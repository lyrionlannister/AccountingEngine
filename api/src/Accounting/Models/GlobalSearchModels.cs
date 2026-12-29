using Accounting.Domain.Enums;
using Accounting.Domain.Invoicing;

namespace Accounting.Models;

/// <summary>Comprobante tal como sale del repositorio de búsqueda global, con el código de su tipo.</summary>
public sealed record GlobalSearchJournalEntryRow(
    Guid PublicId,
    string VoucherTypeCode,
    long? SequenceNumber,
    DateOnly EntryDate,
    JournalEntryStatus Status,
    string Description,
    string? SourceReference);

/// <summary>Cuenta del plan de cuentas tal como sale del repositorio de búsqueda global.</summary>
public sealed record GlobalSearchAccountRow(
    Guid PublicId,
    string Code,
    string Name,
    AccountType Type,
    bool AllowsPosting,
    bool IsActive);

/// <summary>Tercero tal como sale del repositorio de búsqueda global.</summary>
public sealed record GlobalSearchPartyRow(Guid PublicId, string Code, string Name, bool IsActive);

/// <summary>Documento fiscal tal como sale del repositorio de búsqueda global, sin líneas ni totales.</summary>
public sealed record GlobalSearchInvoiceRow(
    Guid PublicId,
    string? OfficialNumber,
    string Series,
    long? Consecutive,
    FiscalDocumentType Type,
    FiscalDocumentStatus Status,
    string ReceiverName,
    string ReceiverTaxId,
    DateTimeOffset IssuedAt);

/// <summary>
/// Coincidencias de la búsqueda global, ya agrupadas por tipo y acotadas por grupo. Todo sale de la empresa
/// activa: el repositorio filtra por empresa en las cuatro consultas.
/// </summary>
public sealed record GlobalSearchData(
    IReadOnlyList<GlobalSearchJournalEntryRow> JournalEntries,
    IReadOnlyList<GlobalSearchAccountRow> Accounts,
    IReadOnlyList<GlobalSearchPartyRow> Parties,
    IReadOnlyList<GlobalSearchInvoiceRow> Invoices);
