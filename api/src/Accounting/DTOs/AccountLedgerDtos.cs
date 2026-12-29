namespace Accounting.DTOs;

/// <summary>
/// Movimiento del libro mayor de una cuenta: una línea contabilizada (<c>Posted</c>) con su comprobante de
/// origen. <see cref="RunningBalance"/> es el saldo acumulado neto (débito − crédito) después del movimiento,
/// calculado desde el saldo inicial del rango aunque la respuesta venga paginada.
/// </summary>
public sealed record AccountLedgerMovementDto(
    Guid JournalEntryPublicId,
    int LineNumber,
    DateOnly EntryDate,
    long? SequenceNumber,
    string VoucherTypeCode,
    Guid? PartyPublicId,
    string? PartyCode,
    string? PartyName,
    string Description,
    decimal Debit,
    decimal Credit,
    decimal RunningBalance);

/// <summary>
/// Totales del rango completo del libro mayor (no solo de la página), en la moneda base de la empresa.
/// Los saldos son netos con signo: positivo = deudor, negativo = acreedor.
/// </summary>
public sealed record AccountLedgerTotalsDto(
    decimal OpeningBalance,
    decimal DebitTotal,
    decimal CreditTotal,
    decimal ClosingBalance,
    string CurrencyCode);

/// <summary>
/// Libro mayor de una cuenta en un rango de fechas: página de movimientos cronológicos más los totales del
/// rango. El saldo inicial es la apertura vigente de la cuenta más sus movimientos contabilizados anteriores
/// a <see cref="From"/> (sin <see cref="From"/>, solo la apertura).
/// </summary>
public sealed record AccountLedgerDto(
    Guid AccountPublicId,
    string AccountCode,
    string AccountName,
    string Nature,
    DateOnly? From,
    DateOnly? To,
    IReadOnlyList<AccountLedgerMovementDto> Items,
    int Page,
    int PageSize,
    int TotalItems,
    AccountLedgerTotalsDto Totals)
{
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalItems / (double)PageSize);
}
