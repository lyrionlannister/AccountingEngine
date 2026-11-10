using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Repositories;

namespace Accounting.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class AccountRepositoryListTests : IAsyncLifetime
{
    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public AccountRepositoryListTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task ListAsync_ReturnsFlatListWithParentPublicId()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();

        const long companyId = 1;
        var parent = Account.Create(companyId, "1", "Activo", AccountNature.Debit, AccountType.Asset, null, false);
        context.Accounts.Add(parent);
        await context.SaveChangesAsync();

        var child = Account.Create(companyId, "1000", "Caja", AccountNature.Debit, AccountType.Asset, parent.Id, true);
        context.Accounts.Add(child);
        await context.SaveChangesAsync();

        var repository = new AccountRepository(context);

        var (items, totalItems) = await repository.ListAsync(
            companyId, parentAccountId: null, nature: null, type: null, isActive: null, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(2, totalItems);
        var childItem = Assert.Single(items, i => i.Code == "1000");
        Assert.Equal(parent.PublicId, childItem.ParentPublicId);
        var parentItem = Assert.Single(items, i => i.Code == "1");
        Assert.Null(parentItem.ParentPublicId);
    }

    [Fact]
    public async Task ListAsync_FiltersByParentAccountId()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();

        const long companyId = 1;
        var parent = Account.Create(companyId, "1", "Activo", AccountNature.Debit, AccountType.Asset, null, false);
        context.Accounts.Add(parent);
        await context.SaveChangesAsync();

        var child = Account.Create(companyId, "1000", "Caja", AccountNature.Debit, AccountType.Asset, parent.Id, true);
        var unrelated = Account.Create(companyId, "4000", "Ingresos", AccountNature.Credit, AccountType.Revenue, null, true);
        context.Accounts.AddRange(child, unrelated);
        await context.SaveChangesAsync();

        var repository = new AccountRepository(context);

        var (items, totalItems) = await repository.ListAsync(
            companyId, parentAccountId: parent.Id, nature: null, type: null, isActive: null, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(1, totalItems);
        Assert.Equal("1000", Assert.Single(items).Code);
    }

    [Fact]
    public async Task ListAsync_FiltersByNatureAndType()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();

        const long companyId = 1;
        context.Accounts.AddRange(
            Account.Create(companyId, "1000", "Caja", AccountNature.Debit, AccountType.Asset, null, true),
            Account.Create(companyId, "4000", "Ingresos", AccountNature.Credit, AccountType.Revenue, null, true));
        await context.SaveChangesAsync();

        var repository = new AccountRepository(context);

        var (items, totalItems) = await repository.ListAsync(
            companyId, parentAccountId: null, nature: AccountNature.Credit, type: AccountType.Revenue,
            isActive: null, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(1, totalItems);
        Assert.Equal("4000", Assert.Single(items).Code);
    }
}
