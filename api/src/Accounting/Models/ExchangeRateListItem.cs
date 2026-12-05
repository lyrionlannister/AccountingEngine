namespace Accounting.Models;

public sealed record ExchangeRateListItem(
    string FromCurrencyCode,
    string ToCurrencyCode,
    decimal Rate,
    DateOnly EffectiveDate,
    string Source);
