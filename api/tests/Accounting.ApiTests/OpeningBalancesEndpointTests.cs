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
        public string CountryCode => "CO";
        public string BaseCurrencyCode => "COP";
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

    private sealed record Refs(Guid PeriodPublicId, Guid AccountPublicId, Guid CapitalPublicId, Guid GroupingAccountPublicId);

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
        var capital = await (await client.SendAsync(Post($"{basePath}/accounts", fixture.Jwt,
            new { code = "3105", name = "Capital social", nature = "Credit", type = "Equity", allowsPosting = true })))
            .Content.ReadFromJsonAsync<AccountDto>();

        if (closePeriod)
        {
            var close = await client.SendAsync(Post($"{basePath}/accounting-periods/{period!.PublicId}/closure", fixture.Jwt, new { }));
            close.EnsureSuccessStatusCode();
        }

        return new Refs(period!.PublicId, account!.PublicId, capital!.PublicId, grouping.PublicId);
    }

    private static object Line(Guid account, decimal debit, decimal credit) =>
        new { accountPublicId = account, debitAmount = debit, creditAmount = credit };

    private static object Body(Guid period, params object[] lines) =>
        new { accountingPeriodPublicId = period, currencyCode = "COP", lines };

    private static object Balanced(Refs refs, decimal amount = 1500.50m) =>
        Body(refs.PeriodPublicId, Line(refs.AccountPublicId, amount, 0m), Line(refs.CapitalPublicId, 0m, amount));

    private static async Task<string?> TitleAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>())!.Title;

    [Fact]
    public async Task Post_BalancedOpening_Returns201ListedAuditedAndInTheBalance()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "ok");
        var refs = await SeedRefsAsync(client, fixture);

        var response = await client.SendAsync(Post(
            $"/api/companies/{fixture.CompanyPublicId}/opening-balances", fixture.Jwt, Balanced(refs)));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<List<OpeningBalanceDto>>();
        Assert.Equal(2, created!.Count);
        Assert.Contains(created, c => c.AccountCode == "1105" && c.DebitAmount == 1500.50m);

        var list = await client.SendAsync(Get(
            $"/api/companies/{fixture.CompanyPublicId}/opening-balances?period={refs.PeriodPublicId}", fixture.Jwt));
        var page = await list.Content.ReadFromJsonAsync<PagedResult<OpeningBalanceDto>>();
        Assert.Equal(2, page!.TotalItems);
        Assert.All(page.Items, i => Assert.Equal("COP", i.CurrencyCode));

        var audit = await client.SendAsync(Get(
            $"/api/companies/{fixture.CompanyPublicId}/audit-trail?operation=OpeningBalanceCreated", fixture.Jwt));
        var auditEntries = (await audit.Content.ReadFromJsonAsync<PagedResult<AuditTrailEntryDto>>())!.Items;
        Assert.Equal(2, auditEntries.Count);
        Assert.Contains(auditEntries, a => a.AccountPublicId == refs.AccountPublicId && a.AccountingPeriodPublicId == refs.PeriodPublicId);

        var balance = await client.SendAsync(Get(
            $"/api/companies/{fixture.CompanyPublicId}/trial-balance?period={refs.PeriodPublicId}", fixture.Jwt));
        var trialBalance = await balance.Content.ReadFromJsonAsync<TrialBalanceResult>();
        Assert.Equal(new TrialBalanceTotalsDto(1500.50m, 1500.50m, 0m, 0m, "COP"), trialBalance!.Totals);
    }

    [Fact]
    public async Task Post_UnbalancedOpening_Returns422AndSavesNothing()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "unbalanced");
        var refs = await SeedRefsAsync(client, fixture);

        var response = await client.SendAsync(Post($"/api/companies/{fixture.CompanyPublicId}/opening-balances", fixture.Jwt,
            Body(refs.PeriodPublicId, Line(refs.AccountPublicId, 100m, 0m), Line(refs.CapitalPublicId, 0m, 90m))));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("Apertura desbalanceada", await TitleAsync(response));
        var list = await client.SendAsync(Get(
            $"/api/companies/{fixture.CompanyPublicId}/opening-balances?period={refs.PeriodPublicId}", fixture.Jwt));
        Assert.Equal(0, (await list.Content.ReadFromJsonAsync<PagedResult<OpeningBalanceDto>>())!.TotalItems);
    }

    [Fact]
    public async Task Post_SecondOpening_Returns409()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "dup");
        var refs = await SeedRefsAsync(client, fixture);
        var path = $"/api/companies/{fixture.CompanyPublicId}/opening-balances";

        (await client.SendAsync(Post(path, fixture.Jwt, Balanced(refs)))).EnsureSuccessStatusCode();
        var response = await client.SendAsync(Post(path, fixture.Jwt, Balanced(refs, 10m)));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Apertura ya cargada", await TitleAsync(response));
    }

    [Fact]
    public async Task Post_InClosedPeriod_Returns409()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "closed");
        var refs = await SeedRefsAsync(client, fixture, closePeriod: true);

        var response = await client.SendAsync(Post(
            $"/api/companies/{fixture.CompanyPublicId}/opening-balances", fixture.Jwt, Balanced(refs)));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Período contable cerrado", await TitleAsync(response));
    }

    [Fact]
    public async Task Post_GroupingAccount_Returns422()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "grouping");
        var refs = await SeedRefsAsync(client, fixture);

        var response = await client.SendAsync(Post($"/api/companies/{fixture.CompanyPublicId}/opening-balances", fixture.Jwt,
            Body(refs.PeriodPublicId, Line(refs.GroupingAccountPublicId, 10m, 0m), Line(refs.CapitalPublicId, 0m, 10m))));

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

        var response = await client.SendAsync(Post($"/api/companies/{other.CompanyPublicId}/opening-balances", other.Jwt,
            Body(otherRefs.PeriodPublicId, Line(ownerRefs.AccountPublicId, 10m, 0m), Line(otherRefs.CapitalPublicId, 0m, 10m))));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Cuenta no encontrada", await TitleAsync(response));
    }

    [Fact]
    public async Task Post_LineWithBothDebitAndCredit_Returns400()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "both");
        var refs = await SeedRefsAsync(client, fixture);

        var response = await client.SendAsync(Post($"/api/companies/{fixture.CompanyPublicId}/opening-balances", fixture.Jwt,
            Body(refs.PeriodPublicId, Line(refs.AccountPublicId, 10m, 10m), Line(refs.CapitalPublicId, 0m, 0m))));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Post_RepeatedAccount_Returns400()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "repeated");
        var refs = await SeedRefsAsync(client, fixture);

        var response = await client.SendAsync(Post($"/api/companies/{fixture.CompanyPublicId}/opening-balances", fixture.Jwt,
            Body(refs.PeriodPublicId, Line(refs.AccountPublicId, 10m, 0m), Line(refs.AccountPublicId, 0m, 10m))));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Post_WithoutLines_Returns400()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "nolines");
        var refs = await SeedRefsAsync(client, fixture);

        var response = await client.SendAsync(Post(
            $"/api/companies/{fixture.CompanyPublicId}/opening-balances", fixture.Jwt, Body(refs.PeriodPublicId)));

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
            $"/api/companies/{fixture.CompanyPublicId}/opening-balances", accountantJwt, Balanced(refs)));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
