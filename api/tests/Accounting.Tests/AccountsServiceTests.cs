using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Services;

namespace Accounting.Tests;

public class AccountsServiceTests
{
    private const long CompanyId = 1;

    [Fact]
    public async Task ListAsync_WithUnknownParentPublicId_ReturnsEmptyNotError()
    {
        var service = new AccountsService(new FakeAccountRepository(), new FakeAuditTrailWriter(), new FakeCurrentCompanyContext());

        var (items, totalItems) = await service.ListAsync(
            CompanyId, parentPublicId: Guid.NewGuid(), nature: null, type: null, isActive: null,
            page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(0, totalItems);
        Assert.Empty(items);
    }

    [Fact]
    public async Task ListAsync_MapsNatureAndTypeAsStrings()
    {
        var repository = new FakeAccountRepository();
        repository.Accounts.Add(Account.Create(CompanyId, "1000", "Caja", AccountNature.Debit, AccountType.Asset, null, true));
        var service = new AccountsService(repository, new FakeAuditTrailWriter(), new FakeCurrentCompanyContext());

        var (items, _) = await service.ListAsync(CompanyId, null, null, null, null, 1, 50, CancellationToken.None);

        var dto = Assert.Single(items);
        Assert.Equal("Debit", dto.Nature);
        Assert.Equal("Asset", dto.Type);
        Assert.Null(dto.ParentPublicId);
    }

    [Fact]
    public async Task GetByPublicIdAsync_WhenNotFound_ReturnsNull()
    {
        var service = new AccountsService(new FakeAccountRepository(), new FakeAuditTrailWriter(), new FakeCurrentCompanyContext());

        var dto = await service.GetByPublicIdAsync(CompanyId, Guid.NewGuid(), CancellationToken.None);

        Assert.Null(dto);
    }

    private static CreateAccountRequest NewRequest(Guid? parentPublicId = null) =>
        new("1105", "Caja general", AccountNature.Debit, AccountType.Asset, parentPublicId,
            AllowsPosting: true, RequiresCostCenter: true, RequiresParty: false, Actor: "user-1");

    [Fact]
    public async Task CreateAsync_AsAdmin_PersistsAccountWithPostingRequirements()
    {
        var repository = new FakeAccountRepository();
        var service = new AccountsService(repository, new FakeAuditTrailWriter(), new FakeCurrentCompanyContext(CompanyId, "Admin"));

        var dto = await service.CreateAsync(CompanyId, NewRequest(), CancellationToken.None);

        var saved = Assert.Single(repository.Accounts);
        Assert.Equal(CompanyId, saved.CompanyId);
        Assert.Equal("1105", saved.Code);
        Assert.True(saved.AllowsPosting);
        Assert.True(saved.RequiresCostCenter);
        Assert.False(saved.RequiresParty);
        Assert.True(saved.IsActive);
        Assert.Equal("1105", dto.Code);
        Assert.Equal("Debit", dto.Nature);
        Assert.Equal("Asset", dto.Type);
        Assert.True(dto.RequiresCostCenter);
    }

    [Fact]
    public async Task CreateAsync_WithParent_LinksParentOfSameCompany()
    {
        var repository = new FakeAccountRepository();
        var parent = Account.Create(CompanyId, "11", "Disponible", AccountNature.Debit, AccountType.Asset, null, false);
        repository.Accounts.Add(parent);
        var service = new AccountsService(repository, new FakeAuditTrailWriter(), new FakeCurrentCompanyContext(CompanyId, "Admin"));

        var dto = await service.CreateAsync(CompanyId, NewRequest(parent.PublicId), CancellationToken.None);

        Assert.Equal(parent.PublicId, dto.ParentPublicId);
        Assert.Equal(parent.Id, repository.Accounts.Single(a => a.Code == "1105").ParentAccountId);
    }

    [Fact]
    public async Task CreateAsync_WithUnknownParent_ThrowsParentAccountNotFound()
    {
        var repository = new FakeAccountRepository();
        var service = new AccountsService(repository, new FakeAuditTrailWriter(), new FakeCurrentCompanyContext(CompanyId, "Admin"));

        await Assert.ThrowsAsync<ParentAccountNotFoundException>(() =>
            service.CreateAsync(CompanyId, NewRequest(Guid.NewGuid()), CancellationToken.None));
        Assert.Empty(repository.Accounts);
    }

    [Fact]
    public async Task CreateAsync_WithParentFromAnotherCompany_ThrowsParentAccountNotFound()
    {
        var repository = new FakeAccountRepository();
        var foreignParent = Account.Create(CompanyId + 1, "11", "Disponible", AccountNature.Debit, AccountType.Asset, null, false);
        repository.Accounts.Add(foreignParent);
        var service = new AccountsService(repository, new FakeAuditTrailWriter(), new FakeCurrentCompanyContext(CompanyId, "Admin"));

        await Assert.ThrowsAsync<ParentAccountNotFoundException>(() =>
            service.CreateAsync(CompanyId, NewRequest(foreignParent.PublicId), CancellationToken.None));
        Assert.Single(repository.Accounts);
    }

    [Theory]
    [InlineData("Accountant")]
    [InlineData("Viewer")]
    public async Task CreateAsync_WithoutAdminRole_ThrowsInsufficientRole(string role)
    {
        var repository = new FakeAccountRepository();
        var service = new AccountsService(repository, new FakeAuditTrailWriter(), new FakeCurrentCompanyContext(CompanyId, role));

        await Assert.ThrowsAsync<InsufficientRoleException>(() =>
            service.CreateAsync(CompanyId, NewRequest(), CancellationToken.None));
        Assert.Empty(repository.Accounts);
    }

    [Fact]
    public async Task CreateAsync_RecordsAccountCreatedAuditWithActor()
    {
        var repository = new FakeAccountRepository();
        var auditTrail = new FakeAuditTrailWriter();
        var service = new AccountsService(repository, auditTrail, new FakeCurrentCompanyContext(CompanyId, "Admin"));

        await service.CreateAsync(CompanyId, NewRequest(), CancellationToken.None);

        var record = Assert.Single(auditTrail.Records);
        Assert.Equal(AuditOperation.AccountCreated, record.Operation);
        Assert.Equal(CompanyId, record.CompanyId);
        Assert.Equal("user-1", record.Actor);
        Assert.Same(repository.Accounts.Single(), record.AuditedEntity);
    }

    [Fact]
    public async Task CreateAsync_WithPostingParent_ThrowsParentAccountAllowsPosting()
    {
        var repository = new FakeAccountRepository();
        var postingParent = Account.Create(CompanyId, "1105", "Caja", AccountNature.Debit, AccountType.Asset, null, allowsPosting: true);
        repository.Accounts.Add(postingParent);
        var auditTrail = new FakeAuditTrailWriter();
        var service = new AccountsService(repository, auditTrail, new FakeCurrentCompanyContext(CompanyId, "Admin"));

        await Assert.ThrowsAsync<ParentAccountAllowsPostingException>(() =>
            service.CreateAsync(CompanyId, NewRequest(postingParent.PublicId) with { Code = "110501" }, CancellationToken.None));
        Assert.Single(repository.Accounts);
        Assert.Empty(auditTrail.Records);
    }
}
