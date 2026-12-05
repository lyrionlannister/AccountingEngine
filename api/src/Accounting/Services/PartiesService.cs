using Accounting.Domain.Enums;
using Accounting.DTOs;
using Shared;

namespace Accounting.Services;

public sealed class PartiesService(IPartyRepository parties, IAuditTrailWriter auditTrail, ICurrentCompanyContext currentCompany)
{
    /// <summary>Alta en el catálogo de la empresa. Solo <c>Admin</c>; se audita en la misma transacción.</summary>
    public async Task<PartyDto> CreateAsync(long companyId, CreateMasterDataRequest request, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");

        var entity = Domain.Party.Create(companyId, request.Code.Trim(), request.Name.Trim());
        auditTrail.Record(AuditOperation.PartyCreated, companyId, request.Actor, entity, DateTimeOffset.UtcNow);
        await parties.AddAsync(entity, cancellationToken);

        return ToDto(entity);
    }

    public async Task<(IReadOnlyList<PartyDto> Items, int TotalItems)> ListAsync(
        long companyId, bool? isActive, int page, int pageSize, CancellationToken cancellationToken)
    {
        var (items, totalItems) = await parties.ListAsync(companyId, isActive, page, pageSize, cancellationToken);
        return (items.Select(ToDto).ToList(), totalItems);
    }

    public async Task<PartyDto?> GetByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken)
    {
        var party = await parties.FindByPublicIdAsync(companyId, publicId, cancellationToken);
        return party is null ? null : ToDto(party);
    }

    private static PartyDto ToDto(Domain.Party p) => new(p.PublicId, p.Code, p.Name, p.IsActive);
}
