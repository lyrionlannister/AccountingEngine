using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Accounting.DTOs;
using Api.Controllers;
using Companies.DTOs;
using Companies.Services;
using Microsoft.Extensions.DependencyInjection;
using Users.DTOs;
using Users.Services;

namespace Accounting.ApiTests;

/// <summary>Editar/desactivar maestros y PUC, checklist de cierre y renombre de empresa por HTTP.</summary>
[Collection(AccountingApiTestCollection.Name)]
public sealed class MasterDataUpdateEndpointTests : IClassFixture<AccountingApiFactory>
{
    private readonly AccountingApiFactory _factory;

    public MasterDataUpdateEndpointTests(AccountingApiTestEnvironment environment) =>
        _factory = new AccountingApiFactory(environment);

    private sealed record Fixture(string CompanyPublicId, string Jwt, long CompanyId, long UserId);

    private async Task<Fixture> SeedAsync(HttpClient client, string suffix)
    {
        using var scope = _factory.Services.CreateScope();
        var email = $"masterdata-update-{suffix}@acme.test";
        var user = await scope.ServiceProvider.GetRequiredService<RegisterUserService>()
            .RegisterAsync(new RegisterUserRequest(email, "s3cret-password"), CancellationToken.None);
        var company = await scope.ServiceProvider.GetRequiredService<CreateTenantWithFirstCompanyService>()
            .CreateAsync(new CreateTenantWithFirstCompanyRequest($"Acme {suffix}", $"Acme Co {suffix}", "CO", user.Id), CancellationToken.None);
        var login = await client.PostAsJsonAsync("/api/auth/login", new AuthController.LoginBody(email, "s3cret-password"));
        login.EnsureSuccessStatusCode();
        var loginBody = await login.Content.ReadFromJsonAsync<AuthController.LoginResponse>();
        return new Fixture(company.CompanyPublicId.ToString(), loginBody!.AccessToken!, company.CompanyId, user.Id);
    }

    private static HttpRequestMessage Send(HttpMethod method, string path, string jwt, object? body = null)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        return request;
    }

    private sealed record MasterData(Guid PublicId, string Code, string Name, bool IsActive);

    [Theory]
    [InlineData("cost-centers")]
    [InlineData("parties")]
    public async Task PutRename_Deactivate_Activate_AsAdmin(string resource)
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, $"ok-{resource}");
        var basePath = $"/api/companies/{fixture.CompanyPublicId}/{resource}";

        var created = await (await client.SendAsync(Send(HttpMethod.Post, basePath, fixture.Jwt,
            new { code = "X1", name = "Original" }))).Content.ReadFromJsonAsync<MasterData>();

        var renamed = await client.SendAsync(Send(HttpMethod.Put, $"{basePath}/{created!.PublicId}", fixture.Jwt,
            new { name = "Renombrado" }));
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        var renamedBody = await renamed.Content.ReadFromJsonAsync<MasterData>();
        Assert.Equal("Renombrado", renamedBody!.Name);
        Assert.Equal("X1", renamedBody.Code);

        var deactivated = await client.SendAsync(Send(HttpMethod.Post, $"{basePath}/{created.PublicId}/deactivation", fixture.Jwt));
        Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);
        Assert.False((await deactivated.Content.ReadFromJsonAsync<MasterData>())!.IsActive);

        var activated = await client.SendAsync(Send(HttpMethod.Post, $"{basePath}/{created.PublicId}/activation", fixture.Jwt));
        Assert.Equal(HttpStatusCode.OK, activated.StatusCode);
        Assert.True((await activated.Content.ReadFromJsonAsync<MasterData>())!.IsActive);
    }

    [Fact]
    public async Task Put_InCompanyWithoutMembership_Returns404()
    {
        using var client = _factory.CreateClient();
        var owner = await SeedAsync(client, "iso-owner");
        var other = await SeedAsync(client, "iso-other");

        var created = await (await client.SendAsync(Send(HttpMethod.Post,
            $"/api/companies/{owner.CompanyPublicId}/parties", owner.Jwt,
            new { code = "900123", name = "Proveedor" }))).Content.ReadFromJsonAsync<MasterData>();

        var response = await client.SendAsync(Send(HttpMethod.Put,
            $"/api/companies/{owner.CompanyPublicId}/parties/{created!.PublicId}", other.Jwt, new { name = "Ajeno" }));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task PutAccount_RenamesKeepingCode()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "account");
        var basePath = $"/api/companies/{fixture.CompanyPublicId}/accounts";

        var created = await (await client.SendAsync(Send(HttpMethod.Post, basePath, fixture.Jwt,
            new { code = "1105", name = "Caja", nature = "Debit", type = "Asset", parentPublicId = (Guid?)null, allowsPosting = true })))
            .Content.ReadFromJsonAsync<AccountDto>();

        var renamed = await client.SendAsync(Send(HttpMethod.Put, $"{basePath}/{created!.PublicId}", fixture.Jwt,
            new { name = "Caja general", nature = "Debit", type = "Asset", parentPublicId = (Guid?)null, allowsPosting = true, requiresCostCenter = false, requiresParty = true }));
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        var body = await renamed.Content.ReadFromJsonAsync<AccountDto>();
        Assert.Equal("Caja general", body!.Name);
        Assert.Equal("1105", body.Code);
        Assert.True(body.RequiresParty);
    }

    [Fact]
    public async Task CloseChecklist_ForOpenPeriodWithoutDrafts_CanClose()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "checklist");
        var periodsPath = $"/api/companies/{fixture.CompanyPublicId}/accounting-periods";

        var period = await (await client.SendAsync(Send(HttpMethod.Post, periodsPath, fixture.Jwt,
            new { name = "2027-01", startDate = "2027-01-01", endDate = "2027-01-31" })))
            .Content.ReadFromJsonAsync<AccountingPeriodDto>();

        var response = await client.SendAsync(Send(HttpMethod.Get, $"{periodsPath}/{period!.PublicId}/close-checklist", fixture.Jwt));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var checklist = await response.Content.ReadFromJsonAsync<PeriodCloseChecklistDto>();
        Assert.True(checklist!.CanClose);
        Assert.All(checklist.Items, i => Assert.NotEqual("Blocking", i.Status));
    }

    [Fact]
    public async Task PutCompany_RenamesAsAdmin()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "rename-company");

        var response = await client.SendAsync(Send(HttpMethod.Put,
            $"/api/companies/{fixture.CompanyPublicId}", fixture.Jwt, new { name = "Acme Colombia S.A.S." }));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<CompanyDto>();
        Assert.Equal("Acme Colombia S.A.S.", body!.Name);
        Assert.Equal("CO", body.CountryCode);
        Assert.Equal("COP", body.BaseCurrencyCode);
    }
}
