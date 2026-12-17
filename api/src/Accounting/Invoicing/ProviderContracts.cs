using Accounting.Domain.Invoicing;

namespace Accounting.Invoicing;

/// <summary>Datos de conexión ya descifrados en memoria; nunca se persisten ni se registran en logs.</summary>
public sealed record ProviderConnection(string Endpoint, string CredentialsJson, string SettingsJson);

/// <summary>Foto inmutable del documento que ve el adaptador; sin entidades EF ni detalles del proveedor.</summary>
public sealed record ProviderInvoiceRequest(
    Guid DocumentPublicId, string CountryCode, string CurrencyCode, FiscalDocumentType Type,
    string Series, string IdempotencyKey, string IssuerTaxId, string IssuerName,
    string ReceiverTaxId, string ReceiverName, DateTimeOffset IssuedAt,
    IReadOnlyList<ProviderInvoiceLine> Lines, decimal Subtotal, decimal TaxTotal, decimal Total);

public sealed record ProviderInvoiceLine(string Description, string? ProductCode, decimal Quantity,
    decimal UnitPrice, decimal TaxRate, string TaxCode, decimal Subtotal, decimal TaxAmount);

public sealed record ProviderEmissionResult(bool Accepted, string? ExternalId, long? Consecutive,
    string? XmlReference, string? PdfReference, string? Error);

public sealed record ProviderStatusResult(string Status, string? ExternalId, string? Error);
public sealed record ProviderCancellationResult(bool Cancelled, string? Error);
public sealed record ProviderRepresentationResult(byte[]? Content, string? ContentType, string? Error);

/// <summary>Interfaces segregadas: un adaptador implementa solo lo que su proveedor soporta.</summary>
public interface IElectronicInvoiceEmitter
{
    string CountryCode { get; }
    string ProviderKey { get; }
    Task<ProviderEmissionResult> EmitAsync(ProviderConnection connection, ProviderInvoiceRequest request, CancellationToken cancellationToken);
}

public interface IElectronicInvoiceCanceller
{
    string CountryCode { get; }
    string ProviderKey { get; }
    Task<ProviderCancellationResult> CancelAsync(ProviderConnection connection, string externalId, string reason, CancellationToken cancellationToken);
}

public interface IElectronicInvoiceStatusQuery
{
    string CountryCode { get; }
    string ProviderKey { get; }
    Task<ProviderStatusResult> GetStatusAsync(ProviderConnection connection, string externalId, CancellationToken cancellationToken);
}

public interface IElectronicInvoiceRepresentationDownloader
{
    string CountryCode { get; }
    string ProviderKey { get; }
    Task<ProviderRepresentationResult> DownloadAsync(ProviderConnection connection, string externalId, string format, CancellationToken cancellationToken);
}

/// <summary>Resuelve el adaptador por país + clave de proveedor; país incorrecto se rechaza, nunca se sustituye.</summary>
public sealed class ElectronicInvoiceProviderRegistry(
    IEnumerable<IElectronicInvoiceEmitter> emitters,
    IEnumerable<IElectronicInvoiceCanceller> cancellers,
    IEnumerable<IElectronicInvoiceStatusQuery> statusQueries,
    IEnumerable<IElectronicInvoiceRepresentationDownloader> downloaders)
{
    public IElectronicInvoiceEmitter EmitterFor(string countryCode, string providerKey) =>
        emitters.FirstOrDefault(e => Matches(e.CountryCode, e.ProviderKey, countryCode, providerKey))
        ?? throw new InvoicingProviderNotFoundException(countryCode, providerKey);

    public IElectronicInvoiceCanceller CancellerFor(string countryCode, string providerKey) =>
        cancellers.FirstOrDefault(e => Matches(e.CountryCode, e.ProviderKey, countryCode, providerKey))
        ?? throw new InvoicingProviderNotFoundException(countryCode, providerKey);

    public IElectronicInvoiceStatusQuery StatusQueryFor(string countryCode, string providerKey) =>
        statusQueries.FirstOrDefault(e => Matches(e.CountryCode, e.ProviderKey, countryCode, providerKey))
        ?? throw new InvoicingProviderNotFoundException(countryCode, providerKey);

    public IElectronicInvoiceRepresentationDownloader DownloaderFor(string countryCode, string providerKey) =>
        downloaders.FirstOrDefault(e => Matches(e.CountryCode, e.ProviderKey, countryCode, providerKey))
        ?? throw new InvoicingProviderNotFoundException(countryCode, providerKey);

    private static bool Matches(string aCountry, string aKey, string country, string key) =>
        string.Equals(aCountry, country, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(aKey, key, StringComparison.OrdinalIgnoreCase);
}

public sealed class InvoicingProviderNotFoundException(string countryCode, string providerKey)
    : Exception($"No hay proveedor de facturación '{providerKey}' registrado para el país {countryCode}.")
{
    public string CountryCode { get; } = countryCode;
    public string ProviderKey { get; } = providerKey;
}

public sealed class InvoicingConfigurationNotFoundException()
    : Exception("La empresa no tiene configuración de facturación electrónica activa.");

public sealed class FiscalDocumentNotFoundException()
    : Exception("El documento fiscal no existe en la empresa activa.");

public sealed class FiscalDocumentIdempotencyConflictException()
    : Exception("Ya existe un documento fiscal distinto con la misma clave de idempotencia.");

public sealed class FiscalDocumentCountryMismatchException(string companyCountry, string documentCountry)
    : Exception($"El documento es de {documentCountry} y la empresa es de {companyCountry}.")
{
    public string CompanyCountry { get; } = companyCountry;
    public string DocumentCountry { get; } = documentCountry;
}
