using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Repositories;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Accounting.IntegrationTests;

/// <summary>
/// La tabla <c>cierres_ejercicio</c> garantiza un solo cierre por empresa y año, es de solo inserción para el rol de
/// la aplicación, y un cierre entra en el arco exclusivo de la auditoría contable.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class FiscalYearClosingSchemaTests : IAsyncLifetime
{
    private const long CompanyId = 1;
    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public FiscalYearClosingSchemaTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static async Task<(long Account, long Period)> SeedAsync(TestDatabase database)
    {
        await using var context = database.NewContext();
        var retained = Account.Create(CompanyId, "3605", "Utilidad acumulada", AccountNature.Credit, AccountType.Equity, null, true);
        var december = AccountingPeriod.Create(CompanyId, "2026-12", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));
        context.AddRange(retained, december);
        await context.SaveChangesAsync();
        return (retained.Id, december.Id);
    }

    [Fact]
    public async Task FiscalYearClosing_IsAuditedAndPersistedWithAPublicId()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        var (account, period) = await SeedAsync(database);

        await using (var context = database.NewContext())
        {
            var closing = FiscalYearClosing.Create(CompanyId, 2026, account, period, "luis", DateTimeOffset.UtcNow);
            context.FiscalYearClosings.Add(closing);
            new AuditTrailWriter(context).Record(AuditOperation.FiscalYearClosed, CompanyId, "luis", closing, DateTimeOffset.UtcNow);
            await context.SaveChangesAsync();
        }

        await using var verify = database.NewContext();
        var saved = await verify.FiscalYearClosings.AsNoTracking().SingleAsync();
        Assert.NotEqual(Guid.Empty, saved.PublicId);
        Assert.Equal(2026, saved.Year);
        var audit = await verify.AuditTrailEntries.AsNoTracking().SingleAsync(a => a.Operation == AuditOperation.FiscalYearClosed);
        Assert.Equal(saved.Id, audit.FiscalYearClosingId);

        var (items, _) = await new AuditTrailRepository(verify)
            .ListAsync(CompanyId, null, AuditOperation.FiscalYearClosed, null, null, 1, 50, CancellationToken.None);
        var item = Assert.Single(items);
        Assert.Equal(saved.PublicId, item.FiscalYearClosingPublicId);
    }

    [Fact]
    public async Task FiscalYearClosing_RejectsASecondClosingOfTheSameYear()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        var (account, period) = await SeedAsync(database);
        await using (var first = database.NewContext())
        {
            first.FiscalYearClosings.Add(FiscalYearClosing.Create(CompanyId, 2026, account, period, "luis", DateTimeOffset.UtcNow));
            await first.SaveChangesAsync();
        }

        await using var second = database.NewContext();
        second.FiscalYearClosings.Add(FiscalYearClosing.Create(CompanyId, 2026, account, period, "ana", DateTimeOffset.UtcNow));
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => second.SaveChangesAsync());
        var postgres = Assert.IsType<PostgresException>(ex.InnerException);
        Assert.Equal("ix_cierres_ejercicio_empresa_anio", postgres.ConstraintName);
    }

    [Fact]
    public async Task AppRole_CannotUpdateOrDeleteAFiscalYearClosing()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        var builder = new NpgsqlConnectionStringBuilder(_postgres) { Username = "motor_contable_app", Password = "test-app-role-password" };
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync();

        foreach (var sql in new[] { "UPDATE cierres_ejercicio SET cerrado_por = 'x'", "DELETE FROM cierres_ejercicio" })
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            var ex = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
            Assert.Equal("42501", ex.SqlState);
        }
    }
}
