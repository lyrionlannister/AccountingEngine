using Accounting.Domain;
using Accounting.Repositories;

namespace Accounting.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class PartyRepositoryListTests : IAsyncLifetime
{
    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public PartyRepositoryListTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task ListAsync_FiltersByCompanyAndIsActive_OrdersByCode()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();

        const long companyId = 1;
        const long otherCompanyId = 2;
        var b = Party.Create(companyId, "B100", "Cliente B");
        var a = Party.Create(companyId, "A100", "Cliente A");
        var inactive = Party.Create(companyId, "C100", "Cliente inactivo");
        inactive.Deactivate();
        var fromOtherCompany = Party.Create(otherCompanyId, "A100", "De otra empresa");
        context.Parties.AddRange(b, a, inactive, fromOtherCompany);
        await context.SaveChangesAsync();

        var repository = new PartyRepository(context);

        var (items, totalItems) = await repository.ListAsync(companyId, isActive: true, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(2, totalItems);
        Assert.Equal(new[] { "A100", "B100" }, items.Select(p => p.Code));
    }
}
