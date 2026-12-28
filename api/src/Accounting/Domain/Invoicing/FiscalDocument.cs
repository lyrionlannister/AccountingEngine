namespace Accounting.Domain.Invoicing;

public enum FiscalDocumentStatus { Draft, Sent, Accepted, Rejected, Cancelled }
public enum FiscalDocumentType { Invoice, CreditNote, DebitNote }

/// <summary>Documento fiscal de una empresa, agnóstico de país y proveedor. La moneda es siempre la base.</summary>
public sealed class FiscalDocument
{
    public long Id { get; private set; }
    public Guid PublicId { get; private set; }
    public long CompanyId { get; private set; }
    public string CountryCode { get; private set; } = string.Empty;
    public string CurrencyCode { get; private set; } = string.Empty;
    public FiscalDocumentType Type { get; private set; }
    public FiscalDocumentStatus Status { get; private set; }
    public string Series { get; private set; } = string.Empty;
    public long? Consecutive { get; private set; }
    public string IdempotencyKey { get; private set; } = string.Empty;
    public string ContentHash { get; private set; } = string.Empty;
    public string IssuerTaxId { get; private set; } = string.Empty;
    public string IssuerName { get; private set; } = string.Empty;
    public string ReceiverTaxId { get; private set; } = string.Empty;
    public string ReceiverName { get; private set; } = string.Empty;
    public DateTimeOffset IssuedAt { get; private set; }
    /// <summary>UUID del SAT (MX) o identificador del documento en el servicio de facturación (CO).</summary>
    public string? ExternalId { get; private set; }
    /// <summary>Número oficial con prefijo, asignado por el proveedor desde el rango autorizado (CO).</summary>
    public string? OfficialNumber { get; private set; }
    /// <summary>CUFE del documento (CO).</summary>
    public string? UniqueCode { get; private set; }
    /// <summary>Nota crédito que anula el documento, mientras el proveedor la valida y después.</summary>
    public string? CancellationExternalId { get; private set; }
    public int SubmissionAttempt { get; private set; } = 1;
    public FiscalReceiver? Receiver { get; private set; }
    public FiscalPayment? Payment { get; private set; }
    public string? XmlReference { get; private set; }
    public string? PdfReference { get; private set; }
    public string? ProviderError { get; private set; }
    public string? CancellationReason { get; private set; }
    public List<FiscalDocumentLine> Lines { get; private set; } = new();
    public List<FiscalDocumentEvent> Events { get; private set; } = new();

    public decimal Subtotal => Lines.Sum(l => l.LineSubtotal);
    public decimal TaxTotal => Lines.Sum(l => l.TaxAmount);
    public decimal Total => Subtotal + TaxTotal;

    private FiscalDocument() { }

    public static FiscalDocument CreateDraft(long companyId, string countryCode, string currencyCode,
        FiscalDocumentType type, string series, string idempotencyKey, string contentHash,
        string issuerTaxId, string issuerName, string receiverTaxId, string receiverName,
        DateTimeOffset issuedAt, IEnumerable<FiscalDocumentLine> lines, string actor,
        FiscalReceiver? receiver = null, FiscalPayment? payment = null)
    {
        var list = lines.ToList();
        if (list.Count == 0) throw new ArgumentException("El documento fiscal necesita al menos una línea.", nameof(lines));
        var doc = new FiscalDocument
        {
            CompanyId = companyId,
            CountryCode = countryCode,
            CurrencyCode = currencyCode,
            Type = type,
            Status = FiscalDocumentStatus.Draft,
            Series = series.Trim(),
            IdempotencyKey = idempotencyKey.Trim(),
            ContentHash = contentHash,
            IssuerTaxId = issuerTaxId.Trim(),
            IssuerName = issuerName.Trim(),
            ReceiverTaxId = receiverTaxId.Trim(),
            ReceiverName = receiverName.Trim(),
            IssuedAt = issuedAt,
            Lines = list,
            Receiver = receiver,
            Payment = payment
        };
        doc.RecordEvent("created", actor, null);
        return doc;
    }

    /// <summary>
    /// Clave estable del envío: repetirlo tras un fallo de red usa la misma, y volver a emitir un documento
    /// rechazado usa otra, porque el proveedor devolvería el mismo rechazo.
    /// </summary>
    public string SubmissionKey => SubmissionAttempt == 1 ? PublicId.ToString() : $"{PublicId}-{SubmissionAttempt}";

    /// <summary>El proveedor ya recibió el documento y aún no informa el resultado.</summary>
    public bool AwaitingProvider => Status == FiscalDocumentStatus.Sent && ExternalId is not null;

    public bool CancellationPending => Status == FiscalDocumentStatus.Accepted && CancellationExternalId is not null;

    public void MarkSent(string actor)
    {
        if (Status is FiscalDocumentStatus.Accepted or FiscalDocumentStatus.Cancelled)
            throw new InvalidOperationException($"Un documento en estado {Status} no se puede enviar de nuevo.");
        if (Status == FiscalDocumentStatus.Rejected)
        {
            SubmissionAttempt++;
            ExternalId = null;
            ProviderError = null;
        }
        Status = FiscalDocumentStatus.Sent;
        RecordEvent("sent", actor, null);
    }

    public void RegisterSubmission(string externalId) => ExternalId = externalId;

    public void MarkAccepted(string externalId, long? consecutive, string? xml, string? pdf, string actor,
        string? officialNumber = null, string? uniqueCode = null)
    {
        Status = FiscalDocumentStatus.Accepted;
        ExternalId = externalId; Consecutive = consecutive ?? Consecutive;
        XmlReference = xml; PdfReference = pdf; ProviderError = null;
        OfficialNumber = officialNumber; UniqueCode = uniqueCode;
        RecordEvent("accepted", actor, officialNumber ?? externalId);
    }

    public void MarkRejected(string error, string actor)
    {
        Status = FiscalDocumentStatus.Rejected; ProviderError = Truncate(error);
        RecordEvent("rejected", actor, ProviderError);
    }

    /// <summary>La nota crédito quedó en validación: el documento sigue aceptado hasta que el proveedor la confirme.</summary>
    public void RequestCancellation(string cancellationExternalId, string reason, string actor)
    {
        EnsureCancellable();
        CancellationExternalId = cancellationExternalId; CancellationReason = reason; ProviderError = null;
        RecordEvent("cancel_requested", actor, reason);
    }

    public void MarkCancellationRejected(string error, string actor)
    {
        CancellationExternalId = null; CancellationReason = null; ProviderError = Truncate(error);
        RecordEvent("cancel_rejected", actor, ProviderError);
    }

    public void MarkCancelled(string reason, string actor)
    {
        EnsureCancellable();
        Status = FiscalDocumentStatus.Cancelled; CancellationReason = reason;
        RecordEvent("cancelled", actor, reason);
    }

    private void EnsureCancellable()
    {
        if (Status != FiscalDocumentStatus.Accepted)
            throw new InvalidOperationException("Solo se puede anular un documento aceptado.");
    }

    private static string Truncate(string text) => text.Length <= 2000 ? text : text[..2000];

    private void RecordEvent(string kind, string actor, string? detail) =>
        Events.Add(FiscalDocumentEvent.Create(CompanyId, kind, actor, detail));
}

/// <summary>Datos del adquiriente que el proveedor exige además del número y el nombre.</summary>
public sealed record FiscalReceiver(string IdentificationType, bool IsLegalEntity, string? Email,
    string? Address, string? MunicipalityCode);

/// <summary>Forma y medio de pago del documento, con los códigos de la autoridad fiscal del país.</summary>
public sealed record FiscalPayment(bool IsCredit, string MethodCode, DateOnly? DueDate);

public sealed class FiscalDocumentLine
{
    public long Id { get; private set; }
    public long FiscalDocumentId { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public string? ProductCode { get; private set; }
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal TaxRate { get; private set; } // fracción: 0.16 MX, 0.19 CO; parametrizable por documento/empresa
    public string TaxCode { get; private set; } = string.Empty;
    public decimal LineSubtotal => Math.Round(Quantity * UnitPrice, 2, MidpointRounding.AwayFromZero);
    public decimal TaxAmount => Math.Round(LineSubtotal * TaxRate, 2, MidpointRounding.AwayFromZero);
    private FiscalDocumentLine() { }
    public static FiscalDocumentLine Create(string description, string? productCode, decimal quantity,
        decimal unitPrice, decimal taxRate, string taxCode)
    {
        if (string.IsNullOrWhiteSpace(description)) throw new ArgumentException("La línea necesita descripción.");
        if (quantity <= 0) throw new ArgumentException("La cantidad debe ser mayor que cero.");
        if (unitPrice < 0) throw new ArgumentException("El precio unitario no puede ser negativo.");
        if (taxRate < 0 || taxRate > 1) throw new ArgumentException("La tasa de impuesto debe estar entre 0 y 1.");
        return new FiscalDocumentLine
        {
            Description = description.Trim(),
            ProductCode = productCode?.Trim(),
            Quantity = quantity,
            UnitPrice = unitPrice,
            TaxRate = taxRate,
            TaxCode = taxCode.Trim()
        };
    }
}

/// <summary>Auditoría de transiciones del documento fiscal.</summary>
public sealed class FiscalDocumentEvent
{
    public long Id { get; private set; }
    public long CompanyId { get; private set; }
    public long FiscalDocumentId { get; private set; }
    public string Kind { get; private set; } = string.Empty;
    public string Actor { get; private set; } = string.Empty;
    public string? Detail { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
    private FiscalDocumentEvent() { }
    public static FiscalDocumentEvent Create(long companyId, string kind, string actor, string? detail) =>
        new() { CompanyId = companyId, Kind = kind, Actor = actor, Detail = detail, OccurredAt = DateTimeOffset.UtcNow };
}

/// <summary>Configuración de facturación por empresa. Credenciales siempre cifradas, nunca en claro.</summary>
public sealed class CompanyInvoicingConfiguration
{
    public long Id { get; private set; }
    public Guid PublicId { get; private set; }
    public long CompanyId { get; private set; }
    public string CountryCode { get; private set; } = string.Empty;
    public string ProviderKey { get; private set; } = string.Empty;
    public string Endpoint { get; private set; } = string.Empty;
    public string EncryptedCredentials { get; private set; } = string.Empty;
    public string SettingsJson { get; private set; } = "{}"; // serie/prefijo, resolución, régimen, clave técnica cifrada aparte en credenciales
    public decimal DefaultTaxRate { get; private set; }
    public bool IsActive { get; private set; }
    private CompanyInvoicingConfiguration() { }
    public static CompanyInvoicingConfiguration Create(long companyId, string countryCode, string providerKey,
        string endpoint, string encryptedCredentials, string settingsJson, decimal defaultTaxRate) =>
        new()
        {
            CompanyId = companyId,
            CountryCode = countryCode,
            ProviderKey = providerKey.Trim().ToLowerInvariant(),
            Endpoint = endpoint.Trim(),
            EncryptedCredentials = encryptedCredentials,
            SettingsJson = string.IsNullOrWhiteSpace(settingsJson) ? "{}" : settingsJson,
            DefaultTaxRate = defaultTaxRate,
            IsActive = true
        };
    public void Update(string providerKey, string endpoint, string? encryptedCredentials, string settingsJson, decimal defaultTaxRate)
    {
        ProviderKey = providerKey.Trim().ToLowerInvariant(); Endpoint = endpoint.Trim();
        if (!string.IsNullOrWhiteSpace(encryptedCredentials)) EncryptedCredentials = encryptedCredentials;
        SettingsJson = string.IsNullOrWhiteSpace(settingsJson) ? "{}" : settingsJson;
        DefaultTaxRate = defaultTaxRate; IsActive = true;
    }
}

/// <summary>
/// Emisor de la empresa en el servicio de facturación. El identificador lo asigna ese servicio y nunca se acepta
/// del cliente: con el de otra empresa se facturaría a su nombre. Uno activo por empresa; los anteriores se
/// conservan porque sus documentos siguen recibiendo eventos.
/// </summary>
public sealed class InvoiceIssuer
{
    public long Id { get; private set; }
    public Guid PublicId { get; private set; }
    public long CompanyId { get; private set; }
    public string ExternalId { get; private set; } = string.Empty;
    public string TaxId { get; private set; } = string.Empty;
    public string LegalName { get; private set; } = string.Empty;
    public long? NumberingRangeId { get; private set; }
    public long? CreditNoteRangeId { get; private set; }
    public bool IsActive { get; private set; }
    public string CreatedBy { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }

    private InvoiceIssuer() { }

    public static InvoiceIssuer Create(long companyId, string externalId, string taxId, string legalName,
        long? numberingRangeId, long? creditNoteRangeId, string actor, DateTimeOffset now) => new()
        {
            CompanyId = companyId,
            ExternalId = externalId.Trim(),
            TaxId = taxId.Trim(),
            LegalName = legalName.Trim(),
            NumberingRangeId = numberingRangeId,
            CreditNoteRangeId = creditNoteRangeId,
            IsActive = true,
            CreatedBy = actor,
            CreatedAt = now
        };

    public void Deactivate() => IsActive = false;
}
