using Accounting.Domain;
using Accounting.Repositories;

namespace Accounting.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class CurrencyRepositoryFindManyByIdTests : IAsyncLifetime
{
    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public CurrencyRepositoryFindManyByIdTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task FindManyByIdAsync_ReturnsMatchingCurrencies()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();

        var usd = Currency.Create("USD", "US Dollar", 2);
        var mxn = Currency.Create("MXN", "Mexican Peso", 2);
        var cop = Currency.Create("COP", "Colombian Peso", 2);
        context.Currencies.AddRange(usd, mxn, cop);
        await context.SaveChangesAsync();

        var repository = new CurrencyRepository(context);

        var result = await repository.FindManyByIdAsync([usd.Id, mxn.Id], CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.Contains(result, c => c.Code == "USD");
        Assert.Contains(result, c => c.Code == "MXN");
        Assert.DoesNotContain(result, c => c.Code == "COP");
    }
}
