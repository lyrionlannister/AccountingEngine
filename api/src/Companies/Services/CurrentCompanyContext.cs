using Shared;

namespace Companies.Services;

public sealed class CurrentCompanyContext : ICurrentCompanyContext
{
    private readonly IMembershipRepository _memberships;
    private readonly ICompanyRepository? _companies;
    private long? _companyId;
    private string? _role;

    public CurrentCompanyContext(IMembershipRepository memberships, ICompanyRepository? companies = null)
    {
        _memberships = memberships;
        _companies = companies;
    }

    public long CompanyId => _companyId
        ?? throw new InvalidOperationException("Company context has not been resolved. Call ResolveAsync first.");

    public string Role => _role
        ?? throw new InvalidOperationException("Company context has not been resolved. Call ResolveAsync first.");

    public async Task ResolveAsync(long userId, long companyId, CancellationToken cancellationToken)
    {
        var membership = await _memberships.FindActiveAsync(userId, companyId, cancellationToken)
            ?? throw new CompanyMembershipNotFoundException(userId, companyId);

        if (_companies is not null)
        {
            var company = await _companies.FindByIdAsync(companyId, cancellationToken);
            if (company is null || !company.IsActive)
                throw new CompanyMembershipNotFoundException(userId, companyId);
        }

        _companyId = membership.CompanyId;
        _role = membership.Role.ToString();
    }
}
