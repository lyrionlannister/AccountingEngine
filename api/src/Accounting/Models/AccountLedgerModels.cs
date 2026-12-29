namespace Accounting.Models;

/// <summary>Movimiento del libro mayor tal como sale del repositorio, todavía sin saldo acumulado.</summary>
public sealed record AccountLedgerMovement(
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
    decimal Credit);

/// <summary>
/// Página del libro mayor con lo necesario para que el saldo acumulado no se rompa al paginar:
/// <see cref="OpeningBalance"/> es el saldo neto al empezar el rango (apertura vigente más movimientos
/// contabilizados anteriores) y <see cref="BalanceBeforePage"/> es el neto de los movimientos del rango que
/// van antes de esta página. Los totales cubren el rango completo.
/// </summary>
public sealed record AccountLedgerData(
    IReadOnlyList<AccountLedgerMovement> Items,
    int TotalItems,
    decimal OpeningBalance,
    decimal BalanceBeforePage,
    decimal DebitTotal,
    decimal CreditTotal);
