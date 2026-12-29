using System.Globalization;

namespace Accounting.Exports;

/// <summary>
/// Formato de importes para el PDF, manual y determinista (sin depender de la cultura del servidor):
/// Colombia agrupa con punto y separa decimales con coma (1.234.567,89); México al contrario (1,234,567.89).
/// El valor de origen es siempre <see cref="decimal"/>.
/// </summary>
public static class ExportMoneyFormatter
{
    public static string Format(decimal amount, string countryCode)
    {
        var colombian = string.Equals(countryCode, "CO", StringComparison.OrdinalIgnoreCase);
        var groupSeparator = colombian ? '.' : ',';
        var decimalSeparator = colombian ? ',' : '.';

        var rounded = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
        var sign = rounded < 0 ? "-" : string.Empty;
        var absolute = Math.Abs(rounded);
        var integerPart = decimal.Truncate(absolute);
        var cents = (int)decimal.Round((absolute - integerPart) * 100m, 0, MidpointRounding.AwayFromZero);
        if (cents == 100)
        {
            integerPart += 1m;
            cents = 0;
        }

        var digits = integerPart.ToString("0", CultureInfo.InvariantCulture);
        var grouped = string.Empty;
        while (digits.Length > 3)
        {
            grouped = groupSeparator + digits[^3..] + grouped;
            digits = digits[..^3];
        }

        return $"{sign}{digits}{grouped}{decimalSeparator}{cents:00}";
    }
}
