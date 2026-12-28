using Accounting.Domain.Billing;
using Accounting.Domain.Notifications;
using Accounting.Notifications;
using Accounting.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Shared;

namespace Accounting.Billing;

public sealed record BillingPlanDto(string Key, string Name, string CountryCode, string CurrencyCode,
    decimal Price, int PeriodMonths, int TrialDays, int MaxCompanies, int MaxUsers);

public sealed record SubscriptionDto(Guid PublicId, string PlanKey, string PlanName, decimal Price,
    string CurrencyCode, int PeriodMonths, string Status, string ProviderKey, string ProviderEnvironment,
    string? CardBrand, string? CardLastFour, string? CardExpMonth, string? CardExpYear,
    string? PaymentSourceStatus, DateTimeOffset? TrialEndsAt, DateTimeOffset? CurrentPeriodEnd,
    DateTimeOffset? NextChargeAt, bool CancelAtPeriodEnd, bool ChargeDue);

public sealed record BillingOverviewDto(
    string CountryCode, bool GatewayAvailable, string? ProviderKey, string? ProviderEnvironment,
    IReadOnlyList<BillingPlanDto> Plans, SubscriptionDto? Subscription);

public sealed record CheckoutConfigDto(
    string ProviderKey, string Environment, string PublicKey,
    string AcceptanceToken, string AcceptancePermalink,
    string PersonalAuthToken, string PersonalAuthPermalink);

public sealed record CheckoutInput(string PlanKey, string CustomerEmail, string CardToken,
    string AcceptanceToken, string PersonalAuthToken, string Actor);

public sealed record CheckoutResultDto(SubscriptionDto Subscription, string PaymentSourceStatus,
    string? ThreeDsStep, string? ThreeDsHtml, bool ChargeAttempted, string? ChargeStatus, string? Message);

/// <summary>
/// Caso de uso comercial: planes por configuración, alta/cambio de suscripción con método de pago,
/// cobro del periodo y cancelación. Solo Admin gestiona; la empresa sale del contexto validado por
/// membresía, nunca de un id que mande el cliente. No conoce Wompi: solo las interfaces por país.
/// </summary>
public sealed class SubscriptionsService(
    ISubscriptionRepository subscriptions,
    PaymentGatewayRegistry gateways,
    IOptions<BillingOptions> options,
    ICurrentCompanyContext currentCompany,
    ILogger<SubscriptionsService> logger,
    ISystemNotifier? notifier = null)
{
    private readonly BillingOptions _options = options.Value;

    public BillingOverviewDto Overview()
    {
        var plans = ActivePlansFor(currentCompany.CountryCode).Select(ToDto).ToList();
        return new BillingOverviewDto(currentCompany.CountryCode,
            gateways.HasGatewayFor(currentCompany.CountryCode),
            gateways.HasGatewayFor(currentCompany.CountryCode) ? gateways.RegistrarFor(currentCompany.CountryCode).ProviderKey : null,
            _options.Wompi.Environment, plans, null);
    }

    public async Task<BillingOverviewDto> OverviewAsync(CancellationToken ct)
    {
        var overview = Overview();
        var subscription = await subscriptions.FindByCompanyAsync(currentCompany.CompanyId, ct);
        return overview with { Subscription = subscription is null ? null : ToDto(subscription) };
    }

    public IReadOnlyList<BillingPlanDto> Plans() =>
        ActivePlansFor(currentCompany.CountryCode).Select(ToDto).ToList();

    public async Task<CheckoutConfigDto> CheckoutConfigAsync(CancellationToken ct)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");
        var registrar = gateways.RegistrarFor(currentCompany.CountryCode);
        var tokens = await registrar.GetAcceptanceTokensAsync(ct);
        return new CheckoutConfigDto(registrar.ProviderKey, _options.Wompi.Environment,
            _options.Wompi.PublicKey ?? string.Empty,
            tokens.AcceptanceToken, tokens.AcceptancePermalink,
            tokens.PersonalAuthToken, tokens.PersonalAuthPermalink);
    }

    /// <summary>
    /// Registra el método de pago y deja la suscripción en prueba (primera vez) o cobra de una vez
    /// (sin prueba vigente). Si la fuente queda PENDING por 3DS, no se cobra hasta que esté AVAILABLE.
    /// </summary>
    public async Task<CheckoutResultDto> CheckoutAsync(CheckoutInput input, CancellationToken ct)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");
        var registrar = gateways.RegistrarFor(currentCompany.CountryCode);
        var plan = RequirePlan(input.PlanKey);
        var now = DateTimeOffset.UtcNow;

        var method = await registrar.RegisterAsync(new RegisterPaymentMethodRequest(
            input.CardToken, input.CustomerEmail, input.AcceptanceToken, input.PersonalAuthToken), ct);
        if (string.IsNullOrWhiteSpace(method.SourceId) || method.Status is "DECLINED" or "ERROR")
            throw new PaymentMethodNotReadyException(method.Error ?? method.Status);

        var subscription = await subscriptions.FindByCompanyAsync(currentCompany.CompanyId, ct);
        var firstTime = subscription is null;
        if (subscription is null)
        {
            subscription = Subscription.StartTrial(currentCompany.CompanyId, currentCompany.CountryCode,
                plan.CurrencyCode, plan.Key, plan.Name, plan.Price, plan.PeriodMonths, plan.TrialDays,
                registrar.ProviderKey, _options.Wompi.Environment, input.Actor, now);
            await subscriptions.AddAsync(subscription, ct);
        }
        else
        {
            subscription.ChangePlan(plan.Key, plan.Name, plan.Price, plan.PeriodMonths, input.Actor, now);
        }
        subscription.AttachPaymentMethod(method.SourceId, method.Status, method.Brand, method.LastFour,
            method.ExpMonth, method.ExpYear, input.CustomerEmail, input.Actor, now);
        await subscriptions.SaveAsync(ct);

        logger.LogInformation("Suscripción {Plan} empresa {CompanyId} método {MethodStatus}",
            plan.Key, currentCompany.CompanyId, method.Status);

        var inTrial = firstTime && plan.TrialDays > 0;
        if (!subscription.PaymentMethodReady)
            return new CheckoutResultDto(ToDto(subscription), method.Status, method.ThreeDsStep, method.ThreeDsHtml,
                false, null, "Completa la autenticación 3D Secure de tu banco para activar el método de pago.");
        if (inTrial)
            return new CheckoutResultDto(ToDto(subscription), method.Status, null, null,
                false, null, $"Prueba gratuita hasta el {subscription.TrialEndsAt:yyyy-MM-dd}; el primer cobro será ese día.");

        if (!subscription.IsChargeDue(DateTimeOffset.UtcNow))
            return new CheckoutResultDto(ToDto(subscription), method.Status, null, null,
                false, null, "Método de pago actualizado; tu periodo actual ya está pagado.");

        var charge = await ChargeCurrentPeriodAsync(subscription, input.Actor, ct);
        return new CheckoutResultDto(ToDto(subscription), method.Status, null, null,
            true, charge.Status.ToString(),
            charge.Status switch
            {
                SubscriptionChargeStatus.Approved => "Pago aprobado; tu suscripción quedó activa.",
                SubscriptionChargeStatus.Pending => "El cobro está en proceso; te avisaremos cuando la pasarela lo confirme.",
                _ => "El cobro no fue aprobado; revisa tu tarjeta e intenta de nuevo."
            });
    }

    /// <summary>Consulta la fuente de pago (polling 3DS) y, si quedó disponible y hay cobro debido, lo intenta.</summary>
    public async Task<CheckoutResultDto> RefreshPaymentMethodAsync(string actor, CancellationToken ct)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");
        var subscription = await RequireSubscriptionAsync(ct);
        if (subscription.PaymentSourceId is null) throw new PaymentMethodNotReadyException(null);
        var registrar = gateways.RegistrarFor(currentCompany.CountryCode);
        var method = await registrar.GetStatusAsync(subscription.PaymentSourceId, ct);
        // Polling 3DS: si la fuente es la misma solo cambia el estado, sin evento de auditoría por consulta.
        if (method.SourceId == subscription.PaymentSourceId)
            subscription.UpdatePaymentSourceStatus(method.Status, DateTimeOffset.UtcNow);
        else
            subscription.AttachPaymentMethod(method.SourceId, method.Status, method.Brand ?? subscription.CardBrand,
                method.LastFour ?? subscription.CardLastFour, method.ExpMonth ?? subscription.CardExpMonth,
                method.ExpYear ?? subscription.CardExpYear, subscription.CustomerEmail ?? string.Empty, actor,
                DateTimeOffset.UtcNow);
        await subscriptions.SaveAsync(ct);

        if (!subscription.PaymentMethodReady)
            return new CheckoutResultDto(ToDto(subscription), method.Status, method.ThreeDsStep, method.ThreeDsHtml,
                false, null, method.Status == "PENDING"
                    ? "Autenticación 3D Secure en curso."
                    : "El método de pago no quedó disponible; registra otra tarjeta.");
        if (subscription.EffectiveStatus(DateTimeOffset.UtcNow) == SubscriptionStatus.Trial)
            return new CheckoutResultDto(ToDto(subscription), method.Status, null, null,
                false, null, "Método de pago listo; estás en prueba gratuita.");
        if (!subscription.IsChargeDue(DateTimeOffset.UtcNow))
            return new CheckoutResultDto(ToDto(subscription), method.Status, null, null,
                false, null, "Método de pago listo; tu periodo actual ya está pagado.");
        var charge = await ChargeCurrentPeriodAsync(subscription, actor, ct);
        return new CheckoutResultDto(ToDto(subscription), method.Status, null, null,
            true, charge.Status.ToString(), null);
    }

    /// <summary>Cobro manual/reintento del periodo debido (Admin). El cobro automático por fecha queda para un worker.</summary>
    public async Task<SubscriptionDto> ChargeNowAsync(string actor, CancellationToken ct)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");
        var subscription = await RequireSubscriptionAsync(ct);
        if (!subscription.PaymentMethodReady)
            throw new PaymentMethodNotReadyException(subscription.PaymentSourceStatus);
        if (!subscription.IsChargeDue(DateTimeOffset.UtcNow))
            throw new SubscriptionChargeNotDueException();
        await ChargeCurrentPeriodAsync(subscription, actor, ct);
        return ToDto(subscription);
    }

    public async Task<SubscriptionDto> CancelAsync(bool atPeriodEnd, string actor, CancellationToken ct)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");
        var subscription = await RequireSubscriptionAsync(ct);
        subscription.Cancel(atPeriodEnd, actor, DateTimeOffset.UtcNow);
        await subscriptions.SaveAsync(ct);
        return ToDto(subscription);
    }

    /// <summary>
    /// Crea el cobro con referencia única, lo guarda antes de llamar a la pasarela (idempotencia) y aplica
    /// el resultado. Si la pasarela deja la transacción PENDING, el webhook la resuelve después. Con un cobro
    /// anterior sin resolver no se crea otro: primero se le pregunta a la pasarela qué pasó con él.
    /// </summary>
    internal async Task<SubscriptionCharge> ChargeCurrentPeriodAsync(
        Subscription subscription, string actor, CancellationToken ct)
    {
        var charger = gateways.ChargerFor(subscription.CountryCode);
        if (subscription.Charges.FirstOrDefault(c => c.Status == SubscriptionChargeStatus.Pending) is { } pending
            && await ResolvePendingChargeAsync(subscription, pending, charger, actor, ct))
            return pending;

        var now = DateTimeOffset.UtcNow;
        var reference = $"esquadra-{subscription.CompanyId}-{now:yyyyMMddHHmmss}-{Guid.NewGuid():N}";
        if (reference.Length > 60) reference = reference[..60];
        var charge = SubscriptionCharge.Create(subscription.CompanyId, subscription.Id, reference,
            subscription.Price, subscription.CurrencyCode, now);
        subscription.Charges.Add(charge);
        await subscriptions.SaveAsync(ct);

        ChargeResult result;
        try
        {
            result = await charger.ChargeAsync(new ChargeRequest(
                subscription.PaymentSourceId!, subscription.Price, subscription.CurrencyCode,
                reference, subscription.CustomerEmail ?? string.Empty), ct);
        }
        catch (BillingGatewayNotConfiguredException ex)
        {
            // Falla antes de crear la transacción: el intento se cierra para no bloquear el siguiente.
            charge.ApplyProviderStatus(SubscriptionChargeStatus.Error, null, ex.Message, DateTimeOffset.UtcNow);
            await subscriptions.SaveAsync(ct);
            throw;
        }
        await ApplyResultAsync(subscription, charge, result, actor, ct);
        return charge;
    }

    /// <summary>
    /// Wompi reintenta sus eventos durante un día. Un cobro sin transacción conocida que pasó este plazo sin
    /// webhook se da por no creado; si aun así llegara aprobado, el webhook todavía puede aplicarlo.
    /// </summary>
    private static readonly TimeSpan UnknownChargeTimeout = TimeSpan.FromHours(48);

    /// <summary>Devuelve true si el cobro anterior quedó resuelto y es el resultado de este intento.</summary>
    private async Task<bool> ResolvePendingChargeAsync(Subscription subscription, SubscriptionCharge pending,
        ISubscriptionCharger charger, string actor, CancellationToken ct)
    {
        if (pending.ProviderTransactionId is null)
        {
            if (DateTimeOffset.UtcNow - pending.CreatedAt < UnknownChargeTimeout)
                throw new SubscriptionChargeInProgressException();
            pending.ApplyProviderStatus(SubscriptionChargeStatus.Error, null,
                "La pasarela nunca confirmó la transacción.", DateTimeOffset.UtcNow);
            await subscriptions.SaveAsync(ct);
            return false;
        }

        var transaction = await charger.GetTransactionAsync(pending.ProviderTransactionId, ct)
            ?? throw new BillingGatewayUnreachableException();
        if (transaction.Status == SubscriptionChargeStatus.Pending)
            throw new SubscriptionChargeInProgressException();
        await ApplyResultAsync(subscription, pending,
            new ChargeResult(transaction.TransactionId, transaction.Status, transaction.Error), actor, ct);
        return true;
    }

    private async Task ApplyResultAsync(Subscription subscription, SubscriptionCharge charge, ChargeResult result,
        string actor, CancellationToken ct)
    {
        if (charge.ApplyProviderStatus(result.Status, result.TransactionId, result.Error, DateTimeOffset.UtcNow))
        {
            if (result.Status == SubscriptionChargeStatus.Approved)
                subscription.MarkChargeApproved(DateTimeOffset.UtcNow, actor);
            else
            {
                subscription.MarkChargeDeclined(DateTimeOffset.UtcNow, _options.GraceDays, _options.RetryDays, actor, result.Error);
                if (notifier is not null)
                    await notifier.NotifyAdminsAsync(subscription.CompanyId, NotificationKind.ChargeFailed,
                        "Cobro de suscripción no aprobado",
                        "El cobro de tu suscripción fue rechazado y entró en periodo de gracia. Revisa tu método de pago.",
                        "/suscripcion", $"charge-failed:{charge.Reference}", ct);
            }
        }
        await subscriptions.SaveAsync(ct);
        logger.LogInformation("Cobro {Reference} empresa {CompanyId} estado {Status}",
            charge.Reference, subscription.CompanyId, charge.Status);
    }

    private async Task<Subscription> RequireSubscriptionAsync(CancellationToken ct) =>
        await subscriptions.FindByCompanyAsync(currentCompany.CompanyId, ct)
        ?? throw new SubscriptionNotFoundException();

    private BillingPlanOptions RequirePlan(string planKey) =>
        ActivePlansFor(currentCompany.CountryCode)
            .FirstOrDefault(p => string.Equals(p.Key, planKey, StringComparison.OrdinalIgnoreCase))
        ?? throw new BillingPlanNotFoundException(planKey);

    private IEnumerable<BillingPlanOptions> ActivePlansFor(string countryCode) =>
        _options.Plans.Where(p => p.IsActive
            && string.Equals(p.CountryCode, countryCode, StringComparison.OrdinalIgnoreCase));

    private static BillingPlanDto ToDto(BillingPlanOptions p) => new(p.Key, p.Name, p.CountryCode,
        p.CurrencyCode, p.Price, p.PeriodMonths, p.TrialDays, p.MaxCompanies, p.MaxUsers);

    private static SubscriptionDto ToDto(Subscription s) => new(s.PublicId, s.PlanKey, s.PlanName, s.Price,
        s.CurrencyCode, s.PeriodMonths, s.EffectiveStatus(DateTimeOffset.UtcNow).ToString(),
        s.ProviderKey, s.ProviderEnvironment, s.CardBrand, s.CardLastFour, s.CardExpMonth, s.CardExpYear,
        s.PaymentSourceStatus, s.TrialEndsAt, s.CurrentPeriodEnd, s.NextChargeAt, s.CancelAtPeriodEnd,
        s.IsChargeDue(DateTimeOffset.UtcNow));
}
