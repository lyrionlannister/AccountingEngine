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

public sealed record TrialBalanceTotalsDto(decimal OpeningDebit, decimal OpeningCredit, decimal DebitTotal, decimal CreditTotal);
