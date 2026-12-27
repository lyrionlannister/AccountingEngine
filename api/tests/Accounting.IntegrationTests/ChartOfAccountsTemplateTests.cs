using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Repositories;
using Accounting.Services;
using Microsoft.EntityFrameworkCore;

namespace Accounting.IntegrationTests;

/// <summary>Plantilla de cuentas contra Postgres: crea la base MX, audita cada cuenta y reaplicar no duplica.</summary>
[Collection(PostgresCollection.Name)]
public sealed class ChartOfAccountsTemplateTests : IAsyncLifetime
{
    private const long CompanyId = 1;
    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public ChartOfAccountsTemplateTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task ApplyAsync_CreatesChartAuditsAndIsIdempotent()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);

        await using (var context = database.NewContext())
        {
            var service = new ChartOfAccountsTemplateService(
                new AccountRepository(context), new AuditTrailWriter(context), new FixedCurrentCompanyContext(CompanyId));
            var first = await service.ApplyAsync(CompanyId, "MX", "luis", CancellationToken.None);
            Assert.NotEmpty(first.CreatedCodes);
            Assert.Empty(first.SkippedCodes);
        }

        await using (var context = database.NewContext())
        {
            var service = new ChartOfAccountsTemplateService(
                new AccountRepository(context), new AuditTrailWriter(context), new FixedCurrentCompanyContext(CompanyId));
            var second = await service.ApplyAsync(CompanyId, "MX", "luis", CancellationToken.None);
            Assert.Empty(second.CreatedCodes);
            Assert.NotEmpty(second.SkippedCodes);
        }

        await using var verify = database.NewContext();
        var accounts = await verify.Accounts.AsNoTracking().Where(a => a.CompanyId == CompanyId).ToListAsync();
        var caja = accounts.Single(a => a.Code == "1010");
        Assert.Equal(accounts.Single(a => a.Code == "1000").Id, caja.ParentAccountId);
        Assert.Equal(accounts.Count, await verify.AuditTrailEntries.CountAsync(
            a => a.CompanyId == CompanyId && a.Operation == AuditOperation.AccountCreated));
    }
}
