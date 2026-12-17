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
public sealed class JournalEntriesListEndpointTests : IClassFixture<AccountingApiFactory>
{
    private readonly AccountingApiFactory _factory;
    private readonly AccountingApiTestEnvironment _environment;

    public JournalEntriesListEndpointTests(AccountingApiTestEnvironment environment)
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
        var email = $"jelist-{suffix}@acme.test";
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
    public async Task GetJournalEntries_ListAndDetail_ResolveReferencesToPublicIdsAndCodes()
    {
        using var client = _factory.CreateClient();
        var fixture = await SeedAsync(client, "ok");

        Account debit, credit;
        Currency currency;
        AccountingPeriod period;
        VoucherType voucherType;
        JournalEntry entry;
        await using (var context = NewContext(fixture.CompanyId))
        {
            currency = await context.Currencies.SingleAsync(c => c.Code == "COP");
            debit = Account.Create(fixture.CompanyId, "1000", "Caja", AccountNature.Debit, AccountType.Asset, null, true);
            credit = Account.Create(fixture.CompanyId, "4000", "Ingresos", AccountNature.Credit, AccountType.Revenue, null, true);
            period = AccountingPeriod.Create(fixture.CompanyId, "2026-01", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
            voucherType = VoucherType.Create(fixture.CompanyId, "GEN", "General", VoucherNumberingMode.Manual);
            context.Accounts.AddRange(debit, credit);
            context.AccountingPeriods.Add(period);
            context.VoucherTypes.Add(voucherType);
            await context.SaveChangesAsync();

            entry = JournalEntry.Create(fixture.CompanyId, voucherType.Id, period.Id, new DateOnly(2026, 1, 15), "Venta de prueba");
            entry.AddLine(debit.Id, null, null, currency.Id, 100m, 0m);
            entry.AddLine(credit.Id, null, null, currency.Id, 0m, 100m);
            entry.AssignSequenceNumber(1);
            context.JournalEntries.Add(entry);
            await context.SaveChangesAsync();
        }

        var listResponse = await client.SendAsync(Get($"/api/companies/{fixture.CompanyPublicId}/journal-entries?q=prueba", fixture.Jwt));
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var list = await listResponse.Content.ReadFromJsonAsync<PagedResult<JournalEntryListItemDto>>();
        var listItem = Assert.Single(list!.Items);
        Assert.Equal("GEN", listItem.VoucherTypeCode);
        Assert.Equal("Draft", listItem.Status);

        var detailResponse = await client.SendAsync(
            Get($"/api/companies/{fixture.CompanyPublicId}/journal-entries/{entry.PublicId}", fixture.Jwt));
        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
        var detail = await detailResponse.Content.ReadFromJsonAsync<JournalEntryDetailDto>();
        Assert.Equal(voucherType.PublicId, detail!.VoucherTypePublicId);
        Assert.Equal(period.PublicId, detail.AccountingPeriodPublicId);
        Assert.Equal(2, detail.Lines.Count);
        Assert.Contains(detail.Lines, l => l.AccountPublicId == debit.PublicId && l.CurrencyCode == "COP" && l.DebitAmount == 100m);
        Assert.Contains(detail.Lines, l => l.AccountPublicId == debit.PublicId && l.AccountName == debit.Name);
    }

    [Fact]
    public async Task GetJournalEntries_FromAnotherCompany_Returns404()
    {
        using var client = _factory.CreateClient();
        var owner = await SeedAsync(client, "iso-owner");
        var other = await SeedAsync(client, "iso-other");

        Account debit, credit;
        Currency currency;
        AccountingPeriod period;
        VoucherType voucherType;
        JournalEntry entry;
        await using (var context = NewContext(owner.CompanyId))
        {
            currency = await context.Currencies.SingleAsync(c => c.Code == "MXN");
            debit = Account.Create(owner.CompanyId, "1000", "Caja", AccountNature.Debit, AccountType.Asset, null, true);
            credit = Account.Create(owner.CompanyId, "4000", "Ingresos", AccountNature.Credit, AccountType.Revenue, null, true);
            period = AccountingPeriod.Create(owner.CompanyId, "2026-01", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
            voucherType = VoucherType.Create(owner.CompanyId, "GEN", "General", VoucherNumberingMode.Manual);
            context.Accounts.AddRange(debit, credit);
            context.AccountingPeriods.Add(period);
            context.VoucherTypes.Add(voucherType);
            await context.SaveChangesAsync();

            entry = JournalEntry.Create(owner.CompanyId, voucherType.Id, period.Id, new DateOnly(2026, 1, 15), "Solo del dueño");
            entry.AddLine(debit.Id, null, null, currency.Id, 1m, 0m);
            entry.AddLine(credit.Id, null, null, currency.Id, 0m, 1m);
            entry.AssignSequenceNumber(1);
            context.JournalEntries.Add(entry);
            await context.SaveChangesAsync();
        }

        var response = await client.SendAsync(
            Get($"/api/companies/{other.CompanyPublicId}/journal-entries/{entry.PublicId}", other.Jwt));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
