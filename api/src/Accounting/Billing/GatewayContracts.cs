using Accounting.Domain.Billing;

namespace Accounting.Billing;

/// <summary>Tokens de aceptación Wompi (términos y habeas data) con los enlaces que el usuario debe ver y aceptar.</summary>
public sealed record AcceptanceTokens(
    string AcceptanceToken, string AcceptancePermalink,
    string PersonalAuthToken, string PersonalAuthPermalink);

/// <summary>
/// Alta de método de pago: la tarjeta se tokeniza en el navegador directo contra la pasarela;
/// a nuestro servidor solo llega el token, nunca número ni CVC.
/// </summary>
public sealed record RegisterPaymentMethodRequest(
    string CardToken, string CustomerEmail, string AcceptanceToken, string PersonalAuthToken);

/// <summary>
/// Fuente de pago registrada. Status AVAILABLE = lista; PENDING = autenticación 3DS en curso y
/// ThreeDsHtml trae el contenido a renderizar en iframe (challenge del banco emisor).
/// </summary>
public sealed record PaymentMethodResult(
    string SourceId, string Status, string? Brand, string? LastFour,
    string? ExpMonth, string? ExpYear, string? ThreeDsStep, string? ThreeDsHtml, string? Error);

public sealed record ChargeRequest(
    string PaymentSourceId, decimal Amount, string CurrencyCode, string Reference, string CustomerEmail);

public sealed record ChargeResult(
    string? TransactionId, SubscriptionChargeStatus Status, string? Error);

/// <summary>Foto de una transacción consultada a la pasarela para cruzar el webhook contra la fuente.</summary>
public sealed record GatewayTransaction(
    string TransactionId, string Reference, long AmountInCents, string CurrencyCode,
    SubscriptionChargeStatus Status, string? Error);

/// <summary>Interfaces segregadas por uso: registrar método, cobrar y consultar no son el mismo consumidor.</summary>
public interface IPaymentMethodRegistrar
{
    string CountryCode { get; }
    string ProviderKey { get; }
    Task<AcceptanceTokens> GetAcceptanceTokensAsync(CancellationToken ct);
    Task<PaymentMethodResult> RegisterAsync(RegisterPaymentMethodRequest request, CancellationToken ct);
    Task<PaymentMethodResult> GetStatusAsync(string paymentSourceId, CancellationToken ct);
}

public interface ISubscriptionCharger
{
    string CountryCode { get; }
    string ProviderKey { get; }
    Task<ChargeResult> ChargeAsync(ChargeRequest request, CancellationToken ct);
    Task<GatewayTransaction?> GetTransactionAsync(string transactionId, CancellationToken ct);
}

/// <summary>Resuelve la pasarela por país; país sin pasarela se rechaza, nunca se sustituye por otra.</summary>
public sealed class PaymentGatewayRegistry(
    IEnumerable<IPaymentMethodRegistrar> registrars,
    IEnumerable<ISubscriptionCharger> chargers)
{
    public IPaymentMethodRegistrar RegistrarFor(string countryCode) =>
        registrars.FirstOrDefault(r => string.Equals(r.CountryCode, countryCode, StringComparison.OrdinalIgnoreCase))
        ?? throw new BillingGatewayNotAvailableException(countryCode);

    public ISubscriptionCharger ChargerFor(string countryCode) =>
        chargers.FirstOrDefault(c => string.Equals(c.CountryCode, countryCode, StringComparison.OrdinalIgnoreCase))
        ?? throw new BillingGatewayNotAvailableException(countryCode);

    public bool HasGatewayFor(string countryCode) =>
        registrars.Any(r => string.Equals(r.CountryCode, countryCode, StringComparison.OrdinalIgnoreCase));
}

public sealed class BillingGatewayNotAvailableException(string countryCode)
    : Exception($"Todavía no hay pasarela de pago configurada para empresas de {countryCode}.")
{
    public string CountryCode { get; } = countryCode;
}

public sealed class BillingGatewayNotConfiguredException(string message) : Exception(message);

public sealed class BillingPlanNotFoundException(string planKey)
    : Exception($"El plan '{planKey}' no existe o no está activo para el país de la empresa.")
{
    public string PlanKey { get; } = planKey;
}

public sealed class SubscriptionNotFoundException()
    : Exception("La empresa activa todavía no tiene suscripción.");

public sealed class PaymentMethodNotReadyException(string? status)
    : Exception(status is null
        ? "La empresa no tiene método de pago registrado."
        : $"El método de pago aún no está disponible (estado {status}); completa la autenticación e intenta de nuevo.")
{
    public string? Status { get; } = status;
}

public sealed class SubscriptionChargeNotDueException()
    : Exception("El periodo actual ya está pagado o la suscripción está cancelada: no hay nada que cobrar.");

public sealed class SubscriptionChargeInProgressException()
    : Exception("Ya hay un cobro en proceso. Espera la confirmación de la pasarela antes de intentar otro.");

public sealed class BillingGatewayUnreachableException()
    : Exception("No se pudo confirmar con la pasarela el cobro anterior; intenta de nuevo en unos minutos.");

public sealed class BillingWebhookSignatureException()
    : Exception("La firma del evento de pago no es válida; el evento fue rechazado.");
