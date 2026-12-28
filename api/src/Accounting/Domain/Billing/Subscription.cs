namespace Accounting.Domain.Billing;

public enum SubscriptionStatus { Trial, Active, Grace, Expired, Cancelled }

public enum SubscriptionChargeStatus { Pending, Approved, Declined, Error }

/// <summary>
/// Suscripción comercial de una empresa (una por empresa). Guarda solo la referencia de la fuente de pago
/// del proveedor y datos de exhibición de la tarjeta (marca, últimos 4, vencimiento): nunca número ni CVC.
/// El precio es foto del plan al contratar; cambiar el plan en configuración no reescribe lo ya contratado.
/// </summary>
public sealed class Subscription
{
    public long Id { get; private set; }
    public Guid PublicId { get; private set; }
    public long CompanyId { get; private set; }
    public string CountryCode { get; private set; } = string.Empty;
    public string CurrencyCode { get; private set; } = string.Empty;
    public string PlanKey { get; private set; } = string.Empty;
    public string PlanName { get; private set; } = string.Empty;
    public decimal Price { get; private set; }
    public int PeriodMonths { get; private set; } = 1;
    public SubscriptionStatus Status { get; private set; }
    public string ProviderKey { get; private set; } = string.Empty;
    public string ProviderEnvironment { get; private set; } = string.Empty;
    public string? PaymentSourceId { get; private set; }
    public string? PaymentSourceStatus { get; private set; }
    public string? CardBrand { get; private set; }
    public string? CardLastFour { get; private set; }
    public string? CardExpMonth { get; private set; }
    public string? CardExpYear { get; private set; }
    public string? CustomerEmail { get; private set; }
    public DateTimeOffset? TrialEndsAt { get; private set; }
    public DateTimeOffset? CurrentPeriodStart { get; private set; }
    public DateTimeOffset? CurrentPeriodEnd { get; private set; }
    public DateTimeOffset? NextChargeAt { get; private set; }
    public DateTimeOffset? GraceEndsAt { get; private set; }
    public bool CancelAtPeriodEnd { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public List<SubscriptionEvent> Events { get; private set; } = new();
    public List<SubscriptionCharge> Charges { get; private set; } = new();

    private Subscription() { }

    public static Subscription StartTrial(long companyId, string countryCode, string currencyCode,
        string planKey, string planName, decimal price, int periodMonths, int trialDays,
        string providerKey, string providerEnvironment, string actor, DateTimeOffset now)
    {
        ValidatePlan(price, periodMonths);
        var subscription = new Subscription
        {
            CompanyId = companyId,
            CountryCode = countryCode,
            CurrencyCode = currencyCode,
            PlanKey = planKey.Trim(),
            PlanName = planName.Trim(),
            Price = price,
            PeriodMonths = periodMonths,
            Status = trialDays > 0 ? SubscriptionStatus.Trial : SubscriptionStatus.Grace,
            ProviderKey = providerKey,
            ProviderEnvironment = providerEnvironment,
            TrialEndsAt = trialDays > 0 ? now.AddDays(trialDays) : null,
            NextChargeAt = trialDays > 0 ? now.AddDays(trialDays) : now,
            CreatedAt = now,
            UpdatedAt = now
        };
        subscription.RecordEvent("created", actor, planKey, now);
        return subscription;
    }

    /// <summary>Cambia de plan conservando estado y periodo; el nuevo precio aplica desde el próximo cobro.</summary>
    public void ChangePlan(string planKey, string planName, decimal price, int periodMonths, string actor, DateTimeOffset now)
    {
        ValidatePlan(price, periodMonths);
        PlanKey = planKey.Trim(); PlanName = planName.Trim(); Price = price; PeriodMonths = periodMonths;
        CancelAtPeriodEnd = false; CancelledAt = null;
        if (Status is SubscriptionStatus.Cancelled or SubscriptionStatus.Expired)
        {
            Status = SubscriptionStatus.Grace;
            NextChargeAt = now;
        }
        Touch(now);
        RecordEvent("plan_changed", actor, planKey, now);
    }

    public void AttachPaymentMethod(string sourceId, string sourceStatus, string? brand, string? lastFour,
        string? expMonth, string? expYear, string customerEmail, string actor, DateTimeOffset now)
    {
        PaymentSourceId = sourceId.Trim();
        PaymentSourceStatus = sourceStatus.Trim();
        CardBrand = brand?.Trim();
        CardLastFour = lastFour?.Trim();
        CardExpMonth = expMonth?.Trim();
        CardExpYear = expYear?.Trim();
        CustomerEmail = customerEmail.Trim();
        Touch(now);
        RecordEvent("payment_method_attached", actor, sourceStatus, now);
    }

    public void UpdatePaymentSourceStatus(string sourceStatus, DateTimeOffset now)
    {
        PaymentSourceStatus = sourceStatus.Trim();
        Touch(now);
    }

    public bool PaymentMethodReady => PaymentSourceId is not null
        && string.Equals(PaymentSourceStatus, "AVAILABLE", StringComparison.OrdinalIgnoreCase);

    /// <summary>Hay un periodo por cobrar: ni el ya pagado y vigente ni una suscripción cancelada se cobran.</summary>
    public bool IsChargeDue(DateTimeOffset now) => EffectiveStatus(now) switch
    {
        SubscriptionStatus.Cancelled => false,
        SubscriptionStatus.Active => CurrentPeriodEnd is null || CurrentPeriodEnd <= now,
        _ => true
    };

    /// <summary>Cobro aprobado: extiende el periodo desde el fin vigente si aún no venció, o desde hoy.</summary>
    public void MarkChargeApproved(DateTimeOffset now, string actor)
    {
        var start = CurrentPeriodEnd is { } end && end > now ? end : now;
        CurrentPeriodStart = start;
        CurrentPeriodEnd = start.AddMonths(PeriodMonths);
        NextChargeAt = CurrentPeriodEnd;
        GraceEndsAt = null;
        TrialEndsAt = null;
        Status = SubscriptionStatus.Active;
        Touch(now);
        RecordEvent("charge_approved", actor, null, now);
    }

    /// <summary>Cobro rechazado: entra en gracia con reintento; vencida la gracia, expira.</summary>
    public void MarkChargeDeclined(DateTimeOffset now, int graceDays, int retryDays, string actor, string? reason)
    {
        GraceEndsAt ??= now.AddDays(graceDays);
        if (now >= GraceEndsAt)
        {
            Status = SubscriptionStatus.Expired;
            NextChargeAt = null;
        }
        else
        {
            Status = SubscriptionStatus.Grace;
            NextChargeAt = now.AddDays(retryDays);
        }
        Touch(now);
        RecordEvent("charge_declined", actor, reason, now);
    }

    public void Cancel(bool atPeriodEnd, string actor, DateTimeOffset now)
    {
        if (Status == SubscriptionStatus.Cancelled) return;
        if (atPeriodEnd && CurrentPeriodEnd is { } end && end > now && Status == SubscriptionStatus.Active)
        {
            CancelAtPeriodEnd = true;
            NextChargeAt = null;
            RecordEvent("cancel_scheduled", actor, null, now);
        }
        else
        {
            Status = SubscriptionStatus.Cancelled;
            CancelAtPeriodEnd = false;
            CancelledAt = now;
            NextChargeAt = null;
            RecordEvent("cancelled", actor, null, now);
        }
        Touch(now);
    }

    /// <summary>Estado que ve el cliente hoy, sin mutar: cancelación programada y gracia vencida se reflejan al leer.</summary>
    public SubscriptionStatus EffectiveStatus(DateTimeOffset now)
    {
        if (CancelAtPeriodEnd && CurrentPeriodEnd is { } end && now >= end) return SubscriptionStatus.Cancelled;
        if (Status == SubscriptionStatus.Grace && GraceEndsAt is { } grace && now >= grace) return SubscriptionStatus.Expired;
        if (Status == SubscriptionStatus.Trial && TrialEndsAt is { } trial && now >= trial && !PaymentMethodReady)
            return SubscriptionStatus.Grace;
        return Status;
    }

    private void Touch(DateTimeOffset now) => UpdatedAt = now;

    private void RecordEvent(string kind, string actor, string? detail, DateTimeOffset now) =>
        Events.Add(SubscriptionEvent.Create(CompanyId, kind, actor, detail, now));

    private static void ValidatePlan(decimal price, int periodMonths)
    {
        if (price <= 0) throw new ArgumentException("El precio del plan debe ser mayor que cero.", nameof(price));
        if (periodMonths < 1) throw new ArgumentException("El periodo del plan debe ser de al menos un mes.", nameof(periodMonths));
    }
}

/// <summary>Intento de cobro de un periodo. La referencia es única y es la clave de idempotencia ante la pasarela.</summary>
public sealed class SubscriptionCharge
{
    public long Id { get; private set; }
    public Guid PublicId { get; private set; }
    public long CompanyId { get; private set; }
    public long SubscriptionId { get; private set; }
    public string Reference { get; private set; } = string.Empty;
    public decimal Amount { get; private set; }
    public string CurrencyCode { get; private set; } = string.Empty;
    public SubscriptionChargeStatus Status { get; private set; }
    public string? ProviderTransactionId { get; private set; }
    public string? FailureReason { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }

    private SubscriptionCharge() { }

    public static SubscriptionCharge Create(long companyId, long subscriptionId, string reference,
        decimal amount, string currencyCode, DateTimeOffset now)
    {
        if (amount <= 0) throw new ArgumentException("El monto del cobro debe ser mayor que cero.", nameof(amount));
        return new SubscriptionCharge
        {
            CompanyId = companyId,
            SubscriptionId = subscriptionId,
            Reference = reference.Trim(),
            Amount = amount,
            CurrencyCode = currencyCode,
            Status = SubscriptionChargeStatus.Pending,
            CreatedAt = now
        };
    }

    /// <summary>
    /// Aplica el estado final del proveedor sin retroceder: aprobado nunca vuelve atrás y un evento viejo
    /// fuera de orden no pisa el resultado. Devuelve true si el estado cambió.
    /// </summary>
    public bool ApplyProviderStatus(SubscriptionChargeStatus status, string? transactionId, string? reason, DateTimeOffset now)
    {
        if (Status == SubscriptionChargeStatus.Approved) return false;
        if (Status != SubscriptionChargeStatus.Pending && status != SubscriptionChargeStatus.Approved) return false;
        if (status == SubscriptionChargeStatus.Pending)
        {
            ProviderTransactionId = transactionId ?? ProviderTransactionId;
            return false;
        }
        Status = status;
        ProviderTransactionId = transactionId ?? ProviderTransactionId;
        FailureReason = status == SubscriptionChargeStatus.Approved ? null : reason;
        ResolvedAt = now;
        return true;
    }
}

/// <summary>Auditoría de transiciones de la suscripción.</summary>
public sealed class SubscriptionEvent
{
    public long Id { get; private set; }
    public long CompanyId { get; private set; }
    public long SubscriptionId { get; private set; }
    public string Kind { get; private set; } = string.Empty;
    public string Actor { get; private set; } = string.Empty;
    public string? Detail { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }

    private SubscriptionEvent() { }

    public static SubscriptionEvent Create(long companyId, string kind, string actor, string? detail, DateTimeOffset now) =>
        new() { CompanyId = companyId, Kind = kind, Actor = actor, Detail = detail, OccurredAt = now };
}

/// <summary>
/// Evento webhook ya procesado, sin empresa: el webhook llega sin sesión y la empresa se resuelve por la
/// referencia del cobro. La clave única hace que el reenvío del proveedor sea idempotente.
/// </summary>
public sealed class PaymentWebhookEvent
{
    public long Id { get; private set; }
    public string ProviderKey { get; private set; } = string.Empty;
    public string Environment { get; private set; } = string.Empty;
    public string EventKey { get; private set; } = string.Empty;
    public string? TransactionId { get; private set; }
    public string? Reference { get; private set; }
    public string Outcome { get; private set; } = string.Empty;
    public DateTimeOffset ReceivedAt { get; private set; }

    private PaymentWebhookEvent() { }

    public static PaymentWebhookEvent Create(string providerKey, string environment, string eventKey,
        string? transactionId, string? reference, string outcome, DateTimeOffset now) =>
        new()
        {
            ProviderKey = providerKey,
            Environment = environment,
            EventKey = eventKey,
            TransactionId = transactionId,
            Reference = reference,
            Outcome = outcome,
            ReceivedAt = now
        };
}
