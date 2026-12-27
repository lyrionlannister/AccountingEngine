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
    public string? ExternalId { get; private set; } // UUID (MX) o CUFE (CO)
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
        DateTimeOffset issuedAt, IEnumerable<FiscalDocumentLine> lines, string actor)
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
            Lines = list
        };
        doc.RecordEvent("created", actor, null);
        return doc;
    }

    public void MarkSent(string actor)
    {
        if (Status is FiscalDocumentStatus.Accepted or FiscalDocumentStatus.Cancelled)
            throw new InvalidOperationException($"Un documento en estado {Status} no se puede enviar de nuevo.");
        Status = FiscalDocumentStatus.Sent;
        RecordEvent("sent", actor, null);
    }

    public void MarkAccepted(string externalId, long? consecutive, string? xml, string? pdf, string actor)
    {
        Status = FiscalDocumentStatus.Accepted;
        ExternalId = externalId; Consecutive = consecutive ?? Consecutive;
        XmlReference = xml; PdfReference = pdf; ProviderError = null;
        RecordEvent("accepted", actor, externalId);
    }

    public void MarkRejected(string error, string actor)
    {
        Status = FiscalDocumentStatus.Rejected; ProviderError = error;
        RecordEvent("rejected", actor, error);
    }

    public void MarkCancelled(string reason, string actor)
    {
        if (Status != FiscalDocumentStatus.Accepted)
            throw new InvalidOperationException("Solo se puede anular un documento aceptado.");
        Status = FiscalDocumentStatus.Cancelled; CancellationReason = reason;
        RecordEvent("cancelled", actor, reason);
    }

    private void RecordEvent(string kind, string actor, string? detail) =>
        Events.Add(FiscalDocumentEvent.Create(CompanyId, kind, actor, detail));
}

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
