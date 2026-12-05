using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Models;
using Accounting.Persistence;
using Accounting.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Accounting.Repositories;

public sealed class AccountRepository : IAccountRepository
{
    private readonly AppDbContext _context;

    public AccountRepository(AppDbContext context) => _context = context;

    public async Task<IReadOnlyList<Account>> FindManyByIdAsync(long companyId, IReadOnlyCollection<long> ids, CancellationToken cancellationToken) =>
        await _context.Accounts.AsNoTracking().Where(a => a.CompanyId == companyId && ids.Contains(a.Id)).ToListAsync(cancellationToken);

    public async Task AddAsync(Account account, CancellationToken cancellationToken)
    {
        _context.Accounts.Add(account);
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "IX_cuentas_empresa_id_codigo"
        })
        {
            DetachFailedInsert(account);
            throw new AccountCodeAlreadyExistsException(account.Code);
        }
    }

    // Tras un conflicto, la cuenta y su registro de auditoría pendiente se sueltan del contexto para que
    // un SaveChanges posterior en el mismo scope no reintente insertarlos.
    private void DetachFailedInsert(Account account)
    {
        foreach (var audit in _context.ChangeTracker.Entries<AuditTrailEntry>()
                     .Where(e => e.State == EntityState.Added && e.Entity.Account == account).ToList())
            audit.State = EntityState.Detached;
        _context.Entry(account).State = EntityState.Detached;
    }

    public Task<Account?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken) =>
        _context.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.CompanyId == companyId && a.PublicId == publicId, cancellationToken);

    public async Task<IReadOnlyList<Account>> FindManyByPublicIdAsync(long companyId, IReadOnlyCollection<Guid> publicIds, CancellationToken cancellationToken) =>
        await _context.Accounts.AsNoTracking().Where(a => a.CompanyId == companyId && publicIds.Contains(a.PublicId)).ToListAsync(cancellationToken);

    public async Task<(IReadOnlyList<AccountListItem> Items, int TotalItems)> ListAsync(
        long companyId, long? parentAccountId, AccountNature? nature, AccountType? type, bool? isActive,
        int page, int pageSize, CancellationToken cancellationToken)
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
