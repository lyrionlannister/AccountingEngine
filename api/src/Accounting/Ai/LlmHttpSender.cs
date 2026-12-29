using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Accounting.Ai;

/// <summary>Respuesta cruda del transporte; el adaptador interpreta el cuerpo según su proveedor.</summary>
internal sealed record LlmHttpResult(int StatusCode, string Body, TimeSpan? RetryAfter);

/// <summary>
/// Transporte HTTP compartido por los adaptadores: POST JSON con timeout y
/// errores de red tipados. No conoce el formato de ningún proveedor y nunca
/// registra claves, encabezados, prompts ni cuerpos de respuesta.
/// En pruebas se inyecta un <see cref="HttpMessageHandler"/> falso, sin red.
/// </summary>
internal sealed class LlmHttpSender(string providerKey, HttpMessageHandler? handler, ILogger? logger)
{
    // Un solo cliente compartido: crear uno por llamada agota sockets bajo carga.
    private static readonly HttpClient Shared = new() { Timeout = Timeout.InfiniteTimeSpan };

    private readonly HttpClient _http = handler is null
        ? Shared
        : new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };

    public async Task<LlmHttpResult> PostJsonAsync(
        string url, IReadOnlyDictionary<string, string> headers, string jsonBody,
        TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        foreach (var (name, value) in headers)
            request.Headers.TryAddWithoutValidation(name, value);
        request.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        // El timeout es por llamada y viene de configuración; la cancelación de
        // quien llama se respeta tal cual, sin disfrazarla de fallo del proveedor.
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);
        try
        {
            using var response = await _http.SendAsync(request, timeoutSource.Token);
            var body = await response.Content.ReadAsStringAsync(timeoutSource.Token);
            var result = new LlmHttpResult(
                (int)response.StatusCode, body, response.Headers.RetryAfter?.Delta);
            if (!response.IsSuccessStatusCode)
                logger?.LogWarning(
                    "Proveedor de IA {ProviderKey} respondió HTTP {StatusCode}.",
                    providerKey, result.StatusCode);
            return result;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger?.LogWarning(
                "Proveedor de IA {ProviderKey} no respondió dentro de {TimeoutSeconds} s.",
                providerKey, timeout.TotalSeconds);
            throw new LlmProviderUnavailableException(providerKey, "tardó demasiado en responder.");
        }
        catch (HttpRequestException ex)
        {
            logger?.LogWarning(
                "No se pudo conectar con el proveedor de IA {ProviderKey} ({ErrorType}).",
                providerKey, ex.GetType().Name);
            throw new LlmProviderUnavailableException(providerKey, "no se pudo establecer la conexión.");
        }
    }
}

/// <summary>
/// Clasificación común de estados HTTP a errores tipados del puerto, igual para
/// todo proveedor. El tipo de error del proveedor se sanea antes de entrar a un
/// mensaje: solo un identificador corto, nunca el cuerpo de la respuesta (que
/// puede repetir el prompt o datos de la cuenta).
/// </summary>
internal static class LlmHttpErrors
{
    public static void ThrowIfFailed(string providerKey, LlmHttpResult result, string? providerErrorType)
    {
        switch (result.StatusCode)
        {
            case >= 200 and < 300:
                return;
            case 401 or 403:
                throw new LlmAuthenticationException(providerKey);
            case 429:
                throw new LlmRateLimitException(providerKey, result.RetryAfter);
            case >= 500:
                throw new LlmProviderUnavailableException(
                    providerKey, $"respondió HTTP {result.StatusCode}.");
            default:
                throw new LlmRequestRejectedException(
                    providerKey, result.StatusCode, Sanitize(providerErrorType));
        }
    }

    private static string? Sanitize(string? errorType)
    {
        if (string.IsNullOrWhiteSpace(errorType))
            return null;
        var clean = new string(errorType.Where(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '.').ToArray());
        return clean.Length is 0 or > 64 ? null : clean;
    }
}
