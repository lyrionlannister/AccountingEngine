namespace Accounting.Billing;

/// <summary>
/// Configuración comercial (sección <c>Billing</c>). Planes y precios viven aquí y en el entorno, no en código:
/// se cambian sin recompilar. Los valores por defecto de appsettings son reversibles y están pendientes de
/// decisión de Luis; no son precios aprobados.
/// </summary>
public sealed class BillingOptions
{
    public const string SectionName = "Billing";

    /// <summary>Días de gracia tras un cobro rechazado antes de expirar la suscripción.</summary>
    public int GraceDays { get; set; } = 5;

    /// <summary>Días entre reintentos de cobro dentro de la gracia.</summary>
    public int RetryDays { get; set; } = 1;

    public List<BillingPlanOptions> Plans { get; set; } = new();

    public WompiOptions Wompi { get; set; } = new();
}

public sealed class BillingPlanOptions
{
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string CountryCode { get; set; } = "CO";
    public string CurrencyCode { get; set; } = "COP";
    public decimal Price { get; set; }
    public int PeriodMonths { get; set; } = 1;
    public int TrialDays { get; set; } = 14;
    public int MaxCompanies { get; set; }
    public int MaxUsers { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>
/// Llaves Wompi por entorno (Billing__Wompi__PublicKey, etc.). Nunca en código ni en el repo.
/// Sandbox: pub_test_/prv_test_/test_events_/test_integrity_ contra https://sandbox.wompi.co/v1.
/// Producción: pub_prod_/prv_prod_/prod_events_/prod_integrity_ contra https://production.wompi.co/v1.
/// </summary>
public sealed class WompiOptions
{
    /// <summary>sandbox | production. Define URL base y prefijos de llave esperados.</summary>
    public string Environment { get; set; } = "sandbox";
    public string? PublicKey { get; set; }
    public string? PrivateKey { get; set; }
    public string? EventsSecret { get; set; }
    public string? IntegritySecret { get; set; }

    public bool IsSandbox => string.Equals(Environment, "sandbox", StringComparison.OrdinalIgnoreCase);

    public string BaseUrl => IsSandbox ? "https://sandbox.wompi.co/v1" : "https://production.wompi.co/v1";

    /// <summary>Nombre del ambiente tal como lo reporta Wompi en los eventos (test | prod).</summary>
    public string EventEnvironment => IsSandbox ? "test" : "prod";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(PublicKey) && !string.IsNullOrWhiteSpace(PrivateKey)
        && !string.IsNullOrWhiteSpace(EventsSecret) && !string.IsNullOrWhiteSpace(IntegritySecret);

    /// <summary>Falla cerrado: sin llaves o con prefijos de otro ambiente no se cobra ni se aceptan webhooks.</summary>
    public void RequireConfigured()
    {
        if (!IsConfigured)
            throw new BillingGatewayNotConfiguredException(
                "Wompi no está configurado: faltan Billing__Wompi__PublicKey, Billing__Wompi__PrivateKey, " +
                "Billing__Wompi__EventsSecret o Billing__Wompi__IntegritySecret en el entorno del servidor.");
        var (pub, prv, events, integrity) = IsSandbox
            ? ("pub_test_", "prv_test_", "test_events_", "test_integrity_")
            : ("pub_prod_", "prv_prod_", "prod_events_", "prod_integrity_");
        if (!PublicKey!.StartsWith(pub, StringComparison.Ordinal)
            || !PrivateKey!.StartsWith(prv, StringComparison.Ordinal)
            || !EventsSecret!.StartsWith(events, StringComparison.Ordinal)
            || !IntegritySecret!.StartsWith(integrity, StringComparison.Ordinal))
            throw new BillingGatewayNotConfiguredException(
                $"Las llaves de Wompi no corresponden al ambiente '{Environment}': revisa los prefijos esperados ({pub}, {prv}, {events}, {integrity}).");
    }
}
