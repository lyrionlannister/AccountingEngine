using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Services;

namespace Accounting.Tests;

public class AccountingPeriodsServiceTests
{
    private const long CompanyId = 1;

    [Fact]
    public async Task ListAsync_MapsStatusAsString()
    {
        var repository = new FakeAccountingPeriodRepository();
        repository.Periods.Add(AccountingPeriod.Create(CompanyId, "2026-01", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31)));
        var service = new AccountingPeriodsService(repository, new FakeAuditTrailWriter(), new FakeCurrentCompanyContext());

        var (items, totalItems) = await service.ListAsync(CompanyId, status: null, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(1, totalItems);
        var dto = Assert.Single(items);
        Assert.Equal("2026-01", dto.Name);
        Assert.Equal("Open", dto.Status);
        Assert.Null(dto.ClosedAt);
    }

    [Fact]
    public async Task GetByPublicIdAsync_WhenNotFound_ReturnsNull()
    {
        var service = new AccountingPeriodsService(new FakeAccountingPeriodRepository(), new FakeAuditTrailWriter(), new FakeCurrentCompanyContext());

        var dto = await service.GetByPublicIdAsync(CompanyId, Guid.NewGuid(), CancellationToken.None);

        Assert.Null(dto);
    }

    [Fact]
    public async Task CreateAsync_AsAdmin_PersistsOpenPeriodAndAudits()
    {
        var repository = new FakeAccountingPeriodRepository();
        var auditTrail = new FakeAuditTrailWriter();
        var service = new AccountingPeriodsService(repository, auditTrail, new FakeCurrentCompanyContext(CompanyId, "Admin"));

        var dto = await service.CreateAsync(CompanyId,
            new CreateAccountingPeriodRequest(" Enero 2027 ", new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31), "user-1"),
            CancellationToken.None);

        var saved = Assert.Single(repository.Periods);
        Assert.Equal("Enero 2027", saved.Name);
        Assert.Equal("Open", dto.Status);
        var record = Assert.Single(auditTrail.Records);
        Assert.Equal(AuditOperation.AccountingPeriodCreated, record.Operation);
        Assert.Same(saved, record.AuditedEntity);
    }

    [Fact]
    public async Task CreateAsync_WithoutAdminRole_ThrowsInsufficientRole()
    {
        var repository = new FakeAccountingPeriodRepository();
        var service = new AccountingPeriodsService(repository, new FakeAuditTrailWriter(), new FakeCurrentCompanyContext(CompanyId, "Accountant"));

        await Assert.ThrowsAsync<InsufficientRoleException>(() => service.CreateAsync(CompanyId,
            new CreateAccountingPeriodRequest("Enero 2027", new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31), "user-1"),
            CancellationToken.None));
        Assert.Empty(repository.Periods);
    }
}
