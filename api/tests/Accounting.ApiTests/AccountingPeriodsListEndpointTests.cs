using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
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
public sealed class AccountingPeriodsListEndpointTests : IClassFixture<AccountingApiFactory>
{
    private readonly AccountingApiFactory _factory;
    private readonly AccountingApiTestEnvironment _environment;

    public AccountingPeriodsListEndpointTests(AccountingApiTestEnvironment environment)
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
        public string CountryCode => "CO";
        public string BaseCurrencyCode => "COP";
    }

    private async Task<Fixture> SeedAsync(HttpClient client, string suffix)
    {
        using var scope = _factory.Services.CreateScope();
        var email = $"periodslist-{suffix}@acme.test";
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
    public async Task GetAccountingPeriods_ListAndDetail_Work()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "ok");

        AccountingPeriod period;
        await using (var context = NewContext(fixture.CompanyId))
        {
            period = AccountingPeriod.Create(fixture.CompanyId, "2026-01", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
            context.AccountingPeriods.Add(period);
            await context.SaveChangesAsync();
        }

        var listResponse = await client.SendAsync(Get($"/api/companies/{fixture.CompanyPublicId}/accounting-periods", fixture.Jwt));
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var list = await listResponse.Content.ReadFromJsonAsync<PagedResult<AccountingPeriodDto>>();
        Assert.Contains(list!.Items, p => p.Name == "2026-01");

        var detailResponse = await client.SendAsync(
            Get($"/api/companies/{fixture.CompanyPublicId}/accounting-periods/{period.PublicId}", fixture.Jwt));
        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
    }

    [Fact]
    public async Task GetAccountingPeriods_FromAnotherCompany_Returns404()
    {
        using var client = _factory.CreateClient();
        var owner = await SeedAsync(client, "iso-owner");
        var other = await SeedAsync(client, "iso-other");

        AccountingPeriod period;
        await using (var context = NewContext(owner.CompanyId))
        {
            period = AccountingPeriod.Create(owner.CompanyId, "2026-02", new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28));
            context.AccountingPeriods.Add(period);
            await context.SaveChangesAsync();
        }

        var response = await client.SendAsync(
            Get($"/api/companies/{other.CompanyPublicId}/accounting-periods/{period.PublicId}", other.Jwt));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
