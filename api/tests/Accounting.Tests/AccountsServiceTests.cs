using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Services;

namespace Accounting.Tests;

public class AccountsServiceTests
{
    private const long CompanyId = 1;

    [Fact]
    public async Task ListAsync_WithUnknownParentPublicId_ReturnsEmptyNotError()
    {
        var service = new AccountsService(new FakeAccountRepository());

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
        var service = new AccountsService(repository);

        var (items, _) = await service.ListAsync(CompanyId, null, null, null, null, 1, 50, CancellationToken.None);

        var dto = Assert.Single(items);
        Assert.Equal("Debit", dto.Nature);
        Assert.Equal("Asset", dto.Type);
        Assert.Null(dto.ParentPublicId);
    }

    [Fact]
    public async Task GetByPublicIdAsync_WhenNotFound_ReturnsNull()
    {
        var service = new AccountsService(new FakeAccountRepository());

        var dto = await service.GetByPublicIdAsync(CompanyId, Guid.NewGuid(), CancellationToken.None);

        Assert.Null(dto);
    }
}
