using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Accounting.Ai.Anthropic;

/// <summary>
/// Adaptador HTTP de Anthropic (Messages API) tras el puerto <see cref="ILlmProvider"/>.
/// Sin SDK: el mapeo de mensajes, herramientas y uso vive solo aquí, y la clave
/// llega por configuración del servidor (Ai__Anthropic__ApiKey). Sin clave
/// falla cerrado antes de cualquier llamada.
/// </summary>
public sealed class AnthropicLlmProvider : ILlmProvider
{
    // Default reversible: modelo económico con herramientas y visión; se cambia
    // por configuración (Ai__Anthropic__Model) sin recompilar.
    private const string DefaultModel = "claude-haiku-4-5";
    private const string DefaultBaseUrl = "https://api.anthropic.com/v1";
    private const string ApiVersion = "2023-06-01";

    private readonly LlmOptions _options;
    private readonly LlmHttpSender _sender;

    public AnthropicLlmProvider(
        IOptions<LlmOptions> options,
        HttpMessageHandler? handler = null,
        ILogger<AnthropicLlmProvider>? logger = null)
    {
        _options = options.Value;
        _sender = new LlmHttpSender(ProviderKey, handler, logger);
    }

    public string ProviderKey => "anthropic";

    // Capacidades del modelo por defecto; si se cambia el modelo se ajustan
    // por configuración (Ai__Anthropic__MaxContextTokens / MaxOutputTokens).
    public LlmCapabilities Capabilities => new(
        SupportsTools: true,
        SupportsVision: true,
        MaxContextTokens: _options.Anthropic.MaxContextTokens ?? 200_000,
        MaxOutputTokens: _options.Anthropic.MaxOutputTokens ?? 64_000);

    public async Task<LlmCompletion> CompleteAsync(
        LlmCompletionRequest request, CancellationToken cancellationToken)
    {
        _options.Anthropic.RequireConfigured(ProviderKey, "Ai__Anthropic__ApiKey");
        var maxOutputTokens = LlmRequestGuard.EnsureSupported(this, request);
        var model = LlmConfigText.FirstNonEmpty(request.Model, _options.Anthropic.Model, DefaultModel);

        var body = BuildBody(request, model, maxOutputTokens);
        var baseUrl = LlmConfigText.FirstNonEmpty(_options.Anthropic.BaseUrl, DefaultBaseUrl).TrimEnd('/');
        var result = await _sender.PostJsonAsync(
            $"{baseUrl}/messages",
            new Dictionary<string, string>
            {
                ["x-api-key"] = _options.Anthropic.ApiKey!,
                ["anthropic-version"] = ApiVersion
            },
            body.ToJsonString(),
            TimeSpan.FromSeconds(_options.TimeoutSeconds),
            cancellationToken);
        LlmHttpErrors.ThrowIfFailed(ProviderKey, result, ExtractErrorType(result.Body));
        return ParseCompletion(result.Body, model);
    }

    private static JsonObject BuildBody(LlmCompletionRequest request, string model, int maxOutputTokens)
    {
        var body = new JsonObject
        {
            ["model"] = model,
            // Anthropic exige el tope de salida en cada petición.
            ["max_tokens"] = maxOutputTokens,
            ["messages"] = ToMessages(request.Messages)
        };

        // El sistema va aparte, no como mensaje; varios se unen en orden.
        var system = string.Join("\n\n", request.Messages
            .Where(m => m.Role == LlmRole.System && !string.IsNullOrEmpty(m.Text))
            .Select(m => m.Text));
        if (system.Length > 0)
            body["system"] = system;

        if (request.Temperature is { } temperature)
            body["temperature"] = Math.Min(temperature, 1.0); // Rango de Anthropic: 0 a 1.
        if (request.Tools is { Count: > 0 } tools)
        {
            body["tools"] = new JsonArray(tools.Select(tool => (JsonNode)new JsonObject
            {
                ["name"] = tool.Name,
                ["description"] = tool.Description,
                ["input_schema"] = JsonNode.Parse(tool.ParametersSchema.GetRawText())
            }).ToArray());
        }
        return body;
    }

    /// <summary>
    /// Anthropic alterna usuario/asistente: resultados de herramienta seguidos
    /// (o cualquier racha del mismo rol) se funden en un solo mensaje de bloques.
    /// </summary>
    private static JsonArray ToMessages(IReadOnlyList<LlmMessage> messages)
    {
        var grouped = new List<(string Role, JsonArray Blocks)>();
        foreach (var message in messages.Where(m => m.Role != LlmRole.System))
        {
            var role = message.Role == LlmRole.Assistant ? "assistant" : "user";
            if (grouped.Count == 0 || grouped[^1].Role != role)
                grouped.Add((role, new JsonArray()));
            foreach (var block in ToBlocks(message))
                grouped[^1].Blocks.Add(block);
        }
        return new JsonArray(grouped.Select(g => (JsonNode)new JsonObject
        {
            ["role"] = g.Role,
            ["content"] = g.Blocks
        }).ToArray());
    }

    private static IEnumerable<JsonObject> ToBlocks(LlmMessage message)
    {
        if (message.Role == LlmRole.Tool)
        {
            yield return new JsonObject
            {
                ["type"] = "tool_result",
                ["tool_use_id"] = message.ToolCallId,
                ["content"] = message.Text ?? string.Empty
            };
            yield break;
        }
        if (message.Images is { Count: > 0 } images)
        {
            foreach (var image in images)
            {
                yield return new JsonObject
                {
                    ["type"] = "image",
                    ["source"] = new JsonObject
                    {
                        ["type"] = "base64",
                        ["media_type"] = image.MediaType,
                        ["data"] = image.Base64Data
                    }
                };
            }
        }
        if (!string.IsNullOrEmpty(message.Text))
            yield return new JsonObject { ["type"] = "text", ["text"] = message.Text };
        if (message.ToolCalls is { Count: > 0 } calls)
        {
            foreach (var call in calls)
            {
                yield return new JsonObject
                {
                    ["type"] = "tool_use",
                    ["id"] = call.Id,
                    ["name"] = call.Name,
                    ["input"] = ParseArguments(call.ArgumentsJson)
                };
            }
        }
    }

    private static JsonNode ParseArguments(string argumentsJson)
    {
        try
        {
            return JsonNode.Parse(argumentsJson) ?? new JsonObject();
        }
        catch (JsonException)
        {
            // Argumentos que el propio modelo devolvió ilegibles no se inventan:
            // viajan como objeto vacío y la herramienta valida lo que reciba.
            return new JsonObject();
        }
    }

    private LlmCompletion ParseCompletion(string body, string requestedModel)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            var root = json.RootElement;

            var texts = new List<string>();
            var toolCalls = new List<LlmToolCall>();
            foreach (var block in root.GetProperty("content").EnumerateArray())
            {
                switch (block.GetProperty("type").GetString())
                {
                    case "text":
                        texts.Add(block.GetProperty("text").GetString() ?? string.Empty);
                        break;
                    case "tool_use":
                        toolCalls.Add(new LlmToolCall(
                            block.GetProperty("id").GetString() ?? string.Empty,
                            block.GetProperty("name").GetString() ?? string.Empty,
                            block.TryGetProperty("input", out var input) ? input.GetRawText() : "{}"));
                        break;
                }
            }

            var usage = root.TryGetProperty("usage", out var usageElement)
                ? new LlmUsage(
                    usageElement.TryGetProperty("input_tokens", out var inputTokens) ? inputTokens.GetInt32() : 0,
                    usageElement.TryGetProperty("output_tokens", out var outputTokens) ? outputTokens.GetInt32() : 0)
                : new LlmUsage(0, 0);

            return new LlmCompletion(
                ProviderKey,
                root.TryGetProperty("model", out var model) ? model.GetString() ?? requestedModel : requestedModel,
                texts.Count > 0 ? string.Join("\n", texts) : null,
                toolCalls,
                ToStopReason(root.TryGetProperty("stop_reason", out var stop) ? stop.GetString() : null, toolCalls),
                usage);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException
                                       or IndexOutOfRangeException or FormatException)
        {
            throw new LlmInvalidResponseException(ProviderKey);
        }
    }

    private static LlmStopReason ToStopReason(string? stopReason, IReadOnlyList<LlmToolCall> toolCalls) =>
        stopReason switch
        {
            "tool_use" => LlmStopReason.ToolUse,
            "max_tokens" => LlmStopReason.MaxTokens,
            "end_turn" or "stop_sequence" => toolCalls.Count > 0 ? LlmStopReason.ToolUse : LlmStopReason.EndTurn,
            _ => LlmStopReason.Other
        };

    private static string? ExtractErrorType(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            if (json.RootElement.TryGetProperty("error", out var error)
                && error.TryGetProperty("type", out var type)
                && type.ValueKind == JsonValueKind.String)
                return type.GetString();
        }
        catch (JsonException)
        {
            // Cuerpo de error ilegible: el estado HTTP ya clasifica el fallo.
        }
        return null;
    }
}
