using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Models;
using Accounting.Persistence;
using Accounting.Services;
using Microsoft.EntityFrameworkCore;

namespace Accounting.Repositories;

public sealed class AccountBalanceSnapshotRepository : IAccountBalanceSnapshotRepository
{
    private readonly AppDbContext _context;

    public AccountBalanceSnapshotRepository(AppDbContext context) => _context = context;

    public async Task<AccountBalanceSnapshot?> FindByIdAsync(long companyId, long accountingPeriodId, long accountId, CancellationToken cancellationToken)
    {
        // Solo el snapshot en moneda base: uno legado en otra moneda (o sin moneda determinada) no se presenta
        // como saldo de la empresa hasta recalcularlo.
        var baseCurrencyId = await BalanceSnapshotRefresher.BaseCurrencyIdAsync(_context, cancellationToken);
        return await _context.AccountBalanceSnapshots
            .FirstOrDefaultAsync(s => s.CompanyId == companyId && s.AccountingPeriodId == accountingPeriodId
                && s.AccountId == accountId && s.CurrencyId == baseCurrencyId, cancellationToken);
    }

    public async Task<(IReadOnlyList<TrialBalanceLine> Items, int TotalItems)> ListTrialBalanceAsync(
        long companyId, long accountingPeriodId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var baseCurrencyId = await BalanceSnapshotRefresher.BaseCurrencyIdAsync(_context, cancellationToken);
        var query = _context.Accounts.AsNoTracking()
            .Where(a => a.CompanyId == companyId)
            .GroupJoin(
                _context.AccountBalanceSnapshots.AsNoTracking()
                    .Where(s => s.CompanyId == companyId && s.AccountingPeriodId == accountingPeriodId && s.CurrencyId == baseCurrencyId),
                a => a.Id, s => s.AccountId,
                (a, snapshots) => new { a, snapshots })
            .SelectMany(x => x.snapshots.DefaultIfEmpty(), (x, snapshot) => new { x.a, snapshot });

        var totalItems = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderBy(x => x.a.Code)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                x.a.Id,
                x.a.PublicId,
                x.a.Code,
                x.a.Name,
                x.a.Nature,
                x.a.Type,
                DebitTotal = x.snapshot != null ? x.snapshot.DebitTotal : 0m,
                CreditTotal = x.snapshot != null ? x.snapshot.CreditTotal : 0m,
                CalculatedAt = x.snapshot != null ? (DateTimeOffset?)x.snapshot.CalculatedAt : null
            })
            .ToListAsync(cancellationToken);

        var openingNets = await GetOpeningNetsAsync(companyId, accountingPeriodId, rows.Select(r => r.Id).ToList(), cancellationToken);

        var items = rows.Select(r =>
        {
            var openingNet = openingNets.GetValueOrDefault(r.Id);
            return new TrialBalanceLine(
                r.PublicId, r.Code, r.Name, r.Nature, r.Type,
                Math.Max(openingNet, 0m), Math.Max(-openingNet, 0m),
                r.DebitTotal, r.CreditTotal, r.CalculatedAt);
        }).ToList();

        return (items, totalItems);
    }

    public async Task<TrialBalanceTotals> GetTrialBalanceTotalsAsync(long companyId, long accountingPeriodId, CancellationToken cancellationToken)
    {
        // Saldos iniciales y snapshots solo existen en cuentas que admiten movimientos, así que sumarlos no cuenta
        // dos veces una cuenta de agrupación.
        var baseCurrencyId = await BalanceSnapshotRefresher.BaseCurrencyIdAsync(_context, cancellationToken);
        var movements = await _context.AccountBalanceSnapshots.AsNoTracking()
            .Where(s => s.CompanyId == companyId && s.AccountingPeriodId == accountingPeriodId && s.CurrencyId == baseCurrencyId)
            .GroupBy(_ => 1)
            .Select(g => new { Debit = g.Sum(s => s.DebitTotal), Credit = g.Sum(s => s.CreditTotal) })
            .SingleOrDefaultAsync(cancellationToken);

        // El saldo inicial se presenta neto por cuenta, así que los totales suman los netos de cada lado.
        var periodStart = await PeriodStartAsync(companyId, accountingPeriodId, cancellationToken);
        var nets = OpeningNetsQuery(companyId, periodStart, baseCurrencyId).Select(n => n.Net);
        var openingDebit = await nets.Where(net => net > 0m).SumAsync(cancellationToken);
        var openingCredit = -await nets.Where(net => net < 0m).SumAsync(cancellationToken);

        return new TrialBalanceTotals(openingDebit, openingCredit, movements?.Debit ?? 0m, movements?.Credit ?? 0m);
    }

    public async Task<IReadOnlyDictionary<long, decimal>> GetOpeningNetsAsync(
        long companyId, long accountingPeriodId, IReadOnlyCollection<long> accountIds, CancellationToken cancellationToken)
    {
        if (accountIds.Count == 0)
            return new Dictionary<long, decimal>();

        var periodStart = await PeriodStartAsync(companyId, accountingPeriodId, cancellationToken);
        var baseCurrencyId = await BalanceSnapshotRefresher.BaseCurrencyIdAsync(_context, cancellationToken);
        return await OpeningNetsQuery(companyId, periodStart, baseCurrencyId)
            .Where(n => accountIds.Contains(n.AccountId) && n.Net != 0m)
            .ToDictionaryAsync(n => n.AccountId, n => n.Net, cancellationToken);
    }

    private async Task<DateOnly> PeriodStartAsync(long companyId, long accountingPeriodId, CancellationToken cancellationToken) =>
        await _context.AccountingPeriods.AsNoTracking()
            .Where(p => p.CompanyId == companyId && p.Id == accountingPeriodId)
            .Select(p => (DateOnly?)p.StartDate)
            .SingleOrDefaultAsync(cancellationToken)
        ?? throw new InvalidOperationException($"Accounting period {accountingPeriodId} not found.");

    // Arrastre calculado (no se guarda copia), solo en moneda base: apertura de los períodos que empiezan hasta ese
    // día más movimientos de los períodos que empiezan antes. Se calcula desde los snapshots, que se mantienen en
    // la transacción de cada asiento y se pueden verificar contra las líneas (§5.7).
    private IQueryable<OpeningNet> OpeningNetsQuery(long companyId, DateOnly periodStart, long baseCurrencyId)
    {
        var periods = _context.AccountingPeriods.AsNoTracking().Where(p => p.CompanyId == companyId);

        var openings = _context.OpeningBalances.AsNoTracking()
            .Where(o => o.CompanyId == companyId && o.IsCurrent && o.CurrencyId == baseCurrencyId)
            .Join(periods.Where(p => p.StartDate <= periodStart), o => o.AccountingPeriodId, p => p.Id,
                (o, _) => new { o.AccountId, Net = o.DebitAmount - o.CreditAmount });

        var priorMovements = _context.AccountBalanceSnapshots.AsNoTracking()
            .Where(s => s.CompanyId == companyId && s.CurrencyId == baseCurrencyId)
            .Join(periods.Where(p => p.StartDate < periodStart), s => s.AccountingPeriodId, p => p.Id,
                (s, _) => new { s.AccountId, Net = s.DebitTotal - s.CreditTotal });

        return openings.Concat(priorMovements)
            .GroupBy(n => n.AccountId)
            .Select(g => new OpeningNet { AccountId = g.Key, Net = g.Sum(n => n.Net) });
    }

    private sealed class OpeningNet
    {
        public long AccountId { get; init; }
        public decimal Net { get; init; }
    }

    public async Task<AccountBalanceSnapshot> RecalculateAsync(
        long companyId, long accountingPeriodId, long accountId, Action<AccountBalanceSnapshot> onRecalculated, CancellationToken cancellationToken)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        await BalanceSnapshotRefresher.LockPeriodAsync(_context, companyId, accountingPeriodId, cancellationToken);

        var snapshot = (await BalanceSnapshotRefresher.RefreshAsync(
            _context, companyId, accountingPeriodId, [accountId], DateTimeOffset.UtcNow, cancellationToken)).Single();
        onRecalculated(snapshot);

        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return snapshot;
    }
}
