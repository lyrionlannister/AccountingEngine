using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Repositories;

namespace Accounting.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class VoucherTypeRepositoryListTests : IAsyncLifetime
{
    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public VoucherTypeRepositoryListTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task ListAsync_FiltersByCompanyAndIsActive_OrdersByCode()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();

        const long companyId = 1;
        const long otherCompanyId = 2;
        var b = VoucherType.Create(companyId, "MAN", "Manual", VoucherNumberingMode.Manual);
        var a = VoucherType.Create(companyId, "GEN", "General", VoucherNumberingMode.Automatic);
        var inactive = VoucherType.Create(companyId, "OLD", "Viejo", VoucherNumberingMode.Automatic);
        inactive.Deactivate();
        var fromOtherCompany = VoucherType.Create(otherCompanyId, "GEN", "De otra empresa", VoucherNumberingMode.Automatic);
        context.VoucherTypes.AddRange(b, a, inactive, fromOtherCompany);
        await context.SaveChangesAsync();

        var repository = new VoucherTypeRepository(context);

        var (items, totalItems) = await repository.ListAsync(companyId, isActive: true, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(2, totalItems);
        Assert.Equal(new[] { "GEN", "MAN" }, items.Select(v => v.Code));
    }
}
