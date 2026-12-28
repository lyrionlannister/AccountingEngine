using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Shared;

namespace Accounting.Services;

public sealed class PostJournalEntryService
{
    private readonly IJournalEntryRepository _journalEntries;
    private readonly IAccountingPeriodRepository _periods;
    private readonly IVoucherTypeRepository _voucherTypes;
    private readonly IAccountRepository _accounts;
    private readonly ICostCenterRepository _costCenters;
    private readonly IPartyRepository _parties;
    private readonly ICurrencyRepository _currencies;
    private readonly IAuditTrailWriter _auditTrail;
    private readonly ICurrentCompanyContext _currentCompany;

    public PostJournalEntryService(
        IJournalEntryRepository journalEntries,
        IAccountingPeriodRepository periods,
        IVoucherTypeRepository voucherTypes,
        IAccountRepository accounts,
        ICostCenterRepository costCenters,
        IPartyRepository parties,
        ICurrencyRepository currencies,
        IAuditTrailWriter auditTrail,
        ICurrentCompanyContext currentCompany)
    {
        _journalEntries = journalEntries;
        _periods = periods;
        _voucherTypes = voucherTypes;
        _accounts = accounts;
        _costCenters = costCenters;
        _parties = parties;
        _currencies = currencies;
        _auditTrail = auditTrail;
        _currentCompany = currentCompany;
    }

    public async Task<JournalEntryResult> PostAsync(PostJournalEntryRequest request, CancellationToken cancellationToken)
    {
        RoleGuard.Require(_currentCompany.Role, "Admin", "Accountant");

        // Antes de la idempotencia: ni siquiera reintentando el contenido exacto se puede suplantar al cierre.
        ReservedSourceModuleGuard.EnsureNotReserved(request.SourceModule);
        request = request with
        {
            SourceModule = ReservedSourceModuleGuard.Normalize(request.SourceModule),
            SourceReference = string.IsNullOrWhiteSpace(request.SourceReference) ? null : request.SourceReference.Trim()
        };

        if (!string.IsNullOrWhiteSpace(request.SourceReference))
        {
            var existing = await _journalEntries.FindBySourceAsync(
                request.CompanyId, request.SourceModule, request.SourceReference, cancellationToken);

            if (existing is not null)
            {
                if (!MatchesRequest(existing, request))
                    throw new JournalEntryIdempotencyConflictException(request.SourceModule, request.SourceReference);

                return ToResult(existing);
            }
        }

        // Moneda base única: una sola moneda en el asiento y esa moneda es la base de la empresa
        // (MX → MXN, CO → COP). Se rechaza antes de tocar la persistencia; el dominio exige una sola en Post().
        if (request.Lines.Select(l => l.CurrencyId).Distinct().Count() > 1)
            throw new JournalEntryMixedCurrenciesException();
        if (request.Lines.Count > 0)
        {
            var currencyId = request.Lines[0].CurrencyId;
            var currency = (await _currencies.FindManyByIdAsync([currencyId], cancellationToken)).FirstOrDefault()
                ?? throw new JournalEntryLineReferenceNotFoundException(nameof(Currency), request.CompanyId, currencyId);
            BaseCurrencyGuard.EnsureUsableForAmounts(
                currency, _currentCompany, request.Lines.SelectMany(l => new[] { l.DebitAmount, l.CreditAmount }));
        }

        var period = await _periods.FindByIdAsync(request.CompanyId, request.AccountingPeriodId, cancellationToken)
            ?? throw new InvalidOperationException($"Accounting period {request.AccountingPeriodId} not found.");
        if (period.Status != PeriodStatus.Open)
            throw new AccountingPeriodClosedException(period.Id);
        if (!period.Contains(request.EntryDate))
            throw new ArgumentException("Entry date is outside the accounting period.", nameof(request));
        if (await _periods.HasClosedPeriodEndingOnOrAfterAsync(
                request.CompanyId, request.EntryDate, period.Id, cancellationToken))
            throw new EntryBackdatedAfterClosedPeriodException(request.EntryDate);

        await EnsureLineReferencesAreUsableAsync(request.CompanyId, request.Lines, cancellationToken);
        await EnsureVoucherTypeIsActiveAsync(request.CompanyId, request.VoucherTypeId, cancellationToken);

        var entry = JournalEntry.Create(
            request.CompanyId, request.VoucherTypeId, request.AccountingPeriodId, request.EntryDate,
            request.Description, request.SourceModule, request.SourceReference);

        foreach (var line in request.Lines)
            entry.AddLine(line.AccountId, line.CostCenterId, line.PartyId, line.CurrencyId, line.DebitAmount, line.CreditAmount, line.Description);

        _auditTrail.Record(AuditOperation.JournalEntryPosted, request.CompanyId, request.PostedBy, entry, DateTimeOffset.UtcNow);

        await JournalEntryPoster.PostAsync(_journalEntries, _voucherTypes, entry, request.SequenceNumber, request.PostedBy, cancellationToken);

        return ToResult(entry);
    }

    /// <summary>
    /// Solo aplica a movimientos nuevos. La reversión y el cierre de ejercicio no pasan por aquí a propósito:
    /// deben poder anular o saldar una cuenta aunque se haya desactivado después de usarla.
    /// </summary>
    private async Task EnsureLineReferencesAreUsableAsync(long companyId, IReadOnlyList<JournalEntryLineRequest> lines, CancellationToken cancellationToken)
    {
        var accountIds = lines.Select(l => l.AccountId).Distinct().ToList();
        var accounts = await _accounts.FindManyByIdAsync(companyId, accountIds, cancellationToken);
        foreach (var accountId in accountIds)
        {
            var account = accounts.FirstOrDefault(a => a.Id == accountId)
                ?? throw new JournalEntryLineReferenceNotFoundException(nameof(Account), companyId, accountId);
            if (!account.AllowsPosting)
                throw new AccountDoesNotAllowPostingException(account.Id);
            if (!account.IsActive)
                throw new InactivePostingReferenceException("La cuenta", account.Code);
            if (account.RequiresCostCenter && lines.Any(l => l.AccountId == accountId && l.CostCenterId is null))
                throw new AccountRequiresDimensionException(account.Code, "un centro de costo");
            if (account.RequiresParty && lines.Any(l => l.AccountId == accountId && l.PartyId is null))
                throw new AccountRequiresDimensionException(account.Code, "un tercero");
        }

        var costCenterIds = lines.Where(l => l.CostCenterId is not null).Select(l => l.CostCenterId!.Value).Distinct().ToList();
        if (costCenterIds.Count > 0)
        {
            var costCenters = await _costCenters.FindManyByIdAsync(companyId, costCenterIds, cancellationToken);
            foreach (var id in costCenterIds)
            {
                var costCenter = costCenters.FirstOrDefault(c => c.Id == id)
                    ?? throw new JournalEntryLineReferenceNotFoundException(nameof(CostCenter), companyId, id);
                if (!costCenter.IsActive)
                    throw new InactivePostingReferenceException("El centro de costo", costCenter.Code);
            }
        }

        var partyIds = lines.Where(l => l.PartyId is not null).Select(l => l.PartyId!.Value).Distinct().ToList();
        if (partyIds.Count > 0)
        {
            var parties = await _parties.FindManyByIdAsync(companyId, partyIds, cancellationToken);
            foreach (var id in partyIds)
            {
                var party = parties.FirstOrDefault(p => p.Id == id)
                    ?? throw new JournalEntryLineReferenceNotFoundException(nameof(Party), companyId, id);
                if (!party.IsActive)
                    throw new InactivePostingReferenceException("El tercero", party.Code);
            }
        }
    }

    private async Task EnsureVoucherTypeIsActiveAsync(long companyId, long voucherTypeId, CancellationToken cancellationToken)
    {
        var voucherType = await _voucherTypes.FindByIdAsync(companyId, voucherTypeId, cancellationToken);
        if (voucherType is { IsActive: false })
            throw new InactivePostingReferenceException("El tipo de comprobante", voucherType.Code);
    }

    private static bool MatchesRequest(JournalEntry existing, PostJournalEntryRequest request)
    {
        if (existing.EntryDate != request.EntryDate || existing.Description != request.Description)
            return false;
        if (existing.Lines.Count != request.Lines.Count)
            return false;

        for (var i = 0; i < existing.Lines.Count; i++)
        {
            var existingLine = existing.Lines[i];
            var requestLine = request.Lines[i];
            if (existingLine.AccountId != requestLine.AccountId
                || existingLine.CostCenterId != requestLine.CostCenterId
                || existingLine.PartyId != requestLine.PartyId
                || existingLine.CurrencyId != requestLine.CurrencyId
                || existingLine.DebitAmount != requestLine.DebitAmount
                || existingLine.CreditAmount != requestLine.CreditAmount)
                return false;
        }

        return true;
    }

    internal static JournalEntryResult ToResult(JournalEntry entry) =>
        new(entry.PublicId, entry.SequenceNumber, entry.Status.ToString(), entry.PostedAt);
}
