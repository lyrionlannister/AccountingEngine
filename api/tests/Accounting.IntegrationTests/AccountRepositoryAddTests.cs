using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Repositories;
using Accounting.Services;
using Microsoft.EntityFrameworkCore;

namespace Accounting.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class AccountRepositoryAddTests : IAsyncLifetime
{
    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public AccountRepositoryAddTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task AddAsync_PersistsAccountAndAssignsPublicId()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();
        var repository = new AccountRepository(context);

        var account = Account.Create(1, "1105", "Caja general", AccountNature.Debit, AccountType.Asset, null, true);
        account.SetPostingRequirements(requiresCostCenter: true, requiresParty: true);

        await repository.AddAsync(account, CancellationToken.None);

        Assert.NotEqual(Guid.Empty, account.PublicId);
        await using var verify = database.NewContext();
        var saved = await verify.Accounts.AsNoTracking().SingleAsync(a => a.PublicId == account.PublicId);
        Assert.True(saved.RequiresCostCenter);
        Assert.True(saved.RequiresParty);
    }

    [Fact]
    public async Task AddAsync_WithDuplicateCodeInSameCompany_ThrowsAccountCodeAlreadyExists()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using (var seed = database.NewContext())
        {
            await new AccountRepository(seed).AddAsync(
                Account.Create(1, "1105", "Caja general", AccountNature.Debit, AccountType.Asset, null, true), CancellationToken.None);
        }

        await using var context = database.NewContext();
        var repository = new AccountRepository(context);

        var ex = await Assert.ThrowsAsync<AccountCodeAlreadyExistsException>(() => repository.AddAsync(
            Account.Create(1, "1105", "Otra caja", AccountNature.Debit, AccountType.Asset, null, true), CancellationToken.None));
        Assert.Equal("1105", ex.Code);
    }

    [Fact]
    public async Task AddAsync_WithSameCodeInAnotherCompany_Succeeds()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();
        var repository = new AccountRepository(context);

        await repository.AddAsync(
            Account.Create(1, "1105", "Caja general", AccountNature.Debit, AccountType.Asset, null, true), CancellationToken.None);
        await repository.AddAsync(
            Account.Create(2, "1105", "Caja general", AccountNature.Debit, AccountType.Asset, null, true), CancellationToken.None);

        await using var verifyCompany1 = database.NewContext(companyId: 1);
        await using var verifyCompany2 = database.NewContext(companyId: 2);
        Assert.Equal(1, await verifyCompany1.Accounts.CountAsync(a => a.Code == "1105"));
        Assert.Equal(1, await verifyCompany2.Accounts.CountAsync(a => a.Code == "1105"));
    }
}
