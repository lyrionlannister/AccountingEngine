using Accounting.Domain;
using Accounting.Repositories;

namespace Accounting.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class CostCenterRepositoryListTests : IAsyncLifetime
{
    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public CostCenterRepositoryListTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task ListAsync_FiltersByCompanyAndIsActive_OrdersByCode()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();

        const long companyId = 1;
        const long otherCompanyId = 2;
        var b = CostCenter.Create(companyId, "B100", "Ventas");
        var a = CostCenter.Create(companyId, "A100", "Administración");
        var inactive = CostCenter.Create(companyId, "C100", "Descontinuado");
        inactive.Deactivate();
        var fromOtherCompany = CostCenter.Create(otherCompanyId, "A100", "De otra empresa");
        context.CostCenters.AddRange(b, a, inactive, fromOtherCompany);
        await context.SaveChangesAsync();

        var repository = new CostCenterRepository(context);

        var (items, totalItems) = await repository.ListAsync(companyId, isActive: true, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(2, totalItems);
        Assert.Equal(new[] { "A100", "B100" }, items.Select(c => c.Code));
    }
}
