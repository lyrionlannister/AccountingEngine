using Companies.Domain;
using Companies.Domain.Enums;
using Companies.DTOs;
using Companies.Repositories;
using Companies.Services;
using Microsoft.EntityFrameworkCore;
using Users.DTOs;
using Users.Persistence;
using Users.Repositories;
using Users.Services;

namespace Companies.IntegrationTests;

/// <summary>
/// Segunda empresa en el tenant del Admin (el caso MX + CO del mismo dueño) e invitación de membresías por
/// correo, con duplicado rechazado y reactivación de una membresía revocada.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SecondCompanyAndMembershipsTests : IAsyncLifetime
{
    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public SecondCompanyAndMembershipsTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<RegisterUserResult> RegisterUserAsync(string email)
    {
        var options = new DbContextOptionsBuilder<UsersDbContext>().UseNpgsql(_postgres).Options;
        await using var usersContext = new UsersDbContext(options);
        return await new RegisterUserService(new UserRepository(usersContext)).RegisterAsync(
            new RegisterUserRequest(email, "s3cret-password"), CancellationToken.None);
    }

    private UsersDbContext NewUsersContext() =>
        new(new DbContextOptionsBuilder<UsersDbContext>().UseNpgsql(_postgres).Options);

    [Fact]
    public async Task CreateAdditionalCompany_MexicoAndColombiaForTheSameOwner_SharesTenantAndAdmin()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();
        var founder = await RegisterUserAsync("founder@acme.test");

        var (_, colombia, _) = await new TenantRepository(context).CreateWithFirstCompanyAsync(
            () => Tenant.Create("Acme"),
            tenantId => Company.Create(tenantId, "Acme Colombia", "CO"),
            companyId => Membership.Create(founder.Id, companyId, CompanyMembershipRole.Admin, DateTimeOffset.UtcNow),
            CancellationToken.None);

        var service = new CreateAdditionalCompanyService(new MembershipRepository(context), new CompanyRepository(context));
        var mexico = await service.CreateAsync(
            new CreateAdditionalCompanyRequest(founder.Id, "Acme México", " mx "), CancellationToken.None);

        Assert.Equal("MX", mexico.CountryCode);
        Assert.Equal("MXN", mexico.BaseCurrencyCode);

        await using var verify = database.NewContext();
        var created = await verify.Companies.SingleAsync(c => c.PublicId == mexico.CompanyPublicId);
        Assert.Equal(colombia.TenantId, created.TenantId);
        var membership = await verify.Memberships.SingleAsync(m => m.CompanyId == created.Id);
        Assert.Equal(founder.Id, membership.UserId);
        Assert.Equal(CompanyMembershipRole.Admin, membership.Role);

        var summaries = await new ListMembershipsForUserService(
                new MembershipRepository(verify), new CompanyRepository(verify))
            .ListActiveAsync(founder.Id, CancellationToken.None);
        Assert.Equal(["COP", "MXN"], summaries.Select(s => s.BaseCurrencyCode).Order());
        Assert.Equal(["CO", "MX"], summaries.Select(s => s.CountryCode).Order());
    }

    [Fact]
    public async Task CreateAdditionalCompany_WithoutAdminMembership_Throws()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();
        var nobody = await RegisterUserAsync("nobody@acme.test");

        var service = new CreateAdditionalCompanyService(new MembershipRepository(context), new CompanyRepository(context));

        await Assert.ThrowsAsync<NoAdminTenantException>(() => service.CreateAsync(
            new CreateAdditionalCompanyRequest(nobody.Id, "Acme México", "MX"), CancellationToken.None));
        await Assert.ThrowsAsync<UnsupportedCountryException>(() => service.CreateAsync(
            new CreateAdditionalCompanyRequest(nobody.Id, "Acme USA", "US"), CancellationToken.None));
    }

    [Fact]
    public async Task InviteMembership_ByEmail_DuplicateRejectedAndRevokedReactivated()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();
        var founder = await RegisterUserAsync("founder@acme.test");
        var accountant = await RegisterUserAsync("contador@acme.test");

        var (_, company, _) = await new TenantRepository(context).CreateWithFirstCompanyAsync(
            () => Tenant.Create("Acme"),
            tenantId => Company.Create(tenantId, "Acme Colombia", "CO"),
            companyId => Membership.Create(founder.Id, companyId, CompanyMembershipRole.Admin, DateTimeOffset.UtcNow),
            CancellationToken.None);

        await using var usersContext = NewUsersContext();
        var invite = new InviteMembershipService(
            new UserRepository(usersContext), new AddMembershipService(new MembershipRepository(context)));

        var member = await invite.InviteAsync(new InviteMembershipRequest(
            founder.Id, company.Id, "  CONTADOR@acme.test ", null, CompanyMembershipRole.Accountant),
            CancellationToken.None);
        Assert.Equal("contador@acme.test", member.Email);
        Assert.Equal("Accountant", member.Role);

        await Assert.ThrowsAsync<MembershipAlreadyExistsException>(() => invite.InviteAsync(
            new InviteMembershipRequest(founder.Id, company.Id, "contador@acme.test", null, CompanyMembershipRole.Viewer),
            CancellationToken.None));
        await Assert.ThrowsAsync<MembershipTargetUserNotFoundException>(() => invite.InviteAsync(
            new InviteMembershipRequest(founder.Id, company.Id, "fantasma@acme.test", null, CompanyMembershipRole.Viewer),
            CancellationToken.None));

        // Revocar y volver a invitar reactiva la misma membresía con el rol nuevo.
        await using (var revokeContext = database.NewContext())
        {
            var membership = await revokeContext.Memberships.SingleAsync(
                m => m.CompanyId == company.Id && m.UserId == accountant.Id);
            membership.Revoke();
            await revokeContext.SaveChangesAsync();
        }

        // Contexto nuevo, como en otra petición: el anterior conserva en memoria la membresía aún activa.
        await using var laterContext = database.NewContext();
        invite = new InviteMembershipService(
            new UserRepository(usersContext), new AddMembershipService(new MembershipRepository(laterContext)));
        var reactivated = await invite.InviteAsync(new InviteMembershipRequest(
            founder.Id, company.Id, null, accountant.PublicId, CompanyMembershipRole.Viewer), CancellationToken.None);
        Assert.Equal(member.MembershipPublicId, reactivated.MembershipPublicId);
        Assert.Equal("Viewer", reactivated.Role);

        var members = await new ListCompanyMembersService(
                new MembershipRepository(context), new UserRepository(usersContext))
            .ListAsync(founder.Id, company.Id, CancellationToken.None);
        Assert.Equal(2, members.Count);
    }
}
