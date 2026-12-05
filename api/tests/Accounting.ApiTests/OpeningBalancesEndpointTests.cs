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
public sealed class OpeningBalancesEndpointTests : IClassFixture<AccountingApiFactory>
{
    private readonly AccountingApiFactory _factory;
    private readonly AccountingApiTestEnvironment _environment;

    public OpeningBalancesEndpointTests(AccountingApiTestEnvironment environment)
    {
        _environment = environment;
        _factory = new AccountingApiFactory(environment);
    }

    private sealed record Fixture(string CompanyPublicId, string Jwt, long CompanyId, long UserId);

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
        var email = $"opening-{suffix}@acme.test";
        var user = await scope.ServiceProvider.GetRequiredService<RegisterUserService>()
            .RegisterAsync(new RegisterUserRequest(email, "s3cret-password"), CancellationToken.None);

        var company = await scope.ServiceProvider.GetRequiredService<CreateTenantWithFirstCompanyService>()
            .CreateAsync(new CreateTenantWithFirstCompanyRequest($"Acme {suffix}", $"Acme Co {suffix}", "CO", user.Id), CancellationToken.None);

        var login = await client.PostAsJsonAsync("/api/auth/login", new AuthController.LoginBody(email, "s3cret-password"));
        login.EnsureSuccessStatusCode();
        var loginBody = await login.Content.ReadFromJsonAsync<AuthController.LoginResponse>();

        return new Fixture(company.CompanyPublicId.ToString(), loginBody!.AccessToken, company.CompanyId, user.Id);
    }

    private static HttpRequestMessage Get(string path, string jwt)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return request;
    }

    private static HttpRequestMessage Post(string path, string jwt, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return request;
    }

    private sealed record Refs(Guid PeriodPublicId, Guid AccountPublicId, Guid GroupingAccountPublicId);

    private async Task<Refs> SeedRefsAsync(HttpClient client, Fixture fixture, bool closePeriod = false)
    {
        var basePath = $"/api/companies/{fixture.CompanyPublicId}";
        var period = await (await client.SendAsync(Post($"{basePath}/accounting-periods", fixture.Jwt,
            new { name = "Enero 2027", startDate = "2027-01-01", endDate = "2027-01-31" })))
            .Content.ReadFromJsonAsync<AccountingPeriodDto>();
        var grouping = await (await client.SendAsync(Post($"{basePath}/accounts", fixture.Jwt,
            new { code = "11", name = "Disponible", nature = "Debit", type = "Asset", allowsPosting = false })))
            .Content.ReadFromJsonAsync<AccountDto>();
        var account = await (await client.SendAsync(Post($"{basePath}/accounts", fixture.Jwt,
            new { code = "1105", name = "Caja", nature = "Debit", type = "Asset", parentPublicId = grouping!.PublicId, allowsPosting = true })))
            .Content.ReadFromJsonAsync<AccountDto>();

        await using (var context = NewContext(fixture.CompanyId))
        {
            if (!await context.Currencies.AnyAsync(c => c.Code == "COP"))
            {
                context.Currencies.Add(Currency.Create("COP", "Peso colombiano", 2));
                await context.SaveChangesAsync();
            }
        }

        if (closePeriod)
        {
            var close = await client.SendAsync(Post($"{basePath}/accounting-periods/{period!.PublicId}/closure", fixture.Jwt, new { }));
            close.EnsureSuccessStatusCode();
        }

        return new Refs(period!.PublicId, account!.PublicId, grouping.PublicId);
    }

    private static object Body(Guid period, Guid account, decimal debit = 1500.50m, decimal credit = 0m, string currency = "COP") =>
        new { accountingPeriodPublicId = period, accountPublicId = account, currencyCode = currency, debitAmount = debit, creditAmount = credit };

    [Fact]
    public async Task Post_AsAdmin_Returns201ListedByPeriodAndAudited()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "ok");
        var refs = await SeedRefsAsync(client, fixture);

        var response = await client.SendAsync(Post(
            $"/api/companies/{fixture.CompanyPublicId}/opening-balances", fixture.Jwt, Body(refs.PeriodPublicId, refs.AccountPublicId)));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<OpeningBalanceDto>();
        Assert.Equal(1500.50m, created!.DebitAmount);
        Assert.Equal("1105", created.AccountCode);

        var list = await client.SendAsync(Get(
            $"/api/companies/{fixture.CompanyPublicId}/opening-balances?period={refs.PeriodPublicId}", fixture.Jwt));
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var page = await list.Content.ReadFromJsonAsync<PagedResult<OpeningBalanceDto>>();
        var item = Assert.Single(page!.Items);
        Assert.Equal(refs.AccountPublicId, item.AccountPublicId);
        Assert.Equal("COP", item.CurrencyCode);

        var audit = await client.SendAsync(Get(
            $"/api/companies/{fixture.CompanyPublicId}/audit-trail?operation=OpeningBalanceCreated", fixture.Jwt));
        var auditEntry = Assert.Single((await audit.Content.ReadFromJsonAsync<PagedResult<AuditTrailEntryDto>>())!.Items);
        Assert.Equal(refs.AccountPublicId, auditEntry.AccountPublicId);
        Assert.Equal(refs.PeriodPublicId, auditEntry.AccountingPeriodPublicId);

        var balance = await client.SendAsync(Get(
            $"/api/companies/{fixture.CompanyPublicId}/accounting-periods/{refs.PeriodPublicId}/accounts/{refs.AccountPublicId}/balance-snapshot",
            fixture.Jwt));
        var balanceDto = await balance.Content.ReadFromJsonAsync<AccountBalanceSnapshotDto>();
        Assert.Equal(1500.50m, balanceDto!.OpeningDebit);
        Assert.Equal(0m, balanceDto.DebitTotal);
    }

    [Fact]
    public async Task Post_SecondBalanceForSameAccountAndPeriod_Returns409()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "dup");
        var refs = await SeedRefsAsync(client, fixture);
        var path = $"/api/companies/{fixture.CompanyPublicId}/opening-balances";

        await client.SendAsync(Post(path, fixture.Jwt, Body(refs.PeriodPublicId, refs.AccountPublicId)));
        var response = await client.SendAsync(Post(path, fixture.Jwt, Body(refs.PeriodPublicId, refs.AccountPublicId, 0m, 10m)));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Saldo inicial duplicado", (await response.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>())!.Title);
    }

    [Fact]
    public async Task Post_InClosedPeriod_Returns409()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "closed");
        var refs = await SeedRefsAsync(client, fixture, closePeriod: true);

        var response = await client.SendAsync(Post(
            $"/api/companies/{fixture.CompanyPublicId}/opening-balances", fixture.Jwt, Body(refs.PeriodPublicId, refs.AccountPublicId)));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Período contable cerrado", (await response.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>())!.Title);
    }

    [Fact]
    public async Task Post_GroupingAccount_Returns422()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "grouping");
        var refs = await SeedRefsAsync(client, fixture);

        var response = await client.SendAsync(Post(
            $"/api/companies/{fixture.CompanyPublicId}/opening-balances", fixture.Jwt, Body(refs.PeriodPublicId, refs.GroupingAccountPublicId)));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Post_AccountFromAnotherCompany_Returns404()
    {
        using var client = _factory.CreateClient();
        var owner = await SeedAsync(client, "iso-owner");
        var other = await SeedAsync(client, "iso-other");
        var ownerRefs = await SeedRefsAsync(client, owner);
        var otherRefs = await SeedRefsAsync(client, other);

        var response = await client.SendAsync(Post(
            $"/api/companies/{other.CompanyPublicId}/opening-balances", other.Jwt, Body(otherRefs.PeriodPublicId, ownerRefs.AccountPublicId)));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Cuenta no encontrada", (await response.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>())!.Title);
    }

    [Fact]
    public async Task Post_BothDebitAndCredit_Returns400()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "both");
        var refs = await SeedRefsAsync(client, fixture);

        var response = await client.SendAsync(Post(
            $"/api/companies/{fixture.CompanyPublicId}/opening-balances", fixture.Jwt, Body(refs.PeriodPublicId, refs.AccountPublicId, 10m, 10m)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Get_UnknownPeriod_Returns404()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "get-404");

        var response = await client.SendAsync(Get(
            $"/api/companies/{fixture.CompanyPublicId}/opening-balances?period={Guid.NewGuid()}", fixture.Jwt));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Post_AsAccountant_Returns403()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "accountant");
        var refs = await SeedRefsAsync(client, fixture);

        const string accountantEmail = "opening-member-accountant@acme.test";
        using (var scope = _factory.Services.CreateScope())
        {
            var member = await scope.ServiceProvider.GetRequiredService<RegisterUserService>()
                .RegisterAsync(new RegisterUserRequest(accountantEmail, "s3cret-password"), CancellationToken.None);
            await scope.ServiceProvider.GetRequiredService<AddMembershipService>().AddAsync(
                new AddMembershipRequest(fixture.UserId, member.Id, fixture.CompanyId, Companies.Domain.Enums.CompanyMembershipRole.Accountant),
                CancellationToken.None);
        }

        var login = await client.PostAsJsonAsync("/api/auth/login", new AuthController.LoginBody(accountantEmail, "s3cret-password"));
        login.EnsureSuccessStatusCode();
        var accountantJwt = (await login.Content.ReadFromJsonAsync<AuthController.LoginResponse>())!.AccessToken;

        var response = await client.SendAsync(Post(
            $"/api/companies/{fixture.CompanyPublicId}/opening-balances", accountantJwt, Body(refs.PeriodPublicId, refs.AccountPublicId)));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
