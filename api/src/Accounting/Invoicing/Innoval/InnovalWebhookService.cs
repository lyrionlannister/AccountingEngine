using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Accounting.Invoicing.Innoval;

public sealed record InnovalWebhookTarget(long CompanyId, string DocumentExternalId);

/// <summary>
/// Autentica el aviso del servicio de facturación, que llega sin sesión, y dice de qué empresa es. La firma es
/// HMAC-SHA256 de <c>marca de tiempo.cuerpo</c>; una marca vieja se rechaza para que no se pueda reenviar un aviso
/// capturado. La empresa sale del emisor guardado aquí, nunca de un dato del aviso.
/// </summary>
public sealed class InnovalWebhookService(IOptions<InnovalOptions> options, IInvoiceIssuerRepository issuers)
{
    private static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(5);

    public async Task<InnovalWebhookTarget?> ResolveAsync(string body, string? timestamp, string? signature, CancellationToken ct)
    {
        if (!IsAuthentic(body, timestamp, signature)) throw new InvoicingWebhookSignatureException();

        string? issuerId, documentId;
        try
        {
            using var json = JsonDocument.Parse(body);
            var data = json.RootElement.GetProperty("data");
            issuerId = data.GetProperty("issuerId").GetString();
            documentId = data.GetProperty("documentId").GetString();
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new ArgumentException("El aviso de facturación no tiene el formato esperado.");
        }
        if (string.IsNullOrWhiteSpace(issuerId) || string.IsNullOrWhiteSpace(documentId)) return null;
        return await issuers.FindCompanyIdByExternalIdAsync(issuerId, ct) is { } companyId
            ? new InnovalWebhookTarget(companyId, documentId) : null;
    }

    private bool IsAuthentic(string body, string? timestamp, string? signature)
    {
        var secret = options.Value.WebhookSecret;
        if (string.IsNullOrWhiteSpace(secret) || string.IsNullOrWhiteSpace(signature)) return false;
        if (!long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            || Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - seconds) > Tolerance.TotalSeconds) return false;
        var expected = Convert.ToHexString(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}"))).ToLowerInvariant();
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(signature.ToLowerInvariant()));
    }
}
