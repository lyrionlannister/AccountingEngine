using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Models;
using Accounting.Persistence;
using Accounting.Services;
using Microsoft.EntityFrameworkCore;

namespace Accounting.Repositories;

public sealed class OpeningBalanceRepository : IOpeningBalanceRepository
{
    private readonly AppDbContext _context;

    public OpeningBalanceRepository(AppDbContext context) => _context = context;

    public async Task AddAsync(OpeningBalance openingBalance, CancellationToken cancellationToken)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        // Mismo bloqueo que el cierre de período: un cierre concurrente espera a esta transacción o la hace esperar.
        var periodStatus = await _context.AccountingPeriods
            .FromSqlInterpolated($"SELECT * FROM periodos_contables WHERE id = {openingBalance.AccountingPeriodId} AND empresa_id = {openingBalance.CompanyId} FOR UPDATE")
            .AsNoTracking()
            .Select(p => (PeriodStatus?)p.Status)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException($"Accounting period {openingBalance.AccountingPeriodId} not found.");

        if (periodStatus != PeriodStatus.Open)
            throw new OpeningBalancePeriodClosedException(openingBalance.AccountingPeriodId);

        await MasterDataInsert.AddAsync(_context, openingBalance, constraint =>
            constraint == "IX_saldos_iniciales_empresa_id_periodo_contable_id_cuenta_id"
                ? new OpeningBalanceAlreadyExistsException(openingBalance.AccountingPeriodId, openingBalance.AccountId)
                : null, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    public Task<OpeningBalance?> FindAsync(long companyId, long accountingPeriodId, long accountId, CancellationToken cancellationToken) =>
        _context.OpeningBalances.AsNoTracking().SingleOrDefaultAsync(
            o => o.CompanyId == companyId && o.AccountingPeriodId == accountingPeriodId && o.AccountId == accountId, cancellationToken);

    public async Task<(IReadOnlyList<OpeningBalanceListItem> Items, int TotalItems)> ListByPeriodAsync(
        long companyId, long accountingPeriodId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = _context.OpeningBalances.AsNoTracking()
            .Where(o => o.CompanyId == companyId && o.AccountingPeriodId == accountingPeriodId);

        var totalItems = await query.CountAsync(cancellationToken);

        var items = await query
            .Join(_context.Accounts.Where(a => a.CompanyId == companyId), o => o.AccountId, a => a.Id, (o, a) => new { o, a })
            .Join(_context.Currencies, x => x.o.CurrencyId, c => c.Id, (x, c) => new { x.o, x.a, c })
            .OrderBy(x => x.a.Code)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new OpeningBalanceListItem(x.a.PublicId, x.a.Code, x.a.Name, x.c.Code, x.o.DebitAmount, x.o.CreditAmount))
            .ToListAsync(cancellationToken);

        return (items, totalItems);
    }
}
