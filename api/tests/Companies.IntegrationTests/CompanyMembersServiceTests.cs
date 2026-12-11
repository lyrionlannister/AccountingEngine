using System.Data.Common;
using Companies.Domain;
using Companies.Domain.Enums;
using Companies.DTOs;
using Companies.Persistence;
using Companies.Repositories;
using Companies.Services;
using Microsoft.EntityFrameworkCore;
using Shared;
using Shared.Auditing;
using Users.DTOs;
using Users.Persistence;
using Users.Repositories;
using Users.Services;

namespace Companies.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class CompanyMembersServiceTests : IAsyncLifetime
{
    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public CompanyMembersServiceTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private UsersDbContext NewUsersContext() =>
        new(new DbContextOptionsBuilder<UsersDbContext>().UseNpgsql(_postgres).Options);

    private async Task<long> RegisterUserAsync(string email)
    {
        await using var usersContext = NewUsersContext();
        var result = await new RegisterUserService(new UserRepository(usersContext)).RegisterAsync(
            new RegisterUserRequest(email, "s3cret-password"), CancellationToken.None);
        return result.Id;
    }

    private sealed record FakeCompanyContext(long CompanyId, string Role) : ICurrentCompanyContext;

    private sealed record Setup(TestDatabase Database, long CompanyId, long FounderId, long ViewerId);

    private async Task<Setup> SetupCompanyAsync()
    {
        var database = await TestDatabase.CreateAsync(_postgres);
        var founderId = await RegisterUserAsync("founder@acme.test");
        var viewerId = await RegisterUserAsync("viewer@acme.test");

        await using var context = database.NewContext();
        var (_, company, _) = await new TenantRepository(context).CreateWithFirstCompanyAsync(
            () => Tenant.Create("Acme"),
            tenantId => Company.Create(tenantId, "Acme MX", "MX"),
            companyId => Membership.Create(founderId, companyId, CompanyMembershipRole.Admin, DateTimeOffset.UtcNow),
            CancellationToken.None);
        await new MembershipRepository(context).AddAsync(
            Membership.Create(viewerId, company.Id, CompanyMembershipRole.Viewer, DateTimeOffset.UtcNow), CancellationToken.None);

        return new Setup(database, company.Id, founderId, viewerId);
    }

    private CompanyMembersService CreateSut(CompaniesDbContext context, ISystemAuditWriter? audit = null) =>
        new(new MembershipRepository(context), new UserRepository(NewUsersContext()), audit ?? new CapturingAuditWriter());

    [Fact]
    public async Task List_AsAdmin_ReturnsActiveMembersWithTheirEmails()
    {
        var setup = await SetupCompanyAsync();
        await using var _ = setup.Database;
        await using var context = setup.Database.NewContext();

        var members = await CreateSut(context).ListAsync(new FakeCompanyContext(setup.CompanyId, "Admin"), CancellationToken.None);

        Assert.Equal(["founder@acme.test", "viewer@acme.test"], members.Select(m => m.Email).Order().ToArray());
        Assert.Equal("Viewer", members.Single(m => m.Email == "viewer@acme.test").Role);
    }

    [Fact]
    public async Task List_AsNonAdmin_Throws()
    {
        var setup = await SetupCompanyAsync();
        await using var _ = setup.Database;
        await using var context = setup.Database.NewContext();

        await Assert.ThrowsAsync<NotCompanyAdminException>(() =>
            CreateSut(context).ListAsync(new FakeCompanyContext(setup.CompanyId, "Viewer"), CancellationToken.None));
    }

    [Fact]
    public async Task Add_ByEmail_CreatesTheMembership_AndAuditsItInTheSameTransaction()
    {
        var setup = await SetupCompanyAsync();
        await using var _ = setup.Database;
        var targetId = await RegisterUserAsync("target@acme.test");
        await using var context = setup.Database.NewContext();
        var audit = new CapturingAuditWriter();

        var added = await CreateSut(context, audit).AddAsync(
            new FakeCompanyContext(setup.CompanyId, "Admin"),
            new AddCompanyMemberRequest(setup.FounderId, "Target@Acme.test", CompanyMembershipRole.Accountant, "203.0.113.5"),
            CancellationToken.None);

        Assert.Equal("target@acme.test", added.Email);
        Assert.Equal("Accountant", added.Role);
        await using var verify = setup.Database.NewContext();
        Assert.True(await verify.Memberships.AnyAsync(m => m.UserId == targetId && m.CompanyId == setup.CompanyId && m.IsActive));

        var written = Assert.Single(audit.Events);
        Assert.True(written.InTransaction);
        Assert.Equal(SystemAuditEventType.MemberAdded, written.Event.Type);
        Assert.Equal(setup.FounderId, written.Event.ActorUserId);
        Assert.Equal("founder@acme.test", written.Event.ActorEmail);
        Assert.Equal(targetId, written.Event.SubjectUserId);
        Assert.Equal(setup.CompanyId, written.Event.CompanyId);
        Assert.Equal("Accountant", written.Event.Detail!["rol"]);
    }

    [Fact]
    public async Task Add_UnknownEmail_ThrowsUserNotFound()
    {
        var setup = await SetupCompanyAsync();
        await using var _ = setup.Database;
        await using var context = setup.Database.NewContext();

        await Assert.ThrowsAsync<MemberUserNotFoundException>(() => CreateSut(context).AddAsync(
            new FakeCompanyContext(setup.CompanyId, "Admin"),
            new AddCompanyMemberRequest(setup.FounderId, "nobody@acme.test", CompanyMembershipRole.Viewer, null),
            CancellationToken.None));
    }

    [Fact]
    public async Task Add_ActiveMember_ThrowsAlreadyMember()
    {
        var setup = await SetupCompanyAsync();
        await using var _ = setup.Database;
        await using var context = setup.Database.NewContext();

        await Assert.ThrowsAsync<MembershipAlreadyExistsException>(() => CreateSut(context).AddAsync(
            new FakeCompanyContext(setup.CompanyId, "Admin"),
            new AddCompanyMemberRequest(setup.FounderId, "viewer@acme.test", CompanyMembershipRole.Accountant, null),
            CancellationToken.None));
    }

    [Fact]
    public async Task Add_AsNonAdmin_Throws()
    {
        var setup = await SetupCompanyAsync();
        await using var _ = setup.Database;
        await RegisterUserAsync("target@acme.test");
        await using var context = setup.Database.NewContext();

        await Assert.ThrowsAsync<NotCompanyAdminException>(() => CreateSut(context).AddAsync(
            new FakeCompanyContext(setup.CompanyId, "Accountant"),
            new AddCompanyMemberRequest(setup.ViewerId, "target@acme.test", CompanyMembershipRole.Admin, null),
            CancellationToken.None));
    }

    [Fact]
    public async Task Add_PreviouslyRevokedMember_ReactivatesTheSameRow()
    {
        var setup = await SetupCompanyAsync();
        await using var _ = setup.Database;
        await using (var revoke = setup.Database.NewContext())
        {
            var row = await revoke.Memberships.SingleAsync(m => m.UserId == setup.ViewerId);
            row.Revoke();
            await revoke.SaveChangesAsync();
        }
        await using var context = setup.Database.NewContext();

        await CreateSut(context).AddAsync(
            new FakeCompanyContext(setup.CompanyId, "Admin"),
            new AddCompanyMemberRequest(setup.FounderId, "viewer@acme.test", CompanyMembershipRole.Accountant, null),
            CancellationToken.None);

        await using var verify = setup.Database.NewContext();
        var rows = await verify.Memberships.Where(m => m.UserId == setup.ViewerId).ToListAsync();
        var single = Assert.Single(rows);
        Assert.True(single.IsActive);
        Assert.Equal(CompanyMembershipRole.Accountant, single.Role);
    }

    [Fact]
    public async Task Add_SameUserConcurrently_OneSucceeds_TheOtherIsAlreadyMember()
    {
        var setup = await SetupCompanyAsync();
        await using var _ = setup.Database;
        await RegisterUserAsync("race@acme.test");
        await using var first = setup.Database.NewContext();
        await using var second = setup.Database.NewContext();
        var request = new AddCompanyMemberRequest(setup.FounderId, "race@acme.test", CompanyMembershipRole.Viewer, null);
        var company = new FakeCompanyContext(setup.CompanyId, "Admin");

        var results = await Task.WhenAll(
            Capture(() => CreateSut(first).AddAsync(company, request, CancellationToken.None)),
            Capture(() => CreateSut(second).AddAsync(company, request, CancellationToken.None)));

        Assert.Single(results, r => r is null);
        Assert.Single(results, r => r is MembershipAlreadyExistsException);
    }

    [Fact]
    public async Task Add_WhenAuditFails_LeavesNoMembership()
    {
        var setup = await SetupCompanyAsync();
        await using var _ = setup.Database;
        var targetId = await RegisterUserAsync("audit-fails@acme.test");
        await using var context = setup.Database.NewContext();

        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateSut(context, new FailingAuditWriter()).AddAsync(
            new FakeCompanyContext(setup.CompanyId, "Admin"),
            new AddCompanyMemberRequest(setup.FounderId, "audit-fails@acme.test", CompanyMembershipRole.Viewer, null),
            CancellationToken.None));

        await using var verify = setup.Database.NewContext();
        Assert.False(await verify.Memberships.AnyAsync(m => m.UserId == targetId));
    }

    private static async Task<Exception?> Capture(Func<Task> action)
    {
        try
        {
            await action();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    internal sealed class CapturingAuditWriter : ISystemAuditWriter
    {
        public List<(SystemAuditEvent Event, bool InTransaction)> Events { get; } = [];

        public Task WriteAsync(SystemAuditEvent auditEvent, CancellationToken cancellationToken)
        {
            Events.Add((auditEvent, false));
            return Task.CompletedTask;
        }

        public Task WriteAsync(SystemAuditEvent auditEvent, DbConnection connection, DbTransaction transaction, CancellationToken cancellationToken)
        {
            Events.Add((auditEvent, transaction.Connection == connection));
            return Task.CompletedTask;
        }
    }

    private sealed class FailingAuditWriter : ISystemAuditWriter
    {
        public Task WriteAsync(SystemAuditEvent auditEvent, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("auditoría caída (prueba)");

        public Task WriteAsync(SystemAuditEvent auditEvent, DbConnection connection, DbTransaction transaction, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("auditoría caída (prueba)");
    }
}
