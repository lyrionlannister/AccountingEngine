using Shared;

namespace Companies.Services;

public sealed class CurrentCompanyContext : ICurrentCompanyContext, ICompanyContextResolver
{
    private readonly IMembershipRepository _memberships;
    private readonly ICompanyRepository _companies;
    private long? _companyId;
    private long? _userId;
    private string? _role;
    private string? _countryCode;

    public CurrentCompanyContext(IMembershipRepository memberships, ICompanyRepository companies)
    {
        _memberships = memberships;
        _companies = companies;
    }

    public long CompanyId => _companyId
        ?? throw new InvalidOperationException("Company context has not been resolved. Call ResolveAsync first.");

    public long UserId => _userId ?? 0;

    public string Role => _role
        ?? throw new InvalidOperationException("Company context has not been resolved. Call ResolveAsync first.");

    public string CountryCode => _countryCode
        ?? throw new InvalidOperationException("Company context has not been resolved. Call ResolveAsync first.");

    public string BaseCurrencyCode => CompanyCountry.BaseCurrencyCodeFor(CountryCode);

    public async Task ResolveAsync(long userId, long companyId, CancellationToken cancellationToken)
    {
        var membership = await _memberships.FindActiveAsync(userId, companyId, cancellationToken)
            ?? throw new CompanyMembershipNotFoundException(userId, companyId);
        var company = await _companies.FindByIdAsync(companyId, cancellationToken)
            ?? throw new CompanyMembershipNotFoundException(userId, companyId);

        if (!company.IsActive)
            throw new CompanyMembershipNotFoundException(userId, companyId);

        _companyId = membership.CompanyId;
        _userId = userId;
        _role = membership.Role.ToString();
        _countryCode = CompanyCountry.Normalize(company.CountryCode);
        // Una empresa legada fuera de MX/CO no tiene moneda base: se rechaza al resolver, no a mitad de un asiento.
        _ = BaseCurrencyCode;
    }

    /// <summary>
    /// Igual que <see cref="ResolveAsync"/> pero sin excepción: para entradas
    /// donde la empresa no viene en la ruta (credencial MCP) y cualquier
    /// falla —sin membresía, empresa inactiva— debe responder lo mismo.
    /// </summary>
    public async Task<bool> TryResolveAsync(long userId, long companyId, CancellationToken cancellationToken)
    {
        try
        {
            await ResolveAsync(userId, companyId, cancellationToken);
            return true;
        }
        catch (CompanyMembershipNotFoundException)
        {
            return false;
        }
    }

    /// <summary>
    /// Fija como activa la empresa que esta misma petición acaba de crear, para sembrar sus datos iniciales: aún no
    /// hay membresía verificable (puede nacer inactiva hasta confirmar el correo) y sin empresa fijada las políticas
    /// RLS rechazan los INSERT. No otorga rol: cualquier servicio que lo exija falla. Nunca usarlo con un id recibido
    /// del cliente.
    /// </summary>
    public void BeginProvisioning(long companyId, string countryCode)
    {
        if (_companyId is not null)
            throw new InvalidOperationException("Company context is already resolved.");

        _companyId = companyId;
        _countryCode = CompanyCountry.Normalize(countryCode);
    }

    /// <summary>
    /// Fija la empresa de una operación sin usuario, como el aviso firmado de un proveedor. El id sale de nuestra base
    /// tras verificar la firma, nunca del mensaje. Tampoco otorga rol.
    /// </summary>
    public void BeginSystemOperation(long companyId, string countryCode) => BeginProvisioning(companyId, countryCode);
}
