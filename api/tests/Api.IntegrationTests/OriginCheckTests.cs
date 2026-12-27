using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;

namespace Api.IntegrationTests;

[Collection(ApiTestCollection.Name)]
public sealed class OriginCheckTests : IClassFixture<AuthApiFactory>
{
    private readonly AuthApiFactory _factory;

    public OriginCheckTests(ApiTestEnvironment environment) => _factory = new AuthApiFactory(environment);

    private static HttpRequestMessage Request(HttpMethod method, string path, string? origin)
    {
        var request = new HttpRequestMessage(method, path);
        if (method != HttpMethod.Get)
            request.Content = JsonContent.Create(new { });
        if (origin is not null)
            request.Headers.Add("Origin", origin);
        return request;
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public async Task MutatingRequest_FromForeignOrigin_Returns403WithSpanishProblem(string method)
    {
        using var client = _factory.CreateClient();

        var response = await client.SendAsync(Request(new HttpMethod(method), "/api/auth/login", "https://evil.example.test"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal("Origen no permitido", problem!.Title);
        Assert.Equal("La solicitud proviene de un sitio no autorizado.", problem.Detail);
    }

    [Fact]
    public async Task MutatingRequest_FromAllowedOrigin_PassesThrough()
    {
        using var client = _factory.CreateClient();

        var response = await client.SendAsync(Request(HttpMethod.Post, "/api/auth/login", AuthApiFactory.AllowedOrigin));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task MutatingRequest_WithoutOrigin_PassesThrough()
    {
        using var client = _factory.CreateClient();

        var response = await client.SendAsync(Request(HttpMethod.Post, "/api/auth/login", origin: null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetRequest_FromForeignOrigin_IsNeverBlocked()
    {
        using var client = _factory.CreateClient();

        var response = await client.SendAsync(Request(HttpMethod.Get, "/api/auth/me", "https://evil.example.test"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
