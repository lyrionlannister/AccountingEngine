using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace Accounting.Invoicing.Mexico;

/// <summary>Cliente del PAC detrás de interfaz propia: en pruebas se sustituye por un fake, sin red.</summary>
public interface IPacClient
{
    Task<PacResponse> StampAsync(ProviderConnection connection, string cfdiXml, string idempotencyKey, CancellationToken ct);
    Task<PacResponse> CancelAsync(ProviderConnection connection, string uuid, string reason, CancellationToken ct);
    Task<PacResponse> GetStatusAsync(ProviderConnection connection, string uuid, CancellationToken ct);
    Task<PacResponse> DownloadAsync(ProviderConnection connection, string uuid, string format, CancellationToken ct);
}

public sealed record PacResponse(bool Ok, string? Uuid, string? Xml, string? PdfReference, string? Status, string? Error, byte[]? Content = null);

/// <summary>
/// Cliente HTTP genérico de PAC: endpoint y credenciales vienen de la configuración por empresa.
/// El contrato JSON exacto depende del PAC que Luis elija; este adaptador aísla ese detalle aquí.
/// </summary>
public sealed class HttpPacClient : IPacClient
{
    public Task<PacResponse> StampAsync(ProviderConnection c, string xml, string key, CancellationToken ct) =>
        SendAsync(c, "timbrar", new { xml, idempotencyKey = key }, ct, key);
    public Task<PacResponse> CancelAsync(ProviderConnection c, string uuid, string reason, CancellationToken ct) =>
        SendAsync(c, "cancelar", new { uuid, motivo = reason }, ct);
    public Task<PacResponse> GetStatusAsync(ProviderConnection c, string uuid, CancellationToken ct) =>
        SendAsync(c, "estado", new { uuid }, ct);
    public Task<PacResponse> DownloadAsync(ProviderConnection c, string uuid, string format, CancellationToken ct) =>
        SendAsync(c, "descargar", new { uuid, formato = format }, ct);

    private static async Task<PacResponse> SendAsync(ProviderConnection connection, string path, object body, CancellationToken ct, string? idempotencyKey = null)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{connection.Endpoint.TrimEnd('/')}/{path}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ExtractToken(connection.CredentialsJson));
        // La clave del documento, no una al azar: si cambia en cada intento, un reintento timbra dos veces.
        if (idempotencyKey is not null) request.Headers.Add("X-Idempotency-Key", idempotencyKey);
        request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var response = await http.SendAsync(request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            return new PacResponse(false, null, null, null, null, $"PAC respondió {(int)response.StatusCode}: {Truncate(text)}");
        using var json = JsonDocument.Parse(text);
        var root = json.RootElement;
        string? Get(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        return new PacResponse(true, Get("uuid"), Get("xml"), Get("pdfUrl"), Get("estado"), Get("error"));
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

    private static string Truncate(string text) => text.Length <= 500 ? text : text[..500];
}

/// <summary>Genera el CFDI 4.0 (sin sello: lo aplica el PAC con el CSD de la empresa).</summary>
public static class CfdiXmlBuilder
{
    private static readonly XNamespace Cfdi = "http://www.sat.gob.mx/cfd/4";

    public static string Build(ProviderInvoiceRequest r, string settingsJson)
    {
        var settings = ParseSettings(settingsJson);
        var conceptos = r.Lines.Select(l => new XElement(Cfdi + "Concepto",
            new XAttribute("ClaveProdServ", l.ProductCode ?? settings.GetValueOrDefault("claveProdServ", "01010101")),
            new XAttribute("Cantidad", Num(l.Quantity)), new XAttribute("ClaveUnidad", settings.GetValueOrDefault("claveUnidad", "E48")),
            new XAttribute("Descripcion", l.Description), new XAttribute("ValorUnitario", Num(l.UnitPrice)),
            new XAttribute("Importe", Num(l.Subtotal)), new XAttribute("ObjetoImp", l.TaxRate > 0 ? "02" : "01"),
            l.TaxRate > 0 ? new XElement(Cfdi + "Impuestos", new XElement(Cfdi + "Traslados",
                new XElement(Cfdi + "Traslado", new XAttribute("Base", Num(l.Subtotal)),
                    new XAttribute("Impuesto", l.TaxCode), new XAttribute("TipoFactor", "Tasa"),
                    new XAttribute("TasaOCuota", l.TaxRate.ToString("0.000000", CultureInfo.InvariantCulture)),
                    new XAttribute("Importe", Num(l.TaxAmount))))) : null));
        var doc = new XDocument(new XElement(Cfdi + "Comprobante",
            new XAttribute(XNamespace.Xmlns + "cfdi", Cfdi.NamespaceName),
            new XAttribute("Version", "4.0"), new XAttribute("Serie", r.Series),
            new XAttribute("Fecha", r.IssuedAt.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)),
            new XAttribute("Moneda", r.CurrencyCode), new XAttribute("SubTotal", Num(r.Subtotal)),
            new XAttribute("Total", Num(r.Total)),
            new XAttribute("TipoDeComprobante", r.Type == Domain.Invoicing.FiscalDocumentType.CreditNote ? "E" : "I"),
            new XAttribute("Exportacion", "01"),
            new XAttribute("MetodoPago", settings.GetValueOrDefault("metodoPago", "PUE")),
            new XAttribute("FormaPago", settings.GetValueOrDefault("formaPago", "03")),
            new XAttribute("LugarExpedicion", settings.GetValueOrDefault("lugarExpedicion", "")),
            new XElement(Cfdi + "Emisor", new XAttribute("Rfc", r.IssuerTaxId), new XAttribute("Nombre", r.IssuerName),
                new XAttribute("RegimenFiscal", settings.GetValueOrDefault("regimenFiscal", "601"))),
            new XElement(Cfdi + "Receptor", new XAttribute("Rfc", r.ReceiverTaxId), new XAttribute("Nombre", r.ReceiverName),
                new XAttribute("DomicilioFiscalReceptor", settings.GetValueOrDefault("domicilioFiscalReceptor", "")),
                new XAttribute("RegimenFiscalReceptor", settings.GetValueOrDefault("regimenFiscalReceptor", "616")),
                new XAttribute("UsoCFDI", settings.GetValueOrDefault("usoCfdi", "G03"))),
            new XElement(Cfdi + "Conceptos", conceptos),
            new XElement(Cfdi + "Impuestos", new XAttribute("TotalImpuestosTrasladados", Num(r.TaxTotal)))));
        return doc.ToString(SaveOptions.DisableFormatting);
    }

    private static string Num(decimal v) => v.ToString("0.00", CultureInfo.InvariantCulture);

    internal static Dictionary<string, string> ParseSettings(string json)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
            foreach (var p in doc.RootElement.EnumerateObject())
                if (p.Value.ValueKind == JsonValueKind.String) result[p.Name] = p.Value.GetString() ?? string.Empty;
        }
        catch (JsonException) { }
        return result;
    }
}

/// <summary>Adaptador México: CFDI 4.0 timbrado por PAC. Clave de proveedor configurable: "pac".</summary>
public sealed class MexicoPacInvoiceProvider(IPacClient pac) :
    IElectronicInvoiceEmitter, IElectronicInvoiceCanceller, IElectronicInvoiceStatusQuery, IElectronicInvoiceRepresentationDownloader
{
    public string CountryCode => "MX";
    public string ProviderKey => "pac";

    public async Task<ProviderEmissionResult> EmitAsync(ProviderConnection connection, ProviderInvoiceRequest request, CancellationToken ct)
    {
        if (request.CountryCode != "MX") return new(false, null, null, null, null, "El adaptador PAC solo emite documentos de México.");
        var xml = CfdiXmlBuilder.Build(request, connection.SettingsJson);
        var result = await pac.StampAsync(connection, xml, request.IdempotencyKey, ct);
        return result.Ok && !string.IsNullOrWhiteSpace(result.Uuid)
            ? new(true, result.Uuid, null, result.Xml, result.PdfReference, null)
            : new(false, null, null, null, null, result.Error ?? "El PAC no devolvió UUID.");
    }

    public async Task<ProviderCancellationResult> CancelAsync(ProviderConnection connection, string externalId, string reason, CancellationToken ct)
    {
        var result = await pac.CancelAsync(connection, externalId, reason, ct);
        return new(result.Ok, result.Error);
    }

    public async Task<ProviderStatusResult> GetStatusAsync(ProviderConnection connection, string externalId, CancellationToken ct)
    {
        var result = await pac.GetStatusAsync(connection, externalId, ct);
        return new(result.Ok ? ProviderDocumentStatus.Accepted : ProviderDocumentStatus.Pending, result.Uuid ?? externalId, result.Error);
    }

    public async Task<ProviderRepresentationResult> DownloadAsync(ProviderConnection connection, string externalId, string format, CancellationToken ct)
    {
        var result = await pac.DownloadAsync(connection, externalId, format, ct);
        return new(result.Content, format.Equals("pdf", StringComparison.OrdinalIgnoreCase) ? "application/pdf" : "application/xml", result.Error);
    }
}
