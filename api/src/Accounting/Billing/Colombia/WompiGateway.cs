using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Accounting.Domain.Billing;
using Microsoft.Extensions.Options;

namespace Accounting.Billing.Colombia;

/// <summary>Cliente HTTP de Wompi detrás de interfaz propia: en pruebas se sustituye por un fake, sin red.</summary>
public interface IWompiClient
{
    Task<WompiResponse> GetAsync(string path, bool usePrivateKey, CancellationToken ct);
    Task<WompiResponse> PostAsync(string path, object body, bool usePrivateKey, CancellationToken ct);
}

public sealed record WompiResponse(bool Ok, int StatusCode, JsonElement? Data, string? Error);

public sealed class HttpWompiClient(IOptions<BillingOptions> options) : IWompiClient
{
    private readonly WompiOptions _wompi = options.Value.Wompi;

    public Task<WompiResponse> GetAsync(string path, bool usePrivateKey, CancellationToken ct) =>
        SendAsync(HttpMethod.Get, path, null, usePrivateKey, ct);

    public Task<WompiResponse> PostAsync(string path, object body, bool usePrivateKey, CancellationToken ct) =>
        SendAsync(HttpMethod.Post, path, body, usePrivateKey, ct);

    private async Task<WompiResponse> SendAsync(HttpMethod method, string path, object? body, bool usePrivateKey, CancellationToken ct)
    {
        _wompi.RequireConfigured();
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        using var request = new HttpRequestMessage(method, $"{_wompi.BaseUrl}/{path.TrimStart('/')}");
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer", usePrivateKey ? _wompi.PrivateKey : _wompi.PublicKey);
        // GET /merchants/info pide la llave pública en este header (guía de tokens de aceptación).
        if (path.TrimStart('/').StartsWith("merchants/info", StringComparison.Ordinal))
            request.Headers.Add("x-merchant-public-key", _wompi.PublicKey);
        if (body is not null)
            request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        try
        {
            using var response = await http.SendAsync(request, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            JsonElement? data = null;
            string? error = null;
            if (!string.IsNullOrWhiteSpace(text))
            {
                using var json = JsonDocument.Parse(text);
                if (json.RootElement.TryGetProperty("data", out var dataElement))
                    data = dataElement.Clone();
                if (json.RootElement.TryGetProperty("error", out var errorElement))
                    error = ExtractError(errorElement);
            }
            if (!response.IsSuccessStatusCode)
                return new WompiResponse(false, (int)response.StatusCode, data,
                    error ?? $"Wompi respondió {(int)response.StatusCode}.");
            return new WompiResponse(true, (int)response.StatusCode, data, error);
        }
        catch (HttpRequestException ex)
        {
            return new WompiResponse(false, 0, null, $"No se pudo conectar con Wompi: {ex.Message}");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return new WompiResponse(false, 0, null, "Wompi tardó demasiado en responder.");
        }
        catch (JsonException)
        {
            return new WompiResponse(false, 0, null, "Wompi devolvió una respuesta que no se pudo leer.");
        }
    }

    private static string? ExtractError(JsonElement error)
    {
        if (error.TryGetProperty("reason", out var reason) && reason.ValueKind == JsonValueKind.String)
            return reason.GetString();
        if (error.TryGetProperty("messages", out var messages))
            return messages.GetRawText();
        return error.GetRawText();
    }
}

/// <summary>
/// Adaptador Wompi Colombia (sandbox por defecto). Flujo según documentación oficial vigente:
/// tokens de aceptación GET /merchants/info, fuente de pago POST /payment_sources con llave privada
/// (con 3DS activado en la cuenta queda PENDING y se consulta GET /payment_sources/{id} hasta AVAILABLE),
/// cobro POST /transactions con payment_source_id, firma de integridad y recurrent=true (COF).
/// En producción el 3DS de fuentes de pago exige activación por soporte de Wompi; en sandbox se simula.
/// </summary>
public sealed class WompiGateway(IWompiClient client, IOptions<BillingOptions> options)
    : IPaymentMethodRegistrar, ISubscriptionCharger
{
    private readonly WompiOptions _wompi = options.Value.Wompi;

    public string CountryCode => "CO";
    public string ProviderKey => "wompi";

    public async Task<AcceptanceTokens> GetAcceptanceTokensAsync(CancellationToken ct)
    {
        _wompi.RequireConfigured();
        var response = await client.GetAsync("merchants/info", usePrivateKey: false, ct);
        if (!response.Ok || response.Data is null)
            throw new BillingGatewayNotConfiguredException(
                response.Error ?? "Wompi no devolvió los tokens de aceptación.");
        var data = response.Data.Value;
        var acceptance = RequiredObject(data, "presigned_acceptance");
        var personal = RequiredObject(data, "presigned_personal_data_auth");
        return new AcceptanceTokens(
            RequiredString(acceptance, "acceptance_token"), OptionalString(acceptance, "permalink") ?? string.Empty,
            RequiredString(personal, "acceptance_token"), OptionalString(personal, "permalink") ?? string.Empty);
    }

    public async Task<PaymentMethodResult> RegisterAsync(RegisterPaymentMethodRequest request, CancellationToken ct)
    {
        _wompi.RequireConfigured();
        var response = await client.PostAsync("payment_sources", new
        {
            type = "CARD",
            token = request.CardToken,
            customer_email = request.CustomerEmail,
            acceptance_token = request.AcceptanceToken,
            accept_personal_auth = request.PersonalAuthToken
        }, usePrivateKey: true, ct);
        return ToPaymentMethodResult(response);
    }

    public async Task<PaymentMethodResult> GetStatusAsync(string paymentSourceId, CancellationToken ct)
    {
        _wompi.RequireConfigured();
        var response = await client.GetAsync(
            $"payment_sources/{Uri.EscapeDataString(paymentSourceId)}", usePrivateKey: true, ct);
        return ToPaymentMethodResult(response);
    }

    public async Task<ChargeResult> ChargeAsync(ChargeRequest request, CancellationToken ct)
    {
        _wompi.RequireConfigured();
        var tokens = await GetAcceptanceTokensAsync(ct);
        var amountInCents = ToCents(request.Amount);
        var response = await client.PostAsync("transactions", new
        {
            amount_in_cents = amountInCents,
            currency = request.CurrencyCode,
            signature = IntegritySignature(request.Reference, amountInCents, request.CurrencyCode),
            customer_email = request.CustomerEmail,
            payment_method = new { installments = 1 },
            reference = request.Reference,
            payment_source_id = ParseSourceId(request.PaymentSourceId),
            recurrent = true,
            acceptance_token = tokens.AcceptanceToken,
            accept_personal_auth = tokens.PersonalAuthToken
        }, usePrivateKey: true, ct);
        // Sin respuesta o con error del servidor no se sabe si Wompi creó la transacción: queda pendiente.
        // Darla por fallida permitiría un segundo cobro.
        if (response.StatusCode is 0 or >= 500)
            return new ChargeResult(null, SubscriptionChargeStatus.Pending, response.Error);
        if (!response.Ok || response.Data is null)
            return new ChargeResult(null, SubscriptionChargeStatus.Error,
                response.Error ?? "Wompi rechazó la creación de la transacción.");
        var data = response.Data.Value;
        return new ChargeResult(
            OptionalString(data, "id"),
            MapTransactionStatus(OptionalString(data, "status")),
            OptionalString(data, "status_message"));
    }

    public async Task<GatewayTransaction?> GetTransactionAsync(string transactionId, CancellationToken ct)
    {
        _wompi.RequireConfigured();
        var response = await client.GetAsync(
            $"transactions/{Uri.EscapeDataString(transactionId)}", usePrivateKey: true, ct);
        if (!response.Ok || response.Data is null) return null;
        var data = response.Data.Value;
        return new GatewayTransaction(
            OptionalString(data, "id") ?? transactionId,
            OptionalString(data, "reference") ?? string.Empty,
            data.TryGetProperty("amount_in_cents", out var amount) && amount.ValueKind == JsonValueKind.Number
                ? amount.GetInt64() : 0,
            OptionalString(data, "currency") ?? string.Empty,
            MapTransactionStatus(OptionalString(data, "status")),
            OptionalString(data, "status_message"));
    }

    /// <summary>Firma de integridad: SHA256(referencia + montoCentavos + moneda + secretoIntegridad).</summary>
    public string IntegritySignature(string reference, long amountInCents, string currencyCode)
    {
        _wompi.RequireConfigured();
        var payload = string.Create(CultureInfo.InvariantCulture,
            $"{reference}{amountInCents}{currencyCode}{_wompi.IntegritySecret}");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
    }

    public static long ToCents(decimal amount) =>
        (long)Math.Round(amount * 100m, 0, MidpointRounding.AwayFromZero);

    public static SubscriptionChargeStatus MapTransactionStatus(string? status) => status?.ToUpperInvariant() switch
    {
        "APPROVED" => SubscriptionChargeStatus.Approved,
        "DECLINED" or "VOIDED" => SubscriptionChargeStatus.Declined,
        "ERROR" => SubscriptionChargeStatus.Error,
        _ => SubscriptionChargeStatus.Pending
    };

    private static PaymentMethodResult ToPaymentMethodResult(WompiResponse response)
    {
        if (!response.Ok || response.Data is null)
            return new PaymentMethodResult(string.Empty, "ERROR", null, null, null, null, null, null,
                response.Error ?? "Wompi no pudo registrar la fuente de pago.");
        var data = response.Data.Value;
        var publicData = data.TryGetProperty("public_data", out var pd) ? pd : default;
        string? threeDsStep = null;
        string? threeDsHtml = null;
        if (data.TryGetProperty("extra", out var extra)
            && extra.TryGetProperty("three_ds_auth", out var threeDs))
        {
            threeDsStep = OptionalString(threeDs, "current_step");
            threeDsHtml = OptionalString(threeDs, "three_ds_method_data");
        }
        return new PaymentMethodResult(
            ReadId(data),
            OptionalString(data, "status") ?? "ERROR",
            BrandFromBin(publicData.ValueKind == JsonValueKind.Object ? OptionalString(publicData, "bin") : null),
            publicData.ValueKind == JsonValueKind.Object ? OptionalString(publicData, "last_four") : null,
            publicData.ValueKind == JsonValueKind.Object ? OptionalString(publicData, "exp_month") : null,
            publicData.ValueKind == JsonValueKind.Object ? OptionalString(publicData, "exp_year") : null,
            threeDsStep, threeDsHtml, response.Error);
    }

    private static string ReadId(JsonElement data)
    {
        if (!data.TryGetProperty("id", out var id)) return string.Empty;
        return id.ValueKind == JsonValueKind.Number
            ? id.GetInt64().ToString(CultureInfo.InvariantCulture)
            : id.GetString() ?? string.Empty;
    }

    private static object ParseSourceId(string paymentSourceId) =>
        long.TryParse(paymentSourceId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var numeric)
            ? numeric
            : paymentSourceId;

    private static string? BrandFromBin(string? bin)
    {
        if (string.IsNullOrWhiteSpace(bin)) return null;
        return bin[0] switch
        {
            '4' => "Visa",
            '5' or '2' => "Mastercard",
            '3' => "Amex",
            _ => null
        };
    }

    private static JsonElement RequiredObject(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object
            ? value
            : throw new BillingGatewayNotConfiguredException($"Wompi no devolvió '{name}' en los tokens de aceptación.");

    private static string RequiredString(JsonElement parent, string name) =>
        OptionalString(parent, name)
        ?? throw new BillingGatewayNotConfiguredException($"Wompi no devolvió '{name}' en los tokens de aceptación.");

    private static string? OptionalString(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object
        && parent.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
