using System.Net;
using System.Text;
using System.Text.Json;
using Accounting.Ai;
using Accounting.Ai.Anthropic;
using Accounting.Ai.OpenAi;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Accounting.Tests;

/// <summary>
/// Contrato de sustitución del puerto LLM: el mismo caso (pedir herramienta,
/// devolver su resultado, cerrar con texto y consumo) pasa igual con el falso
/// y con los adaptadores reales sobre un handler HTTP falso, sin red. Además:
/// mapeo de herramientas ida y vuelta por proveedor, capacidades como datos,
/// fail-closed sin clave y errores tipados sin filtrar secretos.
/// </summary>
public class LlmProviderContractTests
{
    private const string OpenAiKey = "sk-openai-secreta-de-prueba";
    private const string AnthropicKey = "sk-ant-secreta-de-prueba";

    private static readonly LlmToolDefinition ConsultarSaldos = new(
        "consultar_saldos",
        "Consulta el saldo de una cuenta del PUC en el periodo abierto.",
        JsonDocument.Parse("""
            {"type":"object","properties":{"cuenta":{"type":"string"}},"required":["cuenta"]}
            """).RootElement.Clone());

    private static LlmCompletionRequest ToolRequest() => new(
        [LlmMessage.System("Eres el asistente contable de EsQuadra."),
         LlmMessage.User("¿Cuál es el saldo de la cuenta 1105?")],
        Tools: [ConsultarSaldos]);

    private static LlmCompletionRequest FollowUpRequest() => new(
        [LlmMessage.System("Eres el asistente contable de EsQuadra."),
         LlmMessage.User("¿Cuál es el saldo de la cuenta 1105?"),
         LlmMessage.Assistant(null, [new LlmToolCall("call-1", "consultar_saldos", """{"cuenta":"1105"}""")]),
         LlmMessage.ToolResult("call-1", """{"cuenta":"1105","saldo":1250000}""")],
        Tools: [ConsultarSaldos]);

    // ---- Handler HTTP falso: captura la petición y responde lo encolado ----

    private sealed class FakeHandler : HttpMessageHandler
    {
        public List<(string Uri, IReadOnlyDictionary<string, string> Headers, string Body)> Requests { get; } = [];
        public Queue<Func<HttpResponseMessage>> Responses { get; } = new();
        public Exception? Failure { get; set; }
        public TimeSpan Delay { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.RequestUri!.ToString(),
                request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value)), body));
            if (Delay > TimeSpan.Zero)
                await Task.Delay(Delay, cancellationToken);
            if (Failure is not null)
                throw Failure;
            return Responses.Dequeue()();
        }

        public void EnqueueJson(HttpStatusCode status, string json, string? retryAfterSeconds = null)
        {
            Responses.Enqueue(() =>
            {
                var response = new HttpResponseMessage(status)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
                if (retryAfterSeconds is not null)
                    response.Headers.TryAddWithoutValidation("Retry-After", retryAfterSeconds);
                return response;
            });
        }
    }

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception));
    }

    private static IOptions<LlmOptions> Options(
        string? provider = null, bool withKeys = true, double timeoutSeconds = 60) =>
        Microsoft.Extensions.Options.Options.Create(new LlmOptions
        {
            Provider = provider,
            TimeoutSeconds = timeoutSeconds,
            OpenAi = new LlmProviderOptions { ApiKey = withKeys ? OpenAiKey : null },
            Anthropic = new LlmProviderOptions { ApiKey = withKeys ? AnthropicKey : null }
        });

    private const string OpenAiToolCallResponse = """
        {"model":"gpt-4.1-mini","choices":[{"message":{"role":"assistant","content":null,
        "tool_calls":[{"id":"call-1","type":"function","function":{"name":"consultar_saldos",
        "arguments":"{\"cuenta\":\"1105\"}"}}]},"finish_reason":"tool_calls"}],
        "usage":{"prompt_tokens":120,"completion_tokens":18}}
        """;

    private const string OpenAiFinalResponse = """
        {"model":"gpt-4.1-mini","choices":[{"message":{"role":"assistant",
        "content":"El saldo de la cuenta 1105 es $1.250.000."},"finish_reason":"stop"}],
        "usage":{"prompt_tokens":180,"completion_tokens":24}}
        """;

    private const string AnthropicToolCallResponse = """
        {"model":"claude-haiku-4-5","content":[{"type":"tool_use","id":"call-1",
        "name":"consultar_saldos","input":{"cuenta":"1105"}}],"stop_reason":"tool_use",
        "usage":{"input_tokens":120,"output_tokens":18}}
        """;

    private const string AnthropicFinalResponse = """
        {"model":"claude-haiku-4-5","content":[{"type":"text",
        "text":"El saldo de la cuenta 1105 es $1.250.000."}],"stop_reason":"end_turn",
        "usage":{"input_tokens":180,"output_tokens":24}}
        """;

    private static (ILlmProvider Provider, FakeHandler Handler) Build(string providerKey)
    {
        var handler = new FakeHandler();
        ILlmProvider provider = providerKey switch
        {
            "openai" => new OpenAiLlmProvider(Options(), handler),
            "anthropic" => new AnthropicLlmProvider(Options(), handler),
            _ => BuildFake()
        };
        if (providerKey == "openai")
        {
            handler.EnqueueJson(HttpStatusCode.OK, OpenAiToolCallResponse);
            handler.EnqueueJson(HttpStatusCode.OK, OpenAiFinalResponse);
        }
        if (providerKey == "anthropic")
        {
            handler.EnqueueJson(HttpStatusCode.OK, AnthropicToolCallResponse);
            handler.EnqueueJson(HttpStatusCode.OK, AnthropicFinalResponse);
        }
        return (provider, handler);
    }

    private static FakeLlmProvider BuildFake()
    {
        var fake = new FakeLlmProvider();
        fake.Enqueue(new LlmCompletion("fake", "fake-model", null,
            [new LlmToolCall("call-1", "consultar_saldos", """{"cuenta":"1105"}""")],
            LlmStopReason.ToolUse, new LlmUsage(120, 18)));
        fake.Enqueue(new LlmCompletion("fake", "fake-model",
            "El saldo de la cuenta 1105 es $1.250.000.", [],
            LlmStopReason.EndTurn, new LlmUsage(180, 24)));
        return fake;
    }

    // ---- El mismo caso contra los tres proveedores ----

    [Theory]
    [InlineData("fake")]
    [InlineData("openai")]
    [InlineData("anthropic")]
    public async Task MismoCaso_PedirHerramienta_YCerrarConTexto(string providerKey)
    {
        var (provider, _) = Build(providerKey);

        var first = await provider.CompleteAsync(ToolRequest(), CancellationToken.None);
        Assert.Equal(providerKey, first.ProviderKey);
        Assert.Equal(LlmStopReason.ToolUse, first.StopReason);
        var call = Assert.Single(first.ToolCalls);
        Assert.Equal("consultar_saldos", call.Name);
        Assert.Contains("1105", call.ArgumentsJson);
        Assert.Equal(120, first.Usage.InputTokens);
        Assert.Equal(18, first.Usage.OutputTokens);
        Assert.Equal(138, first.Usage.TotalTokens);

        var second = await provider.CompleteAsync(FollowUpRequest(), CancellationToken.None);
        Assert.Equal(LlmStopReason.EndTurn, second.StopReason);
        Assert.Empty(second.ToolCalls);
        Assert.Contains("1.250.000", second.Text);
        Assert.Equal(204, second.Usage.TotalTokens);
    }

    [Theory]
    [InlineData("fake")]
    [InlineData("openai")]
    [InlineData("anthropic")]
    public void Capacidades_DeclaradasComoDatos(string providerKey)
    {
        var (provider, _) = Build(providerKey);
        Assert.True(provider.Capabilities.SupportsTools);
        Assert.True(provider.Capabilities.SupportsVision);
        Assert.True(provider.Capabilities.MaxContextTokens > 0);
        Assert.True(provider.Capabilities.MaxOutputTokens > 0);
    }

    // ---- Mapeo de salida por proveedor (herramientas ida y vuelta) ----

    [Fact]
    public async Task OpenAi_MapeaHerramienta_YResultadoDeHerramienta()
    {
        var (provider, handler) = Build("openai");
        await provider.CompleteAsync(ToolRequest(), CancellationToken.None);
        await provider.CompleteAsync(FollowUpRequest(), CancellationToken.None);

        var (uri, headers, body) = handler.Requests[0];
        Assert.Equal("https://api.openai.com/v1/chat/completions", uri);
        Assert.Equal($"Bearer {OpenAiKey}", headers["Authorization"]);
        using var first = JsonDocument.Parse(body);
        var tool = first.RootElement.GetProperty("tools")[0].GetProperty("function");
        Assert.Equal("consultar_saldos", tool.GetProperty("name").GetString());
        Assert.Equal("object", tool.GetProperty("parameters").GetProperty("type").GetString());
        Assert.Equal("system", first.RootElement.GetProperty("messages")[0].GetProperty("role").GetString());

        using var second = JsonDocument.Parse(handler.Requests[1].Body);
        var messages = second.RootElement.GetProperty("messages");
        var assistantCall = messages[2].GetProperty("tool_calls")[0];
        Assert.Equal("call-1", assistantCall.GetProperty("id").GetString());
        Assert.Contains("1105", assistantCall.GetProperty("function").GetProperty("arguments").GetString());
        Assert.Equal("tool", messages[3].GetProperty("role").GetString());
        Assert.Equal("call-1", messages[3].GetProperty("tool_call_id").GetString());
        Assert.Contains("1250000", messages[3].GetProperty("content").GetString());
    }

    [Fact]
    public async Task Anthropic_MapeaHerramienta_SistemaAparte_YResultadoDeHerramienta()
    {
        var (provider, handler) = Build("anthropic");
        await provider.CompleteAsync(ToolRequest(), CancellationToken.None);
        await provider.CompleteAsync(FollowUpRequest(), CancellationToken.None);

        var (uri, headers, body) = handler.Requests[0];
        Assert.Equal("https://api.anthropic.com/v1/messages", uri);
        Assert.Equal(AnthropicKey, headers["x-api-key"]);
        Assert.Equal("2023-06-01", headers["anthropic-version"]);
        using var first = JsonDocument.Parse(body);
        Assert.Contains("asistente contable", first.RootElement.GetProperty("system").GetString());
        Assert.True(first.RootElement.GetProperty("max_tokens").GetInt32() > 0);
        var tool = first.RootElement.GetProperty("tools")[0];
        Assert.Equal("consultar_saldos", tool.GetProperty("name").GetString());
        Assert.Equal("object", tool.GetProperty("input_schema").GetProperty("type").GetString());
        // El sistema no viaja como mensaje.
        Assert.Equal("user", first.RootElement.GetProperty("messages")[0].GetProperty("role").GetString());

        using var second = JsonDocument.Parse(handler.Requests[1].Body);
        var messages = second.RootElement.GetProperty("messages");
        var toolUse = messages[1].GetProperty("content")[0];
        Assert.Equal("tool_use", toolUse.GetProperty("type").GetString());
        Assert.Equal("1105", toolUse.GetProperty("input").GetProperty("cuenta").GetString());
        var toolResult = messages[2].GetProperty("content")[0];
        Assert.Equal("tool_result", toolResult.GetProperty("type").GetString());
        Assert.Equal("call-1", toolResult.GetProperty("tool_use_id").GetString());
        Assert.Contains("1250000", toolResult.GetProperty("content").GetString());
    }

    [Theory]
    [InlineData("openai")]
    [InlineData("anthropic")]
    public async Task Vision_SeMapeaSegunProveedor(string providerKey)
    {
        var handler = new FakeHandler();
        ILlmProvider provider = providerKey == "openai"
            ? new OpenAiLlmProvider(Options(), handler)
            : new AnthropicLlmProvider(Options(), handler);
        handler.EnqueueJson(HttpStatusCode.OK,
            providerKey == "openai" ? OpenAiFinalResponse : AnthropicFinalResponse);

        var request = new LlmCompletionRequest(
        [
            new LlmMessage(LlmRole.User, "Lee esta factura.",
                Images: [new LlmImageContent("image/png", "aGVsbG8=")])
        ]);
        await provider.CompleteAsync(request, CancellationToken.None);

        var body = handler.Requests[0].Body;
        Assert.Contains("aGVsbG8=", body);
        Assert.Contains(providerKey == "openai" ? "image_url" : "base64", body);
        Assert.Contains("image/png", body);
    }

    // ---- Fail-closed y registro por configuración ----

    [Theory]
    [InlineData("openai")]
    [InlineData("anthropic")]
    public async Task SinClave_FallaCerrado_SinSalirALaRed(string providerKey)
    {
        var handler = new FakeHandler();
        ILlmProvider provider = providerKey == "openai"
            ? new OpenAiLlmProvider(Options(withKeys: false), handler)
            : new AnthropicLlmProvider(Options(withKeys: false), handler);

        var error = await Assert.ThrowsAsync<LlmNotConfiguredException>(
            () => provider.CompleteAsync(ToolRequest(), CancellationToken.None));
        Assert.Contains("Ai__", error.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public void Registro_ResuelveElConfigurado_YFallaCerradoSinConfiguracion()
    {
        ILlmProvider[] providers =
            [new OpenAiLlmProvider(Options()), new AnthropicLlmProvider(Options()), new FakeLlmProvider()];

        Assert.Equal("anthropic", new LlmProviderRegistry(providers, Options("anthropic")).Resolve().ProviderKey);
        Assert.Equal("openai", new LlmProviderRegistry(providers, Options("OpenAI")).Resolve().ProviderKey);
        Assert.Throws<LlmNotConfiguredException>(
            () => new LlmProviderRegistry(providers, Options(provider: null)).Resolve());
        Assert.Throws<LlmNotConfiguredException>(
            () => new LlmProviderRegistry(providers, Options("proveedor-que-no-existe")).Resolve());
    }

    [Fact]
    public void Registro_ClaveDuplicada_EsErrorDeArranque()
    {
        Assert.Throws<InvalidOperationException>(() => new LlmProviderRegistry(
            [new FakeLlmProvider(), new FakeLlmProvider()], Options("fake")));
    }

    // ---- Capacidades y validación compartida ----

    [Fact]
    public async Task SinCapacidadDeclarada_SeRechazaAntesDeLlamar()
    {
        var sinHerramientas = new FakeLlmProvider(
            new LlmCapabilities(SupportsTools: false, SupportsVision: false, 1_000, 100));
        var error = await Assert.ThrowsAsync<LlmCapabilityNotSupportedException>(
            () => sinHerramientas.CompleteAsync(ToolRequest(), CancellationToken.None));
        Assert.Equal("herramientas", error.Capability);

        var conImagen = new LlmCompletionRequest(
            [new LlmMessage(LlmRole.User, "Lee esto.", Images: [new LlmImageContent("image/png", "aGVsbG8=")])]);
        error = await Assert.ThrowsAsync<LlmCapabilityNotSupportedException>(
            () => sinHerramientas.CompleteAsync(conImagen, CancellationToken.None));
        Assert.Equal("visión", error.Capability);

        await Assert.ThrowsAsync<LlmInvalidRequestException>(
            () => sinHerramientas.CompleteAsync(new LlmCompletionRequest([]), CancellationToken.None));
    }

    [Fact]
    public async Task TopeDeSalida_SeRecortaALaCapacidadDeclarada()
    {
        var handler = new FakeHandler();
        handler.EnqueueJson(HttpStatusCode.OK, AnthropicFinalResponse);
        var provider = new AnthropicLlmProvider(Options(), handler);

        await provider.CompleteAsync(
            new LlmCompletionRequest([LlmMessage.User("Hola")], MaxOutputTokens: 999_999),
            CancellationToken.None);

        using var body = JsonDocument.Parse(handler.Requests[0].Body);
        Assert.Equal(provider.Capabilities.MaxOutputTokens,
            body.RootElement.GetProperty("max_tokens").GetInt32());
    }

    // ---- Errores tipados, sin filtrar secretos ----

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, typeof(LlmAuthenticationException))]
    [InlineData(HttpStatusCode.Forbidden, typeof(LlmAuthenticationException))]
    [InlineData(HttpStatusCode.TooManyRequests, typeof(LlmRateLimitException))]
    [InlineData(HttpStatusCode.BadRequest, typeof(LlmRequestRejectedException))]
    [InlineData(HttpStatusCode.InternalServerError, typeof(LlmProviderUnavailableException))]
    public async Task ErroresHttp_SeClasificanPorTipo_SinFiltrarLaClave(
        HttpStatusCode status, Type expected)
    {
        var handler = new FakeHandler();
        // El cuerpo de error repite la clave a propósito: no debe salir en el mensaje ni en el log.
        handler.EnqueueJson(status,
            "{\"error\":{\"type\":\"invalid_request_error\",\"message\":\"clave " + OpenAiKey + " rechazada\"}}",
            retryAfterSeconds: "7");
        var logger = new ListLogger<OpenAiLlmProvider>();
        var provider = new OpenAiLlmProvider(Options(), handler, logger);

        var error = await Assert.ThrowsAsync(expected,
            () => provider.CompleteAsync(ToolRequest(), CancellationToken.None));

        Assert.DoesNotContain(OpenAiKey, error.Message);
        Assert.All(logger.Messages, m => Assert.DoesNotContain(OpenAiKey, m));
        if (error is LlmRateLimitException rateLimit)
            Assert.Equal(TimeSpan.FromSeconds(7), rateLimit.RetryAfter);
        if (error is LlmRequestRejectedException rejected)
            Assert.Equal("invalid_request_error", rejected.ProviderErrorType);
    }

    [Fact]
    public async Task RedCaida_YTimeout_SonProveedorNoDisponible()
    {
        var handler = new FakeHandler { Failure = new HttpRequestException("dns") };
        var provider = new AnthropicLlmProvider(Options(), handler);
        await Assert.ThrowsAsync<LlmProviderUnavailableException>(
            () => provider.CompleteAsync(ToolRequest(), CancellationToken.None));

        var slowHandler = new FakeHandler { Delay = TimeSpan.FromSeconds(5) };
        var slowProvider = new OpenAiLlmProvider(Options(timeoutSeconds: 0.1), slowHandler);
        await Assert.ThrowsAsync<LlmProviderUnavailableException>(
            () => slowProvider.CompleteAsync(ToolRequest(), CancellationToken.None));
    }

    [Fact]
    public async Task RespuestaIlegible_EsErrorTipado()
    {
        var handler = new FakeHandler();
        handler.EnqueueJson(HttpStatusCode.OK, """{"otra":"cosa"}""");
        var provider = new OpenAiLlmProvider(Options(), handler);
        await Assert.ThrowsAsync<LlmInvalidResponseException>(
            () => provider.CompleteAsync(ToolRequest(), CancellationToken.None));
    }

    [Fact]
    public async Task Falso_SinGuion_EsDeterminista_YRegistraLaPeticion()
    {
        var fake = new FakeLlmProvider();
        var request = new LlmCompletionRequest([LlmMessage.User("¿Saldo de bancos?")]);

        var first = await fake.CompleteAsync(request, CancellationToken.None);
        var second = await fake.CompleteAsync(request, CancellationToken.None);

        Assert.Equal(first.Text, second.Text);
        Assert.Equal("[fake] ¿Saldo de bancos?", first.Text);
        Assert.Equal(2, fake.Requests.Count);
        Assert.True(first.Usage.TotalTokens > 0);
    }
}
