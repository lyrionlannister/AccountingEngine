using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Models;
using Accounting.Persistence;
using Api.Contracts;
using Api.Controllers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Users.DTOs;
using Users.Services;

namespace Accounting.ApiTests;

[Collection(AccountingApiTestCollection.Name)]
public sealed class CatalogsEndpointTests : IClassFixture<AccountingApiFactory>
{
    private readonly AccountingApiFactory _factory;
    private readonly AccountingApiTestEnvironment _environment;

    public CatalogsEndpointTests(AccountingApiTestEnvironment environment)
    {
        _environment = environment;
        _factory = new AccountingApiFactory(environment);
    }

    private AppDbContext NewContext()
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

        return new AppDbContext(options, new NoCompanyContext());
    }

    private sealed class NoCompanyContext : Shared.ICurrentCompanyContext
    {
        public long CompanyId => throw new InvalidOperationException("Global catalog; no company context expected.");
        public string Role => throw new InvalidOperationException("Global catalog; no company context expected.");
        public string CountryCode => throw new InvalidOperationException("Global catalog; no company context expected.");
        public string BaseCurrencyCode => throw new InvalidOperationException("Global catalog; no company context expected.");
    }

    private async Task<string> RegisterAndLoginAsync(string suffix)
    {
        using var scope = _factory.Services.CreateScope();
        var email = $"catalogs-{suffix}@acme.test";
        await scope.ServiceProvider.GetRequiredService<RegisterUserService>()
            .RegisterAsync(new RegisterUserRequest(email, "s3cret-password"), CancellationToken.None);

        using var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new AuthController.LoginBody(email, "s3cret-password"));
        login.EnsureSuccessStatusCode();
        var loginBody = await login.Content.ReadFromJsonAsync<AuthController.LoginResponse>();
        return loginBody!.AccessToken;
    }

    private static HttpRequestMessage Get(string path, string? jwt)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (jwt is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return request;
    }

    [Fact]
    public async Task GetCurrencies_WithoutAuth_Returns401()
    {
        using var client = _factory.CreateClient();

        var response = await client.SendAsync(Get("/api/currencies", jwt: null));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetCurrencies_ReturnsPagedActiveAndInactive()
    {
        var jwt = await RegisterAndLoginAsync("list");
        await using (var context = NewContext())
        {
            var active = Currency.Create("GTQ", "Quetzal", 2);
            var inactive = Currency.Create("ZZZ", "Deprecated", 2);
            inactive.Deactivate();
            context.Currencies.AddRange(active, inactive);
            await context.SaveChangesAsync();
        }

        using var client = _factory.CreateClient();
        var response = await client.SendAsync(Get("/api/currencies?isActive=true&pageSize=5", jwt));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<PagedResult<CurrencyDto>>();
        Assert.NotNull(body);
        Assert.Contains(body!.Items, c => c.Code == "GTQ");
        Assert.DoesNotContain(body.Items, c => c.Code == "ZZZ");
    }

    [Fact]
    public async Task GetCurrencies_WithInvalidPageSize_Returns400ProblemDetailsInSpanish()
    {
        var jwt = await RegisterAndLoginAsync("badpage");

        using var client = _factory.CreateClient();
        var response = await client.SendAsync(Get("/api/currencies?pageSize=0", jwt));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>();
        Assert.Equal("Paginación inválida", problem!.Title);
    }

    [Fact]
    public async Task GetExchangeRates_FiltersByFromToAndDate()
    {
        var jwt = await RegisterAndLoginAsync("rates");
        await using (var context = NewContext())
        {
            var from = Currency.Create("QQA", "Test From", 2);
            var to = Currency.Create("QQB", "Test To", 2);
            context.Currencies.AddRange(from, to);
            await context.SaveChangesAsync();

            context.ExchangeRates.Add(ExchangeRate.Create(from.Id, to.Id, 7.75m, new DateOnly(2026, 11, 2), "manual"));
            await context.SaveChangesAsync();
        }

        using var client = _factory.CreateClient();
        var response = await client.SendAsync(
            Get("/api/exchange-rates?from=QQA&to=QQB&date=2026-11-02", jwt));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<PagedResult<ExchangeRateListItem>>();
        Assert.NotNull(body);
        var item = Assert.Single(body!.Items);
        Assert.Equal("QQA", item.FromCurrencyCode);
        Assert.Equal("QQB", item.ToCurrencyCode);
        Assert.Equal(7.75m, item.Rate);
    }
}
