using Shared;

namespace Companies.Services;

public sealed class CurrentCompanyContext : ICurrentCompanyContext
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

        _companyId = membership.CompanyId;
        _userId = userId;
        _role = membership.Role.ToString();
        _countryCode = CompanyCountry.Normalize(company.CountryCode);
        // Una empresa legada fuera de MX/CO no tiene moneda base: se rechaza al resolver, no a mitad de un asiento.
        _ = BaseCurrencyCode;
    }
}
