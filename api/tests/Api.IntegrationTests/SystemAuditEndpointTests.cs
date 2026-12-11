using System.Net;
using System.Net.Http.Json;
using Api.Contracts;
using Api.Controllers;
using Auth.DTOs;
using Companies.Domain;
using Companies.Domain.Enums;
using Companies.Persistence;
using Companies.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Users.Services;

namespace Api.IntegrationTests;

[Collection(ApiTestCollection.Name)]
public sealed class SystemAuditEndpointTests
{
    private readonly ApiTestEnvironment _environment;

    public SystemAuditEndpointTests(ApiTestEnvironment environment) => _environment = environment;

    private static HttpClient CreateHttpsClient(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    /// <summary>Registra (y entra) con un cliente propio: cada cliente guarda su cookie.</summary>
    private static async Task<(HttpClient Client, UsersController.RegisterResponse Registered)> RegisterAsync(
        WebApplicationFactory<Program> factory, string email)
    {
        var client = CreateHttpsClient(factory);
        var response = await client.PostAsJsonAsync("/api/users/register",
            new UsersController.RegisterBody(email, "s3cret-password", "Grupo", $"Empresa {email}", "MX"));
        response.EnsureSuccessStatusCode();
        var registered = await response.Content.ReadFromJsonAsync<UsersController.RegisterResponse>();
        Assert.True(registered!.SessionStarted);
        return (client, registered);
    }

    private static async Task<long> UserIdAsync(WebApplicationFactory<Program> factory, string email)
    {
        using var scope = factory.Services.CreateScope();
        var user = await scope.ServiceProvider.GetRequiredService<IUserRepository>().FindByEmailAsync(email, CancellationToken.None);
        return user!.Id;
    }

    [Fact]
    public async Task Mine_ListsOnlyTheEventsOfTheSessionUser()
    {
        using var factory = new AuthApiFactory(_environment);
        var (alice, _) = await RegisterAsync(factory, "audit-mine-alice@acme.test");
        var (bob, _) = await RegisterAsync(factory, "audit-mine-bob@acme.test");
        using var _a = alice;
        using var _b = bob;

        var page = await alice.GetFromJsonAsync<PagedResult<SystemAuditEntryDto>>("/api/audit/system/mine");

        Assert.Contains(page!.Items, e => e.Type == "UserRegistered");
        Assert.Contains(page.Items, e => e.Type == "LoginSucceeded");
        Assert.All(page.Items, e => Assert.True(
            e.SubjectEmail == "audit-mine-alice@acme.test" || e.ActorEmail == "audit-mine-alice@acme.test"));
    }

    [Fact]
    public async Task Company_AdminSeesItsCompanyEvents_OtherCompanyAdminGets404_ViewerGets403()
    {
        using var factory = new AuthApiFactory(_environment);
        var (owner, registered) = await RegisterAsync(factory, "audit-company-owner@acme.test");
        var (outsider, _) = await RegisterAsync(factory, "audit-company-outsider@acme.test");
        var (viewer, _) = await RegisterAsync(factory, "audit-company-viewer@acme.test");
        using var _o = owner;
        using var _x = outsider;
        using var _v = viewer;

        using (var scope = factory.Services.CreateScope())
        {
            var company = await scope.ServiceProvider.GetRequiredService<ICompanyRepository>()
                .FindByPublicIdAsync(registered.CompanyPublicId, CancellationToken.None);
            await scope.ServiceProvider.GetRequiredService<IMembershipRepository>().AddAsync(
                Membership.Create(await UserIdAsync(factory, "audit-company-viewer@acme.test"), company!.Id,
                    CompanyMembershipRole.Viewer, DateTimeOffset.UtcNow),
                CancellationToken.None);
        }

        var url = $"/api/companies/{registered.CompanyPublicId}/system-audit";

        var page = await owner.GetFromJsonAsync<PagedResult<SystemAuditEntryDto>>(url);
        var registeredEvent = Assert.Single(page!.Items, e => e.Type == "UserRegistered");
        Assert.Equal(registered.CompanyPublicId, registeredEvent.CompanyPublicId);
        Assert.All(page.Items, e => Assert.Equal(registered.CompanyPublicId, e.CompanyPublicId));

        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(url)).StatusCode);

        var forbidden = await viewer.GetAsync(url);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        var problem = await forbidden.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal("Sin acceso a esta auditoría", problem!.Title);
    }

    [Fact]
    public async Task All_IsOnlyForPlatformAdministrators()
    {
        using var factory = new AuthApiFactory(_environment);
        var (regular, _) = await RegisterAsync(factory, "audit-all-regular@acme.test");
        var (admin, _) = await RegisterAsync(factory, "audit-all-admin@acme.test");
        using var _r = regular;
        using var _a = admin;

        var adminUserId = await UserIdAsync(factory, "audit-all-admin@acme.test");
        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<IPlatformAdministratorRepository>().AddAsync(
                PlatformAdministrator.Create(adminUserId, DateTimeOffset.UtcNow), CancellationToken.None);
        try
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await regular.GetAsync("/api/audit/system")).StatusCode);

            var page = await admin.GetFromJsonAsync<PagedResult<SystemAuditEntryDto>>("/api/audit/system?type=UserRegistered");
            Assert.Contains(page!.Items, e => e.SubjectEmail == "audit-all-regular@acme.test");
            Assert.All(page.Items, e => Assert.Equal("UserRegistered", e.Type));
        }
        finally
        {
            // La base es compartida: el bootstrap del primer admin de plataforma (otra prueba) solo corre si no hay ninguno.
            using var scope = factory.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<CompaniesDbContext>();
            await context.PlatformAdministrators.Where(a => a.UserId == adminUserId).ExecuteDeleteAsync();
        }
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task SystemAudit_HasNoWriteEndpoints(string method)
    {
        using var factory = new AuthApiFactory(_environment);
        var (client, _) = await RegisterAsync(factory, $"audit-readonly-{method.ToLowerInvariant()}@acme.test");
        using var _c = client;

        var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), "/api/audit/system/mine"));

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }
}
