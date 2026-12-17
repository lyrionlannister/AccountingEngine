namespace Accounting.DTOs;

/// <summary>Resultado de aplicar la plantilla de plan de cuentas del país: qué se creó y qué ya existía.</summary>
public sealed record ChartOfAccountsTemplateResultDto(
    string CountryCode,
    string BaseCurrencyCode,
    IReadOnlyList<string> CreatedCodes,
    IReadOnlyList<string> SkippedCodes);
