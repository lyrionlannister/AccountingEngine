namespace Accounting.DTOs;

public sealed record CreateOpeningBalanceRequest(
    Guid AccountingPeriodPublicId,
    Guid AccountPublicId,
    string CurrencyCode,
    decimal DebitAmount,
    decimal CreditAmount,
    string Actor);

/// <summary>Saldo inicial de una cuenta en un período. No tiene PublicId propio: lo identifican cuenta + período (D-08).</summary>
public sealed record OpeningBalanceDto(
    Guid AccountingPeriodPublicId,
    Guid AccountPublicId,
    string AccountCode,
    string AccountName,
    string CurrencyCode,
    decimal DebitAmount,
    decimal CreditAmount);
