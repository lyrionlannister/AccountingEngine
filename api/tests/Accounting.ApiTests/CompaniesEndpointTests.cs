using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Accounting.Domain.Enums;
using Accounting.Persistence;
using Api.Contracts;
using Api.Controllers;
using Companies.DTOs;
using Companies.Services;
using Microsoft.Extensions.DependencyInjection;
using Users.DTOs;
using Users.Services;

namespace Accounting.ApiTests;

[Collection(AccountingApiTestCollection.Name)]
public sealed class CompaniesEndpointTests : IClassFixture<AccountingApiFactory>
{
    private readonly AccountingApiFactory _factory;
    private readonly AccountingApiTestEnvironment _environment;

    public CompaniesEndpointTests(AccountingApiTestEnvironment environment)
    {
        _environment = environment;
        _factory = new AccountingApiFactory(environment);
    }

    private sealed record Fixture(string CompanyPublicId, string Jwt, long CompanyId);

    private async Task<Fixture> SeedAsync(HttpClient client, string suffix)
    {
        using var scope = _factory.Services.CreateScope();
        var email = $"companies-{suffix}@acme.test";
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
    public async Task GetMyCompanies_ReturnsActiveMembershipsForCurrentUser()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "mine");

        var response = await client.SendAsync(Get("/api/companies", fixture.Jwt));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<PagedResult<CompanyMembershipDto>>();
        Assert.Contains(body!.Items, m => m.CompanyPublicId.ToString() == fixture.CompanyPublicId && m.Role == "Admin"
            && m.CountryCode == "CO" && m.BaseCurrencyCode == "COP");
    }

    [Fact]
    public async Task GetCompanyByPublicId_WithMembership_ReturnsCompany()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "detail");

        var response = await client.SendAsync(Get($"/api/companies/{fixture.CompanyPublicId}", fixture.Jwt));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dto = await response.Content.ReadFromJsonAsync<CompanyDto>();
        Assert.Equal("CO", dto!.CountryCode);
        Assert.Equal("COP", dto.BaseCurrencyCode);
    }

    [Fact]
    public async Task GetCompanyByPublicId_WithoutMembership_Returns404()
    {
        using var client = _factory.CreateClient();
        var owner = await SeedAsync(client, "iso-owner");
        var other = await SeedAsync(client, "iso-other");

        var response = await client.SendAsync(Get($"/api/companies/{owner.CompanyPublicId}", other.Jwt));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
