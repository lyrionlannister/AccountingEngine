using Companies.DTOs;
using Companies.Persistence;
using Companies.Repositories;
using Companies.Services;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Shared.Auditing;
using Users.Persistence;
using Users.Repositories;

namespace Companies.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class RegisterTenantWithOwnerServiceTests : IAsyncLifetime
{
    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public RegisterTenantWithOwnerServiceTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private RegisterTenantWithOwnerService CreateSut(CompaniesDbContext companiesContext, ISystemAuditWriter? audit = null) =>
        new(new TenantRepository(companiesContext), new UserRepositoryFactory(), audit ?? new CapturingAuditWriter());

    [Fact]
    public async Task RegisterAsync_NewEmail_CreatesOwnerTenantCompanyAndAdminMembership()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var companiesContext = database.NewContext();
        var sut = CreateSut(companiesContext);

        var result = await sut.RegisterAsync(
            new RegisterTenantWithOwnerRequest("owner@acme.test", "s3cret-password", "Acme", "Acme MX", "MX"),
            CancellationToken.None);

        Assert.NotEqual(Guid.Empty, result.OwnerPublicId);
        Assert.NotEqual(Guid.Empty, result.TenantPublicId);
        Assert.NotEqual(Guid.Empty, result.CompanyPublicId);
        Assert.NotEqual(Guid.Empty, result.MembershipPublicId);

        await using var usersContext = new UsersDbContext(
            new DbContextOptionsBuilder<UsersDbContext>().UseNpgsql(_postgres).Options);
        var user = await usersContext.Users.FirstOrDefaultAsync(u => u.Email == "owner@acme.test");
        Assert.NotNull(user);
        Assert.Equal(result.OwnerPublicId, user!.PublicId);
    }

    [Fact]
    public async Task RegisterAsync_DuplicateEmail_PropagatesWithoutCreatingTenantOrCompany()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var firstContext = database.NewContext();
        await CreateSut(firstContext).RegisterAsync(
            new RegisterTenantWithOwnerRequest("duplicate@acme.test", "s3cret-password", "Acme", "Acme MX", "MX"),
            CancellationToken.None);

        await using var secondContext = database.NewContext();
        await Assert.ThrowsAsync<Users.Services.DuplicateEmailException>(() => CreateSut(secondContext).RegisterAsync(
            new RegisterTenantWithOwnerRequest("duplicate@acme.test", "another-password", "Other", "Other MX", "MX"),
            CancellationToken.None));

        await using var verify = database.NewContext();
        Assert.Equal(1, await verify.Tenants.CountAsync());
        Assert.Equal(1, await verify.Companies.CountAsync());
    }

    [Fact]
    public async Task RegisterAsync_WritesUserRegisteredEvent_InsideTheRegistrationTransaction()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var companiesContext = database.NewContext();
        var audit = new CapturingAuditWriter();

        await CreateSut(companiesContext, audit).RegisterAsync(
            new RegisterTenantWithOwnerRequest("audited-owner@acme.test", "s3cret-password", "Acme", "Acme MX", "MX", "203.0.113.7"),
            CancellationToken.None);

        var written = Assert.Single(audit.Events);
        Assert.Equal(SystemAuditEventType.UserRegistered, written.Event.Type);
        Assert.Equal("audited-owner@acme.test", written.Event.SubjectEmail);
        Assert.Equal(written.Event.ActorUserId, written.Event.SubjectUserId);
        Assert.NotNull(written.Event.CompanyId);
        Assert.Equal("203.0.113.7", written.Event.Ip);
        Assert.True(written.InTransaction);
    }

    [Fact]
    public async Task RegisterAsync_WhenAuditFails_RollsBackTheWholeRegistration()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var companiesContext = database.NewContext();

        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateSut(companiesContext, new FailingAuditWriter()).RegisterAsync(
            new RegisterTenantWithOwnerRequest("audit-fails@acme.test", "s3cret-password", "Acme", "Acme MX", "MX"),
            CancellationToken.None));

        await using var verify = database.NewContext();
        Assert.Equal(0, await verify.Tenants.CountAsync());
        Assert.Equal(0, await verify.Companies.CountAsync());
        await using var usersContext = new UsersDbContext(
            new DbContextOptionsBuilder<UsersDbContext>().UseNpgsql(_postgres).Options);
        Assert.False(await usersContext.Users.AnyAsync(u => u.Email == "audit-fails@acme.test"));
    }

    private sealed class CapturingAuditWriter : ISystemAuditWriter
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
