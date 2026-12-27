using System.Net;
using System.Net.Http.Json;
using Companies.DTOs;
using Microsoft.AspNetCore.Mvc;

namespace Api.IntegrationTests;

[Collection(ApiTestCollection.Name)]
public sealed class CompanyMembersEndpointTests
{
    private readonly ApiTestEnvironment _environment;

    public CompanyMembersEndpointTests(ApiTestEnvironment environment) => _environment = environment;

    private static string MembersUrl(Guid companyPublicId) => $"/api/companies/{companyPublicId}/memberships";

    [Fact]
    public async Task Admin_AddsAnExistingUserByEmail_AndSeesItListed()
    {
        using var factory = new AuthApiFactory(_environment);
        var (admin, company) = await TestUsers.RegisterAsync(factory, "members-admin@acme.test");
        var (other, _) = await TestUsers.RegisterAsync(factory, "members-new@acme.test");
        using var _a = admin;
        using var _o = other;

        var response = await admin.PostAsJsonAsync(MembersUrl(company.CompanyPublicId), new { email = "members-new@acme.test", role = "Accountant" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var members = await admin.GetFromJsonAsync<List<CompanyMemberDto>>(MembersUrl(company.CompanyPublicId));
        Assert.Contains(members!, m => m.Email == "members-new@acme.test" && m.Role == "Accountant");
        Assert.Contains(members!, m => m.Email == "members-admin@acme.test" && m.Role == "Admin");
    }

    [Fact]
    public async Task Add_UnknownEmail_Returns404_AndExistingMember_Returns409_InSpanish()
    {
        using var factory = new AuthApiFactory(_environment);
        var (admin, company) = await TestUsers.RegisterAsync(factory, "members-errors@acme.test");
        using var _a = admin;

        var unknown = await admin.PostAsJsonAsync(MembersUrl(company.CompanyPublicId), new { email = "nobody-here@acme.test", role = "Viewer" });
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal("No hay un usuario registrado y verificado con ese correo o identificador.", (await unknown.Content.ReadFromJsonAsync<ProblemDetails>())!.Detail);

        var duplicate = await admin.PostAsJsonAsync(MembersUrl(company.CompanyPublicId), new { email = "members-errors@acme.test", role = "Viewer" });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("Ese usuario ya tiene una membresía activa en esta empresa.", (await duplicate.Content.ReadFromJsonAsync<ProblemDetails>())!.Detail);

        var badRole = await admin.PostAsJsonAsync(MembersUrl(company.CompanyPublicId), new { email = "members-errors@acme.test", role = "Owner" });
        Assert.Equal(HttpStatusCode.BadRequest, badRole.StatusCode);
    }

    [Fact]
    public async Task AdminOfAnotherCompany_Gets404_OnListAndAdd()
    {
        using var factory = new AuthApiFactory(_environment);
        var (owner, company) = await TestUsers.RegisterAsync(factory, "members-owner-a@acme.test");
        var (intruder, _) = await TestUsers.RegisterAsync(factory, "members-owner-b@acme.test");
        using var _o = owner;
        using var _i = intruder;

        Assert.Equal(HttpStatusCode.NotFound, (await intruder.GetAsync(MembersUrl(company.CompanyPublicId))).StatusCode);
        var add = await intruder.PostAsJsonAsync(MembersUrl(company.CompanyPublicId), new { email = "members-owner-b@acme.test", role = "Admin" });
        Assert.Equal(HttpStatusCode.NotFound, add.StatusCode);
    }

    [Fact]
    public async Task NonAdminMember_Gets403()
    {
        using var factory = new AuthApiFactory(_environment);
        var (admin, company) = await TestUsers.RegisterAsync(factory, "members-403-admin@acme.test");
        var (viewer, _) = await TestUsers.RegisterAsync(factory, "members-403-viewer@acme.test");
        using var _a = admin;
        using var _v = viewer;
        (await admin.PostAsJsonAsync(MembersUrl(company.CompanyPublicId), new { email = "members-403-viewer@acme.test", role = "Viewer" }))
            .EnsureSuccessStatusCode();

        var list = await viewer.GetAsync(MembersUrl(company.CompanyPublicId));
        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal("Se requiere rol Admin", (await list.Content.ReadFromJsonAsync<ProblemDetails>())!.Title);
    }

    [Fact]
    public async Task ChangingARoleOrRevoking_ClosesTheAffectedUsersSessions()
    {
        using var factory = new AuthApiFactory(_environment);
        var (admin, company) = await TestUsers.RegisterAsync(factory, "members-change-admin@acme.test");
        var (member, _) = await TestUsers.RegisterAsync(factory, "members-change-member@acme.test");
        using var _a = admin;
        using var _m = member;
        var url = MembersUrl(company.CompanyPublicId);
        var added = await (await admin.PostAsJsonAsync(url, new { email = "members-change-member@acme.test", role = "Viewer" }))
            .Content.ReadFromJsonAsync<CompanyMemberDto>();
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync("/api/auth/me")).StatusCode);

        var changed = await admin.PatchAsJsonAsync($"{url}/{added!.MembershipPublicId}/role", new { role = "Accountant" });

        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await member.GetAsync("/api/auth/me")).StatusCode);
        var members = await admin.GetFromJsonAsync<List<CompanyMemberDto>>(url);
        Assert.Equal("Accountant", members!.Single(m => m.MembershipPublicId == added.MembershipPublicId).Role);

        var login = await member.PostAsJsonAsync("/api/auth/login", new { email = "members-change-member@acme.test", password = "s3cret-password" });
        login.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"{url}/{added.MembershipPublicId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await member.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"{url}/{added.MembershipPublicId}")).StatusCode);
    }

    [Fact]
    public async Task LastAdmin_CannotLeaveTheCompanyWithoutAdministrator()
    {
        using var factory = new AuthApiFactory(_environment);
        var (admin, company) = await TestUsers.RegisterAsync(factory, "members-last-admin@acme.test");
        using var _a = admin;
        var url = MembersUrl(company.CompanyPublicId);
        var own = Assert.Single((await admin.GetFromJsonAsync<List<CompanyMemberDto>>(url))!);

        var response = await admin.DeleteAsync($"{url}/{own.MembershipPublicId}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("La empresa no puede quedarse sin administrador.", (await response.Content.ReadFromJsonAsync<ProblemDetails>())!.Detail);
    }
}
