namespace Accounting.DTOs;

/// <summary>
/// Movimientos del período (snapshot) y saldo inicial de la cuenta en el período, por separado (D-15), siempre en
/// la moneda base de la empresa (<see cref="CurrencyCode"/>). El saldo inicial es el arrastrado (apertura más
/// movimientos de períodos anteriores), neto, en el lado de su signo.
/// </summary>
public sealed record AccountBalanceSnapshotDto(
    decimal DebitTotal, decimal CreditTotal, DateTimeOffset? CalculatedAt, decimal OpeningDebit, decimal OpeningCredit,
    string CurrencyCode);
