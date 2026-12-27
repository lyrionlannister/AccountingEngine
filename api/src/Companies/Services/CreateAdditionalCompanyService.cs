using Companies.Domain;
using Companies.Domain.Enums;
using Companies.DTOs;

namespace Companies.Services;

/// <summary>
/// Crea una empresa adicional en el tenant del usuario (p. ej. la de México y la de Colombia del mismo dueño):
/// el creador debe ser Admin de alguna empresa de ese tenant y queda Admin de la nueva. Si es Admin en varios
/// tenants debe indicar la empresa de referencia; sin Admin en ninguno, no hay tenant donde crearla.
/// </summary>
public sealed class CreateAdditionalCompanyService(
    IMembershipRepository memberships, ICompanyRepository companies)
{
    public async Task<CreateAdditionalCompanyResult> CreateAsync(
        CreateAdditionalCompanyRequest request, CancellationToken cancellationToken)
    {
        var countryCode = SupportedCountryGuard.NormalizeOrThrow(request.CountryCode);
        var tenantId = await ResolveTenantIdAsync(request, cancellationToken);

        var company = Company.Create(tenantId, request.Name, countryCode);
        var (created, membership) = await companies.AddWithMembershipAsync(
            company,
            companyId => Membership.Create(request.CreatorUserId, companyId, CompanyMembershipRole.Admin, DateTimeOffset.UtcNow),
            cancellationToken);

        return new CreateAdditionalCompanyResult(
            created.PublicId, created.Name, created.CountryCode, created.BaseCurrencyCode, membership.PublicId, created.Id);
    }

    private async Task<long> ResolveTenantIdAsync(CreateAdditionalCompanyRequest request, CancellationToken cancellationToken)
    {
        var adminMemberships = (await memberships.ListActiveByUserAsync(request.CreatorUserId, cancellationToken))
            .Where(m => m.Role == CompanyMembershipRole.Admin)
            .ToList();
        if (adminMemberships.Count == 0)
            throw new NoAdminTenantException(request.CreatorUserId);

        var adminCompanies = await companies.FindByIdsAsync(
            adminMemberships.Select(m => m.CompanyId).Distinct().ToList(), cancellationToken);

        if (request.BasedOnCompanyPublicId is { } basedOn)
        {
            var reference = adminCompanies.FirstOrDefault(c => c.PublicId == basedOn)
                ?? throw new NotCompanyAdminException(request.CreatorUserId, 0);
            return reference.TenantId;
        }

        var tenantIds = adminCompanies.Select(c => c.TenantId).Distinct().ToList();
        return tenantIds.Count == 1
            ? tenantIds[0]
            : throw new AmbiguousTenantException(request.CreatorUserId);
    }
}
