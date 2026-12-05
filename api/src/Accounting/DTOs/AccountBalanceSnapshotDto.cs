namespace Accounting.DTOs;

public sealed record AccountBalanceSnapshotDto(decimal DebitTotal, decimal CreditTotal, DateTimeOffset? CalculatedAt);
