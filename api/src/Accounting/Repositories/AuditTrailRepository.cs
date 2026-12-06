using Accounting.Domain.Enums;
using Accounting.Models;
using Accounting.Persistence;
using Accounting.Services;
using Microsoft.EntityFrameworkCore;

namespace Accounting.Repositories;

public sealed class AuditTrailRepository : IAuditTrailRepository
{
    private readonly AppDbContext _context;

    public AuditTrailRepository(AppDbContext context) => _context = context;

    public async Task<(IReadOnlyList<AuditTrailListItem> Items, int TotalItems)> ListAsync(
        long companyId, long? journalEntryId, AuditOperation? operation, DateOnly? from, DateOnly? to,
        int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = _context.AuditTrailEntries.AsNoTracking().Where(e => e.CompanyId == companyId);

        if (journalEntryId is not null)
            query = query.Where(e => e.JournalEntryId == journalEntryId.Value);
        if (operation is not null)
            query = query.Where(e => e.Operation == operation.Value);
        if (from is not null)
        {
            var fromInstant = new DateTimeOffset(from.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            query = query.Where(e => e.OccurredAt >= fromInstant);
        }
        if (to is not null)
        {
            var toExclusive = new DateTimeOffset(to.Value.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            query = query.Where(e => e.OccurredAt < toExclusive);
        }

        var totalItems = await query.CountAsync(cancellationToken);

        // Una sola consulta SQL: las referencias se resuelven con LEFT JOIN por navegación y, para el
        // saldo (sin PublicId propio), con subconsultas correlacionadas acotadas por empresa.
        var items = await query
            .OrderByDescending(e => e.OccurredAt).ThenByDescending(e => e.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(e => new AuditTrailListItem(
                e.PublicId,
                e.Operation,
                e.Actor,
                e.OccurredAt,
                e.Notes,
                e.JournalEntryId != null ? e.JournalEntry!.PublicId : null,
                e.AccountingPeriodId != null
                    ? e.AccountingPeriod!.PublicId
                    : e.AccountBalanceSnapshotId != null
                        ? _context.AccountingPeriods
                            .Where(p => p.CompanyId == companyId && p.Id == e.AccountBalanceSnapshot!.AccountingPeriodId)
                            .Select(p => (Guid?)p.PublicId)
                            .FirstOrDefault()
                        : e.OpeningBalanceId != null
                            ? _context.AccountingPeriods
                                .Where(p => p.CompanyId == companyId && p.Id == e.OpeningBalance!.AccountingPeriodId)
                                .Select(p => (Guid?)p.PublicId)
                                .FirstOrDefault()
                            : e.FiscalYearClosingId != null
                                ? _context.AccountingPeriods
                                    .Where(p => p.CompanyId == companyId && p.Id == e.FiscalYearClosing!.AccountingPeriodId)
                                    .Select(p => (Guid?)p.PublicId)
                                    .FirstOrDefault()
                                : null,
                e.PeriodReopenRequestId != null ? e.PeriodReopenRequest!.PublicId : null,
                e.AccountId != null
                    ? e.Account!.PublicId
                    : e.AccountBalanceSnapshotId != null
                        ? _context.Accounts
                            .Where(a => a.CompanyId == companyId && a.Id == e.AccountBalanceSnapshot!.AccountId)
                            .Select(a => (Guid?)a.PublicId)
                            .FirstOrDefault()
                        : e.OpeningBalanceId != null
                            ? _context.Accounts
                                .Where(a => a.CompanyId == companyId && a.Id == e.OpeningBalance!.AccountId)
                                .Select(a => (Guid?)a.PublicId)
                                .FirstOrDefault()
                            : null,
                e.CostCenterId != null ? e.CostCenter!.PublicId : null,
                e.PartyId != null ? e.Party!.PublicId : null,
                e.VoucherTypeId != null ? e.VoucherType!.PublicId : null,
                e.FiscalYearClosingId != null ? e.FiscalYearClosing!.PublicId : null))
            .ToListAsync(cancellationToken);

        return (items, totalItems);
    }
}
