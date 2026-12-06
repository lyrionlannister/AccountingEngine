using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Models;

namespace Accounting.Services;

public sealed class AuditTrailQueryService(IAuditTrailRepository auditTrail, IJournalEntryRepository journalEntries)
{
    public async Task<(IReadOnlyList<AuditTrailEntryDto> Items, int TotalItems)> ListAsync(
        long companyId, Guid? entryPublicId, AuditOperation? operation, DateOnly? from, DateOnly? to,
        int page, int pageSize, CancellationToken cancellationToken)
    {
        long? journalEntryId = null;
        if (entryPublicId is not null)
        {
            // Mismo criterio que el resto de filtros opcionales: una referencia inexistente en la empresa da vacío, no error.
            var entry = await journalEntries.FindByPublicIdAsync(companyId, entryPublicId.Value, cancellationToken);
            if (entry is null)
                return ([], 0);
            journalEntryId = entry.Id;
        }

        var (items, totalItems) = await auditTrail.ListAsync(
            companyId, journalEntryId, operation, from, to, page, pageSize, cancellationToken);

        return (items.Select(ToDto).ToList(), totalItems);
    }

    private static AuditTrailEntryDto ToDto(AuditTrailListItem i) =>
        new(i.PublicId, i.Operation.ToString(), i.Actor, i.OccurredAt, i.Notes,
            i.JournalEntryPublicId, i.AccountingPeriodPublicId, i.PeriodReopenRequestPublicId, i.AccountPublicId,
            i.CostCenterPublicId, i.PartyPublicId, i.VoucherTypePublicId, i.FiscalYearClosingPublicId);
}
