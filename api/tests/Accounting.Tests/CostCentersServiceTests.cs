using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Services;

namespace Accounting.Tests;

public class CostCentersServiceTests
{
    private const long CompanyId = 1;

    [Fact]
    public async Task ListAsync_MapsToDtos()
    {
        var repository = new FakeCostCenterRepository();
        repository.CostCenters.Add(CostCenter.Create(CompanyId, "A100", "Administración"));
        var service = new CostCentersService(repository, new FakeAuditTrailWriter(), new FakeCurrentCompanyContext());

        var (items, totalItems) = await service.ListAsync(CompanyId, isActive: null, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(1, totalItems);
        var dto = Assert.Single(items);
        Assert.Equal("A100", dto.Code);
        Assert.Equal("Administración", dto.Name);
        Assert.True(dto.IsActive);
    }

    [Fact]
    public async Task GetByPublicIdAsync_WhenNotFound_ReturnsNull()
    {
        var service = new CostCentersService(new FakeCostCenterRepository(), new FakeAuditTrailWriter(), new FakeCurrentCompanyContext());

        var dto = await service.GetByPublicIdAsync(CompanyId, Guid.NewGuid(), CancellationToken.None);

        Assert.Null(dto);
    }

    [Fact]
    public async Task GetByPublicIdAsync_WhenFound_ReturnsDto()
    {
        var repository = new FakeCostCenterRepository();
        var costCenter = CostCenter.Create(CompanyId, "A100", "Administración");
        repository.CostCenters.Add(costCenter);
        var service = new CostCentersService(repository, new FakeAuditTrailWriter(), new FakeCurrentCompanyContext());

        var dto = await service.GetByPublicIdAsync(CompanyId, costCenter.PublicId, CancellationToken.None);

        Assert.NotNull(dto);
        Assert.Equal("A100", dto!.Code);
    }

    [Fact]
    public async Task CreateAsync_AsAdmin_PersistsAndAudits()
    {
        var repository = new FakeCostCenterRepository();
        var auditTrail = new FakeAuditTrailWriter();
        var service = new CostCentersService(repository, auditTrail, new FakeCurrentCompanyContext(CompanyId, "Admin"));

        var dto = await service.CreateAsync(CompanyId, new CreateMasterDataRequest(" CC1 ", "Ventas", "user-1"), CancellationToken.None);

        var saved = Assert.Single(repository.CostCenters);
        Assert.Equal("CC1", saved.Code);
        Assert.Equal("CC1", dto.Code);
        Assert.True(dto.IsActive);
        var record = Assert.Single(auditTrail.Records);
        Assert.Equal(AuditOperation.CostCenterCreated, record.Operation);
        Assert.Same(saved, record.AuditedEntity);
    }

    [Fact]
    public async Task CreateAsync_WithoutAdminRole_ThrowsInsufficientRole()
    {
        var repository = new FakeCostCenterRepository();
        var service = new CostCentersService(repository, new FakeAuditTrailWriter(), new FakeCurrentCompanyContext(CompanyId, "Accountant"));

        await Assert.ThrowsAsync<InsufficientRoleException>(() =>
            service.CreateAsync(CompanyId, new CreateMasterDataRequest("CC1", "Ventas", "user-1"), CancellationToken.None));
        Assert.Empty(repository.CostCenters);
    }
}
