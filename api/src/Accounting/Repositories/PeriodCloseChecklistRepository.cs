using Accounting.Domain.Enums;
using Accounting.Domain.Invoicing;
using Accounting.Persistence;
using Accounting.Services;
using Microsoft.EntityFrameworkCore;

namespace Accounting.Repositories;

public sealed class PeriodCloseChecklistRepository(AppDbContext context) : IPeriodCloseChecklistRepository
{
    public async Task<PeriodCloseChecklistData> GetAsync(
        long companyId, long accountingPeriodId, DateOnly startDate, DateOnly endDate, CancellationToken cancellationToken)
    {
        var earlierOpen = await context.AccountingPeriods.AsNoTracking()
            .Where(p => p.CompanyId == companyId && p.Status == PeriodStatus.Open && p.StartDate < startDate)
            .OrderBy(p => p.StartDate)
            .Select(p => p.Name)
            .ToListAsync(cancellationToken);

        var entries = await context.JournalEntries.AsNoTracking()
            .Where(e => e.CompanyId == companyId && e.AccountingPeriodId == accountingPeriodId
                && e.Status != JournalEntryStatus.Voided)
            .Select(e => new
            {
                e.Status,
                Lines = e.Lines.Count(),
                // Un borrador sin líneas suma NULL en SQL: se lee como cero, no como error.
                Debit = e.Lines.Sum(l => (decimal?)l.DebitAmount) ?? 0m,
                Credit = e.Lines.Sum(l => (decimal?)l.CreditAmount) ?? 0m
            })
            .ToListAsync(cancellationToken);

        // La factura no cuelga de un período: se ubica por su fecha de emisión dentro del rango.
        var rangeStart = new DateTimeOffset(startDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var rangeEnd = new DateTimeOffset(endDate.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var draftInvoices = await context.FiscalDocuments.CountAsync(
            d => d.CompanyId == companyId && d.Status == FiscalDocumentStatus.Draft
                && d.IssuedAt >= rangeStart && d.IssuedAt < rangeEnd, cancellationToken);
        var rejectedInvoices = await context.FiscalDocuments.CountAsync(
            d => d.CompanyId == companyId && d.Status == FiscalDocumentStatus.Rejected
                && d.IssuedAt >= rangeStart && d.IssuedAt < rangeEnd, cancellationToken);

        var pendingReopens = await context.PeriodReopenRequests.CountAsync(
            r => r.CompanyId == companyId && r.Status == PeriodReopenRequestStatus.Pending
                && context.AccountingPeriods.Any(p => p.Id == r.AccountingPeriodId && p.EndDate <= endDate),
            cancellationToken);

        return new PeriodCloseChecklistData(
            earlierOpen,
            entries.Count(e => e.Status == JournalEntryStatus.Draft),
            entries.Count(e => e.Status == JournalEntryStatus.Draft && (e.Lines < 2 || e.Debit != e.Credit)),
            entries.Count(e => e.Status == JournalEntryStatus.Posted && e.Debit != e.Credit),
            draftInvoices,
            rejectedInvoices,
            pendingReopens);
    }
}
