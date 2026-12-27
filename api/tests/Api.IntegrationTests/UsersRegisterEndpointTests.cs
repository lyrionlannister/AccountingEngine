using System.Net;
using System.Net.Http.Json;
using Api.Controllers;

namespace Api.IntegrationTests;

[Collection(ApiTestCollection.Name)]
public sealed class UsersRegisterEndpointTests
{
    private readonly ApiTestEnvironment _environment;

    public UsersRegisterEndpointTests(ApiTestEnvironment environment) => _environment = environment;

    [Fact]
    public async Task Register_ValidBody_Returns202NeutralMessage()
    {
        using var factory = new AuthApiFactory(_environment);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/users/register", new UsersController.RegisterBody(
            "new-owner@acme.test", "s3cret-password", "Acme", "Acme MX", "MX"));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<UsersController.RegisterResponse>();
        Assert.NotNull(body);
        Assert.False(string.IsNullOrWhiteSpace(body!.Message));
    }

    [Theory]
    [InlineData("", "s3cret-password", "Acme", "Acme MX", "MX")]
    [InlineData("not-an-email", "s3cret-password", "Acme", "Acme MX", "MX")]
    [InlineData("valid@acme.test", "s3cret-password", "Acme", "Acme MX", "")]
    [InlineData("valid@acme.test", "corta", "Acme", "Acme MX", "MX")]
    public async Task Register_InvalidBody_Returns400(
        string email, string password, string tenantName, string companyName, string countryCode)
    {
        using var factory = new AuthApiFactory(_environment);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/users/register", new UsersController.RegisterBody(
            email, password, tenantName, companyName, countryCode));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Register_UnsupportedCountry_Returns422WhetherOrNotTheEmailExists()
    {
        using var factory = new AuthApiFactory(_environment);
        using var client = factory.CreateClient();
        UsersController.RegisterBody Body(string email, string country) =>
            new(email, "s3cret-password", "Acme", "Acme", country);
        (await client.PostAsJsonAsync("/api/users/register", Body("country-taken@acme.test", " mx "))).EnsureSuccessStatusCode();

        var taken = await client.PostAsJsonAsync("/api/users/register", Body("country-taken@acme.test", "US"));
        var free = await client.PostAsJsonAsync("/api/users/register", Body("country-free@acme.test", "US"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, taken.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, free.StatusCode);
    }
}
