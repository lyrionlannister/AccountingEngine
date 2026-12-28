using System.Text.Json;
using Accounting.Billing.Colombia;
using Accounting.Domain.Billing;
using Accounting.Domain.Notifications;
using Accounting.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Accounting.Billing;

public sealed record WebhookOutcome(string Outcome, bool AlreadyProcessed);

/// <summary>
/// Webhook de pagos sin sesión: verifica checksum antes de procesar, exige ambiente correcto, cruza
/// monto/moneda contra el cobro guardado y re-consulta la transacción a la pasarela. Repetidos y
/// fuera de orden no duplican ni retroceden estados. Nunca registra el payload completo.
/// </summary>
public sealed class PaymentWebhookService(
    IPaymentWebhookRepository webhooks,
    PaymentGatewayRegistry gateways,
    IOptions<BillingOptions> options,
    ILogger<PaymentWebhookService> logger,
    ISystemNotifier? notifier = null)
{
    private readonly BillingOptions _options = options.Value;

    public async Task<WebhookOutcome> HandleWompiAsync(JsonElement root, CancellationToken ct)
    {
        var wompi = _options.Wompi;
        wompi.RequireConfigured();
        if (!WompiEventChecksum.IsValid(root, wompi.EventsSecret!))
            throw new BillingWebhookSignatureException();

        var environment = GetString(root, "environment") ?? string.Empty;
        var eventType = GetString(root, "event") ?? string.Empty;
        var timestamp = root.TryGetProperty("timestamp", out var ts) ? ts.GetRawText() : string.Empty;
        var transaction = root.TryGetProperty("data", out var data)
            && data.TryGetProperty("transaction", out var tx) ? tx : default;
        var transactionId = transaction.ValueKind == JsonValueKind.Object ? GetString(transaction, "id") : null;
        var reference = transaction.ValueKind == JsonValueKind.Object ? GetString(transaction, "reference") : null;
        var status = transaction.ValueKind == JsonValueKind.Object ? GetString(transaction, "status") : null;
        var eventKey = $"{eventType}:{transactionId}:{status}:{timestamp}";

        if (await webhooks.EventAlreadyProcessedAsync("wompi", environment, eventKey, ct))
            return new WebhookOutcome("already_processed", true);

        var outcome = await ProcessAsync(environment, eventType, transaction, transactionId, reference, status, ct);
        // Sin confirmación del proveedor el evento NO se marca procesado: Wompi reintenta y debe poder entrar.
        if (outcome != "provider_unreachable")
            await webhooks.RecordEventAsync(PaymentWebhookEvent.Create(
                "wompi", environment, eventKey, transactionId, reference, outcome, DateTimeOffset.UtcNow), ct);
        logger.LogInformation("Webhook Wompi {Event} tx {TransactionId} resultado {Outcome}",
            eventType, transactionId, outcome);
        return new WebhookOutcome(outcome, false);
    }

    private async Task<string> ProcessAsync(string environment, string eventType, JsonElement transaction,
        string? transactionId, string? reference, string? status, CancellationToken ct)
    {
        if (!string.Equals(environment, _options.Wompi.EventEnvironment, StringComparison.OrdinalIgnoreCase))
            return "wrong_environment";
        if (eventType != "transaction.updated" || transactionId is null || reference is null)
            return "ignored";

        var charge = await webhooks.FindChargeByReferenceAsync(reference, ct);
        if (charge is null) return "unknown_reference";

        var amountInCents = transaction.TryGetProperty("amount_in_cents", out var amount)
            && amount.ValueKind == JsonValueKind.Number ? amount.GetInt64() : -1;
        var currency = GetString(transaction, "currency") ?? string.Empty;
        if (amountInCents != WompiGateway.ToCents(charge.Amount)
            || !string.Equals(currency, charge.CurrencyCode, StringComparison.OrdinalIgnoreCase))
            return "amount_mismatch";

        // Cruce contra la fuente: el estado que manda es el que Wompi reporta al re-consultar.
        var charger = gateways.ChargerFor("CO");
        var confirmed = await charger.GetTransactionAsync(transactionId, ct);
        if (confirmed is null) return "provider_unreachable";
        if (confirmed.Reference != charge.Reference
            || confirmed.AmountInCents != WompiGateway.ToCents(charge.Amount)
            || !string.Equals(confirmed.CurrencyCode, charge.CurrencyCode, StringComparison.OrdinalIgnoreCase))
            return "provider_mismatch";

        var mapped = confirmed.Status;
        if (mapped == SubscriptionChargeStatus.Pending) return "pending";
        var subscription = await webhooks.FindSubscriptionWithChargesAsync(charge.SubscriptionId, ct);
        if (subscription is null) return "unknown_subscription";
        var tracked = subscription.Charges.FirstOrDefault(c => c.Id == charge.Id) ?? charge;
        if (!tracked.ApplyProviderStatus(mapped, transactionId, confirmed.Error, DateTimeOffset.UtcNow))
            return "already_resolved";
        if (mapped == SubscriptionChargeStatus.Approved)
            subscription.MarkChargeApproved(DateTimeOffset.UtcNow, "wompi-webhook");
        else
        {
            subscription.MarkChargeDeclined(DateTimeOffset.UtcNow, _options.GraceDays, _options.RetryDays,
                "wompi-webhook", confirmed.Error);
            await webhooks.SaveAsync(ct);
            if (notifier is not null)
                await notifier.NotifyAdminsAsync(subscription.CompanyId, NotificationKind.ChargeFailed,
                    "Cobro de suscripción no aprobado",
                    "El cobro de tu suscripción fue rechazado y entró en periodo de gracia. Revisa tu método de pago.",
                    "/suscripcion", $"charge-failed:{tracked.Reference}", ct);
            return "declined";
        }
        await webhooks.SaveAsync(ct);
        return mapped == SubscriptionChargeStatus.Approved ? "approved" : "declined";
    }

    private static string? GetString(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object
        && parent.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
