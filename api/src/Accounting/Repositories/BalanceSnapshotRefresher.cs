using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Accounting.Repositories;

/// <summary>
/// Recalcula por completo los snapshots de saldo de unas cuentas en un período: suma todas sus líneas contabilizadas
/// y crea o actualiza el snapshot. No guarda: el llamador lo hace dentro de su transacción, con el período bloqueado,
/// para que dos escrituras del mismo período no compitan por el mismo snapshot.
/// </summary>
internal static class BalanceSnapshotRefresher
{
    public static async Task<IReadOnlyList<AccountBalanceSnapshot>> RefreshAsync(
        AppDbContext context, long companyId, long accountingPeriodId, IReadOnlyCollection<long> accountIds,
        DateTimeOffset calculatedAt, CancellationToken cancellationToken)
    {
        var sums = await context.JournalEntries
            .Where(e => e.CompanyId == companyId && e.AccountingPeriodId == accountingPeriodId && e.Status == JournalEntryStatus.Posted)
            .SelectMany(e => e.Lines)
            .Where(l => accountIds.Contains(l.AccountId))
            .GroupBy(l => l.AccountId)
            .Select(g => new { AccountId = g.Key, Debit = g.Sum(l => l.DebitAmount), Credit = g.Sum(l => l.CreditAmount) })
            .ToDictionaryAsync(x => x.AccountId, cancellationToken);

        var existing = await context.AccountBalanceSnapshots
            .Where(s => s.CompanyId == companyId && s.AccountingPeriodId == accountingPeriodId && accountIds.Contains(s.AccountId))
            .ToDictionaryAsync(s => s.AccountId, cancellationToken);

        var refreshed = new List<AccountBalanceSnapshot>(accountIds.Count);
        foreach (var accountId in accountIds)
        {
            var (debit, credit) = sums.TryGetValue(accountId, out var sum) ? (sum.Debit, sum.Credit) : (0m, 0m);
            if (existing.TryGetValue(accountId, out var snapshot))
            {
                snapshot.Recalculate(debit, credit, calculatedAt);
            }
            else
            {
                snapshot = AccountBalanceSnapshot.Create(companyId, accountingPeriodId, accountId, debit, credit, calculatedAt);
                context.AccountBalanceSnapshots.Add(snapshot);
            }
            refreshed.Add(snapshot);
        }

        return refreshed;
    }

    /// <summary>Bloquea la fila del período (<c>FOR UPDATE</c>): el mismo bloqueo que toman contabilizar y cerrar.</summary>
    public static Task LockPeriodAsync(AppDbContext context, long companyId, long accountingPeriodId, CancellationToken cancellationToken) =>
        context.AccountingPeriods
            .FromSqlInterpolated($"SELECT * FROM periodos_contables WHERE id = {accountingPeriodId} AND empresa_id = {companyId} FOR UPDATE")
            .AsNoTracking()
            .Select(p => p.Id)
            .SingleOrDefaultAsync(cancellationToken);
}
