using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Repositories;
using Accounting.Services;

namespace Accounting.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class MasterDataRepositoryAddTests : IAsyncLifetime
{
    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public MasterDataRepositoryAddTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task CostCenter_DuplicateCodeInSameCompany_ThrowsMasterDataCodeAlreadyExists()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using (var seed = database.NewContext())
            await new CostCenterRepository(seed).AddAsync(CostCenter.Create(1, "CC1", "Ventas"), CancellationToken.None);

        await using var context = database.NewContext();
        var ex = await Assert.ThrowsAsync<MasterDataCodeAlreadyExistsException>(() =>
            new CostCenterRepository(context).AddAsync(CostCenter.Create(1, "CC1", "Otro"), CancellationToken.None));

        Assert.Equal(MasterDataKind.CostCenter, ex.Kind);
        await new CostCenterRepository(context).AddAsync(CostCenter.Create(2, "CC1", "Otra empresa"), CancellationToken.None);
    }

    [Fact]
    public async Task Party_DuplicateCodeInSameCompany_ThrowsMasterDataCodeAlreadyExists()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using (var seed = database.NewContext())
            await new PartyRepository(seed).AddAsync(Party.Create(1, "900123", "Proveedor"), CancellationToken.None);

        await using var context = database.NewContext();
        var ex = await Assert.ThrowsAsync<MasterDataCodeAlreadyExistsException>(() =>
            new PartyRepository(context).AddAsync(Party.Create(1, "900123", "Otro"), CancellationToken.None));

        Assert.Equal(MasterDataKind.Party, ex.Kind);
    }

    [Fact]
    public async Task VoucherType_DuplicateCodeInSameCompany_ThrowsMasterDataCodeAlreadyExists()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using (var seed = database.NewContext())
            await new VoucherTypeRepository(seed).AddAsync(VoucherType.Create(1, "EGR", "Egresos", VoucherNumberingMode.Automatic), CancellationToken.None);

        await using var context = database.NewContext();
        var ex = await Assert.ThrowsAsync<MasterDataCodeAlreadyExistsException>(() =>
            new VoucherTypeRepository(context).AddAsync(VoucherType.Create(1, "EGR", "Otro", VoucherNumberingMode.Manual), CancellationToken.None));

        Assert.Equal(MasterDataKind.VoucherType, ex.Kind);
    }
}
