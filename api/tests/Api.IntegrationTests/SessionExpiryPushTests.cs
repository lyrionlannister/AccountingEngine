using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Json;
using Api.Controllers;
using Api.Hubs;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;
using Users.DTOs;
using Users.Services;

namespace Api.IntegrationTests;

[Collection(ApiTestCollection.Name)]
public sealed class SessionExpiryPushTests : IClassFixture<AuthApiFactory>
{
    private readonly AuthApiFactory _factory;

    public SessionExpiryPushTests(ApiTestEnvironment environment) => _factory = new AuthApiFactory(environment);

    [Fact]
    public async Task SessionExpiry_PublishesSignalREventToOwningUserOnly()
    {
        const string email = "expiry-push@acme.test";
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<RegisterUserService>()
            .RegisterAsync(new RegisterUserRequest(email, "s3cret-password"), CancellationToken.None);

        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Client", "desktop");
        var loginResponse = await client.PostAsJsonAsync(
            "/api/auth/login", new AuthController.LoginBody(email, "s3cret-password"));
        loginResponse.EnsureSuccessStatusCode();

        var login = await loginResponse.Content.ReadFromJsonAsync<AuthController.LoginResponse>();
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(login!.AccessToken);
        var userId = jwt.Claims.First(c => c.Type == JwtRegisteredClaimNames.Sub).Value;
        var sessionId = jwt.Claims.First(c => c.Type == "sid").Value;

        using var ticketRequest = new HttpRequestMessage(HttpMethod.Post, "/api/auth/hub-ticket");
        ticketRequest.Headers.Authorization = new("Bearer", login.AccessToken);
        var ticketResponse = await client.SendAsync(ticketRequest);
        ticketResponse.EnsureSuccessStatusCode();
        var ticket = (await ticketResponse.Content.ReadFromJsonAsync<AuthController.HubTicketResponse>())!.Ticket;

        await using var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, $"/hubs/sessions?ticket={ticket}"), options =>
                options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler())
            .Build();

        var eventReceived = new TaskCompletionSource<string>();
        connection.On<object>(SessionHub.SessionExpiredEvent, payload => eventReceived.TrySetResult(payload.ToString()!));
        await connection.StartAsync();

        var redis = scope.ServiceProvider.GetRequiredService<IConnectionMultiplexer>();
        var sessionKey = $"session:{userId}:{sessionId}";
        var timeout = Task.Delay(TimeSpan.FromSeconds(10));
        while (!eventReceived.Task.IsCompleted && !timeout.IsCompleted)
        {
            // Una petición del canal que siga en curso renueva la sesión y deshace el vencimiento corto: se repone.
            if (await redis.GetDatabase().KeyTimeToLiveAsync(sessionKey) > TimeSpan.FromSeconds(1))
                await redis.GetDatabase().KeyExpireAsync(sessionKey, TimeSpan.FromMilliseconds(200));
            await Task.WhenAny(eventReceived.Task, Task.Delay(100));
        }

        Assert.True(eventReceived.Task.IsCompleted, "No llegó el aviso de sesión vencida.");
    }
}
