namespace Accounting.DTOs;

public sealed record CurrencyDto(string Code, string Name, int DecimalPlaces, bool IsActive);
