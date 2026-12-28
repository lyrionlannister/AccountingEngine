using Accounting.Domain.Invoicing;
using Accounting.Invoicing;
using Accounting.Invoicing.Mexico;

namespace Accounting.Tests;

public class FiscalDocumentsServiceTests
{
    internal sealed class FakeDocuments : IFiscalDocumentRepository
    {
        public List<FiscalDocument> Docs { get; } = new();
        public Task<FiscalDocument?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken ct) =>
            Task.FromResult(Docs.FirstOrDefault(d => d.CompanyId == companyId && d.PublicId == publicId));
        public Task<FiscalDocument?> FindByIdempotencyKeyAsync(long companyId, string key, CancellationToken ct) =>
            Task.FromResult(Docs.FirstOrDefault(d => d.CompanyId == companyId && d.IdempotencyKey == key));
        public Task<FiscalDocument?> FindByProviderIdAsync(long companyId, string providerId, CancellationToken ct) =>
            Task.FromResult(Docs.FirstOrDefault(d => d.CompanyId == companyId
                && (d.ExternalId == providerId || d.CancellationExternalId == providerId)));
        public Task<(IReadOnlyList<FiscalDocument>, int)> ListAsync(long companyId, int page, int pageSize, CancellationToken ct)
        {
            var filtered = Docs.Where(d => d.CompanyId == companyId).ToList();
            return Task.FromResult(((IReadOnlyList<FiscalDocument>)filtered, filtered.Count));
        }
        public Task AddAsync(FiscalDocument document, CancellationToken ct) { Docs.Add(document); return Task.CompletedTask; }
        public Task SaveAsync(CancellationToken ct) => Task.CompletedTask;
    }

    internal sealed class FakeConfigurations : ICompanyInvoicingConfigurationRepository
    {
        public CompanyInvoicingConfiguration? Config { get; set; }
        public Task<CompanyInvoicingConfiguration?> FindActiveAsync(long companyId, CancellationToken ct) =>
            Task.FromResult(Config is not null && Config.CompanyId == companyId ? Config : null);
        public Task AddAsync(CompanyInvoicingConfiguration configuration, CancellationToken ct) { Config = configuration; return Task.CompletedTask; }
        public Task SaveAsync(CancellationToken ct) => Task.CompletedTask;
    }

    internal sealed class FakeProtector : ICredentialProtector
    {
        public string Protect(string plaintext) => "enc:" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(plaintext));
        public string Unprotect(string protectedValue) =>
            System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(protectedValue[4..]));
    }

    private sealed class FakeProvider(string country = "MX", string key = "pac", bool accept = true) :
        IElectronicInvoiceEmitter, IElectronicInvoiceCanceller, IElectronicInvoiceStatusQuery, IElectronicInvoiceRepresentationDownloader
    {
        public string CountryCode => country;
        public string ProviderKey => key;
        public int EmitCalls { get; private set; }
        public Task<ProviderEmissionResult> EmitAsync(ProviderConnection c, ProviderInvoiceRequest r, CancellationToken ct)
        {
            EmitCalls++;
            return Task.FromResult(accept
                ? new ProviderEmissionResult(true, "UUID-123", 7, "xml-ref", "pdf-ref", null)
                : new ProviderEmissionResult(false, null, null, null, null, "Rechazo del proveedor"));
        }
        public Task<ProviderCancellationResult> CancelAsync(ProviderConnection c, string id, string reason, CancellationToken ct) =>
            Task.FromResult(new ProviderCancellationResult(true, null));
        public Task<ProviderStatusResult> GetStatusAsync(ProviderConnection c, string id, CancellationToken ct) =>
            Task.FromResult(new ProviderStatusResult(ProviderDocumentStatus.Accepted, id, null));
        public Task<ProviderRepresentationResult> DownloadAsync(ProviderConnection c, string id, string format, CancellationToken ct) =>
            Task.FromResult(new ProviderRepresentationResult(Array.Empty<byte>(), "application/pdf", null));
    }

    private static (FiscalDocumentsService Service, FakeDocuments Docs, FakeProvider Provider) Build(
        string country = "MX", string providerKey = "pac", bool accept = true, long companyId = 1)
    {
        var docs = new FakeDocuments();
        var provider = new FakeProvider(country, providerKey, accept);
        var registry = new ElectronicInvoiceProviderRegistry(
            new IElectronicInvoiceEmitter[] { provider }, new IElectronicInvoiceCanceller[] { provider },
            new IElectronicInvoiceStatusQuery[] { provider }, new IElectronicInvoiceRepresentationDownloader[] { provider });
        var service = new FiscalDocumentsService(docs, new FakeConfigurations(), registry, new FakeProtector(),
            new FakeCurrentCompanyContext(companyId, "Admin", country), new FakeInvoiceIssuers());
        return (service, docs, provider);
    }

    private static CreateFiscalDocumentInput Input(string key = "k-1") => new(
        FiscalDocumentType.Invoice, "A", key, "AAA010101AAA", "Emisor SA", "BBB020202BBB", "Receptor SA",
        new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero), new[] { new FiscalLineInput("Servicio", "84111506", 2, 100m, null, null) }, "actor-1");

    private static async Task ConfigureAsync(FiscalDocumentsService service, string providerKey = "pac") =>
        await service.UpsertConfigurationAsync(new UpsertInvoicingConfigurationInput(
            providerKey, "https://proveedor.example", "{\"token\":\"secreto\"}", "{}", 0.16m), CancellationToken.None);

    [Fact]
    public async Task Emit_Accepted_StoresExternalId()
    {
        var (service, _, _) = Build();
        await ConfigureAsync(service);
        var draft = await service.CreateDraftAsync(Input(), CancellationToken.None);
        var emitted = await service.EmitAsync(draft.PublicId, "actor-1", CancellationToken.None);
        Assert.Equal("Accepted", emitted.Status);
        Assert.Equal("UUID-123", emitted.ExternalId);
        Assert.Equal(232m, emitted.Total);
    }

    [Fact]
    public async Task Emit_Rejected_StoresProviderError()
    {
        var (service, _, _) = Build(accept: false);
        await ConfigureAsync(service);
        var draft = await service.CreateDraftAsync(Input(), CancellationToken.None);
        var emitted = await service.EmitAsync(draft.PublicId, "actor-1", CancellationToken.None);
        Assert.Equal("Rejected", emitted.Status);
        Assert.Contains("Rechazo", emitted.ProviderError);
    }

    [Fact]
    public async Task CreateAndEmit_RetryWithSameKey_DoesNotDuplicate()
    {
        var (service, docs, provider) = Build();
        await ConfigureAsync(service);
        var first = await service.CreateDraftAsync(Input(), CancellationToken.None);
        var second = await service.CreateDraftAsync(Input(), CancellationToken.None);
        Assert.Equal(first.PublicId, second.PublicId);
        Assert.Single(docs.Docs);
        await service.EmitAsync(first.PublicId, "actor-1", CancellationToken.None);
        await service.EmitAsync(first.PublicId, "actor-1", CancellationToken.None);
        Assert.Equal(1, provider.EmitCalls);
    }

    [Fact]
    public async Task Cancel_AcceptedDocument_Cancels()
    {
        var (service, _, _) = Build();
        await ConfigureAsync(service);
        var draft = await service.CreateDraftAsync(Input(), CancellationToken.None);
        await service.EmitAsync(draft.PublicId, "actor-1", CancellationToken.None);
        var cancelled = await service.CancelAsync(draft.PublicId, "Error de captura", "actor-1", CancellationToken.None);
        Assert.Equal("Cancelled", cancelled.Status);
    }

    [Fact]
    public async Task Get_OtherCompanyDocument_ReturnsNull()
    {
        var (service, docs, _) = Build(companyId: 1);
        await ConfigureAsync(service);
        var draft = await service.CreateDraftAsync(Input(), CancellationToken.None);
        var (otherService, _, _) = Build(companyId: 2);
        // Mismo almacén, otra empresa: el aislamiento es por CompanyId.
        var isolated = new FiscalDocumentsService(docs, new FakeConfigurations(),
            new ElectronicInvoiceProviderRegistry(Array.Empty<IElectronicInvoiceEmitter>(),
                Array.Empty<IElectronicInvoiceCanceller>(), Array.Empty<IElectronicInvoiceStatusQuery>(),
                Array.Empty<IElectronicInvoiceRepresentationDownloader>()),
            new FakeProtector(), new FakeCurrentCompanyContext(2, "Admin", "MX"), new FakeInvoiceIssuers());
        Assert.Null(await isolated.GetAsync(draft.PublicId, CancellationToken.None));
        Assert.NotNull(otherService);
    }

    [Fact]
    public async Task Configure_ProviderFromOtherCountry_IsRejected()
    {
        var (service, _, _) = Build(country: "MX", providerKey: "pac");
        await Assert.ThrowsAsync<InvoicingProviderNotFoundException>(() =>
            service.UpsertConfigurationAsync(new UpsertInvoicingConfigurationInput(
                "dian", "https://proveedor.example", "{\"token\":\"x\"}", "{}", 0.19m), CancellationToken.None));
    }

    [Fact]
    public void CfdiXml_ContainsVersionAndTotals()
    {
        var request = new ProviderInvoiceRequest(Guid.NewGuid(), "MX", "MXN", FiscalDocumentType.Invoice,
            "A", "k", "AAA010101AAA", "Emisor", "BBB020202BBB", "Receptor", DateTimeOffset.UtcNow,
            new[] { new ProviderInvoiceLine("Servicio", null, 1, 100m, 0.16m, "002", 100m, 16m) }, 100m, 16m, 116m);
        var xml = CfdiXmlBuilder.Build(request, "{}");
        Assert.Contains("Version=\"4.0\"", xml);
        Assert.Contains("Total=\"116.00\"", xml);
    }
}

internal sealed class FakeInvoiceIssuers : IInvoiceIssuerRepository
{
    public List<InvoiceIssuer> Items { get; } = [];
    public Task<InvoiceIssuer?> FindActiveAsync(long companyId, CancellationToken ct) =>
        Task.FromResult(Items.FirstOrDefault(i => i.CompanyId == companyId && i.IsActive));
    public Task ReplaceActiveAsync(InvoiceIssuer issuer, CancellationToken ct)
    {
        foreach (var previous in Items.Where(i => i.CompanyId == issuer.CompanyId)) previous.Deactivate();
        Items.Add(issuer);
        return Task.CompletedTask;
    }
    public Task<long?> FindCompanyIdByExternalIdAsync(string externalId, CancellationToken ct) =>
        Task.FromResult(Items.Where(i => i.ExternalId == externalId).Select(i => (long?)i.CompanyId).FirstOrDefault());
}
