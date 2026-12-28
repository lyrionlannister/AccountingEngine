using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Accounting.Domain.Invoicing;
using Accounting.Invoicing;
using Accounting.Invoicing.Innoval;
using Accounting.Services;
using Microsoft.Extensions.Options;

namespace Accounting.Tests;

public class InnovalInvoicingTests
{
    private const string Secret = "secreto-de-avisos";

    private static readonly IOptions<InnovalOptions> Configured = Options.Create(new InnovalOptions
    {
        BaseUrl = "http://facturacion.test",
        ApiKey = "clave-de-api",
        WebhookSecret = Secret
    });

    private sealed class FakeClient : IInnovalClient
    {
        public List<(string Path, JsonElement Body, string? Key)> Posts { get; } = [];
        public string DocumentStatus { get; set; } = "validating";
        public string NoteStatus { get; set; } = "validating";
        public string Errors { get; set; } = "[]";
        public Exception? Failure { get; set; }

        public Task<JsonElement> PostAsync(string path, object body, string? idempotencyKey, CancellationToken ct)
        {
            Posts.Add((path, JsonSerializer.SerializeToElement(body), idempotencyKey));
            if (Failure is not null) throw Failure;
            return Task.FromResult(path == "issuers" ? Parse("""{"id":"emisor-1"}""")
                : path.EndsWith("/void") ? Document("nota-1", NoteStatus) : Document("doc-1", "validating"));
        }

        public Task<JsonElement> GetAsync(string path, CancellationToken ct) => Task.FromResult(
            path.EndsWith("/ranges") ? Parse("""{"ranges":[{"id":8,"prefix":"SETP","active":true}]}""")
            : path.EndsWith("nota-1") ? Document("nota-1", NoteStatus) : Document("doc-1", DocumentStatus));

        public Task<byte[]> DownloadAsync(string path, CancellationToken ct) => Task.FromResult(Encoding.UTF8.GetBytes(path));

        private JsonElement Document(string id, string status) => Parse(
            $$"""{"id":"{{id}}","status":"{{status}}","officialNumber":"SETP990000001","uniqueCode":"cufe-1","providerErrors":{{Errors}}}""");

        private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement.Clone();
    }

    private sealed record Setup(FiscalDocumentsService Service, FakeClient Client, FakeInvoiceIssuers Issuers);

    private static Setup Build(string role = "Admin")
    {
        var client = new FakeClient();
        var provider = new InnovalInvoiceProvider(client, Configured);
        var registry = new ElectronicInvoiceProviderRegistry([provider], [provider], [provider], [provider], [provider], [provider]);
        var issuers = new FakeInvoiceIssuers();
        return new Setup(new FiscalDocumentsService(new FiscalDocumentsServiceTests.FakeDocuments(),
            new FiscalDocumentsServiceTests.FakeConfigurations(), registry, new FiscalDocumentsServiceTests.FakeProtector(),
            new FakeCurrentCompanyContext(1, role, "CO"), issuers), client, issuers);
    }

    private static Task<InvoiceIssuerDto> ConnectAsync(Setup setup) => setup.Service.ConnectIssuerAsync(
        new ConnectIssuerInput("900123456", "Emisor SAS", 8, null,
            new Dictionary<string, string> { ["clientId"] = "c", ["password"] = "p" }, 0.19m, "actor"), CancellationToken.None);

    private static CreateFiscalDocumentInput Input(string key = "k-1") => new(FiscalDocumentType.Invoice, null, key,
        null, null, "800987654", "Cliente SAS", null, [new FiscalLineInput("Asesoría", "SRV1", 2m, 100000.50m, null, null)],
        "actor", new FiscalReceiver("31", true, "cliente@example.com", null, "11001"), new FiscalPayment(false, "47", null));

    private static async Task<FiscalDocumentDto> EmitAsync(Setup setup)
    {
        await ConnectAsync(setup);
        var draft = await setup.Service.CreateDraftAsync(Input(), CancellationToken.None);
        return await setup.Service.EmitAsync(draft.PublicId, "actor", CancellationToken.None);
    }

    [Fact]
    public async Task Emit_SendsCanonicalDocument_AndWaitsForTheResult()
    {
        var setup = Build();
        var emitted = await EmitAsync(setup);

        Assert.Equal("Sent", emitted.Status);
        Assert.True(emitted.AwaitingProvider);
        var (path, body, key) = setup.Client.Posts.Last();
        Assert.Equal("documents", path);
        Assert.Equal(emitted.PublicId.ToString(), key);
        Assert.Equal("emisor-1", body.GetProperty("issuerId").GetString());
        var item = body.GetProperty("items")[0];
        Assert.Equal("2.00", item.GetProperty("quantity").GetString());
        Assert.Equal("100000.50", item.GetProperty("unitPrice").GetString());
        Assert.Equal("19.00", item.GetProperty("taxes")[0].GetProperty("rate").GetString());
        Assert.Equal("238001.19", body.GetProperty("payments")[0].GetProperty("amount").GetString());
        Assert.Equal("900123456", setup.Issuers.Items.Single().TaxId);
    }

    [Fact]
    public async Task Refresh_WhenAccepted_StoresOfficialNumberAndCufe()
    {
        var setup = Build();
        var emitted = await EmitAsync(setup);
        setup.Client.DocumentStatus = "accepted";

        var synced = await setup.Service.RefreshAsync(emitted.PublicId, "actor", CancellationToken.None);

        Assert.Equal("Accepted", synced.Status);
        Assert.Equal("SETP990000001", synced.OfficialNumber);
        Assert.Equal("cufe-1", synced.UniqueCode);
        Assert.False(synced.AwaitingProvider);
    }

    [Fact]
    public async Task Emit_AfterRejection_UsesANewKey()
    {
        var setup = Build();
        var emitted = await EmitAsync(setup);
        setup.Client.DocumentStatus = "rejected";
        setup.Client.Errors = """["FAJ44a: NIT no autorizado"]""";
        var rejected = await setup.Service.RefreshAsync(emitted.PublicId, "actor", CancellationToken.None);
        Assert.Equal("Rejected", rejected.Status);
        Assert.Contains("FAJ44a", rejected.ProviderError);

        await setup.Service.EmitAsync(emitted.PublicId, "actor", CancellationToken.None);

        var keys = setup.Client.Posts.Where(p => p.Path == "documents").Select(p => p.Key).ToList();
        Assert.Equal([$"{emitted.PublicId}", $"{emitted.PublicId}-2"], keys);
    }

    [Fact]
    public async Task Emit_WhenTheServiceDoesNotAnswer_RetriesWithTheSameKey()
    {
        var setup = Build();
        await ConnectAsync(setup);
        var draft = await setup.Service.CreateDraftAsync(Input(), CancellationToken.None);
        setup.Client.Failure = new InvoicingProviderUnavailableException("sin respuesta");
        await Assert.ThrowsAsync<InvoicingProviderUnavailableException>(
            () => setup.Service.EmitAsync(draft.PublicId, "actor", CancellationToken.None));
        setup.Client.Failure = null;

        var emitted = await setup.Service.EmitAsync(draft.PublicId, "actor", CancellationToken.None);

        Assert.True(emitted.AwaitingProvider);
        Assert.Single(setup.Client.Posts.Where(p => p.Path == "documents").Select(p => p.Key).Distinct());
    }

    [Fact]
    public async Task Emit_WhileAwaiting_DoesNotSendAgain()
    {
        var setup = Build();
        var emitted = await EmitAsync(setup);
        await setup.Service.EmitAsync(emitted.PublicId, "actor", CancellationToken.None);
        Assert.Single(setup.Client.Posts, p => p.Path == "documents");
    }

    [Theory]
    [InlineData("accepted", "Cancelled")]
    [InlineData("rejected", "Accepted")]
    public async Task Cancel_IsFinalOnlyWhenTheCreditNoteIsValidated(string noteStatus, string expected)
    {
        var setup = Build();
        var emitted = await EmitAsync(setup);
        setup.Client.DocumentStatus = "accepted";
        await setup.Service.RefreshAsync(emitted.PublicId, "actor", CancellationToken.None);

        var pending = await setup.Service.CancelAsync(emitted.PublicId, "Error de captura", "actor", CancellationToken.None);
        Assert.Equal("Accepted", pending.Status);
        Assert.True(pending.CancellationPending);

        setup.Client.NoteStatus = noteStatus;
        Assert.True(await setup.Service.SyncFromProviderAsync("nota-1", "aviso", CancellationToken.None));
        var final = await setup.Service.GetAsync(emitted.PublicId, CancellationToken.None);
        Assert.Equal(expected, final!.Status);
        Assert.False(final.CancellationPending);
    }

    [Fact]
    public async Task ConnectIssuer_RequiresAdmin()
    {
        var setup = Build(role: "Accountant");
        await Assert.ThrowsAsync<InsufficientRoleException>(() => ConnectAsync(setup));
        Assert.Empty(setup.Client.Posts);
    }

    [Fact]
    public async Task CreateDraft_WithoutIssuer_IsRejected()
    {
        var setup = Build();
        await Assert.ThrowsAsync<InvoicingConfigurationNotFoundException>(
            () => setup.Service.CreateDraftAsync(Input(), CancellationToken.None));
    }

    public static TheoryData<CreateFiscalDocumentInput> InvalidDrafts() => new()
    {
        Input() with { Type = FiscalDocumentType.CreditNote },
        Input() with { Receiver = null },
        Input() with { Payment = null },
        Input() with { Payment = new FiscalPayment(true, "47", null) },
        Input() with { Lines = [new FiscalLineInput("Asesoría", null, 1.005m, 100m, null, null)] },
        Input() with { Lines = [new FiscalLineInput("Asesoría", null, 1m, 100.123m, null, null)] }
    };

    [Theory]
    [MemberData(nameof(InvalidDrafts))]
    public async Task CreateDraft_WithDataTheProviderWouldReject_Throws(CreateFiscalDocumentInput input)
    {
        var setup = Build();
        await ConnectAsync(setup);
        await Assert.ThrowsAsync<ArgumentException>(() => setup.Service.CreateDraftAsync(input, CancellationToken.None));
    }

    private static string Sign(string timestamp, string body, string secret = Secret) => Convert.ToHexString(
        HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}"))).ToLowerInvariant();

    private const string Notice = """{"id":"e1","type":"document.accepted","data":{"documentId":"doc-1","issuerId":"emisor-1"}}""";

    [Fact]
    public async Task Webhook_ValidSignature_ResolvesTheCompanyFromTheStoredIssuer()
    {
        var setup = Build();
        await ConnectAsync(setup);
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var target = await new InnovalWebhookService(Configured, setup.Issuers)
            .ResolveAsync(Notice, now, Sign(now, Notice), CancellationToken.None);
        Assert.Equal(new InnovalWebhookTarget(1, "doc-1"), target);
    }

    [Theory]
    [InlineData(0, "otro-secreto")]
    [InlineData(-600, Secret)]
    public async Task Webhook_BadSignatureOrOldTimestamp_IsRejected(int offsetSeconds, string secret)
    {
        var timestamp = DateTimeOffset.UtcNow.AddSeconds(offsetSeconds).ToUnixTimeSeconds().ToString();
        await Assert.ThrowsAsync<InvoicingWebhookSignatureException>(() =>
            new InnovalWebhookService(Configured, new FakeInvoiceIssuers())
                .ResolveAsync(Notice, timestamp, Sign(timestamp, Notice, secret), CancellationToken.None));
    }

    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }

    [Fact]
    public async Task Client_AuthenticatesAndSendsTheIdempotencyKey()
    {
        var handler = new StubHandler(HttpStatusCode.Accepted, """{"id":"doc-1"}""");
        await new HttpInnovalClient(Configured, handler).PostAsync("documents", new { }, "clave-1", CancellationToken.None);
        Assert.Equal("http://facturacion.test/v1/documents", handler.Request!.RequestUri!.ToString());
        Assert.Equal("clave-de-api", handler.Request.Headers.GetValues("X-Api-Key").Single());
        Assert.Equal("clave-1", handler.Request.Headers.GetValues("Idempotency-Key").Single());
    }

    [Fact]
    public async Task Client_DistinguishesUnavailableFromRejected()
    {
        await Assert.ThrowsAsync<InvoicingProviderUnavailableException>(() =>
            new HttpInnovalClient(Configured, new StubHandler(HttpStatusCode.BadGateway, "<html>")).GetAsync("x", CancellationToken.None));
        var rejected = await Assert.ThrowsAsync<InvoicingProviderRejectedException>(() =>
            new HttpInnovalClient(Configured, new StubHandler(HttpStatusCode.Conflict, """{"message":"El emisor está inactivo"}"""))
                .GetAsync("x", CancellationToken.None));
        Assert.Equal("El emisor está inactivo", rejected.Message);
    }

    [Fact]
    public async Task Client_WithoutConfiguration_DoesNotCall() =>
        await Assert.ThrowsAsync<InvoicingProviderUnavailableException>(() =>
            new HttpInnovalClient(Options.Create(new InnovalOptions())).GetAsync("x", CancellationToken.None));
}
