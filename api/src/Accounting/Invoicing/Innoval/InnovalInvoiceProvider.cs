using System.Globalization;
using System.Text.Json;
using Accounting.Domain.Invoicing;
using Microsoft.Extensions.Options;

namespace Accounting.Invoicing.Innoval;

/// <summary>
/// Colombia por el servicio de facturación electrónica, que emite ante la DIAN con su proveedor tecnológico. El
/// número, el CUFE y el XML los produce ese servicio desde el rango autorizado del emisor; aquí no se calculan.
/// Emitir y anular son asíncronos: responde que lo recibió y el resultado llega por aviso o por consulta.
/// </summary>
public sealed class InnovalInvoiceProvider(IInnovalClient client, IOptions<InnovalOptions> options) :
    IElectronicInvoiceEmitter, IElectronicInvoiceCanceller, IElectronicInvoiceStatusQuery,
    IElectronicInvoiceRepresentationDownloader, IInvoiceIssuerRegistrar, IInvoiceDraftPolicy
{
    public string CountryCode => "CO";
    public string ProviderKey => "innoval";

    public async Task<string> RegisterAsync(IssuerRegistration registration, CancellationToken ct)
    {
        var issuer = await client.PostAsync("issuers", new
        {
            country = CountryCode,
            provider = options.Value.Provider,
            taxIdentification = registration.TaxId,
            legalName = registration.LegalName,
            mode = "tenant",
            numberingRangeId = registration.NumberingRangeId,
            creditNoteRangeId = registration.CreditNoteRangeId,
            credentials = registration.Credentials
        }, null, ct);
        return RequiredId(issuer);
    }

    public async Task<IReadOnlyList<InvoiceNumberingRange>> ListRangesAsync(string issuerExternalId, CancellationToken ct)
    {
        var response = await client.GetAsync($"issuers/{Uri.EscapeDataString(issuerExternalId)}/ranges", ct);
        if (!response.TryGetProperty("ranges", out var ranges) || ranges.ValueKind != JsonValueKind.Array) return [];
        return ranges.EnumerateArray().Select(r => new InvoiceNumberingRange(
            r.GetProperty("id").GetInt64(), Text(r, "prefix"),
            r.TryGetProperty("active", out var active) && active.ValueKind == JsonValueKind.True)).ToList();
    }

    public void EnsureValid(CreateFiscalDocumentInput input)
    {
        if (input.Type != FiscalDocumentType.Invoice)
            throw new ArgumentException("Solo se crean facturas de venta; la nota crédito se genera al anular una factura.");
        if (input.Receiver is not { } receiver || string.IsNullOrWhiteSpace(receiver.IdentificationType))
            throw new ArgumentException("El tipo de documento y el tipo de persona del cliente son obligatorios.");
        if (input.ReceiverName.Trim().Length > 200 || input.ReceiverTaxId.Trim().Length > 30)
            throw new ArgumentException("El nombre del cliente admite 200 caracteres y su documento, 30.");
        if (input.Payment is not { } payment || string.IsNullOrWhiteSpace(payment.MethodCode))
            throw new ArgumentException("La forma y el medio de pago son obligatorios.");
        if (payment.IsCredit && payment.DueDate is null)
            throw new ArgumentException("Una factura a crédito necesita fecha de vencimiento.");
        foreach (var line in input.Lines)
        {
            if (line.Description.Trim().Length > 300)
                throw new ArgumentException("La descripción de cada línea admite hasta 300 caracteres.");
            // El servicio recibe dos decimales: redondear aquí en silencio cambiaría el total de la factura.
            if (HasMoreThanTwoDecimals(line.Quantity) || HasMoreThanTwoDecimals(line.UnitPrice)
                || line.TaxRate is { } rate && HasMoreThanTwoDecimals(rate * 100))
                throw new ArgumentException("La cantidad, el precio y el porcentaje de impuesto admiten hasta dos decimales.");
        }
    }

    public async Task<ProviderEmissionResult> EmitAsync(ProviderConnection connection, ProviderInvoiceRequest request, CancellationToken ct)
    {
        if (request.Receiver is not { } receiver || request.Payment is not { } payment)
            return new(false, null, null, null, null, "Al documento le faltan los datos del cliente o del pago; créalo de nuevo.");
        try
        {
            var document = await client.PostAsync("documents", new
            {
                issuerId = connection.IssuerExternalId,
                recipient = new
                {
                    identificationType = receiver.IdentificationType,
                    identification = request.ReceiverTaxId,
                    personType = receiver.IsLegalEntity ? "legal" : "individual",
                    name = request.ReceiverName,
                    email = receiver.Email,
                    address = receiver.Address,
                    municipalityCode = receiver.MunicipalityCode
                },
                items = request.Lines.Select((l, i) => new
                {
                    referenceCode = l.ProductCode ?? (i + 1).ToString(CultureInfo.InvariantCulture),
                    name = l.Description,
                    quantity = Decimal(l.Quantity),
                    unitPrice = Decimal(l.UnitPrice),
                    taxes = new[] { new { code = l.TaxCode, rate = Decimal(l.TaxRate * 100) } }
                }),
                payments = new[]
                {
                    new
                    {
                        form = payment.IsCredit ? "credit" : "cash",
                        methodCode = payment.MethodCode,
                        amount = Decimal(request.Total),
                        dueDate = payment.DueDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    }
                }
            }, request.IdempotencyKey, ct);
            return ProviderEmissionResult.InProgress(RequiredId(document));
        }
        catch (InvoicingProviderRejectedException ex)
        {
            return new(false, null, null, null, null, ex.Message);
        }
    }

    public async Task<ProviderCancellationResult> CancelAsync(ProviderConnection connection, string externalId, string reason, CancellationToken ct)
    {
        // En Colombia una factura aceptada no se borra: se anula con una nota crédito, que también se valida.
        var note = await client.PostAsync($"documents/{Uri.EscapeDataString(externalId)}/void", new { reason }, null, ct);
        return ToStatus(note) switch
        {
            { Status: ProviderDocumentStatus.Accepted } => new(true, null),
            { Status: ProviderDocumentStatus.Rejected } rejected => new(false, rejected.Error),
            _ => new(false, null, RequiredId(note))
        };
    }

    public async Task<ProviderStatusResult> GetStatusAsync(ProviderConnection connection, string externalId, CancellationToken ct) =>
        ToStatus(await client.GetAsync($"documents/{Uri.EscapeDataString(externalId)}", ct));

    public async Task<ProviderRepresentationResult> DownloadAsync(ProviderConnection connection, string externalId, string format, CancellationToken ct)
    {
        var isPdf = format.Equals("pdf", StringComparison.OrdinalIgnoreCase);
        var content = await client.DownloadAsync($"documents/{Uri.EscapeDataString(externalId)}/{(isPdf ? "pdf" : "xml")}", ct);
        return new(content, isPdf ? "application/pdf" : "application/xml", null);
    }

    private static ProviderStatusResult ToStatus(JsonElement document) => new(
        Text(document, "status") switch
        {
            // Una factura anulada por fuera de EsQuadra sigue siendo una factura que fue aceptada.
            "accepted" or "voided" => ProviderDocumentStatus.Accepted,
            "rejected" => ProviderDocumentStatus.Rejected,
            _ => ProviderDocumentStatus.Pending
        },
        Text(document, "id"), Errors(document), Text(document, "officialNumber"), Text(document, "uniqueCode"));

    private static string? Errors(JsonElement document)
    {
        if (!document.TryGetProperty("providerErrors", out var errors) || errors.ValueKind != JsonValueKind.Array) return null;
        var text = string.Join("; ", errors.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()));
        return text.Length == 0 ? null : text;
    }

    private static string RequiredId(JsonElement element) => Text(element, "id")
        ?? throw new InvoicingProviderUnavailableException("El servicio de facturación respondió sin identificador.");

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string Decimal(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static bool HasMoreThanTwoDecimals(decimal value) => decimal.Round(value, 2) != value;
}
