namespace Accounting.DTOs;

/// <summary>
/// Comprobante que coincide con la búsqueda global. <see cref="Link"/> es la ruta interna de su detalle;
/// el front no arma rutas de comprobante por su cuenta.
/// </summary>
public sealed record GlobalSearchJournalEntryDto(
    Guid PublicId,
    string VoucherTypeCode,
    long? SequenceNumber,
    DateOnly EntryDate,
    string Status,
    string Description,
    string? SourceReference,
    string Link);

/// <summary>
/// Cuenta del plan de cuentas (PUC en Colombia) que coincide con la búsqueda global. Si admite movimientos,
/// <see cref="Link"/> lleva a su libro mayor; si es de agrupación, al PUC filtrado por su código.
/// </summary>
public sealed record GlobalSearchAccountDto(
    Guid PublicId,
    string Code,
    string Name,
    string Type,
    bool AllowsPosting,
    bool IsActive,
    string Link);

/// <summary>Tercero que coincide con la búsqueda global; <see cref="Link"/> lleva a Maestros, pestaña de terceros.</summary>
public sealed record GlobalSearchPartyDto(
    Guid PublicId,
    string Code,
    string Name,
    bool IsActive,
    string Link);

/// <summary>
/// Factura electrónica (documento fiscal) que coincide con la búsqueda global. El número oficial con prefijo
/// solo existe cuando el proveedor ya lo asignó; antes se muestra la serie con el consecutivo si lo hay.
/// </summary>
public sealed record GlobalSearchInvoiceDto(
    Guid PublicId,
    string? OfficialNumber,
    string Series,
    long? Consecutive,
    string Type,
    string Status,
    string ReceiverName,
    string ReceiverTaxId,
    DateTimeOffset IssuedAt,
    string Link);

/// <summary>
/// Resultado agrupado de la búsqueda global de una empresa: un grupo por tipo de registro, cada uno acotado
/// a <see cref="Limit"/> filas. <see cref="Query"/> es el texto ya recortado que se buscó; una búsqueda
/// demasiado corta devuelve los cuatro grupos vacíos sin tocar la base de datos.
/// </summary>
public sealed record GlobalSearchResultDto(
    string Query,
    int Limit,
    IReadOnlyList<GlobalSearchJournalEntryDto> JournalEntries,
    IReadOnlyList<GlobalSearchAccountDto> Accounts,
    IReadOnlyList<GlobalSearchPartyDto> Parties,
    IReadOnlyList<GlobalSearchInvoiceDto> Invoices);
