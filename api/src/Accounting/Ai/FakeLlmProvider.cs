namespace Accounting.Ai;

/// <summary>
/// Proveedor falso determinista para pruebas (y desarrollo local sin clave):
/// responde lo que se le encole con <see cref="Enqueue"/> y, sin guion, repite
/// el último mensaje de usuario con prefijo [fake]. Registra las peticiones
/// recibidas. Solo se activa si la configuración lo pide explícito
/// (Ai__Provider=fake); nunca es el sustituto silencioso de un proveedor real.
/// </summary>
public sealed class FakeLlmProvider(LlmCapabilities? capabilities = null) : ILlmProvider
{
    private readonly Queue<LlmCompletion> _script = new();

    public string ProviderKey => "fake";

    public LlmCapabilities Capabilities { get; } = capabilities
        ?? new LlmCapabilities(SupportsTools: true, SupportsVision: true,
            MaxContextTokens: 128_000, MaxOutputTokens: 16_384);

    /// <summary>Peticiones recibidas, en orden, para afirmar en pruebas.</summary>
    public List<LlmCompletionRequest> Requests { get; } = [];

    public void Enqueue(LlmCompletion completion) => _script.Enqueue(completion);

    public Task<LlmCompletion> CompleteAsync(
        LlmCompletionRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        LlmRequestGuard.EnsureSupported(this, request);
        Requests.Add(request);
        if (Requests.Count > 100)
            Requests.RemoveAt(0); // Es un singleton: no acumular sin tope en desarrollo.

        if (_script.Count > 0)
            return Task.FromResult(_script.Dequeue() with { ProviderKey = ProviderKey });

        var lastUser = request.Messages.LastOrDefault(m => m.Role == LlmRole.User)?.Text ?? string.Empty;
        var text = $"[fake] {lastUser}";
        return Task.FromResult(new LlmCompletion(
            ProviderKey,
            request.Model ?? "fake-model",
            text,
            [],
            LlmStopReason.EndTurn,
            new LlmUsage(EstimateTokens(request), EstimateTokens(text))));
    }

    // Estimación determinista (4 caracteres por token): suficiente para probar
    // que el consumo viaja en la respuesta, no para facturar.
    private static int EstimateTokens(LlmCompletionRequest request) =>
        Math.Max(1, request.Messages.Sum(m => (m.Text?.Length ?? 0)) / 4);

    private static int EstimateTokens(string text) => Math.Max(1, text.Length / 4);
}
