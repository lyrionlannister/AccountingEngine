using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Accounting.Invoicing;
using Accounting.Invoicing.Innoval;
using Api.Controllers;
using Companies.DTOs;
using Companies.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Users.DTOs;
using Users.Services;

namespace Accounting.ApiTests;

/// <summary>
/// Facturación por el servicio externo con el rol de aplicación, al que sí le aplica RLS: el aviso llega sin sesión
/// y aun así debe encontrar solo el documento de la empresa dueña del emisor.
/// </summary>
[Collection(AccountingApiTestCollection.Name)]
public sealed class InvoicingEndpointTests(AccountingApiTestEnvironment environment)
{
    private const string Secret = "secreto-de-avisos";

    private sealed class FakeInnoval : IInnovalClient
    {
        private int _sequence;
        public string Status { get; set; } = "validating";

        public Task<JsonElement> PostAsync(string path, object body, string? idempotencyKey, CancellationToken ct) =>
            Task.FromResult(Parse($$"""{"id":"{{path.Replace('/', '-')}}-{{Suffix}}-{{++_sequence}}","status":"validating"}"""));

        public Task<JsonElement> GetAsync(string path, CancellationToken ct) => Task.FromResult(Parse(
            $$"""{"id":"{{path.Split('/')[1]}}","status":"{{Status}}","officialNumber":"SETP1","uniqueCode":"cufe-1","providerErrors":[]}"""));

        public Task<byte[]> DownloadAsync(string path, CancellationToken ct) => Task.FromResult("%PDF"u8.ToArray());

        private string Suffix { get; } = Guid.NewGuid().ToString("N");
        private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement.Clone();
    }

    private static WebApplicationFactory<Program> WithInnoval(
        AccountingApiFactory factory, FakeInnoval innoval, string connectionString) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Accounting", connectionString);
            builder.UseSetting("Invoicing:Innoval:WebhookSecret", Secret);
            builder.ConfigureTestServices(services => services.AddSingleton<IInnovalClient>(innoval));
        });

    private string AppRoleConnectionString() => new NpgsqlConnectionStringBuilder(environment.PostgresConnectionString)
    {
        Username = "motor_contable_app",
        Password = "test-app-role-password",
        MaxPoolSize = 10
    }.ConnectionString;

    private static async Task<(HttpClient Client, string BasePath)> SignInAsync(WebApplicationFactory<Program> factory, string ip)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        using var scope = factory.Services.CreateScope();
        var user = await scope.ServiceProvider.GetRequiredService<RegisterUserService>()
            .RegisterAsync(new RegisterUserRequest($"fac-{suffix}@acme.test", "s3cret-password"), CancellationToken.None);
        var company = await scope.ServiceProvider.GetRequiredService<CreateTenantWithFirstCompanyService>()
            .CreateAsync(new CreateTenantWithFirstCompanyRequest(suffix, $"Empresa {suffix}", "CO", user.Id), CancellationToken.None);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(AccountingApiFactory.TestRemoteIpHeader, ip);
        var login = await client.PostAsJsonAsync("/api/auth/login",
            new AuthController.LoginBody($"fac-{suffix}@acme.test", "s3cret-password"));
        login.EnsureSuccessStatusCode();
        var body = await login.Content.ReadFromJsonAsync<AuthController.LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);
        return (client, $"/api/companies/{company.CompanyPublicId}/invoicing");
    }

    private static Task<HttpResponseMessage> ConnectAsync(HttpClient client, string basePath) =>
        client.PostAsJsonAsync($"{basePath}/issuer", new
        {
            taxId = "900123456",
            legalName = "Emisor SAS",
            clientId = "id-muy-secreto",
            clientSecret = "s",
            username = "u",
            password = "clave-muy-secreta",
            defaultTaxRate = 0.19m
        });

    private static async Task<FiscalDocumentDto> EmitAsync(HttpClient client, string basePath)
    {
        var created = await client.PostAsJsonAsync($"{basePath}/documents", new
        {
            type = 0,
            idempotencyKey = Guid.NewGuid().ToString(),
            receiverTaxId = "800987654",
            receiverName = "Cliente SAS",
            lines = new[] { new { description = "Asesoría", quantity = 1m, unitPrice = 100000m } },
            receiver = new { identificationType = "31", isLegalEntity = true, email = "cliente@example.com" },
            payment = new { isCredit = false, methodCode = "47" }
        });
        Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var draft = await created.Content.ReadFromJsonAsync<FiscalDocumentDto>();
        var emitted = await client.PostAsync($"{basePath}/documents/{draft!.PublicId}/emit", null);
        emitted.EnsureSuccessStatusCode();
        return (await emitted.Content.ReadFromJsonAsync<FiscalDocumentDto>())!;
    }

    private static HttpRequestMessage Notice(string documentId, string issuerId, string secret = Secret)
    {
        var body = JsonSerializer.Serialize(new { id = "e1", type = "document.accepted", data = new { documentId, issuerId } });
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/invoicing/innoval/webhook")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Innoval-Timestamp", timestamp);
        request.Headers.Add("X-Innoval-Signature", Convert.ToHexString(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}"))).ToLowerInvariant());
        return request;
    }

    private async Task<string> TextAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(environment.PostgresConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (string)(await command.ExecuteScalarAsync())!;
    }

    [Fact]
    public async Task SignedNotice_AcceptsTheDocument_OnlyInTheCompanyThatOwnsTheIssuer()
    {
        var innoval = new FakeInnoval();
        using var baseFactory = new AccountingApiFactory(environment);
        using var factory = WithInnoval(baseFactory, innoval, AppRoleConnectionString());
        var (client, basePath) = await SignInAsync(factory, "10.9.0.1");
        var (otherClient, otherPath) = await SignInAsync(factory, "10.9.0.2");
        using var anonymous = factory.CreateClient();

        var connected = await ConnectAsync(client, basePath);
        var connectedBody = await connected.Content.ReadAsStringAsync();
        Assert.True(connected.StatusCode == HttpStatusCode.OK, connectedBody);
        Assert.DoesNotContain("secret", connectedBody);
        (await ConnectAsync(otherClient, otherPath)).EnsureSuccessStatusCode();

        var document = await EmitAsync(client, basePath);
        Assert.True(document.AwaitingProvider);
        innoval.Status = "accepted";
        var issuerId = await TextAsync($"""
            SELECT e.id_externo FROM emisores_facturacion e JOIN documentos_fiscales d ON d.empresa_id = e.empresa_id
            WHERE d.id_publico = '{document.PublicId}'
            """);
        var otherIssuerId = await TextAsync($"SELECT id_externo FROM emisores_facturacion WHERE id_externo <> '{issuerId}' ORDER BY id DESC LIMIT 1");

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.SendAsync(Notice(document.ExternalId!, issuerId, "otro-secreto"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await anonymous.SendAsync(Notice(document.ExternalId!, otherIssuerId))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await anonymous.SendAsync(Notice(document.ExternalId!, issuerId))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await anonymous.SendAsync(Notice(document.ExternalId!, issuerId))).StatusCode);

        var accepted = await client.GetFromJsonAsync<FiscalDocumentDto>($"{basePath}/documents/{document.PublicId}");
        Assert.Equal("Accepted", accepted!.Status);
        Assert.Equal("SETP1", accepted.OfficialNumber);
        Assert.Equal("1", await TextAsync($"""
            SELECT count(*)::text FROM eventos_documento_fiscal ev JOIN documentos_fiscales d ON d.id = ev.documento_fiscal_id
            WHERE d.id_publico = '{document.PublicId}' AND ev.tipo = 'accepted'
            """));

        var pdf = await client.GetAsync($"{basePath}/documents/{document.PublicId}/pdf");
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);

        // Otra empresa no lo ve, no lo emite, no lo anula ni lo descarga.
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"{otherPath}/documents/{document.PublicId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"{otherPath}/documents/{document.PublicId}/pdf")).StatusCode);
        foreach (var action in new[] { "emit", "refresh" })
            Assert.Equal(HttpStatusCode.NotFound,
                (await otherClient.PostAsync($"{otherPath}/documents/{document.PublicId}/{action}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.PostAsJsonAsync(
            $"{otherPath}/documents/{document.PublicId}/cancel", new { reason = "x" })).StatusCode);
    }

    [Fact]
    public async Task ConnectingAgain_ReplacesTheActiveIssuer()
    {
        using var baseFactory = new AccountingApiFactory(environment);
        using var factory = WithInnoval(baseFactory, new FakeInnoval(), AppRoleConnectionString());
        var (client, basePath) = await SignInAsync(factory, "10.9.0.3");

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{basePath}/issuer")).StatusCode);
        (await ConnectAsync(client, basePath)).EnsureSuccessStatusCode();
        (await ConnectAsync(client, basePath)).EnsureSuccessStatusCode();

        var issuer = await client.GetFromJsonAsync<InvoiceIssuerDto>($"{basePath}/issuer");
        Assert.Equal("900123456", issuer!.TaxId);
    }
}
