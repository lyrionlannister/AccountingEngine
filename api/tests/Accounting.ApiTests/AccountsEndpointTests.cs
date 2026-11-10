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
public sealed class AccountsEndpointTests : IClassFixture<AccountingApiFactory>
{
    private readonly AccountingApiFactory _factory;
    private readonly AccountingApiTestEnvironment _environment;

    public AccountsEndpointTests(AccountingApiTestEnvironment environment)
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
        var email = $"accounts-{suffix}@acme.test";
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
    public async Task GetAccounts_ReturnsFlatListWithParentPublicId()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "flat");

        Account parent;
        Account child;
        await using (var context = NewContext(fixture.CompanyId))
        {
            parent = Account.Create(fixture.CompanyId, "1", "Activo", AccountNature.Debit, AccountType.Asset, null, false);
            context.Accounts.Add(parent);
            await context.SaveChangesAsync();

            child = Account.Create(fixture.CompanyId, "1000", "Caja", AccountNature.Debit, AccountType.Asset, parent.Id, true);
            context.Accounts.Add(child);
            await context.SaveChangesAsync();
        }

        var response = await client.SendAsync(Get($"/api/companies/{fixture.CompanyPublicId}/accounts", fixture.Jwt));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<PagedResult<AccountDto>>();
        var childDto = Assert.Single(body!.Items, a => a.Code == "1000");
        Assert.Equal(parent.PublicId, childDto.ParentPublicId);

        var detailResponse = await client.SendAsync(
            Get($"/api/companies/{fixture.CompanyPublicId}/accounts/{child.PublicId}", fixture.Jwt));
        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
        var detail = await detailResponse.Content.ReadFromJsonAsync<AccountDto>();
        Assert.Equal(parent.PublicId, detail!.ParentPublicId);
        Assert.Equal("Debit", detail.Nature);
    }

    [Fact]
    public async Task GetAccounts_FromAnotherCompany_Returns404()
    {
        using var client = _factory.CreateClient();
        var owner = await SeedAsync(client, "iso-owner");
        var other = await SeedAsync(client, "iso-other");

        Account account;
        await using (var context = NewContext(owner.CompanyId))
        {
            account = Account.Create(owner.CompanyId, "1000", "Caja", AccountNature.Debit, AccountType.Asset, null, true);
            context.Accounts.Add(account);
            await context.SaveChangesAsync();
        }

        var response = await client.SendAsync(
            Get($"/api/companies/{other.CompanyPublicId}/accounts/{account.PublicId}", other.Jwt));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
