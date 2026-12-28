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

/// <summary>
/// Serie y emisor los manda el cliente solo si el proveedor del país no los asigna. Con uno que administra sus
/// emisores se toman del emisor conectado y del rango autorizado.
/// </summary>
public sealed record CreateFiscalDocumentInput(FiscalDocumentType Type, string? Series, string IdempotencyKey,
    string? IssuerTaxId, string? IssuerName, string ReceiverTaxId, string ReceiverName,
    DateTimeOffset? IssuedAt, IReadOnlyList<FiscalLineInput> Lines, string Actor,
    FiscalReceiver? Receiver = null, FiscalPayment? Payment = null);

public sealed record FiscalDocumentDto(Guid PublicId, string CountryCode, string CurrencyCode, string Type,
    string Status, string Series, long? Consecutive, string? ExternalId, string ReceiverTaxId, string ReceiverName,
    DateTimeOffset IssuedAt, decimal Subtotal, decimal TaxTotal, decimal Total, string? ProviderError,
    string? XmlReference, string? PdfReference, string? OfficialNumber, string? UniqueCode,
    bool AwaitingProvider, bool CancellationPending, string? CancellationReason,
    FiscalReceiver? Receiver, FiscalPayment? Payment, IReadOnlyList<FiscalDocumentLineDto> Lines);

public sealed record FiscalDocumentLineDto(string Description, string? ProductCode, decimal Quantity,
    decimal UnitPrice, decimal TaxRate, string TaxCode, decimal Subtotal, decimal TaxAmount);

public sealed record InvoiceIssuerDto(string TaxId, string LegalName, long? NumberingRangeId,
    long? CreditNoteRangeId, decimal DefaultTaxRate, DateTimeOffset ConnectedAt);

/// <summary>Las credenciales se entregan al proveedor y no se guardan ni se registran aquí.</summary>
public sealed record ConnectIssuerInput(string TaxId, string LegalName, long? NumberingRangeId,
    long? CreditNoteRangeId, IReadOnlyDictionary<string, string> Credentials, decimal DefaultTaxRate, string Actor);

public sealed record InvoicingConfigurationDto(string CountryCode, string ProviderKey, string Endpoint,
    string SettingsJson, decimal DefaultTaxRate, bool HasCredentials);

public sealed record UpsertInvoicingConfigurationInput(string ProviderKey, string Endpoint,
    string? CredentialsJson, string SettingsJson, decimal DefaultTaxRate);

/// <summary>
/// Caso de uso de facturación: crea borradores idempotentes y emite/anula vía el adaptador del país.
/// No conoce al proveedor: solo las interfaces segregadas y el registro por país + proveedor.
/// </summary>
public sealed class FiscalDocumentsService(
    IFiscalDocumentRepository documents,
    ICompanyInvoicingConfigurationRepository configurations,
    ElectronicInvoiceProviderRegistry providers,
    ICredentialProtector credentials,
    ICurrentCompanyContext currentCompany,
    IInvoiceIssuerRepository issuers,
    ISystemNotifier? notifier = null)
{
    public async Task<InvoiceIssuerDto> ConnectIssuerAsync(ConnectIssuerInput input, CancellationToken ct)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");
        if (input.DefaultTaxRate is < 0 or > 1)
            throw new ArgumentException("La tasa de impuesto debe estar entre 0 y 1.");
        var registrar = RequireRegistrar();
        var externalId = await registrar.RegisterAsync(new IssuerRegistration(input.TaxId.Trim(), input.LegalName.Trim(),
            input.NumberingRangeId, input.CreditNoteRangeId, input.Credentials), ct);

        var issuer = InvoiceIssuer.Create(currentCompany.CompanyId, externalId, input.TaxId, input.LegalName,
            input.NumberingRangeId, input.CreditNoteRangeId, input.Actor, DateTimeOffset.UtcNow);
        await issuers.ReplaceActiveAsync(issuer, ct);

        var config = await configurations.FindActiveAsync(currentCompany.CompanyId, ct);
        if (config is null)
            await configurations.AddAsync(CompanyInvoicingConfiguration.Create(currentCompany.CompanyId,
                currentCompany.CountryCode, registrar.ProviderKey, "", "", "{}", input.DefaultTaxRate), ct);
        else
        {
            config.Update(registrar.ProviderKey, "", null, "{}", input.DefaultTaxRate);
            await configurations.SaveAsync(ct);
        }
        return ToDto(issuer, input.DefaultTaxRate);
    }

    public async Task<InvoiceIssuerDto?> GetIssuerAsync(CancellationToken ct)
    {
        var issuer = await issuers.FindActiveAsync(currentCompany.CompanyId, ct);
        if (issuer is null) return null;
        var config = await configurations.FindActiveAsync(currentCompany.CompanyId, ct);
        return ToDto(issuer, config?.DefaultTaxRate ?? 0m);
    }

    public async Task<IReadOnlyList<InvoiceNumberingRange>> ListRangesAsync(CancellationToken ct)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");
        var issuer = await issuers.FindActiveAsync(currentCompany.CompanyId, ct)
            ?? throw new InvoiceIssuerNotConnectedException();
        return await RequireRegistrar().ListRangesAsync(issuer.ExternalId, ct);
    }

    private IInvoiceIssuerRegistrar RequireRegistrar() =>
        providers.FindRegistrarFor(currentCompany.CountryCode)
        ?? throw new InvoicingProviderNotFoundException(currentCompany.CountryCode, "emisor");

    public async Task<InvoicingConfigurationDto> UpsertConfigurationAsync(UpsertInvoicingConfigurationInput input, CancellationToken ct)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");
        // Validar que el adaptador existe para el país de la empresa antes de guardar (país incorrecto → rechazo).
        _ = providers.EmitterFor(currentCompany.CountryCode, input.ProviderKey);
        if (providers.FindRegistrarFor(currentCompany.CountryCode) is not null)
            throw new ArgumentException("En este país la facturación se configura conectando el emisor de la empresa.");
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
        var issuer = await issuers.FindActiveAsync(currentCompany.CompanyId, ct);
        if (providers.FindDraftPolicyFor(currentCompany.CountryCode, config.ProviderKey) is { } policy)
        {
            policy.EnsureValid(input);
            input = input with
            {
                Series = "",
                IssuerTaxId = (issuer ?? throw new InvoiceIssuerNotConnectedException()).TaxId,
                IssuerName = issuer.LegalName
            };
        }
        else if (string.IsNullOrWhiteSpace(input.Series) || string.IsNullOrWhiteSpace(input.IssuerTaxId)
            || string.IsNullOrWhiteSpace(input.IssuerName))
            throw new ArgumentException("La serie, el identificador fiscal y el nombre del emisor son obligatorios.");

        var lines = input.Lines.Select(l => FiscalDocumentLine.Create(l.Description, l.ProductCode, l.Quantity,
            l.UnitPrice, l.TaxRate ?? config.DefaultTaxRate, l.TaxCode ?? DefaultTaxCode())).ToList();
        var doc = FiscalDocument.CreateDraft(currentCompany.CompanyId, currentCompany.CountryCode,
            currentCompany.BaseCurrencyCode, input.Type, input.Series!, input.IdempotencyKey, hash,
            input.IssuerTaxId!, input.IssuerName!, input.ReceiverTaxId, input.ReceiverName,
            input.IssuedAt ?? DateTimeOffset.UtcNow, lines, input.Actor, input.Receiver, input.Payment);
        await documents.AddAsync(doc, ct);
        return ToDto(doc);
    }

    public async Task<FiscalDocumentDto> EmitAsync(Guid publicId, string actor, CancellationToken ct)
    {
        RoleGuard.Require(currentCompany.Role, "Admin", "Accountant");
        var doc = await RequireDocumentAsync(publicId, ct);
        if (doc.Status == FiscalDocumentStatus.Accepted) return ToDto(doc); // reintento idempotente
        if (doc.AwaitingProvider) return await SyncAsync(doc, actor, ct); // ya lo tiene el proveedor: se consulta
        if (doc.CountryCode != currentCompany.CountryCode)
            throw new FiscalDocumentCountryMismatchException(currentCompany.CountryCode, doc.CountryCode);
        var config = await RequireConfigurationAsync(ct);
        var emitter = providers.EmitterFor(doc.CountryCode, config.ProviderKey);
        var connection = await ConnectionAsync(config, ct);
        doc.MarkSent(actor);
        await documents.SaveAsync(ct);
        var result = await emitter.EmitAsync(connection, ToRequest(doc), ct);
        if (result.Pending)
            doc.RegisterSubmission(result.ExternalId!);
        else if (result.Accepted && !string.IsNullOrWhiteSpace(result.ExternalId))
            doc.MarkAccepted(result.ExternalId, result.Consecutive, result.XmlReference, result.PdfReference, actor);
        else
        {
            await RejectAsync(doc, result.Error, actor, ct);
            return ToDto(doc);
        }
        await documents.SaveAsync(ct);
        return ToDto(doc);
    }

    /// <summary>Pregunta al proveedor por una emisión o anulación en curso; sin nada pendiente devuelve el documento igual.</summary>
    public async Task<FiscalDocumentDto> RefreshAsync(Guid publicId, string actor, CancellationToken ct) =>
        await SyncAsync(await RequireDocumentAsync(publicId, ct), actor, ct);

    /// <summary>
    /// Aviso del proveedor para un documento de la empresa activa. El aviso solo dice cuál cambió: el resultado se
    /// vuelve a consultar, así que uno repetido o fuera de orden no altera nada. Devuelve false si no es suyo.
    /// </summary>
    public async Task<bool> SyncFromProviderAsync(string providerId, string actor, CancellationToken ct)
    {
        var doc = await documents.FindByProviderIdAsync(currentCompany.CompanyId, providerId, ct);
        if (doc is null) return false;
        await SyncAsync(doc, actor, ct);
        return true;
    }

    private async Task<FiscalDocumentDto> SyncAsync(FiscalDocument doc, string actor, CancellationToken ct)
    {
        if (!doc.AwaitingProvider && !doc.CancellationPending) return ToDto(doc);
        var config = await RequireConfigurationAsync(ct);
        var query = providers.StatusQueryFor(doc.CountryCode, config.ProviderKey);
        var connection = await ConnectionAsync(config, ct);

        if (doc.AwaitingProvider)
        {
            var emission = await query.GetStatusAsync(connection, doc.ExternalId!, ct);
            if (emission.Status == ProviderDocumentStatus.Pending) return ToDto(doc);
            if (emission.Status == ProviderDocumentStatus.Rejected)
            {
                await RejectAsync(doc, emission.Error, actor, ct);
                return ToDto(doc);
            }
            doc.MarkAccepted(doc.ExternalId!, null, null, null, actor, emission.OfficialNumber, emission.UniqueCode);
        }
        else
        {
            var note = await query.GetStatusAsync(connection, doc.CancellationExternalId!, ct);
            if (note.Status == ProviderDocumentStatus.Pending) return ToDto(doc);
            if (note.Status == ProviderDocumentStatus.Accepted)
                doc.MarkCancelled(doc.CancellationReason!, actor);
            else
                doc.MarkCancellationRejected(note.Error ?? "El proveedor rechazó la nota crédito sin detalle.", actor);
        }
        await documents.SaveAsync(ct);
        return ToDto(doc);
    }

    private async Task RejectAsync(FiscalDocument doc, string? error, string actor, CancellationToken ct)
    {
        doc.MarkRejected(error ?? "El proveedor rechazó el documento sin detalle.", actor);
        await documents.SaveAsync(ct);
        if (notifier is not null)
            await notifier.NotifyAdminsAsync(doc.CompanyId, NotificationKind.InvoiceRejected,
                "Factura electrónica rechazada",
                doc.ProviderError, "/facturacion", $"invoice-rejected:{doc.SubmissionKey}", ct);
    }

    public async Task<FiscalDocumentDto> CancelAsync(Guid publicId, string reason, string actor, CancellationToken ct)
    {
        RoleGuard.Require(currentCompany.Role, "Admin", "Accountant");
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 250)
            throw new ArgumentException("El motivo de la anulación es obligatorio y admite hasta 250 caracteres.");
        reason = reason.Trim();
        var doc = await RequireDocumentAsync(publicId, ct);
        if (doc.Status == FiscalDocumentStatus.Cancelled) return ToDto(doc);
        if (doc.CancellationPending) return await SyncAsync(doc, actor, ct);
        if (doc.Status != FiscalDocumentStatus.Accepted || doc.ExternalId is null)
            throw new ArgumentException("Solo se puede anular un documento aceptado.");
        var config = await RequireConfigurationAsync(ct);
        var canceller = providers.CancellerFor(doc.CountryCode, config.ProviderKey);
        var result = await canceller.CancelAsync(await ConnectionAsync(config, ct), doc.ExternalId, reason, ct);
        if (result.PendingExternalId is not null)
            doc.RequestCancellation(result.PendingExternalId, reason, actor);
        else if (result.Cancelled)
            doc.MarkCancelled(reason, actor);
        else
            throw new InvoicingProviderRejectedException(result.Error ?? "El proveedor no anuló el documento.");
        await documents.SaveAsync(ct);
        return ToDto(doc);
    }

    public async Task<ProviderRepresentationResult> DownloadAsync(Guid publicId, string format, CancellationToken ct)
    {
        var doc = await RequireDocumentAsync(publicId, ct);
        if (doc.Status is not (FiscalDocumentStatus.Accepted or FiscalDocumentStatus.Cancelled) || doc.ExternalId is null)
            throw new ArgumentException("Solo un documento aceptado tiene representación para descargar.");
        var config = await RequireConfigurationAsync(ct);
        var result = await providers.DownloaderFor(doc.CountryCode, config.ProviderKey)
            .DownloadAsync(await ConnectionAsync(config, ct), doc.ExternalId, format, ct);
        return result.Content is null
            ? throw new InvoicingProviderRejectedException(result.Error ?? "El proveedor no entregó el archivo.")
            : result;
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

    private async Task<ProviderConnection> ConnectionAsync(CompanyInvoicingConfiguration config, CancellationToken ct)
    {
        if (providers.FindRegistrarFor(config.CountryCode) is null)
            return new ProviderConnection(config.Endpoint, credentials.Unprotect(config.EncryptedCredentials), config.SettingsJson);
        var issuer = await issuers.FindActiveAsync(config.CompanyId, ct) ?? throw new InvoiceIssuerNotConnectedException();
        return new ProviderConnection("", "", config.SettingsJson, issuer.ExternalId);
    }

    private string DefaultTaxCode() => currentCompany.CountryCode == "CO" ? "01" : "002"; // IVA CO / IVA MX, parametrizable por línea

    private static ProviderInvoiceRequest ToRequest(FiscalDocument doc) => new(
        doc.PublicId, doc.CountryCode, doc.CurrencyCode, doc.Type, doc.Series, doc.SubmissionKey,
        doc.IssuerTaxId, doc.IssuerName, doc.ReceiverTaxId, doc.ReceiverName, doc.IssuedAt,
        doc.Lines.Select(l => new ProviderInvoiceLine(l.Description, l.ProductCode, l.Quantity, l.UnitPrice,
            l.TaxRate, l.TaxCode, l.LineSubtotal, l.TaxAmount)).ToList(),
        doc.Subtotal, doc.TaxTotal, doc.Total, doc.Receiver, doc.Payment);

    private static string ContentHash(CreateFiscalDocumentInput input)
    {
        // El actor no es contenido: un reintento de otro usuario con la misma clave no es conflicto.
        var json = JsonSerializer.Serialize(input with { Actor = "" });
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))).ToLowerInvariant();
    }

    private static FiscalDocumentDto ToDto(FiscalDocument d) => new(d.PublicId, d.CountryCode, d.CurrencyCode,
        d.Type.ToString(), d.Status.ToString(), d.Series, d.Consecutive, d.ExternalId, d.ReceiverTaxId,
        d.ReceiverName, d.IssuedAt, d.Subtotal, d.TaxTotal, d.Total, d.ProviderError, d.XmlReference, d.PdfReference,
        d.OfficialNumber, d.UniqueCode, d.AwaitingProvider, d.CancellationPending, d.CancellationReason,
        d.Receiver, d.Payment, d.Lines.Select(l => new FiscalDocumentLineDto(l.Description, l.ProductCode, l.Quantity,
            l.UnitPrice, l.TaxRate, l.TaxCode, l.LineSubtotal, l.TaxAmount)).ToList());

    private static InvoiceIssuerDto ToDto(InvoiceIssuer i, decimal defaultTaxRate) => new(i.TaxId, i.LegalName,
        i.NumberingRangeId, i.CreditNoteRangeId, defaultTaxRate, i.CreatedAt);

    private static InvoicingConfigurationDto ToDto(CompanyInvoicingConfiguration c) => new(c.CountryCode,
        c.ProviderKey, c.Endpoint, c.SettingsJson, c.DefaultTaxRate, !string.IsNullOrWhiteSpace(c.EncryptedCredentials));
}
