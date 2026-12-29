using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Accounting.Ai.OpenAi;

/// <summary>
/// Adaptador HTTP de OpenAI (Chat Completions) tras el puerto <see cref="ILlmProvider"/>.
/// Sin SDK: el mapeo de mensajes, herramientas y uso vive solo aquí, y la clave
/// llega por configuración del servidor (Ai__OpenAi__ApiKey). Sin clave falla
/// cerrado antes de cualquier llamada.
/// </summary>
public sealed class OpenAiLlmProvider : ILlmProvider
{
    // Default reversible: modelo económico con herramientas y visión; se cambia
    // por configuración (Ai__OpenAi__Model) sin recompilar.
    private const string DefaultModel = "gpt-4.1-mini";
    private const string DefaultBaseUrl = "https://api.openai.com/v1";

    private readonly LlmOptions _options;
    private readonly LlmHttpSender _sender;

    public OpenAiLlmProvider(
        IOptions<LlmOptions> options,
        HttpMessageHandler? handler = null,
        ILogger<OpenAiLlmProvider>? logger = null)
    {
        _options = options.Value;
        _sender = new LlmHttpSender(ProviderKey, handler, logger);
    }

    public string ProviderKey => "openai";

    // Capacidades del modelo por defecto; si se cambia el modelo se ajustan
    // por configuración (Ai__OpenAi__MaxContextTokens / MaxOutputTokens).
    public LlmCapabilities Capabilities => new(
        SupportsTools: true,
        SupportsVision: true,
        MaxContextTokens: _options.OpenAi.MaxContextTokens ?? 1_047_576,
        MaxOutputTokens: _options.OpenAi.MaxOutputTokens ?? 32_768);

    public async Task<LlmCompletion> CompleteAsync(
        LlmCompletionRequest request, CancellationToken cancellationToken)
    {
        _options.OpenAi.RequireConfigured(ProviderKey, "Ai__OpenAi__ApiKey");
        var maxOutputTokens = LlmRequestGuard.EnsureSupported(this, request);
        var model = LlmConfigText.FirstNonEmpty(request.Model, _options.OpenAi.Model, DefaultModel);

        var body = BuildBody(request, model, maxOutputTokens);
        var baseUrl = LlmConfigText.FirstNonEmpty(_options.OpenAi.BaseUrl, DefaultBaseUrl).TrimEnd('/');
        var result = await _sender.PostJsonAsync(
            $"{baseUrl}/chat/completions",
            new Dictionary<string, string> { ["Authorization"] = $"Bearer {_options.OpenAi.ApiKey}" },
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
            ["messages"] = new JsonArray(request.Messages.Select(ToMessage).ToArray<JsonNode?>()),
            ["max_completion_tokens"] = maxOutputTokens
        };
        if (request.Temperature is { } temperature)
            body["temperature"] = temperature;
        if (request.Tools is { Count: > 0 } tools)
        {
            body["tools"] = new JsonArray(tools.Select(tool => (JsonNode)new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject
                {
                    ["name"] = tool.Name,
                    ["description"] = tool.Description,
                    ["parameters"] = JsonNode.Parse(tool.ParametersSchema.GetRawText())
                }
            }).ToArray());
        }
        return body;
    }

    private static JsonObject ToMessage(LlmMessage message)
    {
        var node = new JsonObject { ["role"] = message.Role.ToString().ToLowerInvariant() };
        switch (message.Role)
        {
            case LlmRole.Tool:
                node["tool_call_id"] = message.ToolCallId;
                node["content"] = message.Text ?? string.Empty;
                break;
            case LlmRole.Assistant when message.ToolCalls is { Count: > 0 } calls:
                node["content"] = message.Text;
                node["tool_calls"] = new JsonArray(calls.Select(call => (JsonNode)new JsonObject
                {
                    ["id"] = call.Id,
                    ["type"] = "function",
                    ["function"] = new JsonObject
                    {
                        ["name"] = call.Name,
                        ["arguments"] = call.ArgumentsJson
                    }
                }).ToArray());
                break;
            case LlmRole.User when message.Images is { Count: > 0 } images:
                var parts = new JsonArray();
                if (!string.IsNullOrEmpty(message.Text))
                    parts.Add(new JsonObject { ["type"] = "text", ["text"] = message.Text });
                foreach (var image in images)
                {
                    parts.Add(new JsonObject
                    {
                        ["type"] = "image_url",
                        ["image_url"] = new JsonObject
                        {
                            ["url"] = $"data:{image.MediaType};base64,{image.Base64Data}"
                        }
                    });
                }
                node["content"] = parts;
                break;
            default:
                node["content"] = message.Text ?? string.Empty;
                break;
        }
        return node;
    }

    private LlmCompletion ParseCompletion(string body, string requestedModel)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            var root = json.RootElement;
            var choice = root.GetProperty("choices")[0];
            var message = choice.GetProperty("message");

            var toolCalls = new List<LlmToolCall>();
            if (message.TryGetProperty("tool_calls", out var calls) && calls.ValueKind == JsonValueKind.Array)
            {
                foreach (var call in calls.EnumerateArray())
                {
                    var function = call.GetProperty("function");
                    toolCalls.Add(new LlmToolCall(
                        call.GetProperty("id").GetString() ?? string.Empty,
                        function.GetProperty("name").GetString() ?? string.Empty,
                        function.TryGetProperty("arguments", out var arguments)
                            ? arguments.GetString() ?? "{}"
                            : "{}"));
                }
            }

            var usage = root.TryGetProperty("usage", out var usageElement)
                ? new LlmUsage(
                    usageElement.TryGetProperty("prompt_tokens", out var input) ? input.GetInt32() : 0,
                    usageElement.TryGetProperty("completion_tokens", out var output) ? output.GetInt32() : 0)
                : new LlmUsage(0, 0);

            return new LlmCompletion(
                ProviderKey,
                root.TryGetProperty("model", out var model) ? model.GetString() ?? requestedModel : requestedModel,
                message.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String
                    ? content.GetString()
                    : null,
                toolCalls,
                ToStopReason(choice.TryGetProperty("finish_reason", out var finish) ? finish.GetString() : null, toolCalls),
                usage);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException
                                       or IndexOutOfRangeException or FormatException)
        {
            throw new LlmInvalidResponseException(ProviderKey);
        }
    }

    private static LlmStopReason ToStopReason(string? finishReason, IReadOnlyList<LlmToolCall> toolCalls) =>
        finishReason switch
        {
            "tool_calls" => LlmStopReason.ToolUse,
            "length" => LlmStopReason.MaxTokens,
            "stop" => toolCalls.Count > 0 ? LlmStopReason.ToolUse : LlmStopReason.EndTurn,
            _ => LlmStopReason.Other
        };

    private static string? ExtractErrorType(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            if (json.RootElement.TryGetProperty("error", out var error))
            {
                if (error.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String)
                    return type.GetString();
                if (error.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.String)
                    return code.GetString();
            }
        }
        catch (JsonException)
        {
            // Cuerpo de error ilegible: el estado HTTP ya clasifica el fallo.
        }
        return null;
    }
}
