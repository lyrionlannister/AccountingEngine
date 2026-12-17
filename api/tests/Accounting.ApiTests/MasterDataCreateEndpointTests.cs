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
public sealed class MasterDataCreateEndpointTests : IClassFixture<AccountingApiFactory>
{
    private readonly AccountingApiFactory _factory;
    private readonly AccountingApiTestEnvironment _environment;

    public MasterDataCreateEndpointTests(AccountingApiTestEnvironment environment)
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
        var email = $"masterdata-create-{suffix}@acme.test";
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

    private static object BodyFor(string resource, string code) => resource == "voucher-types"
        ? new { code, name = "Egresos", numberingMode = "Manual" }
        : new { code, name = "Registro de prueba" };

    public sealed record CreatedMasterData(Guid PublicId, string Code, string Name, bool IsActive);

    [Theory]
    [InlineData("cost-centers", "CostCenterCreated")]
    [InlineData("parties", "PartyCreated")]
    [InlineData("voucher-types", "VoucherTypeCreated")]
    public async Task Post_AsAdmin_Returns201VisibleInGetAndAudited(string resource, string operation)
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, $"ok-{resource}");

        var response = await client.SendAsync(Post($"/api/companies/{fixture.CompanyPublicId}/{resource}", fixture.Jwt, BodyFor(resource, "X1")));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        var created = await response.Content.ReadFromJsonAsync<CreatedMasterData>();
        Assert.Equal("X1", created!.Code);
        Assert.True(created.IsActive);

        var detail = await client.SendAsync(Get($"/api/companies/{fixture.CompanyPublicId}/{resource}/{created.PublicId}", fixture.Jwt));
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);

        var audit = await client.SendAsync(Get($"/api/companies/{fixture.CompanyPublicId}/audit-trail?operation={operation}", fixture.Jwt));
        var auditBody = await audit.Content.ReadFromJsonAsync<PagedResult<AuditTrailEntryDto>>();
        var entry = Assert.Single(auditBody!.Items);
        var referenced = resource switch
        {
            "cost-centers" => entry.CostCenterPublicId,
            "parties" => entry.PartyPublicId,
            _ => entry.VoucherTypePublicId
        };
        Assert.Equal(created.PublicId, referenced);
    }

    [Theory]
    [InlineData("cost-centers", "Código de centro de costo duplicado")]
    [InlineData("parties", "Código de tercero duplicado")]
    [InlineData("voucher-types", "Código de tipo de comprobante duplicado")]
    public async Task Post_WithDuplicateCode_Returns409InSpanish(string resource, string title)
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, $"dup-{resource}");

        var first = await client.SendAsync(Post($"/api/companies/{fixture.CompanyPublicId}/{resource}", fixture.Jwt, BodyFor(resource, "X1")));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var second = await client.SendAsync(Post($"/api/companies/{fixture.CompanyPublicId}/{resource}", fixture.Jwt, BodyFor(resource, "X1")));

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var problem = await second.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>();
        Assert.Equal(title, problem!.Title);
    }

    [Theory]
    [InlineData("cost-centers")]
    [InlineData("parties")]
    [InlineData("voucher-types")]
    public async Task Post_InCompanyWithoutMembership_Returns404(string resource)
    {
        using var client = _factory.CreateClient();
        var owner = await SeedAsync(client, $"iso-owner-{resource}");
        var other = await SeedAsync(client, $"iso-other-{resource}");

        var response = await client.SendAsync(Post($"/api/companies/{owner.CompanyPublicId}/{resource}", other.Jwt, BodyFor(resource, "X1")));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("cost-centers")]
    [InlineData("parties")]
    [InlineData("voucher-types")]
    public async Task Post_AsAccountant_Returns403(string resource)
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, $"accountant-{resource}");

        var accountantEmail = $"masterdata-create-member-{resource}@acme.test";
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

        var response = await client.SendAsync(Post($"/api/companies/{fixture.CompanyPublicId}/{resource}", accountantJwt, BodyFor(resource, "X1")));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task PostVoucherType_WithoutNumberingMode_Returns400()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "voucher-no-mode");

        var response = await client.SendAsync(Post(
            $"/api/companies/{fixture.CompanyPublicId}/voucher-types", fixture.Jwt, new { code = "EGR", name = "Egresos" }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
