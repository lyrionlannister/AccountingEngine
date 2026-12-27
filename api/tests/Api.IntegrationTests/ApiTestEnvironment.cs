using Accounting.Domain.Enums;
using Accounting.Persistence;
using Companies.Domain.Enums;
using Companies.Persistence;
using Companies.Repositories;
using Companies.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;
using Users.Persistence;

namespace Api.IntegrationTests;

public sealed class ApiTestEnvironment : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
    private readonly RedisContainer _redis = new RedisBuilder("redis:7-alpine")
        .WithCommand("redis-server", "--notify-keyspace-events", "Ex")
        .Build();

    public string PostgresConnectionString => _postgres.GetConnectionString();

    public string RedisConnectionString => _redis.GetConnectionString();

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), _redis.StartAsync());

        var dataSourceBuilder = new NpgsqlDataSourceBuilder(PostgresConnectionString);
        dataSourceBuilder.MapEnum<CompanyMembershipRole>("rol_membresia");
        var dataSource = dataSourceBuilder.Build();

        await using var companiesContext = new CompaniesDbContext(new DbContextOptionsBuilder<CompaniesDbContext>()
            .UseNpgsql(dataSource, b => b.MapEnum<CompanyMembershipRole>("rol_membresia"))
            .Options);
        await companiesContext.Database.MigrateAsync();

        await using var usersContext = new UsersDbContext(
            new DbContextOptionsBuilder<UsersDbContext>().UseNpgsql(PostgresConnectionString).Options);
        await usersContext.Database.MigrateAsync();

        await using var authContext = new Auth.Persistence.AuthDbContext(
            new DbContextOptionsBuilder<Auth.Persistence.AuthDbContext>().UseNpgsql(PostgresConnectionString).Options);
        await authContext.Database.MigrateAsync();

        // El registro siembra el plan de cuentas de la empresa nueva: también hace falta el esquema contable.
        Environment.SetEnvironmentVariable("ACCOUNTING_APP_DB_PASSWORD", "test-app-role-password");
        var accountingSourceBuilder = new NpgsqlDataSourceBuilder(PostgresConnectionString);
        accountingSourceBuilder.MapEnum<AccountNature>("naturaleza_cuenta");
        accountingSourceBuilder.MapEnum<AccountType>("tipo_cuenta");
        accountingSourceBuilder.MapEnum<PeriodStatus>("estado_periodo");
        accountingSourceBuilder.MapEnum<JournalEntryStatus>("estado_asiento");
        await using var accountingSource = accountingSourceBuilder.Build();
        await using var accountingContext = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(accountingSource, b =>
            {
                b.MapEnum<AccountNature>("naturaleza_cuenta");
                b.MapEnum<AccountType>("tipo_cuenta");
                b.MapEnum<PeriodStatus>("estado_periodo");
                b.MapEnum<JournalEntryStatus>("estado_asiento");
            }).Options,
            new CurrentCompanyContext(new MembershipRepository(companiesContext), new CompanyRepository(companiesContext)));
        await accountingContext.Database.MigrateAsync();
    }

    public async Task DisposeAsync() =>
        await Task.WhenAll(_postgres.DisposeAsync().AsTask(), _redis.DisposeAsync().AsTask());
}

[CollectionDefinition(Name)]
public sealed class ApiTestCollection : ICollectionFixture<ApiTestEnvironment>
{
    public const string Name = "Api test environment";
}
