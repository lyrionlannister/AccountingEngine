using Accounting.Domain;
using Accounting.Repositories;

namespace Accounting.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class ExchangeRateRepositoryTests : IAsyncLifetime
{
    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public ExchangeRateRepositoryTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task ListAsync_ReturnsCurrencyCodesNotInternalIds()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();

        var usd = Currency.Create("USD", "US Dollar", 2);
        var mxn = Currency.Create("MXN", "Mexican Peso", 2);
        context.Currencies.AddRange(usd, mxn);
        await context.SaveChangesAsync();

        context.ExchangeRates.Add(ExchangeRate.Create(usd.Id, mxn.Id, 18.5m, new DateOnly(2026, 11, 1), "manual"));
        await context.SaveChangesAsync();

        var repository = new ExchangeRateRepository(context);

        var (items, totalItems) = await repository.ListAsync(
            fromCurrencyCode: null, toCurrencyCode: null, effectiveDate: null, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(1, totalItems);
        var item = Assert.Single(items);
        Assert.Equal("USD", item.FromCurrencyCode);
        Assert.Equal("MXN", item.ToCurrencyCode);
        Assert.Equal(18.5m, item.Rate);
    }

    [Fact]
    public async Task ListAsync_FiltersByFromToAndDate()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();

        var usd = Currency.Create("USD", "US Dollar", 2);
        var mxn = Currency.Create("MXN", "Mexican Peso", 2);
        var cop = Currency.Create("COP", "Colombian Peso", 2);
        context.Currencies.AddRange(usd, mxn, cop);
        await context.SaveChangesAsync();

        context.ExchangeRates.AddRange(
            ExchangeRate.Create(usd.Id, mxn.Id, 18.5m, new DateOnly(2026, 11, 1), "manual"),
            ExchangeRate.Create(usd.Id, mxn.Id, 18.7m, new DateOnly(2026, 11, 5), "manual"),
            ExchangeRate.Create(usd.Id, cop.Id, 4000m, new DateOnly(2026, 11, 1), "manual"));
        await context.SaveChangesAsync();

        var repository = new ExchangeRateRepository(context);

        var (items, totalItems) = await repository.ListAsync(
            fromCurrencyCode: "USD", toCurrencyCode: "MXN", effectiveDate: new DateOnly(2026, 11, 5),
            page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(1, totalItems);
        Assert.Equal(18.7m, Assert.Single(items).Rate);
    }

    [Fact]
    public async Task ListAsync_WithUnknownCurrencyCodeFilter_ReturnsEmptyNotError()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();

        var repository = new ExchangeRateRepository(context);

        var (items, totalItems) = await repository.ListAsync(
            fromCurrencyCode: "ZZZ", toCurrencyCode: null, effectiveDate: null, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(0, totalItems);
        Assert.Empty(items);
    }
}
