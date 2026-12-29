namespace Companies.Domain;

public sealed class Company
{
    public long Id { get; private set; }
    public Guid PublicId { get; private set; }
    public long TenantId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string CountryCode { get; private set; } = string.Empty;
    public bool IsActive { get; private set; }

    /// <summary>
    /// Moneda base única obligatoria de la empresa, derivada del país (MX → MXN, CO → COP). No se persiste:
    /// cambiarla exigiría cambiar el país. Espeja <c>Shared.CompanyCountry</c>, que el dominio no puede referenciar.
    /// </summary>
    public string BaseCurrencyCode => CountryCode switch
    {
        "MX" => "MXN",
        "CO" => "COP",
        _ => throw new InvalidOperationException(
            $"La empresa tiene el país '{CountryCode}', que no está soportado: solo se admiten México (MX) y Colombia (CO).")
    };

    private Company()
    {
    }

    public static Company Create(long tenantId, string name, string countryCode, bool isActive = true)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Name is required.", nameof(name));
        var normalizedCountryCode = string.IsNullOrWhiteSpace(countryCode)
            ? string.Empty
            : countryCode.Trim().ToUpperInvariant();
        if (normalizedCountryCode is not ("MX" or "CO"))
            throw new ArgumentException(
                "Solo se admiten empresas de México (MX) y Colombia (CO); cada una contabiliza en su moneda base (MXN o COP).",
                nameof(countryCode));

        return new Company
        {
            TenantId = tenantId,
            Name = name.Trim(),
            CountryCode = normalizedCountryCode,
            IsActive = isActive
        };
    }

    /// <summary>
    /// Renombra la empresa. El país (y con él la moneda base) no se edita: cambiarlo reescribiría la contabilidad.
    /// Los datos fiscales del emisor viven en la configuración de facturación, no aquí.
    /// </summary>
    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Name is required.", nameof(name));
        Name = name.Trim();
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;
}
