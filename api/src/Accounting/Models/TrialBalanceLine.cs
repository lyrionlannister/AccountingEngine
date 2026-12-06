using Accounting.Domain.Enums;

namespace Accounting.Models;

/// <summary>
/// Línea de balanza de un período: movimientos desde el snapshot (D-07) y saldo inicial en columnas separadas
/// (D-15). El saldo inicial es el arrastrado (apertura más movimientos de períodos anteriores), neto, en el lado
/// de su signo.
/// </summary>
public sealed record TrialBalanceLine(
    Guid AccountPublicId,
    string AccountCode,
    string AccountName,
    AccountNature Nature,
    AccountType Type,
    decimal OpeningDebit,
    decimal OpeningCredit,
    decimal DebitTotal,
    decimal CreditTotal,
    DateTimeOffset? CalculatedAt);

/// <summary>Totales de la balanza sobre todas las cuentas del período, no solo la página pedida.</summary>
public sealed record TrialBalanceTotals(decimal OpeningDebit, decimal OpeningCredit, decimal DebitTotal, decimal CreditTotal);
