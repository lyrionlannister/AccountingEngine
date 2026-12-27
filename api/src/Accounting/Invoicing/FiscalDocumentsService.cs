using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Accounting.Domain.Invoicing;
using Accounting.Domain.Notifications;
using Accounting.Notifications;
using Accounting.Services;
using Shared;

namespace Accounting.Invoicing;

public sealed record FiscalLineInput(string Description, string? ProductCode, decimal Quantity,
    decimal UnitPrice, decimal? TaxRate, string? TaxCode);

public sealed record CreateFiscalDocumentInput(FiscalDocumentType Type, string Series, string IdempotencyKey,
    string IssuerTaxId, string IssuerName, string ReceiverTaxId, string ReceiverName,
    DateTimeOffset? IssuedAt, IReadOnlyList<FiscalLineInput> Lines, string Actor);

public sealed record FiscalDocumentDto(Guid PublicId, string CountryCode, string CurrencyCode, string Type,
    string Status, string Series, long? Consecutive, string? ExternalId, string ReceiverTaxId, string ReceiverName,
    DateTimeOffset IssuedAt, decimal Subtotal, decimal TaxTotal, decimal Total, string? ProviderError,
    string? XmlReference, string? PdfReference);

public sealed record InvoicingConfigurationDto(string CountryCode, string ProviderKey, string Endpoint,
    string SettingsJson, decimal DefaultTaxRate, bool HasCredentials);

public sealed record UpsertInvoicingConfigurationInput(string ProviderKey, string Endpoint,
    string? CredentialsJson, string SettingsJson, decimal DefaultTaxRate);

/// <summary>
/// Caso de uso de facturación: crea borradores idempotentes y emite/anula vía el adaptador del país.
/// No conoce PAC ni DIAN: solo las interfaces segregadas y el registro por país + proveedor.
/// </summary>
public sealed class FiscalDocumentsService(
    IFiscalDocumentRepository documents,
    ICompanyInvoicingConfigurationRepository configurations,
    ElectronicInvoiceProviderRegistry providers,
    ICredentialProtector credentials,
    ICurrentCompanyContext currentCompany,
    ISystemNotifier? notifier = null)
{
    public async Task<InvoicingConfigurationDto> UpsertConfigurationAsync(UpsertInvoicingConfigurationInput input, CancellationToken ct)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");
        // Validar que el adaptador existe para el país de la empresa antes de guardar (país incorrecto → rechazo).
        _ = providers.EmitterFor(currentCompany.CountryCode, input.ProviderKey);
        var existing = await configurations.FindActiveAsync(currentCompany.CompanyId, ct);
        var encrypted = string.IsNullOrWhiteSpace(input.CredentialsJson) ? null : credentials.Protect(input.CredentialsJson);
        if (existing is null)
        {
            if (encrypted is null) throw new ArgumentException("Las credenciales del proveedor son obligatorias al configurar por primera vez.");
            existing = CompanyInvoicingConfiguration.Create(currentCompany.CompanyId, currentCompany.CountryCode,
                input.ProviderKey, input.Endpoint, encrypted, input.SettingsJson, input.DefaultTaxRate);
            await configurations.AddAsync(existing, ct);
        }
        else
        {
            existing.Update(input.ProviderKey, input.Endpoint, encrypted, input.SettingsJson, input.DefaultTaxRate);
            await configurations.SaveAsync(ct);
        }
        return ToDto(existing);
    }

    public async Task<InvoicingConfigurationDto?> GetConfigurationAsync(CancellationToken ct)
    {
        var config = await configurations.FindActiveAsync(currentCompany.CompanyId, ct);
        return config is null ? null : ToDto(config);
    }

    public async Task<FiscalDocumentDto> CreateDraftAsync(CreateFiscalDocumentInput input, CancellationToken ct)
    {
        RoleGuard.Require(currentCompany.Role, "Admin", "Accountant");
        var config = await RequireConfigurationAsync(ct);
        var hash = ContentHash(input);
        var existing = await documents.FindByIdempotencyKeyAsync(currentCompany.CompanyId, input.IdempotencyKey.Trim(), ct);
        if (existing is not null)
        {
            if (existing.ContentHash != hash) throw new FiscalDocumentIdempotencyConflictException();
            return ToDto(existing);
        }
        var lines = input.Lines.Select(l => FiscalDocumentLine.Create(l.Description, l.ProductCode, l.Quantity,
            l.UnitPrice, l.TaxRate ?? config.DefaultTaxRate, l.TaxCode ?? DefaultTaxCode())).ToList();
        var doc = FiscalDocument.CreateDraft(currentCompany.CompanyId, currentCompany.CountryCode,
            currentCompany.BaseCurrencyCode, input.Type, input.Series, input.IdempotencyKey, hash,
            input.IssuerTaxId, input.IssuerName, input.ReceiverTaxId, input.ReceiverName,
            input.IssuedAt ?? DateTimeOffset.UtcNow, lines, input.Actor);
        await documents.AddAsync(doc, ct);
        return ToDto(doc);
    }

    public async Task<FiscalDocumentDto> EmitAsync(Guid publicId, string actor, CancellationToken ct)
    {
        RoleGuard.Require(currentCompany.Role, "Admin", "Accountant");
        var doc = await RequireDocumentAsync(publicId, ct);
        if (doc.Status == FiscalDocumentStatus.Accepted) return ToDto(doc); // reintento idempotente
        if (doc.CountryCode != currentCompany.CountryCode)
            throw new FiscalDocumentCountryMismatchException(currentCompany.CountryCode, doc.CountryCode);
        var config = await RequireConfigurationAsync(ct);
        var emitter = providers.EmitterFor(doc.CountryCode, config.ProviderKey);
        doc.MarkSent(actor);
        await documents.SaveAsync(ct);
        var result = await emitter.EmitAsync(Connection(config), ToRequest(doc), ct);
        if (result.Accepted && !string.IsNullOrWhiteSpace(result.ExternalId))
            doc.MarkAccepted(result.ExternalId, result.Consecutive, result.XmlReference, result.PdfReference, actor);
        else
        {
            doc.MarkRejected(result.Error ?? "El proveedor rechazó el documento sin detalle.", actor);
            await documents.SaveAsync(ct);
            if (notifier is not null)
                await notifier.NotifyAdminsAsync(doc.CompanyId, NotificationKind.InvoiceRejected,
                    "Factura electrónica rechazada",
                    doc.ProviderError, "/facturacion", $"invoice-rejected:{doc.PublicId}", ct);
            return ToDto(doc);
        }
        await documents.SaveAsync(ct);
        return ToDto(doc);
    }

    public async Task<FiscalDocumentDto> CancelAsync(Guid publicId, string reason, string actor, CancellationToken ct)
    {
        RoleGuard.Require(currentCompany.Role, "Admin", "Accountant");
        var doc = await RequireDocumentAsync(publicId, ct);
        if (doc.Status == FiscalDocumentStatus.Cancelled) return ToDto(doc);
        var config = await RequireConfigurationAsync(ct);
        var canceller = providers.CancellerFor(doc.CountryCode, config.ProviderKey);
        var result = await canceller.CancelAsync(Connection(config), doc.ExternalId
            ?? throw new InvalidOperationException("El documento no tiene identificador externo para anular."), reason, ct);
        if (!result.Cancelled) throw new InvalidOperationException(result.Error ?? "El proveedor no anuló el documento.");
        doc.MarkCancelled(reason, actor);
        await documents.SaveAsync(ct);
        return ToDto(doc);
    }

    public async Task<(IReadOnlyList<FiscalDocumentDto> Items, int Total)> ListAsync(int page, int pageSize, CancellationToken ct)
    {
        var (items, total) = await documents.ListAsync(currentCompany.CompanyId, page, pageSize, ct);
        return (items.Select(ToDto).ToList(), total);
    }

    public async Task<FiscalDocumentDto?> GetAsync(Guid publicId, CancellationToken ct)
    {
        var doc = await documents.FindByPublicIdAsync(currentCompany.CompanyId, publicId, ct);
        return doc is null ? null : ToDto(doc);
    }

    private async Task<CompanyInvoicingConfiguration> RequireConfigurationAsync(CancellationToken ct) =>
        await configurations.FindActiveAsync(currentCompany.CompanyId, ct)
        ?? throw new InvoicingConfigurationNotFoundException();

    private async Task<FiscalDocument> RequireDocumentAsync(Guid publicId, CancellationToken ct) =>
        await documents.FindByPublicIdAsync(currentCompany.CompanyId, publicId, ct)
        ?? throw new FiscalDocumentNotFoundException();

    private ProviderConnection Connection(CompanyInvoicingConfiguration config) =>
        new(config.Endpoint, credentials.Unprotect(config.EncryptedCredentials), config.SettingsJson);

    private string DefaultTaxCode() => currentCompany.CountryCode == "CO" ? "01" : "002"; // IVA CO / IVA MX, parametrizable por línea

    private static ProviderInvoiceRequest ToRequest(FiscalDocument doc) => new(
        doc.PublicId, doc.CountryCode, doc.CurrencyCode, doc.Type, doc.Series, doc.IdempotencyKey,
        doc.IssuerTaxId, doc.IssuerName, doc.ReceiverTaxId, doc.ReceiverName, doc.IssuedAt,
        doc.Lines.Select(l => new ProviderInvoiceLine(l.Description, l.ProductCode, l.Quantity, l.UnitPrice,
            l.TaxRate, l.TaxCode, l.LineSubtotal, l.TaxAmount)).ToList(),
        doc.Subtotal, doc.TaxTotal, doc.Total);

    private static string ContentHash(CreateFiscalDocumentInput input)
    {
        // El actor no es contenido: un reintento de otro usuario con la misma clave no es conflicto.
        var json = JsonSerializer.Serialize(input with { Actor = "" });
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))).ToLowerInvariant();
    }

    private static FiscalDocumentDto ToDto(FiscalDocument d) => new(d.PublicId, d.CountryCode, d.CurrencyCode,
        d.Type.ToString(), d.Status.ToString(), d.Series, d.Consecutive, d.ExternalId, d.ReceiverTaxId,
        d.ReceiverName, d.IssuedAt, d.Subtotal, d.TaxTotal, d.Total, d.ProviderError, d.XmlReference, d.PdfReference);

    private static InvoicingConfigurationDto ToDto(CompanyInvoicingConfiguration c) => new(c.CountryCode,
        c.ProviderKey, c.Endpoint, c.SettingsJson, c.DefaultTaxRate, !string.IsNullOrWhiteSpace(c.EncryptedCredentials));
}
