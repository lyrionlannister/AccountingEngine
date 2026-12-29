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
        var (items, totalItems) = await parties.ListAsync(companyId, isActive, null, page, pageSize, cancellationToken);
        return (items.Select(ToDto).ToList(), totalItems);
    }

    /// <summary>
    /// Busca terceros por código o nombre dentro de la empresa, sin distinguir mayúsculas. El texto se
    /// recorta y se acota igual que en el buscador global, y el patrón LIKE va escapado: «%» y «_» del
    /// texto son literales, nunca comodines. Sin texto equivale a listar.
    /// </summary>
    public async Task<(IReadOnlyList<PartyDto> Items, int TotalItems)> SearchAsync(
        long companyId, string? query, bool? isActive, int page, int pageSize, CancellationToken cancellationToken)
    {
        var text = GlobalSearchQueryService.Normalize(query);
        var pattern = text.Length == 0 ? null : GlobalSearchQueryService.ContainsPattern(text);
        var (items, totalItems) = await parties.ListAsync(
            companyId, isActive, pattern, page, pageSize, cancellationToken);
        return (items.Select(ToDto).ToList(), totalItems);
    }

    public async Task<PartyDto?> GetByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken)
    {
        var party = await parties.FindByPublicIdAsync(companyId, publicId, cancellationToken);
        return party is null ? null : ToDto(party);
    }

    /// <summary>Renombra el tercero. Solo <c>Admin</c>; el código no cambia.</summary>
    public async Task<PartyDto> UpdateAsync(
        long companyId, Guid publicId, UpdateMasterDataRequest request, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");
        var party = await parties.FindForUpdateAsync(companyId, publicId, cancellationToken)
            ?? throw new MasterDataNotFoundException(MasterDataKind.Party);
        party.Rename(request.Name);
        auditTrail.Record(AuditOperation.PartyUpdated, companyId, request.Actor, party, DateTimeOffset.UtcNow);
        await parties.SaveAsync(cancellationToken);
        return ToDto(party);
    }

    /// <summary>
    /// Desactiva el tercero: deja de admitir movimientos nuevos, su historia queda intacta. Solo <c>Admin</c>.
    /// No se desactiva si borradores vivos lo usan. Idempotente.
    /// </summary>
    public async Task<PartyDto> DeactivateAsync(long companyId, Guid publicId, string actor, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");
        var party = await parties.FindForUpdateAsync(companyId, publicId, cancellationToken)
            ?? throw new MasterDataNotFoundException(MasterDataKind.Party);
        if (party.IsActive)
        {
            var drafts = await parties.CountDraftReferencesAsync(companyId, party.Id, cancellationToken);
            if (drafts > 0)
                throw new MasterDataInUseException(
                    $"El tercero «{party.Code}» está en {drafts} línea(s) de borradores sin contabilizar: contabilízalos o descártalos antes de desactivarlo.");
            party.Deactivate();
            auditTrail.Record(AuditOperation.PartyDeactivated, companyId, actor, party, DateTimeOffset.UtcNow);
            await parties.SaveAsync(cancellationToken);
        }
        return ToDto(party);
    }

    /// <summary>Reactiva el tercero. Solo <c>Admin</c>. Idempotente.</summary>
    public async Task<PartyDto> ActivateAsync(long companyId, Guid publicId, string actor, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");
        var party = await parties.FindForUpdateAsync(companyId, publicId, cancellationToken)
            ?? throw new MasterDataNotFoundException(MasterDataKind.Party);
        if (!party.IsActive)
        {
            party.Activate();
            auditTrail.Record(AuditOperation.PartyActivated, companyId, actor, party, DateTimeOffset.UtcNow);
            await parties.SaveAsync(cancellationToken);
        }
        return ToDto(party);
    }

    private static PartyDto ToDto(Domain.Party p) => new(p.PublicId, p.Code, p.Name, p.IsActive);
}
