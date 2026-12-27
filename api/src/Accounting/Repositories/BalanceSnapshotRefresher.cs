using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Persistence;
using Accounting.Services;
using Microsoft.EntityFrameworkCore;

namespace Accounting.Repositories;

/// <summary>
/// Recalcula por completo los snapshots de saldo de unas cuentas en un período: suma todas sus líneas
/// contabilizadas en la moneda base de la empresa y crea o actualiza el snapshot llevando esa moneda. No guarda:
/// el llamador lo hace dentro de su transacción, con el período bloqueado, para que dos escrituras del mismo
/// período no compitan por el mismo snapshot.
/// </summary>
internal static class BalanceSnapshotRefresher
{
    /// <summary>Id de la moneda base de la empresa activa; si no está en el catálogo, error claro en español.</summary>
    public static async Task<long> BaseCurrencyIdAsync(AppDbContext context, CancellationToken cancellationToken)
    {
        var code = context.CurrentBaseCurrencyCode;
        return await context.Currencies.AsNoTracking()
                .Where(c => c.Code == code)
                .Select(c => (long?)c.Id)
                .SingleOrDefaultAsync(cancellationToken)
            ?? throw new BaseCurrencyNotConfiguredException(code);
    }

    public static async Task<IReadOnlyList<AccountBalanceSnapshot>> RefreshAsync(
        AppDbContext context, long companyId, long accountingPeriodId, IReadOnlyCollection<long> accountIds,
        DateTimeOffset calculatedAt, CancellationToken cancellationToken)
    {
        var baseCurrencyId = await BaseCurrencyIdAsync(context, cancellationToken);

        var sums = await context.JournalEntries
            .Where(e => e.CompanyId == companyId && e.AccountingPeriodId == accountingPeriodId && e.Status == JournalEntryStatus.Posted)
            .SelectMany(e => e.Lines)
            .Where(l => accountIds.Contains(l.AccountId) && l.CurrencyId == baseCurrencyId)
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
                snapshot.Recalculate(baseCurrencyId, debit, credit, calculatedAt);
            }
            else
            {
                snapshot = AccountBalanceSnapshot.Create(companyId, accountingPeriodId, accountId, baseCurrencyId, debit, credit, calculatedAt);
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
