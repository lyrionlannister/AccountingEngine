using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Shared;

namespace Accounting.Services;

/// <summary>
/// Validaciones de un asiento que se va a contabilizar, compartidas por el alta directa
/// (<see cref="PostJournalEntryService"/>) y por la contabilización de un borrador
/// (<see cref="JournalEntryDraftsService"/>): moneda base única de la empresa, período abierto con la fecha
/// dentro y sin retrodatación tras un cierre, referencias de línea existentes, activas y con sus dimensiones,
/// y tipo de comprobante activo. Guardar un borrador usa solo las de existencia y moneda; el resto se exige
/// al contabilizar, porque entre guardar y contabilizar una referencia pudo desactivarse o el período cerrarse.
/// </summary>
internal sealed class JournalEntryPostingRules(
    IAccountingPeriodRepository periods,
    IVoucherTypeRepository voucherTypes,
    IAccountRepository accounts,
    ICostCenterRepository costCenters,
    IPartyRepository parties,
    ICurrencyRepository currencies,
    ICurrentCompanyContext currentCompany)
{
    /// <summary>
    /// Moneda base única: una sola moneda en el asiento y esa moneda es la base de la empresa
    /// (MX → MXN, CO → COP), activa y con importes dentro de sus decimales.
    /// </summary>
    public async Task EnsureSingleBaseCurrencyAsync(
        long companyId, IReadOnlyList<JournalEntryLineRequest> lines, CancellationToken cancellationToken)
    {
        if (lines.Select(l => l.CurrencyId).Distinct().Count() > 1)
            throw new JournalEntryMixedCurrenciesException();
        if (lines.Count == 0)
            return;

        var currencyId = lines[0].CurrencyId;
        var currency = (await currencies.FindManyByIdAsync([currencyId], cancellationToken)).FirstOrDefault()
            ?? throw new JournalEntryLineReferenceNotFoundException(nameof(Currency), companyId, currencyId);
        BaseCurrencyGuard.EnsureUsableForAmounts(
            currency, currentCompany, lines.SelectMany(l => new[] { l.DebitAmount, l.CreditAmount }));
    }

    public async Task<AccountingPeriod> EnsurePeriodOpenForEntryAsync(
        long companyId, long accountingPeriodId, DateOnly entryDate, CancellationToken cancellationToken)
    {
        var period = await periods.FindByIdAsync(companyId, accountingPeriodId, cancellationToken)
            ?? throw new InvalidOperationException($"Accounting period {accountingPeriodId} not found.");
        if (period.Status != PeriodStatus.Open)
            throw new AccountingPeriodClosedException(period.Id);
        if (!period.Contains(entryDate))
            throw new ArgumentException("Entry date is outside the accounting period.", nameof(entryDate));
        if (await periods.HasClosedPeriodEndingOnOrAfterAsync(companyId, entryDate, period.Id, cancellationToken))
            throw new EntryBackdatedAfterClosedPeriodException(entryDate);
        return period;
    }

    /// <summary>Las referencias de línea existen en la empresa (aislamiento). No exige que estén activas.</summary>
    public async Task EnsureLineReferencesExistAsync(
        long companyId, IReadOnlyList<JournalEntryLineRequest> lines, CancellationToken cancellationToken) =>
        await LoadLineReferencesAsync(companyId, lines, cancellationToken);

    /// <summary>
    /// Solo aplica a movimientos nuevos. La reversión y el cierre de ejercicio no pasan por aquí a propósito:
    /// deben poder anular o saldar una cuenta aunque se haya desactivado después de usarla.
    /// </summary>
    public async Task EnsureLineReferencesAreUsableAsync(
        long companyId, IReadOnlyList<JournalEntryLineRequest> lines, CancellationToken cancellationToken)
    {
        var (lineAccounts, lineCostCenters, lineParties) = await LoadLineReferencesAsync(companyId, lines, cancellationToken);

        foreach (var account in lineAccounts)
        {
            if (!account.AllowsPosting)
                throw new AccountDoesNotAllowPostingException(account.Id);
            if (!account.IsActive)
                throw new InactivePostingReferenceException("La cuenta", account.Code);
            if (account.RequiresCostCenter && lines.Any(l => l.AccountId == account.Id && l.CostCenterId is null))
                throw new AccountRequiresDimensionException(account.Code, "un centro de costo");
            if (account.RequiresParty && lines.Any(l => l.AccountId == account.Id && l.PartyId is null))
                throw new AccountRequiresDimensionException(account.Code, "un tercero");
        }

        foreach (var costCenter in lineCostCenters)
        {
            if (!costCenter.IsActive)
                throw new InactivePostingReferenceException("El centro de costo", costCenter.Code);
        }

        foreach (var party in lineParties)
        {
            if (!party.IsActive)
                throw new InactivePostingReferenceException("El tercero", party.Code);
        }
    }

    public async Task EnsureVoucherTypeIsActiveAsync(long companyId, long voucherTypeId, CancellationToken cancellationToken)
    {
        var voucherType = await voucherTypes.FindByIdAsync(companyId, voucherTypeId, cancellationToken);
        if (voucherType is { IsActive: false })
            throw new InactivePostingReferenceException("El tipo de comprobante", voucherType.Code);
    }

    /// <summary>El tipo de comprobante existe en la empresa (aislamiento). No exige que esté activo.</summary>
    public async Task<VoucherType> EnsureVoucherTypeExistsAsync(
        long companyId, long voucherTypeId, CancellationToken cancellationToken) =>
        await voucherTypes.FindByIdAsync(companyId, voucherTypeId, cancellationToken)
        ?? throw new JournalEntryLineReferenceNotFoundException(nameof(VoucherType), companyId, voucherTypeId);

    /// <summary>El tipo de comprobante existe en la empresa y está activo; lo devuelve para numerar.</summary>
    public async Task<VoucherType> EnsureVoucherTypeUsableAsync(
        long companyId, long voucherTypeId, CancellationToken cancellationToken)
    {
        var voucherType = await EnsureVoucherTypeExistsAsync(companyId, voucherTypeId, cancellationToken);
        if (!voucherType.IsActive)
            throw new InactivePostingReferenceException("El tipo de comprobante", voucherType.Code);
        return voucherType;
    }

    private async Task<(IReadOnlyList<Account> Accounts, IReadOnlyList<CostCenter> CostCenters, IReadOnlyList<Party> Parties)>
        LoadLineReferencesAsync(long companyId, IReadOnlyList<JournalEntryLineRequest> lines, CancellationToken cancellationToken)
    {
        var accountIds = lines.Select(l => l.AccountId).Distinct().ToList();
        var foundAccounts = await accounts.FindManyByIdAsync(companyId, accountIds, cancellationToken);
        var lineAccounts = accountIds
            .Select(id => foundAccounts.FirstOrDefault(a => a.Id == id)
                ?? throw new JournalEntryLineReferenceNotFoundException(nameof(Account), companyId, id))
            .ToList();

        var costCenterIds = lines.Where(l => l.CostCenterId is not null).Select(l => l.CostCenterId!.Value).Distinct().ToList();
        var foundCostCenters = costCenterIds.Count == 0
            ? []
            : await costCenters.FindManyByIdAsync(companyId, costCenterIds, cancellationToken);
        var lineCostCenters = costCenterIds
            .Select(id => foundCostCenters.FirstOrDefault(c => c.Id == id)
                ?? throw new JournalEntryLineReferenceNotFoundException(nameof(CostCenter), companyId, id))
            .ToList();

        var partyIds = lines.Where(l => l.PartyId is not null).Select(l => l.PartyId!.Value).Distinct().ToList();
        var foundParties = partyIds.Count == 0
            ? []
            : await parties.FindManyByIdAsync(companyId, partyIds, cancellationToken);
        var lineParties = partyIds
            .Select(id => foundParties.FirstOrDefault(p => p.Id == id)
                ?? throw new JournalEntryLineReferenceNotFoundException(nameof(Party), companyId, id))
            .ToList();

        return (lineAccounts, lineCostCenters, lineParties);
    }
}
