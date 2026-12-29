using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Models;
using Shared;

namespace Accounting.Services;

public sealed class AccountsService(IAccountRepository accounts, IAuditTrailWriter auditTrail, ICurrentCompanyContext currentCompany)
{
    /// <summary>
    /// Alta de una cuenta del catálogo de la empresa. Solo <c>Admin</c>. El padre, si se indica, debe existir
    /// en la misma empresa y ser de agrupación (sin movimientos). La unicidad del código la garantiza el índice
    /// único (empresa, código). El alta y su registro de auditoría se guardan en la misma transacción.
    /// </summary>
    public async Task<AccountDto> CreateAsync(long companyId, CreateAccountRequest request, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");

        long? parentAccountId = null;
        if (request.ParentPublicId is not null)
        {
            var parent = await accounts.FindByPublicIdAsync(companyId, request.ParentPublicId.Value, cancellationToken)
                ?? throw new ParentAccountNotFoundException(request.ParentPublicId.Value);
            if (parent.AllowsPosting)
                throw new ParentAccountAllowsPostingException(request.ParentPublicId.Value);
            parentAccountId = parent.Id;
        }

        var account = Account.Create(
            companyId, request.Code.Trim(), request.Name.Trim(), request.Nature, request.Type, parentAccountId, request.AllowsPosting);
        account.SetPostingRequirements(request.RequiresCostCenter, request.RequiresParty);
        auditTrail.Record(AuditOperation.AccountCreated, companyId, request.Actor, account, DateTimeOffset.UtcNow);

        await accounts.AddAsync(account, cancellationToken);

        return new AccountDto(
            account.PublicId, account.Code, account.Name, account.Nature.ToString(), account.Type.ToString(),
            request.ParentPublicId, account.AllowsPosting, account.RequiresCostCenter, account.RequiresParty, account.IsActive);
    }

    public async Task<(IReadOnlyList<AccountDto> Items, int TotalItems)> ListAsync(
        long companyId, Guid? parentPublicId, AccountNature? nature, AccountType? type, bool? isActive,
        int page, int pageSize, CancellationToken cancellationToken)
    {
        long? parentAccountId = null;
        if (parentPublicId is not null)
        {
            var parent = await accounts.FindByPublicIdAsync(companyId, parentPublicId.Value, cancellationToken);
            if (parent is null)
                return (Array.Empty<AccountDto>(), 0);
            parentAccountId = parent.Id;
        }

        var (items, totalItems) = await accounts.ListAsync(
            companyId, parentAccountId, nature, type, isActive, null, page, pageSize, cancellationToken);

        return (items.Select(ToDto).ToList(), totalItems);
    }

    /// <summary>
    /// Busca cuentas del plan (PUC en Colombia) por código o nombre dentro de la empresa, sin distinguir
    /// mayúsculas y combinable con naturaleza, tipo y estado. Mismo recorte y escape del patrón que el
    /// buscador global; sin texto equivale a listar con esos filtros.
    /// </summary>
    public async Task<(IReadOnlyList<AccountDto> Items, int TotalItems)> SearchAsync(
        long companyId, string? query, AccountNature? nature, AccountType? type, bool? isActive,
        int page, int pageSize, CancellationToken cancellationToken)
    {
        var text = GlobalSearchQueryService.Normalize(query);
        var pattern = text.Length == 0 ? null : GlobalSearchQueryService.ContainsPattern(text);
        var (items, totalItems) = await accounts.ListAsync(
            companyId, null, nature, type, isActive, pattern, page, pageSize, cancellationToken);
        return (items.Select(ToDto).ToList(), totalItems);
    }

    public async Task<AccountDto?> GetByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken)
    {
        var account = await accounts.FindByPublicIdAsync(companyId, publicId, cancellationToken);
        if (account is null)
            return null;

        Guid? parentPublicId = null;
        if (account.ParentAccountId is not null)
        {
            var parents = await accounts.FindManyByIdAsync(companyId, [account.ParentAccountId.Value], cancellationToken);
            parentPublicId = parents.FirstOrDefault()?.PublicId;
        }

        return new AccountDto(
            account.PublicId, account.Code, account.Name, account.Nature.ToString(), account.Type.ToString(),
            parentPublicId, account.AllowsPosting, account.RequiresCostCenter, account.RequiresParty, account.IsActive);
    }

    /// <summary>
    /// Edita una cuenta. Solo <c>Admin</c>. El código no cambia. Con movimientos (comprobantes no descartados
    /// o apertura vigente) solo cambian el nombre y las exigencias por movimiento: naturaleza, tipo, agrupación
    /// y si admite movimientos quedan fijos, porque cambiarlos reescribiría libros ya emitidos. Pasar a admitir
    /// movimientos exige no tener subcuentas activas; la agrupación nueva debe existir, ser de agrupación,
    /// estar activa y no crear un ciclo.
    /// </summary>
    public async Task<AccountDto> UpdateAsync(
        long companyId, Guid publicId, UpdateAccountRequest request, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");

        var account = await accounts.FindForUpdateAsync(companyId, publicId, cancellationToken)
            ?? throw new MasterDataNotFoundException(null);

        long? parentAccountId = null;
        if (request.ParentPublicId is not null)
        {
            var parent = await accounts.FindByPublicIdAsync(companyId, request.ParentPublicId.Value, cancellationToken)
                ?? throw new ParentAccountNotFoundException(request.ParentPublicId.Value);
            if (parent.Id == account.Id)
                throw new MasterDataInUseException("Una cuenta no puede ser su propia cuenta de agrupación.");
            if (parent.AllowsPosting)
                throw new ParentAccountAllowsPostingException(request.ParentPublicId.Value);
            if (!parent.IsActive && parent.Id != account.ParentAccountId)
                throw new MasterDataInUseException(
                    $"La cuenta de agrupación «{parent.Code}» está inactiva: actívala antes de colgar cuentas de ella.");
            var ancestors = await accounts.ListAncestorIdsAsync(companyId, parent.Id, cancellationToken);
            if (ancestors.Contains(account.Id))
                throw new MasterDataInUseException(
                    "La agrupación elegida crearía un ciclo: esa cuenta ya cuelga de esta.");
            parentAccountId = parent.Id;
        }

        var structuralChange = request.Nature != account.Nature || request.Type != account.Type
            || request.AllowsPosting != account.AllowsPosting || parentAccountId != account.ParentAccountId;
        if (structuralChange && await accounts.HasMovementsAsync(companyId, account.Id, cancellationToken))
            throw new MasterDataInUseException(
                $"La cuenta «{account.Code}» ya tiene movimientos: solo se puede cambiar su nombre y lo que exige por movimiento. " +
                "Su naturaleza, tipo, agrupación y si admite movimientos quedan fijos.");

        if (!account.AllowsPosting && request.AllowsPosting
            && await accounts.CountActiveChildrenAsync(companyId, account.Id, cancellationToken) > 0)
            throw new MasterDataInUseException(
                $"La cuenta «{account.Code}» tiene subcuentas activas: una cuenta que admite movimientos no puede tener subcuentas. " +
                "Mueve o desactiva primero sus subcuentas.");

        account.Update(request.Name.Trim(), request.Nature, request.Type, parentAccountId,
            request.AllowsPosting, request.RequiresCostCenter, request.RequiresParty);
        auditTrail.Record(AuditOperation.AccountUpdated, companyId, request.Actor, account, DateTimeOffset.UtcNow);
        await accounts.SaveAsync(cancellationToken);

        return new AccountDto(
            account.PublicId, account.Code, account.Name, account.Nature.ToString(), account.Type.ToString(),
            request.ParentPublicId, account.AllowsPosting, account.RequiresCostCenter, account.RequiresParty, account.IsActive);
    }

    /// <summary>
    /// Desactiva una cuenta: deja de admitir movimientos nuevos, su historia queda intacta. Solo <c>Admin</c>.
    /// No se desactiva con subcuentas activas ni con borradores vivos que la usen. Idempotente.
    /// </summary>
    public async Task<AccountDto> DeactivateAsync(long companyId, Guid publicId, string actor, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");
        var account = await accounts.FindForUpdateAsync(companyId, publicId, cancellationToken)
            ?? throw new MasterDataNotFoundException(null);

        if (account.IsActive)
        {
            var children = await accounts.CountActiveChildrenAsync(companyId, account.Id, cancellationToken);
            if (children > 0)
                throw new MasterDataInUseException(
                    $"La cuenta «{account.Code}» tiene {children} subcuenta(s) activa(s): desactívalas o muévelas antes de desactivar la agrupación.");
            var drafts = await accounts.CountDraftReferencesAsync(companyId, account.Id, cancellationToken);
            if (drafts > 0)
                throw new MasterDataInUseException(
                    $"La cuenta «{account.Code}» está en {drafts} línea(s) de borradores sin contabilizar: contabilízalos o descártalos antes de desactivarla.");
            account.Deactivate();
            auditTrail.Record(AuditOperation.AccountDeactivated, companyId, actor, account, DateTimeOffset.UtcNow);
            await accounts.SaveAsync(cancellationToken);
        }
        return await GetByPublicIdAsync(companyId, publicId, cancellationToken) ?? throw new MasterDataNotFoundException(null);
    }

    /// <summary>Reactiva una cuenta desactivada. Solo <c>Admin</c>. Idempotente.</summary>
    public async Task<AccountDto> ActivateAsync(long companyId, Guid publicId, string actor, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");
        var account = await accounts.FindForUpdateAsync(companyId, publicId, cancellationToken)
            ?? throw new MasterDataNotFoundException(null);
        if (!account.IsActive)
        {
            account.Activate();
            auditTrail.Record(AuditOperation.AccountActivated, companyId, actor, account, DateTimeOffset.UtcNow);
            await accounts.SaveAsync(cancellationToken);
        }
        return await GetByPublicIdAsync(companyId, publicId, cancellationToken) ?? throw new MasterDataNotFoundException(null);
    }

    private static AccountDto ToDto(AccountListItem item) => new(
        item.PublicId, item.Code, item.Name, item.Nature.ToString(), item.Type.ToString(),
        item.ParentPublicId, item.AllowsPosting, item.RequiresCostCenter, item.RequiresParty, item.IsActive);
}
