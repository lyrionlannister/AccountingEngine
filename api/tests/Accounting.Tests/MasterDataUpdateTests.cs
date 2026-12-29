using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Services;

namespace Accounting.Tests;

/// <summary>Edición y desactivación de maestros y PUC: roles, aislamiento y referencias vivas que bloquean.</summary>
public class MasterDataUpdateTests
{
    private const long CompanyId = 1;

    private static UpdateAccountRequest AccountUpdate(string name = "Caja mayor") =>
        new(name, AccountNature.Debit, AccountType.Asset, null, AllowsPosting: true,
            RequiresCostCenter: false, RequiresParty: false, Actor: "user-1");

    [Fact]
    public async Task UpdateAccount_AsAdmin_RenamesAndAudits()
    {
        var repository = new FakeAccountRepository();
        var account = Account.Create(CompanyId, "1105", "Caja", AccountNature.Debit, AccountType.Asset, null, true).WithIds(7);
        repository.Accounts.Add(account);
        var audit = new FakeAuditTrailWriter();
        var service = new AccountsService(repository, audit, new FakeCurrentCompanyContext(CompanyId, "Admin"));

        var dto = await service.UpdateAsync(CompanyId, account.PublicId, AccountUpdate(), CancellationToken.None);

        Assert.Equal("Caja mayor", dto.Name);
        Assert.Equal("1105", dto.Code);
        Assert.Equal(AuditOperation.AccountUpdated, Assert.Single(audit.Records).Operation);
    }

    [Fact]
    public async Task UpdateAccount_WithMovements_StructuralChangeThrowsButRenameWorks()
    {
        var repository = new FakeAccountRepository { HasMovements = true };
        var account = Account.Create(CompanyId, "1105", "Caja", AccountNature.Debit, AccountType.Asset, null, true).WithIds(7);
        repository.Accounts.Add(account);
        var service = new AccountsService(repository, new FakeAuditTrailWriter(), new FakeCurrentCompanyContext(CompanyId, "Admin"));

        await Assert.ThrowsAsync<MasterDataInUseException>(() => service.UpdateAsync(
            CompanyId, account.PublicId, AccountUpdate() with { Nature = AccountNature.Credit }, CancellationToken.None));

        var dto = await service.UpdateAsync(CompanyId, account.PublicId, AccountUpdate("Caja renombrada"), CancellationToken.None);
        Assert.Equal("Caja renombrada", dto.Name);
    }

    [Fact]
    public async Task UpdateAccount_ToPostingWithActiveChildren_Throws()
    {
        var repository = new FakeAccountRepository();
        var parent = Account.Create(CompanyId, "11", "Disponible", AccountNature.Debit, AccountType.Asset, null, false).WithIds(1);
        var child = Account.Create(CompanyId, "1105", "Caja", AccountNature.Debit, AccountType.Asset, 1, true).WithIds(2);
        repository.Accounts.AddRange([parent, child]);
        var service = new AccountsService(repository, new FakeAuditTrailWriter(), new FakeCurrentCompanyContext(CompanyId, "Admin"));

        await Assert.ThrowsAsync<MasterDataInUseException>(() =>
            service.UpdateAsync(CompanyId, parent.PublicId, AccountUpdate("Disponible"), CancellationToken.None));
    }

    [Fact]
    public async Task UpdateAccount_WithDescendantAsParent_ThrowsCycle()
    {
        var repository = new FakeAccountRepository();
        var root = Account.Create(CompanyId, "1", "Activo", AccountNature.Debit, AccountType.Asset, null, false).WithIds(1);
        var child = Account.Create(CompanyId, "11", "Disponible", AccountNature.Debit, AccountType.Asset, 1, false).WithIds(2);
        repository.Accounts.AddRange([root, child]);
        var service = new AccountsService(repository, new FakeAuditTrailWriter(), new FakeCurrentCompanyContext(CompanyId, "Admin"));

        var request = new UpdateAccountRequest("Activo", AccountNature.Debit, AccountType.Asset, child.PublicId,
            AllowsPosting: false, RequiresCostCenter: false, RequiresParty: false, Actor: "user-1");
        await Assert.ThrowsAsync<MasterDataInUseException>(() =>
            service.UpdateAsync(CompanyId, root.PublicId, request, CancellationToken.None));
    }

    [Fact]
    public async Task DeactivateAccount_WithActiveChildrenOrDrafts_Throws_AndWithoutThemDeactivatesIdempotently()
    {
        var repository = new FakeAccountRepository();
        var parent = Account.Create(CompanyId, "11", "Disponible", AccountNature.Debit, AccountType.Asset, null, false).WithIds(1);
        var child = Account.Create(CompanyId, "1105", "Caja", AccountNature.Debit, AccountType.Asset, 1, true).WithIds(2);
        repository.Accounts.AddRange([parent, child]);
        var audit = new FakeAuditTrailWriter();
        var service = new AccountsService(repository, audit, new FakeCurrentCompanyContext(CompanyId, "Admin"));

        await Assert.ThrowsAsync<MasterDataInUseException>(() =>
            service.DeactivateAsync(CompanyId, parent.PublicId, "user-1", CancellationToken.None));

        repository.DraftReferences = 2;
        await Assert.ThrowsAsync<MasterDataInUseException>(() =>
            service.DeactivateAsync(CompanyId, child.PublicId, "user-1", CancellationToken.None));

        repository.DraftReferences = 0;
        var dto = await service.DeactivateAsync(CompanyId, child.PublicId, "user-1", CancellationToken.None);
        Assert.False(dto.IsActive);
        var again = await service.DeactivateAsync(CompanyId, child.PublicId, "user-1", CancellationToken.None);
        Assert.False(again.IsActive);
        Assert.Single(audit.Records, r => r.Operation == AuditOperation.AccountDeactivated);

        var reactivated = await service.ActivateAsync(CompanyId, child.PublicId, "user-1", CancellationToken.None);
        Assert.True(reactivated.IsActive);
    }

    [Theory]
    [InlineData("Accountant")]
    [InlineData("Viewer")]
    public async Task UpdateAndDeactivate_WithoutAdminRole_Throw(string role)
    {
        var accounts = new FakeAccountRepository();
        var account = Account.Create(CompanyId, "1105", "Caja", AccountNature.Debit, AccountType.Asset, null, true).WithIds(7);
        accounts.Accounts.Add(account);
        var service = new AccountsService(accounts, new FakeAuditTrailWriter(), new FakeCurrentCompanyContext(CompanyId, role));

        await Assert.ThrowsAsync<InsufficientRoleException>(() =>
            service.UpdateAsync(CompanyId, account.PublicId, AccountUpdate(), CancellationToken.None));
        await Assert.ThrowsAsync<InsufficientRoleException>(() =>
            service.DeactivateAsync(CompanyId, account.PublicId, "user-1", CancellationToken.None));
        Assert.True(account.IsActive);
    }

    [Fact]
    public async Task UpdateAccount_FromAnotherCompany_ThrowsNotFound()
    {
        var repository = new FakeAccountRepository();
        var foreign = Account.Create(CompanyId + 1, "1105", "Caja ajena", AccountNature.Debit, AccountType.Asset, null, true).WithIds(7);
        repository.Accounts.Add(foreign);
        var service = new AccountsService(repository, new FakeAuditTrailWriter(), new FakeCurrentCompanyContext(CompanyId, "Admin"));

        await Assert.ThrowsAsync<MasterDataNotFoundException>(() =>
            service.UpdateAsync(CompanyId, foreign.PublicId, AccountUpdate(), CancellationToken.None));
        Assert.Equal("Caja ajena", foreign.Name);
    }

    [Fact]
    public async Task PartyAndCostCenter_RenameDeactivateBlockedByDraftsAndReactivate()
    {
        var parties = new FakePartyRepository { DraftReferences = 1 };
        var party = Party.Create(CompanyId, "900123", "Proveedor").WithIds(3);
        parties.Parties.Add(party);
        var partyService = new PartiesService(parties, new FakeAuditTrailWriter(), new FakeCurrentCompanyContext(CompanyId, "Admin"));

        var renamed = await partyService.UpdateAsync(
            CompanyId, party.PublicId, new UpdateMasterDataRequest("Proveedor S.A.S.", "user-1"), CancellationToken.None);
        Assert.Equal("Proveedor S.A.S.", renamed.Name);
        Assert.Equal("900123", renamed.Code);
        await Assert.ThrowsAsync<MasterDataInUseException>(() =>
            partyService.DeactivateAsync(CompanyId, party.PublicId, "user-1", CancellationToken.None));
        parties.DraftReferences = 0;
        Assert.False((await partyService.DeactivateAsync(CompanyId, party.PublicId, "user-1", CancellationToken.None)).IsActive);
        Assert.True((await partyService.ActivateAsync(CompanyId, party.PublicId, "user-1", CancellationToken.None)).IsActive);

        var centers = new FakeCostCenterRepository();
        var center = CostCenter.Create(CompanyId, "ADM", "Administración").WithIds(4);
        centers.CostCenters.Add(center);
        var centerService = new CostCentersService(centers, new FakeAuditTrailWriter(), new FakeCurrentCompanyContext(CompanyId, "Viewer"));
        await Assert.ThrowsAsync<InsufficientRoleException>(() => centerService.UpdateAsync(
            CompanyId, center.PublicId, new UpdateMasterDataRequest("Admin", "user-1"), CancellationToken.None));
    }

    [Fact]
    public async Task VoucherType_NumberingChangeWithEntries_Throws_AndDeactivateBlockedByDrafts()
    {
        var repository = new FakeVoucherTypeRepository { HasEntries = true, DraftEntries = 1 };
        var voucherType = VoucherType.Create(CompanyId, "CE", "Egresos", VoucherNumberingMode.Automatic).WithIds(5);
        repository.VoucherTypes.Add(voucherType);
        var service = new VoucherTypesService(repository, new FakeAuditTrailWriter(), new FakeCurrentCompanyContext(CompanyId, "Admin"));

        await Assert.ThrowsAsync<MasterDataInUseException>(() => service.UpdateAsync(
            CompanyId, voucherType.PublicId,
            new UpdateVoucherTypeRequest("Egresos", VoucherNumberingMode.Manual, "user-1"), CancellationToken.None));

        var renamed = await service.UpdateAsync(
            CompanyId, voucherType.PublicId,
            new UpdateVoucherTypeRequest("Comprobantes de egreso", VoucherNumberingMode.Automatic, "user-1"),
            CancellationToken.None);
        Assert.Equal("Comprobantes de egreso", renamed.Name);

        await Assert.ThrowsAsync<MasterDataInUseException>(() =>
            service.DeactivateAsync(CompanyId, voucherType.PublicId, "user-1", CancellationToken.None));
        repository.DraftEntries = 0;
        Assert.False((await service.DeactivateAsync(CompanyId, voucherType.PublicId, "user-1", CancellationToken.None)).IsActive);
    }
}
