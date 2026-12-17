using Accounting.Domain.Enums;
using Accounting.DTOs;
using Shared;

namespace Accounting.Services;

public sealed class ReverseJournalEntryService
{
    private readonly IJournalEntryRepository _journalEntries;
    private readonly IAccountingPeriodRepository _periods;
    private readonly IVoucherTypeRepository _voucherTypes;
    private readonly ICurrencyRepository _currencies;
    private readonly IAuditTrailWriter _auditTrail;
    private readonly ICurrentCompanyContext _currentCompany;

    public ReverseJournalEntryService(
        IJournalEntryRepository journalEntries,
        IAccountingPeriodRepository periods,
        IVoucherTypeRepository voucherTypes,
        ICurrencyRepository currencies,
        IAuditTrailWriter auditTrail,
        ICurrentCompanyContext currentCompany)
    {
        _journalEntries = journalEntries;
        _periods = periods;
        _voucherTypes = voucherTypes;
        _currencies = currencies;
        _auditTrail = auditTrail;
        _currentCompany = currentCompany;
    }

    public async Task<JournalEntryResult> ReverseAsync(ReverseJournalEntryRequest request, CancellationToken cancellationToken)
    {
        RoleGuard.Require(_currentCompany.Role, "Admin", "Accountant");

        var original = await _journalEntries.FindByIdAsync(request.CompanyId, request.JournalEntryId, cancellationToken)
            ?? throw new InvalidOperationException($"Journal entry {request.JournalEntryId} not found.");

        // Las pólizas de cierre no se revierten a mano: el ejercicio ya quedó cerrado con ellas.
        ReservedSourceModuleGuard.EnsureNotReserved(original.SourceModule);

        var period = await _periods.FindByIdAsync(request.CompanyId, original.AccountingPeriodId, cancellationToken)
            ?? throw new InvalidOperationException($"Accounting period {original.AccountingPeriodId} not found.");
        if (period.Status != PeriodStatus.Open)
            throw new AccountingPeriodClosedException(period.Id);
        if (!period.Contains(request.EntryDate))
            throw new ArgumentException("Entry date is outside the accounting period.", nameof(request));
        if (await _periods.HasClosedPeriodEndingOnOrAfterAsync(
                request.CompanyId, request.EntryDate, period.Id, cancellationToken))
            throw new EntryBackdatedAfterClosedPeriodException(request.EntryDate);

        // La reversa también es un asiento de la empresa: solo se revierte en moneda base. Un asiento legado
        // en otra moneda se corrige con un asiento nuevo en moneda base, no con su espejo.
        var currencyIds = original.Lines.Select(l => l.CurrencyId).Distinct().ToList();
        foreach (var currency in await _currencies.FindManyByIdAsync(currencyIds, cancellationToken))
            BaseCurrencyGuard.EnsureUsableForAmounts(
                currency, _currentCompany,
                original.Lines.Where(l => l.CurrencyId == currency.Id)
                    .SelectMany(l => new[] { l.DebitAmount, l.CreditAmount }));

        var reversal = original.Reverse(request.EntryDate, request.Description);

        _auditTrail.Record(AuditOperation.JournalEntryReversed, request.CompanyId, request.PostedBy, reversal, DateTimeOffset.UtcNow);

        await JournalEntryPoster.PostAsync(_journalEntries, _voucherTypes, reversal, request.SequenceNumber, request.PostedBy, cancellationToken);

        return PostJournalEntryService.ToResult(reversal);
    }
}
