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
        var period = await LockPeriodsAndRequireOpenAsync(companyId, accountingPeriodId, cancellationToken);
        await RequireNoPostedEntriesAsync(companyId, cancellationToken);
        await RequireNotBackdatedAsync(companyId, period, cancellationToken);

        if (await _context.OpeningBalances.AnyAsync(o => o.CompanyId == companyId && o.IsCurrent, cancellationToken))
            throw new CompanyOpeningAlreadyLoadedException(companyId);

        _context.OpeningBalances.AddRange(opening);
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task ReplaceOpeningAsync(
        long companyId, long accountingPeriodId, IReadOnlyList<OpeningBalance> opening, CancellationToken cancellationToken)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var period = await LockPeriodsAndRequireOpenAsync(companyId, accountingPeriodId, cancellationToken);
        await RequireNoPostedEntriesAsync(companyId, cancellationToken);
        await RequireNotBackdatedAsync(companyId, period, cancellationToken);

        var current = await _context.OpeningBalances
            .Where(o => o.CompanyId == companyId && o.IsCurrent)
            .ToListAsync(cancellationToken);
        if (current.Count == 0)
            throw new OpeningNotLoadedException();

        foreach (var superseded in current)
            superseded.MarkSuperseded();
        // Primero se apaga la vigencia anterior: el índice único filtrado no admite dos vigentes por cuenta.
        await _context.SaveChangesAsync(cancellationToken);

        _context.OpeningBalances.AddRange(opening);
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    // Se bloquean todos los períodos de la empresa, en orden de id: la apertura es única por empresa, así que
    // dos aperturas en períodos distintos tienen que esperarse. Contabilizar y cerrar bloquean un solo período,
    // por eso este orden no forma ciclos con ellos.
    private async Task<(long Id, PeriodStatus Status, DateOnly StartDate)> LockPeriodsAndRequireOpenAsync(
        long companyId, long accountingPeriodId, CancellationToken cancellationToken)
    {
        var periods = await _context.AccountingPeriods
            .FromSqlInterpolated($"SELECT * FROM periodos_contables WHERE empresa_id = {companyId} ORDER BY id FOR UPDATE")
            .AsNoTracking()
            .Select(p => new { p.Id, p.Status, p.StartDate })
            .ToListAsync(cancellationToken);

        var period = periods.SingleOrDefault(p => p.Id == accountingPeriodId)
            ?? throw new InvalidOperationException($"Accounting period {accountingPeriodId} not found.");
        if (period.Status != PeriodStatus.Open)
            throw new OpeningBalancePeriodClosedException(accountingPeriodId);
        return (period.Id, period.Status, period.StartDate);
    }

    // La apertura es la foto inicial: una vez contabilizado el primer asiento ya no se carga ni se corrige.
    // Como contabilizar bloquea su período y aquí están todos bloqueados, ningún asiento se cuela en el medio.
    private async Task RequireNoPostedEntriesAsync(long companyId, CancellationToken cancellationToken)
    {
        if (await _context.JournalEntries.AnyAsync(
                e => e.CompanyId == companyId && e.Status == JournalEntryStatus.Posted, cancellationToken))
            throw new OpeningAfterPostingException();
    }

    private async Task RequireNotBackdatedAsync(
        long companyId, (long Id, PeriodStatus Status, DateOnly StartDate) period, CancellationToken cancellationToken)
    {
        // La apertura rige desde el inicio de su período: si ya hay un período cerrado que termina en o después
        // de ese día, cargarla sería retrodatación tras el cierre. Se lee con los períodos ya bloqueados.
        var backdated = await _context.AccountingPeriods.AsNoTracking()
            .AnyAsync(p => p.CompanyId == companyId && p.Id != period.Id
                && p.Status == PeriodStatus.Closed && p.EndDate >= period.StartDate, cancellationToken);
        if (backdated)
            throw new EntryBackdatedAfterClosedPeriodException(period.StartDate);
    }

    public async Task<(IReadOnlyList<OpeningBalanceListItem> Items, int TotalItems)> ListByPeriodAsync(
        long companyId, long accountingPeriodId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = _context.OpeningBalances.AsNoTracking()
            .Where(o => o.CompanyId == companyId && o.AccountingPeriodId == accountingPeriodId && o.IsCurrent);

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
