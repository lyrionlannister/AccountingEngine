using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Models;
using Accounting.Persistence;
using Api.Contracts;
using Api.Controllers;
using Companies.DTOs;
using Companies.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Users.DTOs;
using Users.Services;

namespace Accounting.ApiTests;

[Collection(AccountingApiTestCollection.Name)]
public sealed class TrialBalanceEndpointTests : IClassFixture<AccountingApiFactory>
{
    private readonly AccountingApiFactory _factory;
    private readonly AccountingApiTestEnvironment _environment;

    public TrialBalanceEndpointTests(AccountingApiTestEnvironment environment)
    {
        _environment = environment;
        _factory = new AccountingApiFactory(environment);
    }

    private sealed record Fixture(string CompanyPublicId, string Jwt, long CompanyId);

    private AppDbContext NewContext(long companyId)
    {
        var dataSourceBuilder = new NpgsqlDataSourceBuilder(_environment.PostgresConnectionString);
        dataSourceBuilder.MapEnum<AccountNature>("naturaleza_cuenta");
        dataSourceBuilder.MapEnum<AccountType>("tipo_cuenta");
        dataSourceBuilder.MapEnum<PeriodStatus>("estado_periodo");
        dataSourceBuilder.MapEnum<JournalEntryStatus>("estado_asiento");
        var dataSource = dataSourceBuilder.Build();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(dataSource, o =>
            {
                o.MapEnum<AccountNature>("naturaleza_cuenta");
                o.MapEnum<AccountType>("tipo_cuenta");
                o.MapEnum<PeriodStatus>("estado_periodo");
                o.MapEnum<JournalEntryStatus>("estado_asiento");
            })
            .Options;

        return new AppDbContext(options, new FixedCompanyContext(companyId));
    }

    private sealed class FixedCompanyContext(long companyId) : Shared.ICurrentCompanyContext
    {
        public long CompanyId => companyId;
        public string Role => "Admin";
    }

    private async Task<Fixture> SeedAsync(HttpClient client, string suffix)
    {
        using var scope = _factory.Services.CreateScope();
        var email = $"trialbalance-{suffix}@acme.test";
        var user = await scope.ServiceProvider.GetRequiredService<RegisterUserService>()
            .RegisterAsync(new RegisterUserRequest(email, "s3cret-password"), CancellationToken.None);

        var company = await scope.ServiceProvider.GetRequiredService<CreateTenantWithFirstCompanyService>()
            .CreateAsync(new CreateTenantWithFirstCompanyRequest($"Acme {suffix}", $"Acme Co {suffix}", "CO", user.Id), CancellationToken.None);

        var login = await client.PostAsJsonAsync("/api/auth/login", new AuthController.LoginBody(email, "s3cret-password"));
        login.EnsureSuccessStatusCode();
        var loginBody = await login.Content.ReadFromJsonAsync<AuthController.LoginResponse>();

        return new Fixture(company.CompanyPublicId.ToString(), loginBody!.AccessToken, company.CompanyId);
    }

    private static HttpRequestMessage Get(string path, string jwt)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return request;
    }

    [Fact]
    public async Task GetBalanceSnapshot_WhenNoneExists_ReturnsZeroWithNullCalculatedAt()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "nosnap");

        Account account;
        AccountingPeriod period;
        await using (var context = NewContext(fixture.CompanyId))
        {
            account = Account.Create(fixture.CompanyId, "1000", "Caja", AccountNature.Debit, AccountType.Asset, null, true);
            period = AccountingPeriod.Create(fixture.CompanyId, "2026-01", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
            context.Accounts.Add(account);
            context.AccountingPeriods.Add(period);
            await context.SaveChangesAsync();
        }

        var response = await client.SendAsync(Get(
            $"/api/companies/{fixture.CompanyPublicId}/accounting-periods/{period.PublicId}/accounts/{account.PublicId}/balance-snapshot",
            fixture.Jwt));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dto = await response.Content.ReadFromJsonAsync<AccountBalanceSnapshotDto>();
        Assert.Equal(0m, dto!.DebitTotal);
        Assert.Null(dto.CalculatedAt);
        Assert.Equal(0m, dto.OpeningDebit);
        Assert.Equal(0m, dto.OpeningCredit);
    }

    [Fact]
    public async Task GetTrialBalance_IncludesAccountsWithoutSnapshot_AndBalances()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "balance");

        Account withSnapshot, withoutSnapshot;
        AccountingPeriod period;
        await using (var context = NewContext(fixture.CompanyId))
        {
            withSnapshot = Account.Create(fixture.CompanyId, "1000", "Caja", AccountNature.Debit, AccountType.Asset, null, true);
            withoutSnapshot = Account.Create(fixture.CompanyId, "4000", "Ingresos", AccountNature.Credit, AccountType.Revenue, null, true);
            period = AccountingPeriod.Create(fixture.CompanyId, "2026-01", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
            context.Accounts.AddRange(withSnapshot, withoutSnapshot);
            context.AccountingPeriods.Add(period);
            await context.SaveChangesAsync();

            context.AccountBalanceSnapshots.Add(
                AccountBalanceSnapshot.Create(fixture.CompanyId, period.Id, withSnapshot.Id, 200m, 0m, DateTimeOffset.UtcNow));
            var currency = await context.Currencies.FirstOrDefaultAsync(c => c.Code == "CLP") ?? Currency.Create("CLP", "Peso chileno", 0);
            if (context.Entry(currency).State == EntityState.Detached)
                context.Currencies.Add(currency);
            await context.SaveChangesAsync();
            context.OpeningBalances.Add(OpeningBalance.Create(fixture.CompanyId, period.Id, withSnapshot.Id, currency.Id, 75m, 0m));
            await context.SaveChangesAsync();
        }

        var response = await client.SendAsync(
            Get($"/api/companies/{fixture.CompanyPublicId}/trial-balance?period={period.PublicId}", fixture.Jwt));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<TrialBalanceResult>();
        Assert.Equal(2, body!.TotalItems);
        Assert.Equal(1, body.TotalPages);
        var line = Assert.Single(body.Items, l => l.AccountCode == "1000");
        Assert.Equal(200m, line.DebitTotal);
        Assert.Equal(75m, line.OpeningDebit);
        Assert.Equal("Caja", line.AccountName);
        Assert.Equal("Debit", line.Nature);
        Assert.Equal("Asset", line.Type);
        Assert.Equal(new TrialBalanceTotalsDto(75m, 0m, 200m, 0m), body.Totals);
        var emptyLine = Assert.Single(body.Items, l => l.AccountCode == "4000");
        Assert.Equal(0m, emptyLine.DebitTotal);
        Assert.Null(emptyLine.CalculatedAt);
    }

    [Fact]
    public async Task GetTrialBalance_OfTheNextPeriod_CarriesForwardTheBalances()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "carry");

        Account cash;
        AccountingPeriod january, february;
        await using (var context = NewContext(fixture.CompanyId))
        {
            cash = Account.Create(fixture.CompanyId, "1000", "Caja", AccountNature.Debit, AccountType.Asset, null, true);
            january = AccountingPeriod.Create(fixture.CompanyId, "2026-01", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
            february = AccountingPeriod.Create(fixture.CompanyId, "2026-02", new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28));
            context.Accounts.Add(cash);
            context.AccountingPeriods.AddRange(january, february);
            await context.SaveChangesAsync();
            var currency = await context.Currencies.SingleAsync(c => c.Code == "COP");
            context.OpeningBalances.Add(OpeningBalance.Create(fixture.CompanyId, january.Id, cash.Id, currency.Id, 75m, 0m));
            context.AccountBalanceSnapshots.Add(
                AccountBalanceSnapshot.Create(fixture.CompanyId, january.Id, cash.Id, 200m, 25m, DateTimeOffset.UtcNow));
            await context.SaveChangesAsync();
        }

        var response = await client.SendAsync(
            Get($"/api/companies/{fixture.CompanyPublicId}/trial-balance?period={february.PublicId}", fixture.Jwt));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<TrialBalanceResult>();
        var line = Assert.Single(body!.Items);
        Assert.Equal(250m, line.OpeningDebit);
        Assert.Equal(0m, line.DebitTotal);
        Assert.Equal(new TrialBalanceTotalsDto(250m, 0m, 0m, 0m), body.Totals);

        var snapshot = await client.SendAsync(Get(
            $"/api/companies/{fixture.CompanyPublicId}/accounting-periods/{february.PublicId}/accounts/{cash.PublicId}/balance-snapshot",
            fixture.Jwt));
        var dto = await snapshot.Content.ReadFromJsonAsync<AccountBalanceSnapshotDto>();
        Assert.Equal(250m, dto!.OpeningDebit);
    }

    [Fact]
    public async Task GetTrialBalance_WithUnknownPeriod_Returns404()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "badperiod");

        var response = await client.SendAsync(
            Get($"/api/companies/{fixture.CompanyPublicId}/trial-balance?period={Guid.NewGuid()}", fixture.Jwt));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetTrialBalance_WithPeriodFromAnotherCompany_Returns404()
    {
        using var client = _factory.CreateClient();
        var owner = await SeedAsync(client, "iso-owner");
        var other = await SeedAsync(client, "iso-other");

        AccountingPeriod period;
        await using (var context = NewContext(owner.CompanyId))
        {
            period = AccountingPeriod.Create(owner.CompanyId, "2026-01", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
            context.AccountingPeriods.Add(period);
            await context.SaveChangesAsync();
        }

        var response = await client.SendAsync(
            Get($"/api/companies/{other.CompanyPublicId}/trial-balance?period={period.PublicId}", other.Jwt));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
