using Accounting.Domain.Enums;
using Accounting.DTOs;

namespace Accounting.Services;

public sealed class JournalEntriesQueryService(
    IJournalEntryRepository journalEntries,
    IAccountingPeriodRepository accountingPeriods,
    IVoucherTypeRepository voucherTypes,
    IAccountRepository accounts,
    ICostCenterRepository costCenters,
    IPartyRepository parties,
    ICurrencyRepository currencies)
{
    public async Task<(IReadOnlyList<JournalEntryListItemDto> Items, int TotalItems)> ListAsync(
        long companyId, Guid? periodPublicId, Guid? voucherTypePublicId, JournalEntryStatus? status,
        DateOnly? from, DateOnly? to, Guid? accountPublicId, string? q, int page, int pageSize,
        CancellationToken cancellationToken)
    {
        long? periodId = null;
        if (periodPublicId is not null)
        {
            var period = await accountingPeriods.FindByPublicIdAsync(companyId, periodPublicId.Value, cancellationToken);
            if (period is null)
                return (Array.Empty<JournalEntryListItemDto>(), 0);
            periodId = period.Id;
        }

        long? voucherTypeId = null;
        if (voucherTypePublicId is not null)
        {
            var voucherType = await voucherTypes.FindByPublicIdAsync(companyId, voucherTypePublicId.Value, cancellationToken);
            if (voucherType is null)
                return (Array.Empty<JournalEntryListItemDto>(), 0);
            voucherTypeId = voucherType.Id;
        }

        long? accountId = null;
        if (accountPublicId is not null)
        {
            var account = await accounts.FindByPublicIdAsync(companyId, accountPublicId.Value, cancellationToken);
            if (account is null)
                return (Array.Empty<JournalEntryListItemDto>(), 0);
            accountId = account.Id;
        }

        var (items, totalItems) = await journalEntries.ListAsync(
            companyId, periodId, voucherTypeId, status, from, to, accountId, q, page, pageSize, cancellationToken);

        var dtos = items.Select(i => new JournalEntryListItemDto(
            i.PublicId, i.VoucherTypeCode, i.EntryDate, i.SequenceNumber, i.Status.ToString(),
            i.Description, i.SourceModule, i.SourceReference)).ToList();

        return (dtos, totalItems);
    }

    public async Task<JournalEntryDetailDto?> GetDetailByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken)
    {
        var entry = await journalEntries.FindByPublicIdAsync(companyId, publicId, cancellationToken);
        if (entry is null)
            return null;

        var voucherType = await voucherTypes.FindByIdAsync(companyId, entry.VoucherTypeId, cancellationToken);
        var period = await accountingPeriods.FindByIdAsync(companyId, entry.AccountingPeriodId, cancellationToken);

        Guid? reversalOfPublicId = null;
        if (entry.ReversalOfEntryId is not null)
        {
            var reversed = await journalEntries.FindByIdAsync(companyId, entry.ReversalOfEntryId.Value, cancellationToken);
            reversalOfPublicId = reversed?.PublicId;
        }

        var accountIds = entry.Lines.Select(l => l.AccountId).Distinct().ToList();
        var costCenterIds = entry.Lines.Select(l => l.CostCenterId).Where(id => id is not null).Select(id => id!.Value).Distinct().ToList();
        var partyIds = entry.Lines.Select(l => l.PartyId).Where(id => id is not null).Select(id => id!.Value).Distinct().ToList();
        var currencyIds = entry.Lines.Select(l => l.CurrencyId).Distinct().ToList();

        var accountsById = (await accounts.FindManyByIdAsync(companyId, accountIds, cancellationToken)).ToDictionary(a => a.Id);
        var costCentersById = (await costCenters.FindManyByIdAsync(companyId, costCenterIds, cancellationToken)).ToDictionary(c => c.Id);
        var partiesById = (await parties.FindManyByIdAsync(companyId, partyIds, cancellationToken)).ToDictionary(p => p.Id);
        var currenciesById = (await currencies.FindManyByIdAsync(currencyIds, cancellationToken)).ToDictionary(c => c.Id);

        var lineDtos = entry.Lines.Select(l => new JournalEntryLineDto(
            accountsById[l.AccountId].PublicId,
            accountsById[l.AccountId].Code,
            l.CostCenterId is not null ? costCentersById[l.CostCenterId.Value].PublicId : null,
            l.PartyId is not null ? partiesById[l.PartyId.Value].PublicId : null,
            currenciesById[l.CurrencyId].Code,
            l.DebitAmount,
            l.CreditAmount,
            l.Description,
            accountsById[l.AccountId].Name)).ToList();

        return new JournalEntryDetailDto(
            entry.PublicId, voucherType!.PublicId, voucherType.Code, period!.PublicId, period.Name,
            entry.EntryDate, entry.SequenceNumber, entry.Status.ToString(), entry.Description,
            entry.SourceModule, entry.SourceReference, reversalOfPublicId, entry.PostedAt, entry.PostedBy, lineDtos);
    }
}
