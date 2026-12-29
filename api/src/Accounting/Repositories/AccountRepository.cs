using Accounting.Domain;
using Accounting.Domain.Enums;

using Accounting.Models;
using Accounting.Persistence;
using Accounting.Services;
using Microsoft.EntityFrameworkCore;

namespace Accounting.Repositories;

public sealed class AccountRepository : IAccountRepository
{
    private readonly AppDbContext _context;

    public AccountRepository(AppDbContext context) => _context = context;

    public async Task<IReadOnlyList<Account>> FindManyByIdAsync(long companyId, IReadOnlyCollection<long> ids, CancellationToken cancellationToken) =>
        await _context.Accounts.AsNoTracking().Where(a => a.CompanyId == companyId && ids.Contains(a.Id)).ToListAsync(cancellationToken);

    public Task AddAsync(Account account, CancellationToken cancellationToken) =>
        MasterDataInsert.AddAsync(_context, account, constraint => constraint == "IX_cuentas_empresa_id_codigo"
            ? new AccountCodeAlreadyExistsException(account.Code)
            : null, cancellationToken);

    public async Task<IReadOnlyList<Account>> FindAllByCompanyAsync(long companyId, CancellationToken cancellationToken) =>
        await _context.Accounts.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.CompanyId == companyId)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Account>> AddMissingByCodeAsync(
        long companyId, IReadOnlyList<Account> accounts, Action<IReadOnlyList<Account>> onInserted,
        CancellationToken cancellationToken)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var key = $"plantilla_cuentas:{companyId}";
        await _context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);

        var existingCodes = (await _context.Accounts.IgnoreQueryFilters().AsNoTracking()
                .Where(a => a.CompanyId == companyId)
                .Select(a => a.Code)
                .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.Ordinal);
        var missing = accounts.Where(a => !existingCodes.Contains(a.Code)).ToList();
        if (missing.Count == 0)
        {
            await transaction.CommitAsync(cancellationToken);
            return missing;
        }

        _context.Accounts.AddRange(missing);
        onInserted(missing);
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return missing;
    }

    public Task<Account?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken) =>
        _context.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.CompanyId == companyId && a.PublicId == publicId, cancellationToken);

    public async Task<IReadOnlyList<Account>> FindManyByPublicIdAsync(long companyId, IReadOnlyCollection<Guid> publicIds, CancellationToken cancellationToken) =>
        await _context.Accounts.AsNoTracking().Where(a => a.CompanyId == companyId && publicIds.Contains(a.PublicId)).ToListAsync(cancellationToken);

    public Task<Account?> FindForUpdateAsync(long companyId, Guid publicId, CancellationToken cancellationToken) =>
        _context.Accounts.FirstOrDefaultAsync(a => a.CompanyId == companyId && a.PublicId == publicId, cancellationToken);

    public Task SaveAsync(CancellationToken cancellationToken) => _context.SaveChangesAsync(cancellationToken);

    public Task<int> CountActiveChildrenAsync(long companyId, long accountId, CancellationToken cancellationToken) =>
        _context.Accounts.CountAsync(
            a => a.CompanyId == companyId && a.ParentAccountId == accountId && a.IsActive, cancellationToken);

    public Task<int> CountDraftReferencesAsync(long companyId, long accountId, CancellationToken cancellationToken) =>
        _context.JournalEntries
            .Where(e => e.CompanyId == companyId && e.Status == JournalEntryStatus.Draft)
            .SelectMany(e => e.Lines)
            .CountAsync(l => l.AccountId == accountId, cancellationToken);

    public async Task<bool> HasMovementsAsync(long companyId, long accountId, CancellationToken cancellationToken) =>
        await _context.JournalEntries
            .Where(e => e.CompanyId == companyId && e.Status != JournalEntryStatus.Voided)
            .SelectMany(e => e.Lines)
            .AnyAsync(l => l.AccountId == accountId, cancellationToken)
        || await _context.OpeningBalances.AnyAsync(
            o => o.CompanyId == companyId && o.AccountId == accountId && o.IsCurrent, cancellationToken);

    public async Task<IReadOnlyList<long>> ListAncestorIdsAsync(long companyId, long accountId, CancellationToken cancellationToken)
    {
        var ancestors = new List<long>();
        var currentId = accountId;
        // Tope defensivo: un ciclo previo en datos no debe colgar la edición.
        for (var depth = 0; depth < 64; depth++)
        {
            var parentId = await _context.Accounts.AsNoTracking()
                .Where(a => a.CompanyId == companyId && a.Id == currentId)
                .Select(a => a.ParentAccountId)
                .FirstOrDefaultAsync(cancellationToken);
            if (parentId is null || ancestors.Contains(parentId.Value))
                break;
            ancestors.Add(parentId.Value);
            currentId = parentId.Value;
        }
        return ancestors;
    }

    public async Task<(IReadOnlyList<AccountListItem> Items, int TotalItems)> ListAsync(
        long companyId, long? parentAccountId, AccountNature? nature, AccountType? type, bool? isActive,
        string? searchPattern, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = _context.Accounts.AsNoTracking().Where(a => a.CompanyId == companyId);

        if (parentAccountId is not null)
            query = query.Where(a => a.ParentAccountId == parentAccountId.Value);
        if (nature is not null)
            query = query.Where(a => a.Nature == nature.Value);
        if (type is not null)
            query = query.Where(a => a.Type == type.Value);
        if (isActive is not null)
            query = query.Where(a => a.IsActive == isActive.Value);
        if (searchPattern is not null)
            query = query.Where(a => EF.Functions.ILike(a.Code, searchPattern, "\\")
                                     || EF.Functions.ILike(a.Name, searchPattern, "\\"));

        var totalItems = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(a => a.Code)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new AccountListItem(
                a.PublicId, a.Code, a.Name, a.Nature, a.Type,
                _context.Accounts.Where(p => p.Id == a.ParentAccountId).Select(p => (Guid?)p.PublicId).FirstOrDefault(),
                a.AllowsPosting, a.RequiresCostCenter, a.RequiresParty, a.IsActive))
            .ToListAsync(cancellationToken);

        return (items, totalItems);
    }
}
