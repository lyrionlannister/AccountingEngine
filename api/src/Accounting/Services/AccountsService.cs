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
            companyId, parentAccountId, nature, type, isActive, page, pageSize, cancellationToken);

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

    private static AccountDto ToDto(AccountListItem item) => new(
        item.PublicId, item.Code, item.Name, item.Nature.ToString(), item.Type.ToString(),
        item.ParentPublicId, item.AllowsPosting, item.RequiresCostCenter, item.RequiresParty, item.IsActive);
}
