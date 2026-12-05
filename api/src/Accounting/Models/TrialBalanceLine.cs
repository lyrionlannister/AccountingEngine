namespace Accounting.Models;

public sealed record TrialBalanceLine(
    Guid AccountPublicId,
    string AccountCode,
    decimal DebitTotal,
    decimal CreditTotal,
    DateTimeOffset? CalculatedAt);
