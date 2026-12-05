namespace Accounting.DTOs;

/// <summary>Movimientos del período (snapshot) y saldo inicial de la cuenta en el período, por separado (D-15).</summary>
public sealed record AccountBalanceSnapshotDto(
    decimal DebitTotal, decimal CreditTotal, DateTimeOffset? CalculatedAt, decimal OpeningDebit, decimal OpeningCredit);
