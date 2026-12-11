using Auth.DTOs;
using Auth.Repositories;
using Auth.Services;
using Companies.Repositories;
using Companies.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Shared.Auditing;
using StackExchange.Redis;
using Users.DTOs;
using Users.Repositories;
using Users.Services;

namespace Auth.IntegrationTests;

[Collection(AuthTestCollection.Name)]
public sealed class SystemAuditTests : IAsyncLifetime
{
    private readonly AuthTestEnvironment _env;
    private string _postgres = null!;
    private IConnectionMultiplexer _redis = null!;

    public SystemAuditTests(AuthTestEnvironment env) => _env = env;

    public async Task InitializeAsync()
    {
        _postgres = await _env.CreatePostgresDatabaseAsync();
        _redis = await ConnectionMultiplexer.ConnectAsync(_env.RedisConnectionString);
    }

    public Task DisposeAsync()
    {
        _redis.Dispose();
        return Task.CompletedTask;
    }

    private static SystemAuditEvent SampleEvent(string email = "sample@acme.test") =>
        new(SystemAuditEventType.LoginSucceeded, 1, email, 1, email, null, "203.0.113.1");

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_postgres);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    [Theory]
    [InlineData("UPDATE auditoria_sistema SET ip = '10.0.0.1'")]
    [InlineData("DELETE FROM auditoria_sistema")]
    [InlineData("TRUNCATE auditoria_sistema")]
    public async Task Table_RejectsUpdateDeleteAndTruncate_WithInsufficientPrivilege_EvenForTheOwner(string sql)
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using (var context = database.NewAuthContext())
            await new SystemAuditWriter(context).WriteAsync(SampleEvent(), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(sql));

        Assert.Equal("42501", ex.SqlState);
        await using var verify = database.NewAuthContext();
        Assert.Equal(1, await verify.SystemAudit.CountAsync());
    }

    [Fact]
    public async Task AppRole_CreatedBeforeTheMigration_CanOnlySelectAndInsert()
    {
        // Base ya migrada por Accounting: el rol existe y hereda privilegios por defecto sobre tablas nuevas.
        await ExecuteAsync("""
            DO $$
            BEGIN
                IF NOT EXISTS (SELECT FROM pg_catalog.pg_roles WHERE rolname = 'motor_contable_app') THEN
                    CREATE ROLE motor_contable_app LOGIN PASSWORD 'test-app-role-password';
                END IF;
            END
            $$;
            ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO motor_contable_app;
            """);

        await using var database = await TestDatabase.CreateAsync(_postgres);

        await using var connection = new NpgsqlConnection(_postgres);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT has_table_privilege('motor_contable_app', 'auditoria_sistema', 'SELECT'),
                   has_table_privilege('motor_contable_app', 'auditoria_sistema', 'INSERT'),
                   has_table_privilege('motor_contable_app', 'auditoria_sistema', 'UPDATE'),
                   has_table_privilege('motor_contable_app', 'auditoria_sistema', 'DELETE')
            """;
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();

        Assert.True(reader.GetBoolean(0));
        Assert.True(reader.GetBoolean(1));
        Assert.False(reader.GetBoolean(2));
        Assert.False(reader.GetBoolean(3));
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task WriteAsync_InCallerTransaction_CommitsOrRollsBackWithIt(bool commit, int expectedRows)
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var connection = new NpgsqlConnection(_postgres);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        await using (var context = database.NewAuthContext())
            await new SystemAuditWriter(context).WriteAsync(SampleEvent(), connection, transaction, CancellationToken.None);

        if (commit)
            await transaction.CommitAsync();
        else
            await transaction.RollbackAsync();

        await using var verify = database.NewAuthContext();
        Assert.Equal(expectedRows, await verify.SystemAudit.CountAsync());
    }

    private LoginService BuildLoginService(TestDatabase database)
    {
        var companiesContext = database.NewCompaniesContext();
        return new LoginService(
            new FindUserCredentialsService(new UserRepository(database.NewUsersContext())),
            new FailoverSessionStore(
                new RedisSessionStore(_redis),
                new PostgresSessionFallbackStore(database.NewAuthContext()),
                NullLogger<FailoverSessionStore>.Instance),
            new ListMembershipsForUserService(new MembershipRepository(companiesContext), new CompanyRepository(companiesContext)),
            new SystemAuditWriter(database.NewAuthContext()));
    }

    private static async Task RegisterUserAsync(TestDatabase database, string email)
    {
        await using var usersContext = database.NewUsersContext();
        await new RegisterUserService(new UserRepository(usersContext)).RegisterAsync(
            new RegisterUserRequest(email, "s3cret-password"), CancellationToken.None);
    }

    [Fact]
    public async Task Login_AuditsSuccess_WrongPassword_AndSessionConflict_WithoutStoringThePassword()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await RegisterUserAsync(database, "audited-login@acme.test");
        var sut = BuildLoginService(database);

        await Assert.ThrowsAsync<InvalidCredentialsException>(() => sut.LoginAsync(
            new LoginRequest("audited-login@acme.test", "wrong-password", "203.0.113.10"), CancellationToken.None));
        var ok = await sut.LoginAsync(
            new LoginRequest("audited-login@acme.test", "s3cret-password", "203.0.113.10"), CancellationToken.None);
        await Assert.ThrowsAsync<SessionConflictException>(() => sut.LoginAsync(
            new LoginRequest("audited-login@acme.test", "s3cret-password", "198.51.100.20"), CancellationToken.None));

        await using var verify = database.NewAuthContext();
        var rows = await verify.SystemAudit.OrderBy(r => r.Id).ToListAsync();
        Assert.Equal(
            [SystemAuditEventType.LoginFailed, SystemAuditEventType.LoginSucceeded, SystemAuditEventType.LoginFailed],
            rows.Select(r => r.Type).ToArray());
        Assert.Null(rows[0].SubjectUserId);
        Assert.Equal("audited-login@acme.test", rows[0].SubjectEmail);
        Assert.Equal(ok.UserId, rows[1].ActorUserId);
        Assert.Equal("203.0.113.10", rows[1].Ip);
        Assert.Equal(ok.UserId, rows[2].SubjectUserId);
        Assert.Contains("sesion_activa_en_otra_ip", rows[2].DetailJson);
        Assert.All(rows, r => Assert.DoesNotContain("password", r.DetailJson ?? string.Empty));
    }

    [Fact]
    public async Task Logout_AuditsTheUserWithItsEmail()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await RegisterUserAsync(database, "audited-logout@acme.test");
        var login = await BuildLoginService(database).LoginAsync(
            new LoginRequest("audited-logout@acme.test", "s3cret-password", "203.0.113.11"), CancellationToken.None);

        var sut = new LogoutService(
            new FailoverSessionStore(
                new RedisSessionStore(_redis),
                new PostgresSessionFallbackStore(database.NewAuthContext()),
                NullLogger<FailoverSessionStore>.Instance),
            new SystemAuditWriter(database.NewAuthContext()),
            new FindUserEmailService(new UserRepository(database.NewUsersContext())));
        await sut.LogoutAsync(login.UserId, login.SessionId, "203.0.113.11", CancellationToken.None);

        await using var verify = database.NewAuthContext();
        var last = await verify.SystemAudit.OrderByDescending(r => r.Id).FirstAsync();
        Assert.Equal(SystemAuditEventType.LoggedOut, last.Type);
        Assert.Equal(login.UserId, last.SubjectUserId);
        Assert.Equal("audited-logout@acme.test", last.SubjectEmail);
    }
}
