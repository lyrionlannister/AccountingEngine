namespace Accounting.Models;

public sealed record OpeningBalanceListItem(
    Guid AccountPublicId,
    string AccountCode,
    string AccountName,
    string CurrencyCode,
    decimal DebitAmount,
    decimal CreditAmount);
