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

        var active = Currency.Create("USD", "US Dollar", 2);
        var inactive = Currency.Create("MXN", "Mexican Peso", 2);
        inactive.Deactivate();
        context.Currencies.AddRange(active, inactive);
        await context.SaveChangesAsync();

        var repository = new CurrencyRepository(context);

        var (items, totalItems) = await repository.ListAsync(isActive: true, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(1, totalItems);
        Assert.Single(items);
        Assert.Equal("USD", items[0].Code);
    }

    [Fact]
    public async Task ListAsync_WithoutFilter_ReturnsAllAndPaginates()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();

        context.Currencies.AddRange(
            Currency.Create("USD", "US Dollar", 2),
            Currency.Create("MXN", "Mexican Peso", 2),
            Currency.Create("COP", "Colombian Peso", 2));
        await context.SaveChangesAsync();

        var repository = new CurrencyRepository(context);

        var (items, totalItems) = await repository.ListAsync(isActive: null, page: 1, pageSize: 2, CancellationToken.None);

        Assert.Equal(3, totalItems);
        Assert.Equal(2, items.Count);
    }
}
