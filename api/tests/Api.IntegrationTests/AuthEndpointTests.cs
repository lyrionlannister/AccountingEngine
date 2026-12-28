using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using Api.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Users.DTOs;
using Users.Services;

namespace Api.IntegrationTests;

[Collection(ApiTestCollection.Name)]
public sealed class AuthEndpointTests : IClassFixture<AuthApiFactory>
{
    private readonly AuthApiFactory _factory;

    public AuthEndpointTests(ApiTestEnvironment environment) => _factory = new AuthApiFactory(environment);

    private async Task RegisterUserAsync(string email, string password)
    {
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<RegisterUserService>()
            .RegisterAsync(new RegisterUserRequest(email, password), CancellationToken.None);
    }

    private static HttpRequestMessage LoginRequestFrom(string email, string password, string? ip = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new AuthController.LoginBody(email, password))
        };
        if (ip is not null)
            request.Headers.Add(AuthApiFactory.TestRemoteIpHeader, ip);
        return request;
    }

    [Fact]
    public async Task Login_FromDifferentIpThanAnActiveSession_Returns409WithSpanishMessage()
    {
        const string email = "ip-conflict@acme.test";
        await RegisterUserAsync(email, "s3cret-password");
        using var client = _factory.CreateClient();

        var first = await client.SendAsync(LoginRequestFrom(email, "s3cret-password", "203.0.113.10"));
        first.EnsureSuccessStatusCode();

        var conflict = await client.SendAsync(LoginRequestFrom(email, "s3cret-password", "198.51.100.20"));

        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        var problem = await conflict.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal("Ya existe una sesión activa", problem!.Title);
        Assert.Equal(
            "Ya existe una sesión activa. Cierra sesión en tu otro dispositivo para iniciar aquí.",
            problem.Detail);
    }

    private static HttpRequestMessage DesktopLoginRequestFrom(string email, string password)
    {
        var request = LoginRequestFrom(email, password);
        request.Headers.Add("X-Client", "desktop");
        return request;
    }

    private HttpClient CreateHttpsClient() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    private static string AccessCookieFrom(HttpResponseMessage response) =>
        response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("ae_access=", StringComparison.Ordinal));

    private static string TokenFromCookie(string setCookie) =>
        setCookie.Split(';')[0]["ae_access=".Length..];

    [Fact]
    public async Task Login_SetsHttpOnlySecureLaxCookie_AndOmitsTokenFromBody()
    {
        const string email = "cookie-login@acme.test";
        await RegisterUserAsync(email, "s3cret-password");
        using var client = CreateHttpsClient();

        var response = await client.SendAsync(LoginRequestFrom(email, "s3cret-password"));

        response.EnsureSuccessStatusCode();
        var cookie = AccessCookieFrom(response).ToLowerInvariant();
        Assert.Contains("httponly", cookie);
        Assert.Contains("secure", cookie);
        Assert.Contains("samesite=lax", cookie);
        Assert.Contains("path=/", cookie);
        Assert.Contains("max-age=3600", cookie);
        var json = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("accessToken", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("memberships", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Login_FromDesktopClient_ReturnsAccessTokenInBody()
    {
        const string email = "valid-login@acme.test";
        await RegisterUserAsync(email, "s3cret-password");
        using var client = _factory.CreateClient();

        var response = await client.SendAsync(DesktopLoginRequestFrom(email, "s3cret-password"));

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<AuthController.LoginResponse>();
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(body!.AccessToken);
        Assert.NotNull(jwt.Claims.FirstOrDefault(c => c.Type == "sid"));
    }

    [Fact]
    public async Task CookieOnly_AuthenticatesRequest_AndLogoutClearsCookie()
    {
        const string email = "cookie-auth@acme.test";
        await RegisterUserAsync(email, "s3cret-password");
        using var client = CreateHttpsClient();
        var login = await client.SendAsync(LoginRequestFrom(email, "s3cret-password"));
        login.EnsureSuccessStatusCode();

        var logout = await client.PostAsync("/api/auth/logout", null);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        var cleared = AccessCookieFrom(logout).ToLowerInvariant();
        Assert.StartsWith("ae_access=;", cleared);
        Assert.Contains("expires=thu, 01 jan 1970", cleared);
    }

    [Fact]
    public async Task CookieWithTamperedSignature_Returns401()
    {
        const string email = "cookie-tampered@acme.test";
        await RegisterUserAsync(email, "s3cret-password");
        using var client = _factory.CreateClient();
        var login = await client.SendAsync(LoginRequestFrom(email, "s3cret-password"));
        var token = TokenFromCookie(AccessCookieFrom(login));
        var tampered = token[..^4] + (token.EndsWith("AAAA", StringComparison.Ordinal) ? "BBBB" : "AAAA");

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        request.Headers.Add("Cookie", $"ae_access={tampered}");
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task CookieOfRevokedSession_Returns401()
    {
        const string email = "cookie-revoked@acme.test";
        await RegisterUserAsync(email, "s3cret-password");
        using var client = _factory.CreateClient();
        var login = await client.SendAsync(LoginRequestFrom(email, "s3cret-password"));
        var token = TokenFromCookie(AccessCookieFrom(login));

        using var first = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        first.Headers.Add("Cookie", $"ae_access={token}");
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(first)).StatusCode);

        using var second = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        second.Headers.Add("Cookie", $"ae_access={token}");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(second)).StatusCode);
    }

    [Fact]
    public async Task AuthorizationHeader_TakesPriorityOverCookie()
    {
        const string email = "header-priority@acme.test";
        await RegisterUserAsync(email, "s3cret-password");
        using var client = _factory.CreateClient();
        var login = await (await client.SendAsync(DesktopLoginRequestFrom(email, "s3cret-password")))
            .Content.ReadFromJsonAsync<AuthController.LoginResponse>();

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        request.Headers.Add("Authorization", $"Bearer {login!.AccessToken}");
        request.Headers.Add("Cookie", "ae_access=not-a-jwt");
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task HubNegotiate_WithTokenInQueryString_Returns401()
    {
        const string email = "hub-query-token@acme.test";
        await RegisterUserAsync(email, "s3cret-password");
        using var client = _factory.CreateClient();
        var login = await (await client.SendAsync(DesktopLoginRequestFrom(email, "s3cret-password")))
            .Content.ReadFromJsonAsync<AuthController.LoginResponse>();

        var response = await client.PostAsync(
            $"/hubs/sessions/negotiate?negotiateVersion=1&access_token={login!.AccessToken}", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithSessionCookie_ReturnsEmailMembershipsAndTokenExpiry()
    {
        const string email = "me-endpoint@acme.test";
        await RegisterUserAsync(email, "s3cret-password");
        using var client = CreateHttpsClient();
        var before = DateTimeOffset.UtcNow;
        (await client.SendAsync(LoginRequestFrom(email, "s3cret-password"))).EnsureSuccessStatusCode();

        var response = await client.GetAsync("/api/auth/me");

        response.EnsureSuccessStatusCode();
        var me = await response.Content.ReadFromJsonAsync<AuthController.MeResponse>();
        Assert.Equal(email, me!.Email);
        Assert.True(me.UserId > 0);
        Assert.Empty(me.Memberships);
        Assert.False(me.MfaEnabled);
        Assert.InRange(me.ExpiresAt, before.AddMinutes(59), before.AddMinutes(61));
    }

    [Fact]
    public async Task Me_WithoutSession_Returns401()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Logout_RevokesSession_SubsequentAuthenticatedRequestReturns401()
    {
        const string email = "logout-revokes@acme.test";
        await RegisterUserAsync(email, "s3cret-password");
        using var client = _factory.CreateClient();

        var loginResponse = await client.SendAsync(DesktopLoginRequestFrom(email, "s3cret-password"));
        var login = await loginResponse.Content.ReadFromJsonAsync<AuthController.LoginResponse>();

        using var firstLogout = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        firstLogout.Headers.Add("Authorization", $"Bearer {login!.AccessToken}");
        var firstLogoutResponse = await client.SendAsync(firstLogout);
        Assert.Equal(HttpStatusCode.NoContent, firstLogoutResponse.StatusCode);

        using var secondLogout = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        secondLogout.Headers.Add("Authorization", $"Bearer {login.AccessToken}");
        var secondLogoutResponse = await client.SendAsync(secondLogout);
        Assert.Equal(HttpStatusCode.Unauthorized, secondLogoutResponse.StatusCode);
    }

    [Fact]
    public async Task Login_11thAttemptWithinWindow_Returns429()
    {
        const string email = "rate-limited@acme.test";
        await RegisterUserAsync(email, "s3cret-password");
        using var client = _factory.CreateClient();

        HttpResponseMessage? last = null;
        for (var attempt = 0; attempt < 11; attempt++)
            last = await client.SendAsync(LoginRequestFrom(email, "s3cret-password", "203.0.113.50"));

        Assert.Equal(HttpStatusCode.TooManyRequests, last!.StatusCode);
    }

    [Fact]
    public async Task Login_11thAttemptForSameAccountFromDifferentIps_Returns429()
    {
        const string email = "rate-limited-distributed@acme.test";
        await RegisterUserAsync(email, "s3cret-password");
        using var client = _factory.CreateClient();

        HttpResponseMessage? last = null;
        for (var attempt = 0; attempt < 11; attempt++)
            last = await client.SendAsync(LoginRequestFrom(email, "wrong-password", $"203.0.114.{attempt}"));

        Assert.Equal(HttpStatusCode.TooManyRequests, last!.StatusCode);
    }

    [Fact]
    public async Task Login_WithMissingEmail_Returns400()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsync("/api/auth/login",
            JsonContent.Create(new { Password = "s3cret-password" }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
