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
public sealed class AccountingPeriodCreateEndpointTests : IClassFixture<AccountingApiFactory>
{
    private readonly AccountingApiFactory _factory;
    private readonly AccountingApiTestEnvironment _environment;

    public AccountingPeriodCreateEndpointTests(AccountingApiTestEnvironment environment)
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
        var email = $"period-create-{suffix}@acme.test";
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

    private static object PeriodBody(string name, string start, string end) => new { name, startDate = start, endDate = end };

    private string PeriodsPath(Fixture fixture) => $"/api/companies/{fixture.CompanyPublicId}/accounting-periods";

    [Fact]
    public async Task Post_AsAdmin_Returns201VisibleInGetAndAudited()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "ok");

        var response = await client.SendAsync(Post(PeriodsPath(fixture), fixture.Jwt, PeriodBody("Enero 2027", "2027-01-01", "2027-01-31")));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        var created = await response.Content.ReadFromJsonAsync<AccountingPeriodDto>();
        Assert.Equal("Open", created!.Status);
        Assert.Equal(new DateOnly(2027, 1, 31), created.EndDate);

        var detail = await client.SendAsync(Get($"{PeriodsPath(fixture)}/{created.PublicId}", fixture.Jwt));
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);

        var audit = await client.SendAsync(Get($"/api/companies/{fixture.CompanyPublicId}/audit-trail?operation=AccountingPeriodCreated", fixture.Jwt));
        var auditBody = await audit.Content.ReadFromJsonAsync<PagedResult<AuditTrailEntryDto>>();
        Assert.Equal(created.PublicId, Assert.Single(auditBody!.Items).AccountingPeriodPublicId);
    }

    [Fact]
    public async Task Post_OverlappingPeriod_Returns409InSpanish()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "overlap");

        await client.SendAsync(Post(PeriodsPath(fixture), fixture.Jwt, PeriodBody("Enero 2027", "2027-01-01", "2027-01-31")));
        var response = await client.SendAsync(Post(PeriodsPath(fixture), fixture.Jwt, PeriodBody("Quincena", "2027-01-16", "2027-02-15")));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>();
        Assert.Equal("Período solapado", problem!.Title);
    }

    [Fact]
    public async Task Post_DuplicateName_Returns409InSpanish()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "dup-name");

        await client.SendAsync(Post(PeriodsPath(fixture), fixture.Jwt, PeriodBody("Enero 2027", "2027-01-01", "2027-01-31")));
        var response = await client.SendAsync(Post(PeriodsPath(fixture), fixture.Jwt, PeriodBody("Enero 2027", "2027-03-01", "2027-03-31")));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>();
        Assert.Equal("Nombre de período duplicado", problem!.Title);
    }

    [Fact]
    public async Task Post_EndBeforeStart_Returns400()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "bad-range");

        var response = await client.SendAsync(Post(PeriodsPath(fixture), fixture.Jwt, PeriodBody("Mal", "2027-02-01", "2027-01-01")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Post_InCompanyWithoutMembership_Returns404()
    {
        using var client = _factory.CreateClient();
        var owner = await SeedAsync(client, "iso-owner");
        var other = await SeedAsync(client, "iso-other");

        var response = await client.SendAsync(Post(PeriodsPath(owner), other.Jwt, PeriodBody("Enero 2027", "2027-01-01", "2027-01-31")));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Post_AsAccountant_Returns403()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "accountant");

        const string accountantEmail = "period-create-member-accountant@acme.test";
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

        var response = await client.SendAsync(Post(PeriodsPath(fixture), accountantJwt, PeriodBody("Enero 2027", "2027-01-01", "2027-01-31")));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
