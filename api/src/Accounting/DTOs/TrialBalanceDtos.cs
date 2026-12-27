namespace Accounting.DTOs;

public sealed record TrialBalanceLineDto(
    Guid AccountPublicId,
    string AccountCode,
    string AccountName,
    string Nature,
    string Type,
    decimal OpeningDebit,
    decimal OpeningCredit,
    decimal DebitTotal,
    decimal CreditTotal,
    DateTimeOffset? CalculatedAt);

/// <summary>Totales de la balanza, siempre en la moneda base de la empresa (<see cref="CurrencyCode"/>).</summary>
public sealed record TrialBalanceTotalsDto(
    decimal OpeningDebit, decimal OpeningCredit, decimal DebitTotal, decimal CreditTotal, string CurrencyCode);
