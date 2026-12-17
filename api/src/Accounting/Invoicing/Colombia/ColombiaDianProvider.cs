using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Accounting.Invoicing.Mexico;

namespace Accounting.Invoicing.Colombia;

/// <summary>Cliente del proveedor tecnológico DIAN detrás de interfaz propia: fake en pruebas, sin red.</summary>
public interface IDianProviderClient
{
    Task<DianResponse> SendAsync(ProviderConnection connection, string ublXml, string cufe, string idempotencyKey, CancellationToken ct);
    Task<DianResponse> SendCreditNoteAsync(ProviderConnection connection, string cufe, string reason, CancellationToken ct);
    Task<DianResponse> GetStatusAsync(ProviderConnection connection, string cufe, CancellationToken ct);
    Task<DianResponse> DownloadAsync(ProviderConnection connection, string cufe, string format, CancellationToken ct);
}

public sealed record DianResponse(bool Ok, string? Cufe, string? Xml, string? PdfReference, string? Status, string? Error, byte[]? Content = null);

/// <summary>Cliente HTTP genérico de proveedor tecnológico; endpoint y credenciales por empresa.</summary>
public sealed class HttpDianProviderClient : IDianProviderClient
{
    public Task<DianResponse> SendAsync(ProviderConnection c, string xml, string cufe, string key, CancellationToken ct) =>
        SendAsync(c, "enviar", new { xml, cufe, idempotencyKey = key }, ct);
    public Task<DianResponse> SendCreditNoteAsync(ProviderConnection c, string cufe, string reason, CancellationToken ct) =>
        SendAsync(c, "nota-credito", new { cufe, motivo = reason }, ct);
    public Task<DianResponse> GetStatusAsync(ProviderConnection c, string cufe, CancellationToken ct) =>
        SendAsync(c, "estado", new { cufe }, ct);
    public Task<DianResponse> DownloadAsync(ProviderConnection c, string cufe, string format, CancellationToken ct) =>
        SendAsync(c, "descargar", new { cufe, formato = format }, ct);

    private static async Task<DianResponse> SendAsync(ProviderConnection connection, string path, object body, CancellationToken ct)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{connection.Endpoint.TrimEnd('/')}/{path}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ExtractToken(connection.CredentialsJson));
        request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var response = await http.SendAsync(request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            return new DianResponse(false, null, null, null, null, $"Proveedor DIAN respondió {(int)response.StatusCode}: {(text.Length <= 500 ? text : text[..500])}");
        using var json = JsonDocument.Parse(text);
        var root = json.RootElement;
        string? Get(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        return new DianResponse(true, Get("cufe"), Get("xml"), Get("pdfUrl"), Get("estado"), Get("error"));
    }

    private static string ExtractToken(string credentialsJson)
    {
        try
        {
            using var json = JsonDocument.Parse(credentialsJson);
            return json.RootElement.TryGetProperty("token", out var t) ? t.GetString() ?? string.Empty : credentialsJson;
        }
        catch (JsonException) { return credentialsJson; }
    }
}

/// <summary>CUFE según anexo técnico DIAN: SHA-384 de la concatenación de campos + clave técnica.</summary>
public static class CufeCalculator
{
    public static string Compute(ProviderInvoiceRequest r, string consecutive, string technicalKey)
    {
        var raw = string.Concat(consecutive,
            r.IssuedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            r.IssuedAt.ToString("HH:mm:ss-05:00", CultureInfo.InvariantCulture),
            Num(r.Subtotal), "01", Num(r.TaxTotal), "04", "0.00", "03", "0.00",
            Num(r.Total), r.IssuerTaxId, r.ReceiverTaxId, technicalKey, "2");
        return Convert.ToHexString(SHA384.HashData(Encoding.UTF8.GetBytes(raw))).ToLowerInvariant();
    }
    private static string Num(decimal v) => v.ToString("0.00", CultureInfo.InvariantCulture);
}

/// <summary>Genera factura UBL 2.1 DIAN (sin firma: la aplica el proveedor tecnológico).</summary>
public static class UblXmlBuilder
{
    private static readonly XNamespace Inv = "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2";
    private static readonly XNamespace Cac = "urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2";
    private static readonly XNamespace Cbc = "urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2";

    public static string Build(ProviderInvoiceRequest r, string cufe, string consecutive, string settingsJson)
    {
        var settings = CfdiXmlBuilder.ParseSettings(settingsJson);
        var lines = r.Lines.Select((l, i) => new XElement(Cac + "InvoiceLine",
            new XElement(Cbc + "ID", i + 1),
            new XElement(Cbc + "InvoicedQuantity", new XAttribute("unitCode", settings.GetValueOrDefault("unidad", "EA")), Num(l.Quantity)),
            new XElement(Cbc + "LineExtensionAmount", new XAttribute("currencyID", r.CurrencyCode), Num(l.Subtotal)),
            new XElement(Cac + "TaxTotal",
                new XElement(Cbc + "TaxAmount", new XAttribute("currencyID", r.CurrencyCode), Num(l.TaxAmount)),
                new XElement(Cac + "TaxSubtotal",
                    new XElement(Cbc + "TaxableAmount", new XAttribute("currencyID", r.CurrencyCode), Num(l.Subtotal)),
                    new XElement(Cbc + "TaxAmount", new XAttribute("currencyID", r.CurrencyCode), Num(l.TaxAmount)),
                    new XElement(Cac + "TaxCategory",
                        new XElement(Cbc + "Percent", (l.TaxRate * 100).ToString("0.00", CultureInfo.InvariantCulture)),
                        new XElement(Cac + "TaxScheme", new XElement(Cbc + "ID", l.TaxCode), new XElement(Cbc + "Name", "IVA"))))),
            new XElement(Cac + "Item", new XElement(Cbc + "Description", l.Description),
                new XElement(Cac + "SellersItemIdentification", new XElement(Cbc + "ID", l.ProductCode ?? (i + 1).ToString(CultureInfo.InvariantCulture)))),
            new XElement(Cac + "Price", new XElement(Cbc + "PriceAmount", new XAttribute("currencyID", r.CurrencyCode), Num(l.UnitPrice)))));
        var doc = new XDocument(new XElement(Inv + "Invoice",
            new XAttribute(XNamespace.Xmlns + "cac", Cac.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "cbc", Cbc.NamespaceName),
            new XElement(Cbc + "UBLVersionID", "UBL 2.1"),
            new XElement(Cbc + "CustomizationID", "10"),
            new XElement(Cbc + "ProfileID", "DIAN 2.1: Factura Electrónica de Venta"),
            new XElement(Cbc + "ID", consecutive),
            new XElement(Cbc + "UUID", new XAttribute("schemeName", "CUFE-SHA384"), cufe),
            new XElement(Cbc + "IssueDate", r.IssuedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            new XElement(Cbc + "IssueTime", r.IssuedAt.ToString("HH:mm:ss-05:00", CultureInfo.InvariantCulture)),
            new XElement(Cbc + "InvoiceTypeCode", "01"),
            new XElement(Cbc + "DocumentCurrencyCode", r.CurrencyCode),
            Party("AccountingSupplierParty", r.IssuerTaxId, r.IssuerName),
            Party("AccountingCustomerParty", r.ReceiverTaxId, r.ReceiverName),
            new XElement(Cac + "TaxTotal",
                new XElement(Cbc + "TaxAmount", new XAttribute("currencyID", r.CurrencyCode), Num(r.TaxTotal))),
            new XElement(Cac + "LegalMonetaryTotal",
                new XElement(Cbc + "LineExtensionAmount", new XAttribute("currencyID", r.CurrencyCode), Num(r.Subtotal)),
                new XElement(Cbc + "TaxExclusiveAmount", new XAttribute("currencyID", r.CurrencyCode), Num(r.Subtotal)),
                new XElement(Cbc + "TaxInclusiveAmount", new XAttribute("currencyID", r.CurrencyCode), Num(r.Total)),
                new XElement(Cbc + "PayableAmount", new XAttribute("currencyID", r.CurrencyCode), Num(r.Total))),
            lines));
        return doc.ToString(SaveOptions.DisableFormatting);
    }

    private static XElement Party(string name, string taxId, string partyName) => new(Cac + name,
        new XElement(Cac + "Party",
            new XElement(Cac + "PartyName", new XElement(Cbc + "Name", partyName)),
            new XElement(Cac + "PartyTaxScheme",
                new XElement(Cbc + "RegistrationName", partyName),
                new XElement(Cbc + "CompanyID", taxId),
                new XElement(Cac + "TaxScheme", new XElement(Cbc + "ID", "01"), new XElement(Cbc + "Name", "IVA")))));

    private static string Num(decimal v) => v.ToString("0.00", CultureInfo.InvariantCulture);
}

/// <summary>Adaptador Colombia: UBL 2.1 + CUFE vía proveedor tecnológico DIAN. Anular = nota crédito.</summary>
public sealed class ColombiaDianInvoiceProvider(IDianProviderClient client) :
    IElectronicInvoiceEmitter, IElectronicInvoiceCanceller, IElectronicInvoiceStatusQuery, IElectronicInvoiceRepresentationDownloader
{
    public string CountryCode => "CO";
    public string ProviderKey => "dian";

    public async Task<ProviderEmissionResult> EmitAsync(ProviderConnection connection, ProviderInvoiceRequest request, CancellationToken ct)
    {
        if (request.CountryCode != "CO") return new(false, null, null, null, null, "El adaptador DIAN solo emite documentos de Colombia.");
        var settings = CfdiXmlBuilder.ParseSettings(connection.SettingsJson);
        var consecutive = settings.GetValueOrDefault("prefijo", request.Series) +
            settings.GetValueOrDefault("consecutivo", "1");
        var technicalKey = ExtractTechnicalKey(connection.CredentialsJson);
        if (string.IsNullOrWhiteSpace(technicalKey))
            return new(false, null, null, null, null, "Falta la clave técnica DIAN en las credenciales de la empresa.");
        var cufe = CufeCalculator.Compute(request, consecutive, technicalKey);
        var xml = UblXmlBuilder.Build(request, cufe, consecutive, connection.SettingsJson);
        var result = await client.SendAsync(connection, xml, cufe, request.IdempotencyKey, ct);
        long? number = long.TryParse(new string(consecutive.Where(char.IsDigit).ToArray()), out var n) ? n : null;
        return result.Ok
            ? new(true, result.Cufe ?? cufe, number, result.Xml, result.PdfReference, null)
            : new(false, null, null, null, null, result.Error ?? "El proveedor DIAN rechazó el documento.");
    }

    public async Task<ProviderCancellationResult> CancelAsync(ProviderConnection connection, string externalId, string reason, CancellationToken ct)
    {
        // En Colombia una factura aceptada no se borra: se anula con nota crédito referenciando el CUFE.
        var result = await client.SendCreditNoteAsync(connection, externalId, reason, ct);
        return new(result.Ok, result.Error);
    }

    public async Task<ProviderStatusResult> GetStatusAsync(ProviderConnection connection, string externalId, CancellationToken ct)
    {
        var result = await client.GetStatusAsync(connection, externalId, ct);
        return new(result.Status ?? (result.Ok ? "accepted" : "unknown"), result.Cufe ?? externalId, result.Error);
    }

    public async Task<ProviderRepresentationResult> DownloadAsync(ProviderConnection connection, string externalId, string format, CancellationToken ct)
    {
        var result = await client.DownloadAsync(connection, externalId, format, ct);
        return new(result.Content, format.Equals("pdf", StringComparison.OrdinalIgnoreCase) ? "application/pdf" : "application/xml", result.Error);
    }

    private static string ExtractTechnicalKey(string credentialsJson)
    {
        try
        {
            using var json = JsonDocument.Parse(credentialsJson);
            return json.RootElement.TryGetProperty("claveTecnica", out var v) ? v.GetString() ?? string.Empty : string.Empty;
        }
        catch (JsonException) { return string.Empty; }
    }
}
