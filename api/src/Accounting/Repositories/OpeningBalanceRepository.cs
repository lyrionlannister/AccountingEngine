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

    public async Task AddOpeningAsync(
        long companyId, long accountingPeriodId, IReadOnlyList<OpeningBalance> opening, CancellationToken cancellationToken)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        // Se bloquean todos los períodos de la empresa, en orden de id: la apertura es única por empresa, así que
        // dos aperturas en períodos distintos tienen que esperarse. Contabilizar y cerrar bloquean un solo período,
        // por eso este orden no forma ciclos con ellos.
        var periods = await _context.AccountingPeriods
            .FromSqlInterpolated($"SELECT * FROM periodos_contables WHERE empresa_id = {companyId} ORDER BY id FOR UPDATE")
            .AsNoTracking()
            .Select(p => new { p.Id, p.Status })
            .ToListAsync(cancellationToken);

        var period = periods.SingleOrDefault(p => p.Id == accountingPeriodId)
            ?? throw new InvalidOperationException($"Accounting period {accountingPeriodId} not found.");
        if (period.Status != PeriodStatus.Open)
            throw new OpeningBalancePeriodClosedException(accountingPeriodId);

        if (await _context.OpeningBalances.AnyAsync(o => o.CompanyId == companyId, cancellationToken))
            throw new CompanyOpeningAlreadyLoadedException(companyId);

        _context.OpeningBalances.AddRange(opening);
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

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
