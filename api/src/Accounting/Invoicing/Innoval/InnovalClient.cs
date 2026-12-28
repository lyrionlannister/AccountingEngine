using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Accounting.Invoicing.Innoval;

/// <summary>Cliente HTTP del servicio de facturación detrás de interfaz propia: en pruebas no hay red.</summary>
public interface IInnovalClient
{
    Task<JsonElement> GetAsync(string path, CancellationToken ct);
    Task<JsonElement> PostAsync(string path, object body, string? idempotencyKey, CancellationToken ct);
    Task<byte[]> DownloadAsync(string path, CancellationToken ct);
}

/// <summary>
/// Separa los dos fallos que importan al facturar: sin respuesta cierta (se repite con la misma clave) y rechazo por
/// contenido (hay que corregir). Nunca registra cuerpos: el alta de emisor lleva credenciales.
/// </summary>
public sealed class HttpInnovalClient(IOptions<InnovalOptions> options, HttpMessageHandler? handler = null) : IInnovalClient
{
    private static readonly SocketsHttpHandler SharedHandler = new() { PooledConnectionLifetime = TimeSpan.FromMinutes(5) };
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private readonly InnovalOptions _options = options.Value;

    public async Task<JsonElement> GetAsync(string path, CancellationToken ct) =>
        Parse(await SendAsync(HttpMethod.Get, path, null, null, ct));

    public async Task<JsonElement> PostAsync(string path, object body, string? idempotencyKey, CancellationToken ct) =>
        Parse(await SendAsync(HttpMethod.Post, path, body, idempotencyKey, ct));

    public Task<byte[]> DownloadAsync(string path, CancellationToken ct) => SendAsync(HttpMethod.Get, path, null, null, ct);

    private async Task<byte[]> SendAsync(HttpMethod method, string path, object? body, string? idempotencyKey, CancellationToken ct)
    {
        _options.RequireConfigured();
        using var http = new HttpClient(handler ?? SharedHandler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(30) };
        using var request = new HttpRequestMessage(method, $"{_options.BaseUrl!.TrimEnd('/')}/v1/{path}");
        request.Headers.Add("X-Api-Key", _options.ApiKey);
        if (idempotencyKey is not null) request.Headers.Add("Idempotency-Key", idempotencyKey);
        if (body is not null)
            request.Content = new StringContent(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json");
        try
        {
            using var response = await http.SendAsync(request, ct);
            var content = await response.Content.ReadAsByteArrayAsync(ct);
            if (response.IsSuccessStatusCode) return content;
            if ((int)response.StatusCode >= 500 || response.StatusCode is HttpStatusCode.Unauthorized
                or HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout)
                throw new InvoicingProviderUnavailableException(
                    $"El servicio de facturación no está disponible (código {(int)response.StatusCode}). Intenta de nuevo en unos minutos.");
            throw new InvoicingProviderRejectedException(ReadMessage(content)
                ?? $"El servicio de facturación rechazó la operación (código {(int)response.StatusCode}).");
        }
        catch (HttpRequestException)
        {
            throw new InvoicingProviderUnavailableException(
                "No hubo respuesta del servicio de facturación. Intenta de nuevo en unos minutos.");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new InvoicingProviderUnavailableException(
                "El servicio de facturación tardó demasiado en responder. Intenta de nuevo en unos minutos.");
        }
    }

    private static JsonElement Parse(byte[] content)
    {
        try
        {
            using var json = JsonDocument.Parse(content);
            return json.RootElement.Clone();
        }
        catch (JsonException)
        {
            throw new InvoicingProviderUnavailableException("El servicio de facturación devolvió una respuesta que no se pudo leer.");
        }
    }

    private static string? ReadMessage(byte[] content)
    {
        try
        {
            using var json = JsonDocument.Parse(content);
            return json.RootElement.ValueKind == JsonValueKind.Object
                && json.RootElement.TryGetProperty("message", out var message)
                && message.ValueKind == JsonValueKind.String ? message.GetString() : null;
        }
        catch (JsonException) { return null; }
    }
}
