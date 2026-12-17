using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Models;
using Accounting.Persistence;
using Accounting.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Accounting.Repositories;

public sealed class FiscalYearClosingRepository : IFiscalYearClosingRepository
{
    private readonly AppDbContext _context;

    public FiscalYearClosingRepository(AppDbContext context) => _context = context;

    public async Task<FiscalYearClosePlan> CloseAsync(
        long companyId, int year, Func<FiscalYearState, FiscalYearClosePlan> plan, CancellationToken cancellationToken)
    {
        var firstDay = new DateOnly(year, 1, 1);
        var lastDay = new DateOnly(year, 12, 31);

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        await FiscalYearLock.AcquireAsync(_context, companyId, [year], cancellationToken);

        // Los períodos que tocan el año, bloqueados en orden de id (el mismo orden que la apertura): mientras dure el
        // cierre nadie contabiliza, cierra ni reabre un período del año, así que los saldos leídos no cambian.
        var periods = await _context.AccountingPeriods
            .FromSqlInterpolated($"SELECT * FROM periodos_contables WHERE empresa_id = {companyId} AND fecha_inicio <= {lastDay} AND fecha_fin >= {firstDay} ORDER BY id FOR UPDATE")
            .ToListAsync(cancellationToken);
        var periodIds = periods.Select(p => p.Id).ToList();

        var periodIdsWithDrafts = (await _context.JournalEntries
            .Where(e => e.CompanyId == companyId && periodIds.Contains(e.AccountingPeriodId) && e.Status == JournalEntryStatus.Draft)
            .Select(e => e.AccountingPeriodId)
            .Distinct()
            .ToListAsync(cancellationToken)).ToHashSet();
        var alreadyClosed = await _context.FiscalYearClosings.AnyAsync(c => c.CompanyId == companyId && c.Year == year, cancellationToken);
        var balances = alreadyClosed ? [] : await ProfitAndLossBalancesAsync(companyId, periodIds, cancellationToken);
        var (priorUnclosedYear, hasPriorPeriods) = await PriorYearsAsync(companyId, year, firstDay, cancellationToken);

        var result = plan(new FiscalYearState(
            periods, periodIdsWithDrafts, alreadyClosed, balances, priorUnclosedYear, hasPriorPeriods));

        if (result.Entries.Count > 0)
        {
            var lastSequence = await VoucherSequence.LockAndGetLastAsync(_context, companyId, result.VoucherTypeId, cancellationToken);
            foreach (var entry in result.Entries)
                result.OnSequenceReserved(entry, ++lastSequence);
            _context.JournalEntries.AddRange(result.Entries);
        }
        _context.FiscalYearClosings.Add(result.Closing);
        await SaveChangesTranslatingConflictsAsync(year, cancellationToken);

        if (result.Entries.Count > 0)
        {
            // Mismo criterio que contabilizar: los saldos de las cuentas tocadas se recalculan en la transacción (§5.7).
            var accountIds = result.Entries.SelectMany(e => e.Lines).Select(l => l.AccountId).Distinct().ToList();
            await BalanceSnapshotRefresher.RefreshAsync(
                _context, companyId, result.Closing.AccountingPeriodId, accountIds, DateTimeOffset.UtcNow, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public async Task<IReadOnlyList<FiscalYearClosingListItem>> ListAsync(long companyId, CancellationToken cancellationToken)
    {
        var closings = await _context.FiscalYearClosings.AsNoTracking()
            .Where(c => c.CompanyId == companyId)
            .Join(_context.Accounts.Where(a => a.CompanyId == companyId), c => c.RetainedEarningsAccountId, a => a.Id, (c, a) => new { c, a })
            .Join(_context.AccountingPeriods.Where(p => p.CompanyId == companyId), x => x.c.AccountingPeriodId, p => p.Id, (x, p) => new { x.c, x.a, p })
            .OrderByDescending(x => x.c.Year)
            .Select(x => new { x.c.PublicId, x.c.Year, AccountPublicId = x.a.PublicId, x.a.Code, PeriodPublicId = x.p.PublicId, x.c.ClosedAt, x.c.ClosedBy })
            .ToListAsync(cancellationToken);

        var entries = await _context.JournalEntries.AsNoTracking()
            .Where(e => e.CompanyId == companyId && e.SourceModule == FiscalYearClosingEntries.SourceModule
                && e.ReversalOfEntryId == null && e.Status == JournalEntryStatus.Posted)
            .OrderBy(e => e.SourceReference)
            .Select(e => new { e.PublicId, e.SourceReference })
            .ToListAsync(cancellationToken);
        // Defensa ante filas legadas o suplantadas: solo referencias con la forma exacta del cierre
        // ("2026-MXN" / "2026-COP") entran al listado; una referencia nula o rara no rompe ni se cuela.
        var entriesByYear = entries
            .Where(e => TryGetClosingYear(e.SourceReference, out _))
            .ToLookup(e => e.SourceReference!.Split('-')[0]);

        return closings.Select(c => new FiscalYearClosingListItem(
            c.PublicId, c.Year, c.AccountPublicId, c.Code, c.PeriodPublicId, c.ClosedAt, c.ClosedBy,
            entriesByYear[c.Year.ToString(System.Globalization.CultureInfo.InvariantCulture)].Select(e => e.PublicId).ToList())).ToList();
    }

    // Años anteriores con períodos: el cierre va en orden, así que el primer año anterior con períodos y sin
    // cierre bloquea. Un año sin períodos (empresa que arranca después) no bloquea.
    private async Task<(int? PriorUnclosedYear, bool HasPriorPeriods)> PriorYearsAsync(
        long companyId, int year, DateOnly firstDay, CancellationToken cancellationToken)
    {
        var priorPeriods = await _context.AccountingPeriods.AsNoTracking()
            .Where(p => p.CompanyId == companyId && p.StartDate < firstDay)
            .Select(p => new { p.StartDate, p.EndDate })
            .ToListAsync(cancellationToken);
        if (priorPeriods.Count == 0)
            return (null, false);

        var closedYears = (await _context.FiscalYearClosings.AsNoTracking()
            .Where(c => c.CompanyId == companyId && c.Year < year)
            .Select(c => c.Year)
            .ToListAsync(cancellationToken)).ToHashSet();

        var candidateYears = priorPeriods
            .SelectMany(p => Enumerable.Range(p.StartDate.Year, Math.Min(p.EndDate.Year, year - 1) - p.StartDate.Year + 1))
            .Distinct()
            .Order();
        return (candidateYears.FirstOrDefault(y => !closedYears.Contains(y), -1) is var prior && prior != -1 ? prior : null, true);
    }

    private static bool TryGetClosingYear(string? sourceReference, out int year)
    {
        year = 0;
        if (sourceReference is null)
            return false;
        var parts = sourceReference.Split('-');
        return parts.Length == 2
            && int.TryParse(parts[0], System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out year)
            && year is >= 1900 and <= 9999
            && parts[1] is "MXN" or "COP";
    }

    public Task<int?> FindClosedYearAsync(long companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        _context.FiscalYearClosings.AsNoTracking()
            .Where(c => c.CompanyId == companyId && c.Year >= from.Year && c.Year <= to.Year)
            .OrderBy(c => c.Year)
            .Select(c => (int?)c.Year)
            .FirstOrDefaultAsync(cancellationToken);

    // Neto de cada cuenta de ingresos y gastos en el año, solo en la moneda base de la empresa, por centro de
    // costo y tercero: líneas contabilizadas de los períodos del año más la apertura cargada en ellos (que no
    // tiene centro de costo ni tercero).
    private async Task<IReadOnlyList<ProfitAndLossBalance>> ProfitAndLossBalancesAsync(
        long companyId, IReadOnlyList<long> periodIds, CancellationToken cancellationToken)
    {
        var profitAndLossAccounts = _context.Accounts
            .Where(a => a.CompanyId == companyId && (a.Type == AccountType.Revenue || a.Type == AccountType.Expense))
            .Select(a => a.Id);

        var baseCurrencyId = await BalanceSnapshotRefresher.BaseCurrencyIdAsync(_context, cancellationToken);
        var fromLines = await _context.JournalEntries
            .Where(e => e.CompanyId == companyId && periodIds.Contains(e.AccountingPeriodId) && e.Status == JournalEntryStatus.Posted)
            .SelectMany(e => e.Lines)
            .Where(l => profitAndLossAccounts.Contains(l.AccountId) && l.CurrencyId == baseCurrencyId)
            .GroupBy(l => new { l.AccountId, l.CurrencyId, l.CostCenterId, l.PartyId })
            .Select(g => new { g.Key.AccountId, g.Key.CurrencyId, g.Key.CostCenterId, g.Key.PartyId, Net = g.Sum(l => l.DebitAmount - l.CreditAmount) })
            .ToListAsync(cancellationToken);

        var fromOpening = await _context.OpeningBalances
            .Where(o => o.CompanyId == companyId && periodIds.Contains(o.AccountingPeriodId) && o.IsCurrent
                && profitAndLossAccounts.Contains(o.AccountId) && o.CurrencyId == baseCurrencyId)
            .GroupBy(o => new { o.AccountId, o.CurrencyId })
            .Select(g => new { g.Key.AccountId, g.Key.CurrencyId, Net = g.Sum(o => o.DebitAmount - o.CreditAmount) })
            .ToListAsync(cancellationToken);

        var nets = fromLines
            .Select(l => (l.AccountId, l.CurrencyId, l.CostCenterId, l.PartyId, l.Net))
            .Concat(fromOpening.Select(o => (o.AccountId, o.CurrencyId, CostCenterId: (long?)null, PartyId: (long?)null, o.Net)))
            .GroupBy(n => (n.AccountId, n.CurrencyId, n.CostCenterId, n.PartyId))
            .Select(g => (Key: g.Key, Net: g.Sum(n => n.Net)))
            .Where(n => n.Net != 0m)
            .ToList();
        if (nets.Count == 0)
            return [];

        var currencyIds = nets.Select(n => n.Key.CurrencyId).Distinct().ToList();
        var currencyCodes = await _context.Currencies.AsNoTracking()
            .Where(c => currencyIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Code, cancellationToken);

        return nets.Select(n => new ProfitAndLossBalance(
            n.Key.AccountId, n.Key.CurrencyId, currencyCodes[n.Key.CurrencyId], n.Key.CostCenterId, n.Key.PartyId, n.Net)).ToList();
    }

    private async Task SaveChangesTranslatingConflictsAsync(int year, CancellationToken cancellationToken)
    {
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "ix_cierres_ejercicio_empresa_anio" or "ix_asientos_contables_idempotencia_origen"
        })
        {
            throw new FiscalYearAlreadyClosedException(year);
        }
    }
}
