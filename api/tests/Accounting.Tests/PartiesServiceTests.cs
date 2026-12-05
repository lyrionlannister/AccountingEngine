using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Services;

namespace Accounting.Tests;

public class PartiesServiceTests
{
    private const long CompanyId = 1;

    [Fact]
    public async Task ListAsync_MapsToDtos()
    {
        var repository = new FakePartyRepository();
        repository.Parties.Add(Party.Create(CompanyId, "C100", "Cliente"));
        var service = new PartiesService(repository, new FakeAuditTrailWriter(), new FakeCurrentCompanyContext());

        var (items, totalItems) = await service.ListAsync(CompanyId, isActive: null, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(1, totalItems);
        Assert.Equal("C100", Assert.Single(items).Code);
    }

    [Fact]
    public async Task GetByPublicIdAsync_WhenNotFound_ReturnsNull()
    {
        var service = new PartiesService(new FakePartyRepository(), new FakeAuditTrailWriter(), new FakeCurrentCompanyContext());

        var dto = await service.GetByPublicIdAsync(CompanyId, Guid.NewGuid(), CancellationToken.None);

        Assert.Null(dto);
    }

    [Fact]
    public async Task CreateAsync_AsAdmin_PersistsAndAudits()
    {
        var repository = new FakePartyRepository();
        var auditTrail = new FakeAuditTrailWriter();
        var service = new PartiesService(repository, auditTrail, new FakeCurrentCompanyContext(CompanyId, "Admin"));

        var dto = await service.CreateAsync(CompanyId, new CreateMasterDataRequest("900123", "Proveedor S.A.", "user-1"), CancellationToken.None);

        var saved = Assert.Single(repository.Parties);
        Assert.Equal("900123", dto.Code);
        var record = Assert.Single(auditTrail.Records);
        Assert.Equal(AuditOperation.PartyCreated, record.Operation);
        Assert.Same(saved, record.AuditedEntity);
    }

    [Fact]
    public async Task CreateAsync_WithoutAdminRole_ThrowsInsufficientRole()
    {
        var repository = new FakePartyRepository();
        var service = new PartiesService(repository, new FakeAuditTrailWriter(), new FakeCurrentCompanyContext(CompanyId, "Viewer"));

        await Assert.ThrowsAsync<InsufficientRoleException>(() =>
            service.CreateAsync(CompanyId, new CreateMasterDataRequest("900123", "Proveedor S.A.", "user-1"), CancellationToken.None));
        Assert.Empty(repository.Parties);
    }
}
