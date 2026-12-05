using Accounting.Domain.Enums;
using Accounting.Models;
using Accounting.Services;

namespace Accounting.Tests;

public class AuditTrailQueryServiceTests
{
    private const long CompanyId = 1;

    [Fact]
    public async Task ListAsync_WithUnknownEntryPublicId_ReturnsEmptyWithoutQueryingAudit()
    {
        var auditTrail = new FakeAuditTrailRepository();
        var service = new AuditTrailQueryService(auditTrail, new FakeJournalEntryRepository());

        var (items, totalItems) = await service.ListAsync(
            CompanyId, entryPublicId: Guid.NewGuid(), operation: null, from: null, to: null, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(0, totalItems);
        Assert.Empty(items);
        Assert.Equal(0, auditTrail.Calls);
    }

    [Fact]
    public async Task ListAsync_MapsOperationAsString_AndPassesFilters()
    {
        var auditTrail = new FakeAuditTrailRepository();
        var periodPublicId = Guid.NewGuid();
        var occurredAt = new DateTimeOffset(2026, 2, 1, 9, 0, 0, TimeSpan.Zero);
        auditTrail.Items.Add(new AuditTrailListItem(
            Guid.NewGuid(), AuditOperation.PeriodClosed, "luis", occurredAt, "Cierre", null, periodPublicId, null, null, null, null, null));
        var service = new AuditTrailQueryService(auditTrail, new FakeJournalEntryRepository());

        var (items, totalItems) = await service.ListAsync(
            CompanyId, entryPublicId: null, AuditOperation.PeriodClosed,
            new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28), page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(1, totalItems);
        var dto = Assert.Single(items);
        Assert.Equal("PeriodClosed", dto.Operation);
        Assert.Equal("luis", dto.Actor);
        Assert.Equal(occurredAt, dto.OccurredAt);
        Assert.Equal(periodPublicId, dto.AccountingPeriodPublicId);
        Assert.Equal((CompanyId, (long?)null, (AuditOperation?)AuditOperation.PeriodClosed, (DateOnly?)new DateOnly(2026, 2, 1), (DateOnly?)new DateOnly(2026, 2, 28)), auditTrail.LastCall);
    }
}
