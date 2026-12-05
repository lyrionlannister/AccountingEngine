using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Persistence;
using Accounting.Services;
using Microsoft.EntityFrameworkCore;

namespace Accounting.Repositories;

public sealed class AccountingPeriodRepository : IAccountingPeriodRepository
{
    private readonly AppDbContext _context;

    public AccountingPeriodRepository(AppDbContext context) => _context = context;

    public Task<AccountingPeriod?> FindByIdAsync(long companyId, long id, CancellationToken cancellationToken) =>
        _context.AccountingPeriods.FirstOrDefaultAsync(p => p.CompanyId == companyId && p.Id == id, cancellationToken);

    public Task AddAsync(AccountingPeriod period, CancellationToken cancellationToken) =>
        MasterDataInsert.AddAsync<AccountingPeriod>(_context, period, constraint => constraint switch
        {
            "IX_periodos_contables_empresa_id_nombre" => new AccountingPeriodNameAlreadyExistsException(period.Name),
            "ex_periodos_contables_sin_solapamiento" => new AccountingPeriodOverlapException(period.StartDate, period.EndDate),
            _ => null
        }, cancellationToken);

    public Task<AccountingPeriod?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken) =>
        _context.AccountingPeriods.AsNoTracking().FirstOrDefaultAsync(p => p.CompanyId == companyId && p.PublicId == publicId, cancellationToken);

    public async Task UpdateAsync(AccountingPeriod period, CancellationToken cancellationToken) =>
        await _context.SaveChangesAsync(cancellationToken);

    public async Task<(IReadOnlyList<AccountingPeriod> Items, int TotalItems)> ListAsync(
        long companyId, PeriodStatus? status, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = _context.AccountingPeriods.AsNoTracking().Where(p => p.CompanyId == companyId);
        if (status is not null)
            query = query.Where(p => p.Status == status.Value);

        var totalItems = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(p => p.StartDate).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);

        return (items, totalItems);
    }

    public async Task<AccountingPeriod> CloseAsync(
        long companyId, long accountingPeriodId, Func<AccountingPeriod, CancellationToken, Task> closeAction, CancellationToken cancellationToken)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        var period = await _context.AccountingPeriods
            .FromSqlInterpolated($"SELECT * FROM periodos_contables WHERE id = {accountingPeriodId} AND empresa_id = {companyId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException($"Accounting period {accountingPeriodId} not found.");

        await closeAction(period, cancellationToken);

        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return period;
    }
}
