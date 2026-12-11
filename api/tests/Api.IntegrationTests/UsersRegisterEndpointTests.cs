using System.Net;
using System.Net.Http.Json;
using Api.Controllers;
using Auth.Domain;
using Auth.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Api.IntegrationTests;

[Collection(ApiTestCollection.Name)]
public sealed class UsersRegisterEndpointTests
{
    private readonly ApiTestEnvironment _environment;

    public UsersRegisterEndpointTests(ApiTestEnvironment environment) => _environment = environment;

    [Fact]
    public async Task Register_ValidBody_Returns201WithOnlyGuidIds()
    {
        using var factory = new AuthApiFactory(_environment);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/users/register", new UsersController.RegisterBody(
            "new-owner@acme.test", "s3cret-password", "Acme", "Acme MX", "MX"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<UsersController.RegisterResponse>();
        Assert.NotNull(body);
        Assert.NotEqual(Guid.Empty, body!.OwnerPublicId);
        Assert.NotEqual(Guid.Empty, body.TenantPublicId);
        Assert.NotEqual(Guid.Empty, body.CompanyPublicId);
        Assert.NotEqual(Guid.Empty, body.MembershipPublicId);

        var raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("\"id\"", raw, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("", "s3cret-password", "Acme", "Acme MX", "MX")]
    [InlineData("not-an-email", "s3cret-password", "Acme", "Acme MX", "MX")]
    [InlineData("valid@acme.test", "s3cret-password", "Acme", "Acme MX", "mx")]
    [InlineData("valid@acme.test", "s3cret-password", "Acme", "Acme MX", "MEX")]
    public async Task Register_InvalidBody_Returns400(
        string email, string password, string tenantName, string companyName, string countryCode)
    {
        using var factory = new AuthApiFactory(_environment);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/users/register", new UsersController.RegisterBody(
            email, password, tenantName, companyName, countryCode));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static UsersController.RegisterBody BodyFor(string email) =>
        new(email, "s3cret-password", "Acme", "Acme MX", "MX");

    private static HttpClient CreateHttpsClient(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    [Fact]
    public async Task Register_OpensSession_WithHttpOnlyCookie_AndMeAnswersWithTheNewUser()
    {
        using var factory = new AuthApiFactory(_environment);
        using var client = CreateHttpsClient(factory);

        var response = await client.PostAsJsonAsync("/api/users/register", BodyFor("enters-directly@acme.test"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("ae_access=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie.ToLowerInvariant());
        var raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("accessToken", raw, StringComparison.OrdinalIgnoreCase);
        var body = await response.Content.ReadFromJsonAsync<UsersController.RegisterResponse>();
        Assert.True(body!.SessionStarted);

        var me = await client.GetFromJsonAsync<AuthController.MeResponse>("/api/auth/me");
        Assert.Equal("enters-directly@acme.test", me!.Email);
        Assert.Single(me.Memberships);
    }

    [Fact]
    public async Task Register_FromDesktopClient_ReturnsAccessTokenInBody()
    {
        using var factory = new AuthApiFactory(_environment);
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/users/register")
        {
            Content = JsonContent.Create(BodyFor("desktop-register@acme.test")),
        };
        request.Headers.Add("X-Client", "desktop");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<UsersController.RegisterResponse>();
        Assert.False(string.IsNullOrWhiteSpace(body!.AccessToken));
    }

    [Fact]
    public async Task Register_WhenSessionCannotBeOpened_KeepsTheAccount_AndAnswers201WithoutCookie()
    {
        using var baseFactory = new AuthApiFactory(_environment);
        using var factory = baseFactory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped<ISessionStore, UnavailableSessionStore>()));
        using var client = CreateHttpsClient(factory);

        var response = await client.PostAsJsonAsync("/api/users/register", BodyFor("no-session@acme.test"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.False(response.Headers.TryGetValues("Set-Cookie", out var cookies)
            && cookies.Any(c => c.StartsWith("ae_access=", StringComparison.Ordinal)));
        var body = await response.Content.ReadFromJsonAsync<UsersController.RegisterResponse>();
        Assert.False(body!.SessionStarted);

        var again = await client.PostAsJsonAsync("/api/users/register", BodyFor("no-session@acme.test"));
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    private sealed class UnavailableSessionStore : ISessionStore
    {
        public Task<UserSession> CreateAsync(long userId, string ip, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Almacén de sesiones no disponible (prueba).");

        public Task<UserSession?> FindAsync(long userId, Guid sessionId, CancellationToken cancellationToken) =>
            Task.FromResult<UserSession?>(null);

        public Task TouchAsync(long userId, Guid sessionId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task RevokeAsync(long userId, Guid sessionId, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
