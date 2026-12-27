using Companies.DTOs;

namespace Companies.Services;

public sealed class CompaniesQueryService(
    ICompanyRepository companies,
    ListMembershipsForUserService memberships,
    IMembershipRepository? membershipRepository = null)
{
    public async Task<CompanyDto?> GetByPublicIdAsync(Guid publicId, CancellationToken cancellationToken) =>
        await GetByPublicIdForUserAsync(null, publicId, cancellationToken);

    public async Task<CompanyDto?> GetByPublicIdForUserAsync(
        long? userId, Guid publicId, CancellationToken cancellationToken)
    {
        var company = await companies.FindByPublicIdAsync(publicId, cancellationToken);
        if (company is null)
            return null;

        // Sin membresía activa la empresa no existe para el solicitante.
        if (userId is not null && membershipRepository is not null
            && await membershipRepository.FindActiveAsync(userId.Value, company.Id, cancellationToken) is null)
            return null;

        return new CompanyDto(company.PublicId, company.Name, company.CountryCode, company.BaseCurrencyCode, company.IsActive);
    }

    public async Task<IReadOnlyList<CompanyMembershipDto>> GetMyMembershipsAsync(long userId, CancellationToken cancellationToken)
    {
        var summaries = await memberships.ListActiveAsync(userId, cancellationToken);
        return summaries.Select(m => new CompanyMembershipDto(m.CompanyPublicId, m.CompanyName, m.Role.ToString(), m.CountryCode, m.BaseCurrencyCode)).ToList();
    }
}
