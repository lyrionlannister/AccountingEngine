using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Persistence;
using Api.Contracts;
using Api.Controllers;
using Companies.DTOs;
using Companies.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Users.DTOs;
using Users.Services;

namespace Accounting.ApiTests;

[Collection(AccountingApiTestCollection.Name)]
public sealed class MasterDataEndpointTests : IClassFixture<AccountingApiFactory>
{
    private readonly AccountingApiFactory _factory;
    private readonly AccountingApiTestEnvironment _environment;

    public MasterDataEndpointTests(AccountingApiTestEnvironment environment)
    {
        _environment = environment;
        _factory = new AccountingApiFactory(environment);
    }

    private sealed record Fixture(string CompanyPublicId, string Jwt, long CompanyId);

    private AppDbContext NewContext(long companyId)
    {
        var dataSourceBuilder = new NpgsqlDataSourceBuilder(_environment.PostgresConnectionString);
        dataSourceBuilder.MapEnum<AccountNature>("naturaleza_cuenta");
        dataSourceBuilder.MapEnum<AccountType>("tipo_cuenta");
        dataSourceBuilder.MapEnum<PeriodStatus>("estado_periodo");
        dataSourceBuilder.MapEnum<JournalEntryStatus>("estado_asiento");
        var dataSource = dataSourceBuilder.Build();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(dataSource, o =>
            {
                o.MapEnum<AccountNature>("naturaleza_cuenta");
                o.MapEnum<AccountType>("tipo_cuenta");
                o.MapEnum<PeriodStatus>("estado_periodo");
                o.MapEnum<JournalEntryStatus>("estado_asiento");
            })
            .Options;

        return new AppDbContext(options, new FixedCompanyContext(companyId));
    }

    private sealed class FixedCompanyContext(long companyId) : Shared.ICurrentCompanyContext
    {
        public long CompanyId => companyId;
        public string Role => "Admin";
        public string CountryCode => "CO";
        public string BaseCurrencyCode => "COP";
    }

    private async Task<Fixture> SeedAsync(HttpClient client, string suffix)
    {
        using var scope = _factory.Services.CreateScope();
        var email = $"masterdata-{suffix}@acme.test";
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
    public async Task GetCostCenters_ListAndDetail_Work()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "cc-ok");

        CostCenter costCenter;
        await using (var context = NewContext(fixture.CompanyId))
        {
            costCenter = CostCenter.Create(fixture.CompanyId, "A100", "Administración");
            context.CostCenters.Add(costCenter);
            await context.SaveChangesAsync();
        }

        var listResponse = await client.SendAsync(Get($"/api/companies/{fixture.CompanyPublicId}/cost-centers", fixture.Jwt));
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var list = await listResponse.Content.ReadFromJsonAsync<PagedResult<CostCenterDto>>();
        Assert.Contains(list!.Items, c => c.Code == "A100");

        var detailResponse = await client.SendAsync(
            Get($"/api/companies/{fixture.CompanyPublicId}/cost-centers/{costCenter.PublicId}", fixture.Jwt));
        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);

        var missingResponse = await client.SendAsync(
            Get($"/api/companies/{fixture.CompanyPublicId}/cost-centers/{Guid.NewGuid()}", fixture.Jwt));
        Assert.Equal(HttpStatusCode.NotFound, missingResponse.StatusCode);
    }

    [Fact]
    public async Task GetCostCenters_FromAnotherCompany_Returns404()
    {
        using var client = _factory.CreateClient();
        var owner = await SeedAsync(client, "cc-iso-owner");
        var other = await SeedAsync(client, "cc-iso-other");

        CostCenter costCenter;
        await using (var context = NewContext(owner.CompanyId))
        {
            costCenter = CostCenter.Create(owner.CompanyId, "A200", "Solo del dueño");
            context.CostCenters.Add(costCenter);
            await context.SaveChangesAsync();
        }

        var response = await client.SendAsync(
            Get($"/api/companies/{other.CompanyPublicId}/cost-centers/{costCenter.PublicId}", other.Jwt));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetParties_ListAndDetail_Work()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "party-ok");

        Party party;
        await using (var context = NewContext(fixture.CompanyId))
        {
            party = Party.Create(fixture.CompanyId, "C100", "Cliente");
            context.Parties.Add(party);
            await context.SaveChangesAsync();
        }

        var listResponse = await client.SendAsync(Get($"/api/companies/{fixture.CompanyPublicId}/parties", fixture.Jwt));
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var list = await listResponse.Content.ReadFromJsonAsync<PagedResult<PartyDto>>();
        Assert.Contains(list!.Items, p => p.Code == "C100");

        var detailResponse = await client.SendAsync(
            Get($"/api/companies/{fixture.CompanyPublicId}/parties/{party.PublicId}", fixture.Jwt));
        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
    }

    [Fact]
    public async Task GetParties_FromAnotherCompany_Returns404()
    {
        using var client = _factory.CreateClient();
        var owner = await SeedAsync(client, "party-iso-owner");
        var other = await SeedAsync(client, "party-iso-other");

        Party party;
        await using (var context = NewContext(owner.CompanyId))
        {
            party = Party.Create(owner.CompanyId, "C200", "Solo del dueño");
            context.Parties.Add(party);
            await context.SaveChangesAsync();
        }

        var response = await client.SendAsync(
            Get($"/api/companies/{other.CompanyPublicId}/parties/{party.PublicId}", other.Jwt));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetVoucherTypes_ListAndDetail_Work()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "vt-ok");

        VoucherType voucherType;
        await using (var context = NewContext(fixture.CompanyId))
        {
            voucherType = VoucherType.Create(fixture.CompanyId, "GEN", "General", VoucherNumberingMode.Automatic);
            context.VoucherTypes.Add(voucherType);
            await context.SaveChangesAsync();
        }

        var listResponse = await client.SendAsync(Get($"/api/companies/{fixture.CompanyPublicId}/voucher-types", fixture.Jwt));
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var list = await listResponse.Content.ReadFromJsonAsync<PagedResult<VoucherTypeDto>>();
        var dto = Assert.Single(list!.Items, v => v.Code == "GEN");
        Assert.Equal("Automatic", dto.NumberingMode);

        var detailResponse = await client.SendAsync(
            Get($"/api/companies/{fixture.CompanyPublicId}/voucher-types/{voucherType.PublicId}", fixture.Jwt));
        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
    }

    [Fact]
    public async Task GetVoucherTypes_FromAnotherCompany_Returns404()
    {
        using var client = _factory.CreateClient();
        var owner = await SeedAsync(client, "vt-iso-owner");
        var other = await SeedAsync(client, "vt-iso-other");

        VoucherType voucherType;
        await using (var context = NewContext(owner.CompanyId))
        {
            voucherType = VoucherType.Create(owner.CompanyId, "MAN", "Solo del dueño", VoucherNumberingMode.Manual);
            context.VoucherTypes.Add(voucherType);
            await context.SaveChangesAsync();
        }

        var response = await client.SendAsync(
            Get($"/api/companies/{other.CompanyPublicId}/voucher-types/{voucherType.PublicId}", other.Jwt));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
