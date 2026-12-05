using Accounting.DTOs;

namespace Accounting.Services;

public sealed class AccountBalanceSnapshotsQueryService(
    IAccountBalanceSnapshotRepository snapshots, IOpeningBalanceRepository openingBalances)
{
    public async Task<AccountBalanceSnapshotDto> GetSnapshotAsync(
        long companyId, long periodId, long accountId, CancellationToken cancellationToken)
    {
        var snapshot = await snapshots.FindByIdAsync(companyId, periodId, accountId, cancellationToken);
        var opening = await openingBalances.FindAsync(companyId, periodId, accountId, cancellationToken);
        return new AccountBalanceSnapshotDto(
            snapshot?.DebitTotal ?? 0m, snapshot?.CreditTotal ?? 0m, snapshot?.CalculatedAt,
            opening?.DebitAmount ?? 0m, opening?.CreditAmount ?? 0m);
    }

    /// <summary>Página de la balanza más los totales del período completo (no solo de la página).</summary>
    public async Task<(IReadOnlyList<TrialBalanceLineDto> Items, int TotalItems, TrialBalanceTotalsDto Totals)> GetTrialBalanceAsync(
        long companyId, long periodId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var (items, totalItems) = await snapshots.ListTrialBalanceAsync(companyId, periodId, page, pageSize, cancellationToken);
        var totals = await snapshots.GetTrialBalanceTotalsAsync(companyId, periodId, cancellationToken);

        var lines = items.Select(l => new TrialBalanceLineDto(
            l.AccountPublicId, l.AccountCode, l.AccountName, l.Nature.ToString(), l.Type.ToString(),
            l.OpeningDebit, l.OpeningCredit, l.DebitTotal, l.CreditTotal, l.CalculatedAt)).ToList();

        return (lines, totalItems,
            new TrialBalanceTotalsDto(totals.OpeningDebit, totals.OpeningCredit, totals.DebitTotal, totals.CreditTotal));
    }
}
