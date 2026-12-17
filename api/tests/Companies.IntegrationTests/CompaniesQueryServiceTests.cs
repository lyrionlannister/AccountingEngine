using Companies.Domain;
using Companies.Domain.Enums;
using Companies.Repositories;
using Companies.Services;

namespace Companies.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class CompaniesQueryServiceTests : IAsyncLifetime
{
    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public CompaniesQueryServiceTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task GetByPublicIdAsync_WhenFound_ReturnsCompanyDto()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();

        var tenants = new TenantRepository(context);
        var (_, company, _) = await tenants.CreateWithFirstCompanyAsync(
            () => Tenant.Create("Acme"),
            tenantId => Company.Create(tenantId, "Acme Colombia", "CO"),
            companyId => Membership.Create(userId: 1, companyId, CompanyMembershipRole.Admin, DateTimeOffset.UtcNow),
            CancellationToken.None);

        var sut = new CompaniesQueryService(
            new CompanyRepository(context),
            new ListMembershipsForUserService(new MembershipRepository(context), new CompanyRepository(context)));

        var dto = await sut.GetByPublicIdAsync(company.PublicId, CancellationToken.None);

        Assert.NotNull(dto);
        Assert.Equal("Acme Colombia", dto!.Name);
        Assert.Equal("CO", dto.CountryCode);
        Assert.Equal("COP", dto.BaseCurrencyCode);
        Assert.True(dto.IsActive);
    }

    [Fact]
    public async Task GetByPublicIdAsync_WhenNotFound_ReturnsNull()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();

        var sut = new CompaniesQueryService(
            new CompanyRepository(context),
            new ListMembershipsForUserService(new MembershipRepository(context), new CompanyRepository(context)));

        var dto = await sut.GetByPublicIdAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Null(dto);
    }

    [Fact]
    public async Task GetMyMembershipsAsync_MapsRoleAsString()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();

        var tenants = new TenantRepository(context);
        await tenants.CreateWithFirstCompanyAsync(
            () => Tenant.Create("Acme"),
            tenantId => Company.Create(tenantId, "Acme Colombia", "CO"),
            companyId => Membership.Create(userId: 42, companyId, CompanyMembershipRole.Viewer, DateTimeOffset.UtcNow),
            CancellationToken.None);

        var sut = new CompaniesQueryService(
            new CompanyRepository(context),
            new ListMembershipsForUserService(new MembershipRepository(context), new CompanyRepository(context)));

        var result = await sut.GetMyMembershipsAsync(userId: 42, CancellationToken.None);

        var membership = Assert.Single(result);
        Assert.Equal("Viewer", membership.Role);
        Assert.Equal("Acme Colombia", membership.CompanyName);
    }
}
