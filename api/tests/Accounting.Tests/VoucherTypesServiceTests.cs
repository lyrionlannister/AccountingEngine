using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Services;

namespace Accounting.Tests;

public class VoucherTypesServiceTests
{
    private const long CompanyId = 1;

    [Fact]
    public async Task ListAsync_MapsNumberingModeAsString()
    {
        var repository = new FakeVoucherTypeRepository();
        repository.VoucherTypes.Add(VoucherType.Create(CompanyId, "GEN", "General", VoucherNumberingMode.Automatic));
        var service = new VoucherTypesService(repository, new FakeAuditTrailWriter(), new FakeCurrentCompanyContext());

        var (items, totalItems) = await service.ListAsync(CompanyId, isActive: null, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(1, totalItems);
        var dto = Assert.Single(items);
        Assert.Equal("GEN", dto.Code);
        Assert.Equal("Automatic", dto.NumberingMode);
    }

    [Fact]
    public async Task GetByPublicIdAsync_WhenNotFound_ReturnsNull()
    {
        var service = new VoucherTypesService(new FakeVoucherTypeRepository(), new FakeAuditTrailWriter(), new FakeCurrentCompanyContext());

        var dto = await service.GetByPublicIdAsync(CompanyId, Guid.NewGuid(), CancellationToken.None);

        Assert.Null(dto);
    }

    [Fact]
    public async Task CreateAsync_AsAdmin_PersistsWithNumberingModeAndAudits()
    {
        var repository = new FakeVoucherTypeRepository();
        var auditTrail = new FakeAuditTrailWriter();
        var service = new VoucherTypesService(repository, auditTrail, new FakeCurrentCompanyContext(CompanyId, "Admin"));

        var dto = await service.CreateAsync(
            CompanyId, new CreateVoucherTypeRequest("EGR", "Egresos", VoucherNumberingMode.Manual, "user-1"), CancellationToken.None);

        var saved = Assert.Single(repository.VoucherTypes);
        Assert.Equal(VoucherNumberingMode.Manual, saved.NumberingMode);
        Assert.Equal("Manual", dto.NumberingMode);
        var record = Assert.Single(auditTrail.Records);
        Assert.Equal(AuditOperation.VoucherTypeCreated, record.Operation);
        Assert.Same(saved, record.AuditedEntity);
    }

    [Fact]
    public async Task CreateAsync_WithoutAdminRole_ThrowsInsufficientRole()
    {
        var repository = new FakeVoucherTypeRepository();
        var service = new VoucherTypesService(repository, new FakeAuditTrailWriter(), new FakeCurrentCompanyContext(CompanyId, "Accountant"));

        await Assert.ThrowsAsync<InsufficientRoleException>(() => service.CreateAsync(
            CompanyId, new CreateVoucherTypeRequest("EGR", "Egresos", VoucherNumberingMode.Manual, "user-1"), CancellationToken.None));
        Assert.Empty(repository.VoucherTypes);
    }
}
