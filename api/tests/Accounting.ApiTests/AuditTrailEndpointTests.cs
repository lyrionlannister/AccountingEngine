using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Persistence;
using Accounting.Repositories;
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
public sealed class AuditTrailEndpointTests : IClassFixture<AccountingApiFactory>
{
    private readonly AccountingApiFactory _factory;
    private readonly AccountingApiTestEnvironment _environment;

    public AuditTrailEndpointTests(AccountingApiTestEnvironment environment)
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
        var email = $"audittrail-{suffix}@acme.test";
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

    private static async Task<AccountingPeriod> SeedAuditAsync(AppDbContext context, long companyId, string actor)
    {
        var period = AccountingPeriod.Create(companyId, "2026-01", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
        context.AccountingPeriods.Add(period);
        await context.SaveChangesAsync();
        new AuditTrailWriter(context).Record(
            AuditOperation.PeriodClosed, companyId, actor, period, new DateTimeOffset(2026, 2, 1, 9, 0, 0, TimeSpan.Zero), "Cierre mensual");
        await context.SaveChangesAsync();
        return period;
    }

    [Fact]
    public async Task GetAuditTrail_ReturnsCompanyEvents_Paged_AndFiltersByOperation()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "ok");

        AccountingPeriod period;
        await using (var context = NewContext(fixture.CompanyId))
            period = await SeedAuditAsync(context, fixture.CompanyId, "luis");

        var response = await client.SendAsync(Get($"/api/companies/{fixture.CompanyPublicId}/audit-trail", fixture.Jwt));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<PagedResult<AuditTrailEntryDto>>();
        var item = Assert.Single(page!.Items);
        Assert.Equal("PeriodClosed", item.Operation);
        Assert.Equal("luis", item.Actor);
        Assert.Equal(period.PublicId, item.AccountingPeriodPublicId);
        Assert.Equal(1, page.TotalItems);

        var filtered = await client.SendAsync(
            Get($"/api/companies/{fixture.CompanyPublicId}/audit-trail?operation=JournalEntryPosted&from=2026-01-01&to=2026-12-31", fixture.Jwt));
        Assert.Equal(HttpStatusCode.OK, filtered.StatusCode);
        var filteredPage = await filtered.Content.ReadFromJsonAsync<PagedResult<AuditTrailEntryDto>>();
        Assert.Empty(filteredPage!.Items);
    }

    [Fact]
    public async Task GetAuditTrail_DoesNotLeakOtherCompanyEvents()
    {
        using var client = _factory.CreateClient();
        var owner = await SeedAsync(client, "iso-owner");
        var other = await SeedAsync(client, "iso-other");

        await using (var context = NewContext(owner.CompanyId))
            await SeedAuditAsync(context, owner.CompanyId, "owner-actor");

        var ownList = await client.SendAsync(Get($"/api/companies/{other.CompanyPublicId}/audit-trail", other.Jwt));
        Assert.Equal(HttpStatusCode.OK, ownList.StatusCode);
        var page = await ownList.Content.ReadFromJsonAsync<PagedResult<AuditTrailEntryDto>>();
        Assert.DoesNotContain(page!.Items, i => i.Actor == "owner-actor");

        var crossCompany = await client.SendAsync(Get($"/api/companies/{owner.CompanyPublicId}/audit-trail", other.Jwt));
        Assert.Equal(HttpStatusCode.NotFound, crossCompany.StatusCode);
    }
}
