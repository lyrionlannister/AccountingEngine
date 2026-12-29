using Accounting.DTOs;
using Shared;

namespace Accounting.Services;

public sealed class AccountBalanceSnapshotsQueryService(
    IAccountBalanceSnapshotRepository snapshots,
    IAccountingPeriodRepository accountingPeriods,
    IAccountRepository accounts,
    ICurrentCompanyContext currentCompany)
{
    public async Task<AccountBalanceSnapshotDto> GetSnapshotAsync(
        long companyId, long periodId, long accountId, CancellationToken cancellationToken)
    {
        var snapshot = await snapshots.FindByIdAsync(companyId, periodId, accountId, cancellationToken);
        var openingNets = await snapshots.GetOpeningNetsAsync(companyId, periodId, [accountId], cancellationToken);
        var openingNet = openingNets.GetValueOrDefault(accountId);
        return new AccountBalanceSnapshotDto(
            snapshot?.DebitTotal ?? 0m, snapshot?.CreditTotal ?? 0m, snapshot?.CalculatedAt,
            Math.Max(openingNet, 0m), Math.Max(-openingNet, 0m), currentCompany.BaseCurrencyCode);
    }

    /// <summary>
    /// Saldo de una cuenta en un período, resueltos por su id público dentro de la empresa: una cuenta o un
    /// período de otra empresa devuelve null (no existe para esta consulta), igual que en la pantalla.
    /// </summary>
    public async Task<AccountBalanceSnapshotDto?> GetSnapshotByPublicIdsAsync(
        long companyId, Guid periodPublicId, Guid accountPublicId, CancellationToken cancellationToken)
    {
        var period = await accountingPeriods.FindByPublicIdAsync(companyId, periodPublicId, cancellationToken);
        if (period is null)
            return null;
        var account = await accounts.FindByPublicIdAsync(companyId, accountPublicId, cancellationToken);
        if (account is null)
            return null;
        return await GetSnapshotAsync(companyId, period.Id, account.Id, cancellationToken);
    }

    /// <summary>Balanza de un período resuelto por id público en la empresa; período ajeno o inexistente: null.</summary>
    public async Task<(IReadOnlyList<TrialBalanceLineDto> Items, int TotalItems, TrialBalanceTotalsDto Totals)?>
        GetTrialBalanceByPeriodPublicIdAsync(
            long companyId, Guid periodPublicId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var period = await accountingPeriods.FindByPublicIdAsync(companyId, periodPublicId, cancellationToken);
        if (period is null)
            return null;
        return await GetTrialBalanceAsync(companyId, period.Id, page, pageSize, cancellationToken);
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
            new TrialBalanceTotalsDto(totals.OpeningDebit, totals.OpeningCredit, totals.DebitTotal, totals.CreditTotal, currentCompany.BaseCurrencyCode));
    }
}
