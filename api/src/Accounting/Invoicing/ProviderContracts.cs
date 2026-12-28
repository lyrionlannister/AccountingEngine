using Accounting.Domain.Invoicing;

namespace Accounting.Invoicing;

/// <summary>Datos de conexión ya descifrados en memoria; nunca se persisten ni se registran en logs.</summary>
public sealed record ProviderConnection(string Endpoint, string CredentialsJson, string SettingsJson, string? IssuerExternalId = null);

/// <summary>Foto inmutable del documento que ve el adaptador; sin entidades EF ni detalles del proveedor.</summary>
public sealed record ProviderInvoiceRequest(
    Guid DocumentPublicId, string CountryCode, string CurrencyCode, FiscalDocumentType Type,
    string Series, string IdempotencyKey, string IssuerTaxId, string IssuerName,
    string ReceiverTaxId, string ReceiverName, DateTimeOffset IssuedAt,
    IReadOnlyList<ProviderInvoiceLine> Lines, decimal Subtotal, decimal TaxTotal, decimal Total,
    FiscalReceiver? Receiver = null, FiscalPayment? Payment = null);

public sealed record ProviderInvoiceLine(string Description, string? ProductCode, decimal Quantity,
    decimal UnitPrice, decimal TaxRate, string TaxCode, decimal Subtotal, decimal TaxAmount);

public sealed record ProviderEmissionResult(bool Accepted, string? ExternalId, long? Consecutive,
    string? XmlReference, string? PdfReference, string? Error)
{
    /// <summary>El proveedor recibió el documento y lo valida aparte: el resultado llega por aviso o por consulta.</summary>
    public static ProviderEmissionResult InProgress(string externalId) =>
        new(false, externalId, null, null, null, null) { Pending = true };

    public bool Pending { get; private init; }
}

public enum ProviderDocumentStatus { Pending, Accepted, Rejected }

public sealed record ProviderStatusResult(ProviderDocumentStatus Status, string? ExternalId, string? Error,
    string? OfficialNumber = null, string? UniqueCode = null);

/// <summary>Con <paramref name="PendingExternalId"/> la anulación quedó en validación y aún no es definitiva.</summary>
public sealed record ProviderCancellationResult(bool Cancelled, string? Error, string? PendingExternalId = null);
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

public sealed record IssuerRegistration(string TaxId, string LegalName, long? NumberingRangeId,
    long? CreditNoteRangeId, IReadOnlyDictionary<string, string> Credentials);

public sealed record InvoiceNumberingRange(long Id, string? Prefix, bool Active);

/// <summary>Alta del emisor ante el proveedor. Las credenciales pasan de largo: el proveedor las guarda, aquí no.</summary>
public interface IInvoiceIssuerRegistrar
{
    string CountryCode { get; }
    string ProviderKey { get; }
    Task<string> RegisterAsync(IssuerRegistration registration, CancellationToken cancellationToken);
    Task<IReadOnlyList<InvoiceNumberingRange>> ListRangesAsync(string issuerExternalId, CancellationToken cancellationToken);
}

/// <summary>Lo que el proveedor exige de un borrador; se valida al crearlo y no al emitirlo.</summary>
public interface IInvoiceDraftPolicy
{
    string CountryCode { get; }
    string ProviderKey { get; }
    void EnsureValid(CreateFiscalDocumentInput input);
}

/// <summary>Resuelve el adaptador por país + clave de proveedor; país incorrecto se rechaza, nunca se sustituye.</summary>
public sealed class ElectronicInvoiceProviderRegistry(
    IEnumerable<IElectronicInvoiceEmitter> emitters,
    IEnumerable<IElectronicInvoiceCanceller> cancellers,
    IEnumerable<IElectronicInvoiceStatusQuery> statusQueries,
    IEnumerable<IElectronicInvoiceRepresentationDownloader> downloaders,
    IEnumerable<IInvoiceIssuerRegistrar>? registrars = null,
    IEnumerable<IInvoiceDraftPolicy>? draftPolicies = null)
{
    /// <summary>Proveedor del país que administra sus propios emisores, o null si se configura con credenciales.</summary>
    public IInvoiceIssuerRegistrar? FindRegistrarFor(string countryCode) =>
        registrars?.FirstOrDefault(e => string.Equals(e.CountryCode, countryCode, StringComparison.OrdinalIgnoreCase));

    public IInvoiceDraftPolicy? FindDraftPolicyFor(string countryCode, string providerKey) =>
        draftPolicies?.FirstOrDefault(e => Matches(e.CountryCode, e.ProviderKey, countryCode, providerKey));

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

public sealed class InvoiceIssuerNotConnectedException()
    : Exception("Conecta el emisor de facturación de la empresa antes de facturar.");

/// <summary>El proveedor no respondió: no se sabe si recibió la operación, así que se repite con la misma clave.</summary>
public sealed class InvoicingProviderUnavailableException(string message) : Exception(message);

/// <summary>El proveedor rechazó la operación por su contenido.</summary>
public sealed class InvoicingProviderRejectedException(string message) : Exception(message);

public sealed class InvoicingWebhookSignatureException()
    : Exception("La firma del aviso de facturación no es válida; el aviso fue rechazado.");
