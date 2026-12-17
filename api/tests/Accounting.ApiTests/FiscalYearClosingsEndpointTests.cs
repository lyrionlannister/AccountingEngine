using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Accounting.DTOs;
using Api.Contracts;
using Api.Controllers;
using Companies.DTOs;
using Companies.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Users.DTOs;
using Users.Services;

namespace Accounting.ApiTests;

[Collection(AccountingApiTestCollection.Name)]
public sealed class FiscalYearClosingsEndpointTests : IClassFixture<AccountingApiFactory>
{
    private readonly AccountingApiFactory _factory;

    public FiscalYearClosingsEndpointTests(AccountingApiTestEnvironment environment) => _factory = new AccountingApiFactory(environment);

    private sealed record Fixture(string BasePath, string Jwt, long CompanyId, long UserId);

    private sealed record Refs(
        Guid Cash, Guid Retained, Guid Revenue, Guid Liability, Guid Daily, Guid Closing, Guid Manual,
        Guid FirstHalf, Guid SecondHalf, Guid January2027);

    private async Task<Fixture> SeedAsync(HttpClient client, string suffix)
    {
        using var scope = _factory.Services.CreateScope();
        var email = $"fiscal-{suffix}@acme.test";
        var user = await scope.ServiceProvider.GetRequiredService<RegisterUserService>()
            .RegisterAsync(new RegisterUserRequest(email, "s3cret-password"), CancellationToken.None);
        var company = await scope.ServiceProvider.GetRequiredService<CreateTenantWithFirstCompanyService>()
            .CreateAsync(new CreateTenantWithFirstCompanyRequest($"Acme {suffix}", $"Acme Co {suffix}", "MX", user.Id), CancellationToken.None);

        var login = await client.PostAsJsonAsync("/api/auth/login", new AuthController.LoginBody(email, "s3cret-password"));
        login.EnsureSuccessStatusCode();
        var jwt = (await login.Content.ReadFromJsonAsync<AuthController.LoginResponse>())!.AccessToken;
        return new Fixture($"/api/companies/{company.CompanyPublicId}", jwt, company.CompanyId, user.Id);
    }

    private static HttpRequestMessage Request(HttpMethod method, string path, string jwt, object? body = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return request;
    }

    private static async Task<T> PostOkAsync<T>(HttpClient client, Fixture f, string path, object body)
    {
        var response = await client.SendAsync(Request(HttpMethod.Post, f.BasePath + path, f.Jwt, body));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, Fixture f, string path, object body, string? jwt = null) =>
        client.SendAsync(Request(HttpMethod.Post, f.BasePath + path, jwt ?? f.Jwt, body));

    private static async Task<Guid> AccountAsync(HttpClient client, Fixture f, string code, string nature, string type) =>
        (await PostOkAsync<AccountDto>(client, f, "/accounts", new { code, name = code, nature, type, allowsPosting = true })).PublicId;

    private static async Task<Guid> VoucherTypeAsync(HttpClient client, Fixture f, string code, string numberingMode) =>
        (await PostOkAsync<VoucherTypeDto>(client, f, "/voucher-types", new { code, name = code, numberingMode })).PublicId;

    private static async Task<Guid> PeriodAsync(HttpClient client, Fixture f, string name, string start, string end) =>
        (await PostOkAsync<AccountingPeriodDto>(client, f, "/accounting-periods", new { name, startDate = start, endDate = end })).PublicId;

    private static async Task PostEntryAsync(HttpClient client, Fixture f, Guid voucherType, Guid period, string date, Guid debit, Guid credit, decimal amount)
    {
        var response = await PostAsync(client, f, "/journal-entries", new
        {
            voucherTypePublicId = voucherType,
            accountingPeriodPublicId = period,
            entryDate = date,
            description = "Movimiento",
            lines = new object[]
            {
                new { accountPublicId = debit, currencyCode = "MXN", debitAmount = amount, creditAmount = 0m },
                new { accountPublicId = credit, currencyCode = "MXN", debitAmount = 0m, creditAmount = amount }
            }
        });
        response.EnsureSuccessStatusCode();
    }

    /// <summary>Un año con una venta de 1000 en el primer semestre (ya cerrado) y el segundo semestre abierto.</summary>
    private static async Task<Refs> SeedYearAsync(HttpClient client, Fixture f, bool closeFirstHalf = true)
    {
        var refs = new Refs(
            Cash: await AccountAsync(client, f, "1105", "Debit", "Asset"),
            Retained: await AccountAsync(client, f, "3605", "Credit", "Equity"),
            Revenue: await AccountAsync(client, f, "4105", "Credit", "Revenue"),
            Liability: await AccountAsync(client, f, "2105", "Credit", "Liability"),
            Daily: await VoucherTypeAsync(client, f, "DIA", "Automatic"),
            Closing: await VoucherTypeAsync(client, f, "CIE", "Automatic"),
            Manual: await VoucherTypeAsync(client, f, "MAN", "Manual"),
            FirstHalf: await PeriodAsync(client, f, "2026-S1", "2026-01-01", "2026-06-30"),
            SecondHalf: await PeriodAsync(client, f, "2026-S2", "2026-07-01", "2026-12-31"),
            January2027: await PeriodAsync(client, f, "2027-01", "2027-01-01", "2027-01-31"));

        await PostEntryAsync(client, f, refs.Daily, refs.FirstHalf, "2026-03-10", refs.Cash, refs.Revenue, 1000m);
        if (closeFirstHalf)
            (await PostAsync(client, f, $"/accounting-periods/{refs.FirstHalf}/closure", new { })).EnsureSuccessStatusCode();
        return refs;
    }

    private static object CloseBody(Refs refs, Guid? account = null, Guid? voucherType = null, int year = 2026) =>
        new { year, retainedEarningsAccountPublicId = account ?? refs.Retained, voucherTypePublicId = voucherType ?? refs.Closing };

    private static async Task<string?> TitleAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ProblemDetails>())!.Title;

    [Fact]
    public async Task Post_ClosesTheYear_AndTheNextYearCarriesTheProfitInRetainedEarnings()
    {
        using var client = _factory.CreateClient();
        var f = await SeedAsync(client, "ok");
        var refs = await SeedYearAsync(client, f);

        var response = await PostAsync(client, f, "/fiscal-year-closings", CloseBody(refs));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var closing = await response.Content.ReadFromJsonAsync<FiscalYearClosingDto>();
        Assert.Equal(2026, closing!.Year);
        Assert.Equal("3605", closing.RetainedEarningsAccountCode);
        Assert.Equal(refs.SecondHalf, closing.AccountingPeriodPublicId);
        var entryId = Assert.Single(closing.JournalEntryPublicIds);

        var entry = await client.SendAsync(Request(HttpMethod.Get, $"{f.BasePath}/journal-entries/{entryId}", f.Jwt));
        Assert.Equal(HttpStatusCode.OK, entry.StatusCode);

        var period = await (await client.SendAsync(Request(HttpMethod.Get, $"{f.BasePath}/accounting-periods/{refs.SecondHalf}", f.Jwt)))
            .Content.ReadFromJsonAsync<AccountingPeriodDto>();
        Assert.Equal("Closed", period!.Status);

        var list = await (await client.SendAsync(Request(HttpMethod.Get, $"{f.BasePath}/fiscal-year-closings", f.Jwt)))
            .Content.ReadFromJsonAsync<List<FiscalYearClosingDto>>();
        Assert.Equal(closing.PublicId, Assert.Single(list!).PublicId);

        var balance = await (await client.SendAsync(Request(HttpMethod.Get, $"{f.BasePath}/trial-balance?period={refs.January2027}", f.Jwt)))
            .Content.ReadFromJsonAsync<TrialBalanceResult>();
        Assert.Equal(1000m, balance!.Items.Single(l => l.AccountCode == "3605").OpeningCredit);
        Assert.Equal(0m, balance.Items.Single(l => l.AccountCode == "4105").OpeningCredit);
        Assert.Equal(new TrialBalanceTotalsDto(1000m, 1000m, 0m, 0m, "MXN"), balance.Totals);

        var audit = await (await client.SendAsync(Request(HttpMethod.Get, $"{f.BasePath}/audit-trail?operation=FiscalYearClosed", f.Jwt)))
            .Content.ReadFromJsonAsync<PagedResult<AuditTrailEntryDto>>();
        var auditEntry = Assert.Single(audit!.Items);
        Assert.Equal(closing.PublicId, auditEntry.FiscalYearClosingPublicId);
        Assert.Equal(refs.SecondHalf, auditEntry.AccountingPeriodPublicId);
    }

    [Fact]
    public async Task AfterClosing_TheYearCannotBeClosedAgainNorReopenedNorReceiveNewPeriods()
    {
        using var client = _factory.CreateClient();
        var f = await SeedAsync(client, "locked");
        var refs = await SeedYearAsync(client, f);
        (await PostAsync(client, f, "/fiscal-year-closings", CloseBody(refs))).EnsureSuccessStatusCode();

        var again = await PostAsync(client, f, "/fiscal-year-closings", CloseBody(refs));
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("Ejercicio ya cerrado", await TitleAsync(again));

        var reopen = await PostAsync(client, f, $"/accounting-periods/{refs.FirstHalf}/reopen-requests", new { reason = "Ajuste" });
        Assert.Equal(HttpStatusCode.Conflict, reopen.StatusCode);
        Assert.Equal("Ejercicio cerrado", await TitleAsync(reopen));

        var newPeriod = await PostAsync(client, f, "/accounting-periods", new { name = "2026-extra", startDate = "2026-03-01", endDate = "2026-03-31" });
        Assert.Equal(HttpStatusCode.Conflict, newPeriod.StatusCode);
        Assert.Equal("Ejercicio cerrado", await TitleAsync(newPeriod));
    }

    [Fact]
    public async Task Post_WithAnEarlierPeriodStillOpen_Returns409()
    {
        using var client = _factory.CreateClient();
        var f = await SeedAsync(client, "open");
        var refs = await SeedYearAsync(client, f, closeFirstHalf: false);

        var response = await PostAsync(client, f, "/fiscal-year-closings", CloseBody(refs));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Períodos abiertos en el ejercicio", await TitleAsync(response));
    }

    [Fact]
    public async Task Post_WithANonEquityAccount_Returns422()
    {
        using var client = _factory.CreateClient();
        var f = await SeedAsync(client, "liability");
        var refs = await SeedYearAsync(client, f);

        var response = await PostAsync(client, f, "/fiscal-year-closings", CloseBody(refs, account: refs.Liability));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("Cuenta de utilidad no válida", await TitleAsync(response));
    }

    [Fact]
    public async Task Post_WithAManualVoucherType_Returns422()
    {
        using var client = _factory.CreateClient();
        var f = await SeedAsync(client, "manual");
        var refs = await SeedYearAsync(client, f);

        var response = await PostAsync(client, f, "/fiscal-year-closings", CloseBody(refs, voucherType: refs.Manual));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Post_WithAnAccountOfAnotherCompany_Returns404()
    {
        using var client = _factory.CreateClient();
        var owner = await SeedAsync(client, "iso-owner");
        var other = await SeedAsync(client, "iso-other");
        var ownerRefs = await SeedYearAsync(client, owner);
        var otherRefs = await SeedYearAsync(client, other);

        var response = await PostAsync(client, other, "/fiscal-year-closings", CloseBody(otherRefs, account: ownerRefs.Retained));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Cuenta no encontrada", await TitleAsync(response));
    }

    [Fact]
    public async Task Post_WithAnInvalidYear_Returns400()
    {
        using var client = _factory.CreateClient();
        var f = await SeedAsync(client, "year");
        var refs = await SeedYearAsync(client, f);

        var response = await PostAsync(client, f, "/fiscal-year-closings", CloseBody(refs, year: 0));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Post_AsAccountant_Returns403()
    {
        using var client = _factory.CreateClient();
        var f = await SeedAsync(client, "accountant");
        var refs = await SeedYearAsync(client, f);

        const string accountantEmail = "fiscal-member-accountant@acme.test";
        using (var scope = _factory.Services.CreateScope())
        {
            var member = await scope.ServiceProvider.GetRequiredService<RegisterUserService>()
                .RegisterAsync(new RegisterUserRequest(accountantEmail, "s3cret-password"), CancellationToken.None);
            await scope.ServiceProvider.GetRequiredService<AddMembershipService>().AddAsync(
                new AddMembershipRequest(f.UserId, member.Id, f.CompanyId, Companies.Domain.Enums.CompanyMembershipRole.Accountant),
                CancellationToken.None);
        }
        var login = await client.PostAsJsonAsync("/api/auth/login", new AuthController.LoginBody(accountantEmail, "s3cret-password"));
        login.EnsureSuccessStatusCode();
        var accountantJwt = (await login.Content.ReadFromJsonAsync<AuthController.LoginResponse>())!.AccessToken;

        var response = await PostAsync(client, f, "/fiscal-year-closings", CloseBody(refs), accountantJwt);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
