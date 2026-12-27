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
        var email = $"accounts-{suffix}@acme.test";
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

    private static HttpRequestMessage Post(string path, string jwt, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return request;
    }

    private static object NewAccountBody(string code, Guid? parentPublicId = null) => new
    {
        code,
        name = "Caja general",
        nature = "Debit",
        type = "Asset",
        parentPublicId,
        allowsPosting = true,
        requiresCostCenter = true,
        requiresParty = false
    };

    [Fact]
    public async Task PostAccount_AsAdmin_Returns201AndIsVisibleInGet()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "post-ok");

        var parentResponse = await client.SendAsync(Post(
            $"/api/companies/{fixture.CompanyPublicId}/accounts", fixture.Jwt,
            new { code = "11", name = "Disponible", nature = "Debit", type = "Asset", allowsPosting = false }));
        Assert.Equal(HttpStatusCode.Created, parentResponse.StatusCode);
        var parent = await parentResponse.Content.ReadFromJsonAsync<AccountDto>();

        var response = await client.SendAsync(Post(
            $"/api/companies/{fixture.CompanyPublicId}/accounts", fixture.Jwt, NewAccountBody("1105", parent!.PublicId)));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<AccountDto>();
        Assert.NotEqual(Guid.Empty, created!.PublicId);
        Assert.Equal(parent.PublicId, created.ParentPublicId);
        Assert.True(created.RequiresCostCenter);
        Assert.NotNull(response.Headers.Location);

        var detail = await client.SendAsync(
            Get($"/api/companies/{fixture.CompanyPublicId}/accounts/{created.PublicId}", fixture.Jwt));
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        var detailDto = await detail.Content.ReadFromJsonAsync<AccountDto>();
        Assert.Equal("1105", detailDto!.Code);
        Assert.Equal("Debit", detailDto.Nature);
        Assert.Equal(parent.PublicId, detailDto.ParentPublicId);
    }

    [Fact]
    public async Task PostAccount_WithDuplicateCode_Returns409InSpanish()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "post-dup");

        var first = await client.SendAsync(Post($"/api/companies/{fixture.CompanyPublicId}/accounts", fixture.Jwt, NewAccountBody("1105")));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var second = await client.SendAsync(Post($"/api/companies/{fixture.CompanyPublicId}/accounts", fixture.Jwt, NewAccountBody("1105")));

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var problem = await second.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>();
        Assert.Equal("Código de cuenta duplicado", problem!.Title);
    }

    [Fact]
    public async Task PostAccount_WithParentFromAnotherCompany_Returns404()
    {
        using var client = _factory.CreateClient();
        var owner = await SeedAsync(client, "post-parent-owner");
        var other = await SeedAsync(client, "post-parent-other");

        var ownerParent = await client.SendAsync(Post(
            $"/api/companies/{owner.CompanyPublicId}/accounts", owner.Jwt,
            new { code = "11", name = "Disponible", nature = "Debit", type = "Asset", allowsPosting = false }));
        var ownerParentDto = await ownerParent.Content.ReadFromJsonAsync<AccountDto>();

        var response = await client.SendAsync(Post(
            $"/api/companies/{other.CompanyPublicId}/accounts", other.Jwt, NewAccountBody("1105", ownerParentDto!.PublicId)));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>();
        Assert.Equal("Cuenta padre no encontrada", problem!.Title);
    }

    [Fact]
    public async Task PostAccount_InCompanyWithoutMembership_Returns404()
    {
        using var client = _factory.CreateClient();
        var owner = await SeedAsync(client, "post-iso-owner");
        var other = await SeedAsync(client, "post-iso-other");

        var response = await client.SendAsync(Post($"/api/companies/{owner.CompanyPublicId}/accounts", other.Jwt, NewAccountBody("1105")));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        await using var context = NewContext(owner.CompanyId);
        Assert.False(await context.Accounts.AnyAsync(a => a.Code == "1105"));
    }

    [Fact]
    public async Task PostAccount_AsAccountant_Returns403()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "post-accountant");

        const string accountantEmail = "accounts-post-accountant-member@acme.test";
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

        var response = await client.SendAsync(Post($"/api/companies/{fixture.CompanyPublicId}/accounts", accountantJwt, NewAccountBody("1105")));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData(null, "Debit")]
    [InlineData("1105", "NoExiste")]
    public async Task PostAccount_WithInvalidBody_Returns400(string? code, string nature)
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, $"post-invalid-{nature}");

        var response = await client.SendAsync(Post(
            $"/api/companies/{fixture.CompanyPublicId}/accounts", fixture.Jwt,
            new { code, name = "Caja", nature, type = "Asset", allowsPosting = true }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostAccount_WithPostingParent_Returns422()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "post-posting-parent");

        var parentResponse = await client.SendAsync(Post($"/api/companies/{fixture.CompanyPublicId}/accounts", fixture.Jwt, NewAccountBody("1105")));
        var parent = await parentResponse.Content.ReadFromJsonAsync<AccountDto>();

        var response = await client.SendAsync(Post(
            $"/api/companies/{fixture.CompanyPublicId}/accounts", fixture.Jwt, NewAccountBody("110501", parent!.PublicId)));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>();
        Assert.Equal("La cuenta padre admite movimientos", problem!.Title);
    }

    [Fact]
    public async Task PostAccount_IsRecordedInAuditTrail()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "post-audit");

        var response = await client.SendAsync(Post($"/api/companies/{fixture.CompanyPublicId}/accounts", fixture.Jwt, NewAccountBody("1105")));
        var created = await response.Content.ReadFromJsonAsync<AccountDto>();

        var audit = await client.SendAsync(Get(
            $"/api/companies/{fixture.CompanyPublicId}/audit-trail?operation=AccountCreated", fixture.Jwt));
        Assert.Equal(HttpStatusCode.OK, audit.StatusCode);
        var body = await audit.Content.ReadFromJsonAsync<PagedResult<AuditTrailEntryDto>>();
        var entry = Assert.Single(body!.Items);
        Assert.Equal("AccountCreated", entry.Operation);
        Assert.Equal(created!.PublicId, entry.AccountPublicId);
        Assert.Equal(fixture.UserId.ToString(), entry.Actor);
    }
}
