using Accounting.Domain;
using Accounting.Repositories;
using Accounting.Services;

namespace Accounting.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class AccountingPeriodRepositoryAddTests : IAsyncLifetime
{
    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public AccountingPeriodRepositoryAddTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static AccountingPeriod Period(long companyId, string name, string start, string end) =>
        AccountingPeriod.Create(companyId, name, DateOnly.Parse(start), DateOnly.Parse(end));

    [Fact]
    public async Task AddAsync_AdjacentPeriodsAndSameDatesInAnotherCompany_Succeed()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();
        var repository = new AccountingPeriodRepository(context);

        await repository.AddAsync(Period(1, "Enero 2027", "2027-01-01", "2027-01-31"), CancellationToken.None);
        await repository.AddAsync(Period(1, "Febrero 2027", "2027-02-01", "2027-02-28"), CancellationToken.None);
        await repository.AddAsync(Period(2, "Enero 2027", "2027-01-01", "2027-01-31"), CancellationToken.None);
    }

    [Theory]
    [InlineData("2027-01-15", "2027-02-15")]
    [InlineData("2027-01-31", "2027-02-28")]
    [InlineData("2027-01-01", "2027-01-31")]
    [InlineData("2026-12-01", "2027-03-31")]
    public async Task AddAsync_OverlappingPeriodInSameCompany_ThrowsOverlap(string start, string end)
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using (var seed = database.NewContext())
            await new AccountingPeriodRepository(seed).AddAsync(Period(1, "Enero 2027", "2027-01-01", "2027-01-31"), CancellationToken.None);

        await using var context = database.NewContext();
        await Assert.ThrowsAsync<AccountingPeriodOverlapException>(() =>
            new AccountingPeriodRepository(context).AddAsync(Period(1, "Otro", start, end), CancellationToken.None));
    }

    [Fact]
    public async Task AddAsync_DuplicateNameInSameCompany_ThrowsNameAlreadyExists()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using (var seed = database.NewContext())
            await new AccountingPeriodRepository(seed).AddAsync(Period(1, "Enero 2027", "2027-01-01", "2027-01-31"), CancellationToken.None);

        await using var context = database.NewContext();
        var ex = await Assert.ThrowsAsync<AccountingPeriodNameAlreadyExistsException>(() =>
            new AccountingPeriodRepository(context).AddAsync(Period(1, "Enero 2027", "2027-03-01", "2027-03-31"), CancellationToken.None));
        Assert.Equal("Enero 2027", ex.Name);
    }

    [Fact]
    public async Task AddAsync_ConcurrentOverlappingInserts_OnlyOneSucceeds()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);

        async Task<Exception?> InsertAsync(string name)
        {
            await using var context = database.NewContext();
            return await Record.ExceptionAsync(() =>
                new AccountingPeriodRepository(context).AddAsync(Period(1, name, "2027-05-01", "2027-05-31"), CancellationToken.None));
        }

        var results = await Task.WhenAll(InsertAsync("Mayo A"), InsertAsync("Mayo B"));

        Assert.Single(results, r => r is null);
        Assert.Single(results, r => r is AccountingPeriodOverlapException);
    }
}
