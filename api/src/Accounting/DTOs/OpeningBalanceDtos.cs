namespace Accounting.DTOs;

/// <summary>Apertura de la empresa: todos sus saldos iniciales, en una moneda, de una sola vez (D-C3).</summary>
public sealed record CreateOpeningRequest(
    Guid AccountingPeriodPublicId,
    string CurrencyCode,
    IReadOnlyList<OpeningLineRequest> Lines,
    string Actor);

public sealed record OpeningLineRequest(Guid AccountPublicId, decimal DebitAmount, decimal CreditAmount);

/// <summary>Saldo inicial de una cuenta en un período. No tiene PublicId propio: lo identifican cuenta + período (D-08).</summary>
public sealed record OpeningBalanceDto(
    Guid AccountingPeriodPublicId,
    Guid AccountPublicId,
    string AccountCode,
    string AccountName,
    string CurrencyCode,
    decimal DebitAmount,
    decimal CreditAmount);

/// <summary>
/// Corrección de la apertura ya cargada: reemplaza sus saldos por estos, solo antes de contabilizar el primer
/// asiento y con motivo obligatorio, que queda en la auditoría de cada saldo nuevo.
/// </summary>
public sealed record CorrectOpeningRequest(
    Guid AccountingPeriodPublicId,
    string CurrencyCode,
    IReadOnlyList<OpeningLineRequest> Lines,
    string Reason,
    string Actor);
