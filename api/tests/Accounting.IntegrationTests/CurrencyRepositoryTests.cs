using Microsoft.EntityFrameworkCore;
using Accounting.Domain;
using Accounting.Repositories;

namespace Accounting.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class CurrencyRepositoryTests : IAsyncLifetime
{
    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public CurrencyRepositoryTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task ListAsync_WithIsActiveFilter_ReturnsOnlyMatching()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();

        // MXN, COP y USD vienen del catálogo inicial (migración SeedInitialCurrencies).
        var inactive = await context.Currencies.SingleAsync(c => c.Code == "MXN");
        inactive.Deactivate();
        await context.SaveChangesAsync();

        var repository = new CurrencyRepository(context);

        var (items, totalItems) = await repository.ListAsync(isActive: true, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(2, totalItems);
        Assert.DoesNotContain(items, c => c.Code == "MXN");
        Assert.Contains(items, c => c.Code == "USD");
    }

    [Fact]
    public async Task ListAsync_WithoutFilter_ReturnsAllAndPaginates()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();

        // MXN, COP y USD vienen del catálogo inicial (migración SeedInitialCurrencies).
        var repository = new CurrencyRepository(context);

        var (items, totalItems) = await repository.ListAsync(isActive: null, page: 1, pageSize: 2, CancellationToken.None);

        Assert.Equal(3, totalItems);
        Assert.Equal(2, items.Count);
    }
}
