using System.Net.Http.Json;
using Api.Controllers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Users.Services;

namespace Api.IntegrationTests;

internal sealed record TestUser(Guid CompanyPublicId);

/// <summary>Usuarios de prueba que se registran por HTTP y quedan con su cookie de sesión en su propio cliente.</summary>
internal static class TestUsers
{
    public static HttpClient CreateHttpsClient(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    public static async Task<(HttpClient Client, TestUser Registered)> RegisterAsync(
        WebApplicationFactory<Program> factory, string email)
    {
        var client = CreateHttpsClient(factory);
        var response = await client.PostAsJsonAsync("/api/users/register",
            new UsersController.RegisterBody(email, "s3cret-password", "Grupo", $"Empresa {email}", "MX"));
        response.EnsureSuccessStatusCode();
        var registered = await response.Content.ReadFromJsonAsync<UsersController.RegisterResponse>();
        if (registered is not { SessionStarted: true })
            throw new InvalidOperationException("El registro de prueba no abrió sesión.");

        var me = await client.GetFromJsonAsync<AuthController.MeResponse>("/api/auth/me");
        return (client, new TestUser(me!.Memberships.Single().CompanyPublicId));
    }

    public static async Task<long> UserIdAsync(WebApplicationFactory<Program> factory, string email)
    {
        using var scope = factory.Services.CreateScope();
        var user = await scope.ServiceProvider.GetRequiredService<IUserRepository>().FindByEmailAsync(email, CancellationToken.None);
        return user!.Id;
    }
}
