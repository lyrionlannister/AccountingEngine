using Companies.DTOs;

namespace Companies.Services;

public sealed class CompaniesQueryService(ICompanyRepository companies, ListMembershipsForUserService memberships)
{
    public async Task<CompanyDto?> GetByPublicIdAsync(Guid publicId, CancellationToken cancellationToken)
    {
        var company = await companies.FindByPublicIdAsync(publicId, cancellationToken);
        return company is null ? null : new CompanyDto(company.PublicId, company.Name, company.CountryCode, company.BaseCurrencyCode, company.IsActive);
    }

    public async Task<IReadOnlyList<CompanyMembershipDto>> GetMyMembershipsAsync(long userId, CancellationToken cancellationToken)
    {
        var summaries = await memberships.ListActiveAsync(userId, cancellationToken);
        return summaries.Select(m => new CompanyMembershipDto(m.CompanyPublicId, m.CompanyName, m.Role.ToString(), m.CountryCode, m.BaseCurrencyCode)).ToList();
    }
}
