using Accounting.Domain;
using Shared;

namespace Accounting.Services;

/// <summary>
/// Regla de moneda base única: todo lo que se contabiliza en una empresa va en su moneda base
/// (MX → MXN, CO → COP), sin conversión, con la moneda activa en el catálogo y con importes que respetan
/// sus decimales. La usan el alta de asientos, la reversa, la apertura y el cierre.
/// </summary>
internal static class BaseCurrencyGuard
{
    public static void EnsureIsBaseCurrency(Currency currency, ICurrentCompanyContext currentCompany)
    {
        if (!string.Equals(currency.Code, currentCompany.BaseCurrencyCode, StringComparison.Ordinal))
            throw new CurrencyNotBaseCurrencyException(currency.Code, currentCompany.BaseCurrencyCode);
    }

    public static void EnsureIsBaseCurrency(string currencyCode, ICurrentCompanyContext currentCompany)
    {
        var normalized = CurrencyCodes.Normalize(currencyCode);
        if (!string.Equals(normalized, currentCompany.BaseCurrencyCode, StringComparison.Ordinal))
            throw new CurrencyNotBaseCurrencyException(normalized, currentCompany.BaseCurrencyCode);
    }

    public static void EnsureActive(Currency currency)
    {
        if (!currency.IsActive)
            throw new CurrencyInactiveException(currency.Code);
    }

    /// <summary>Base + activa + importes dentro de los decimales de la moneda, en ese orden.</summary>
    public static void EnsureUsableForAmounts(
        Currency currency, ICurrentCompanyContext currentCompany, IEnumerable<decimal> amounts)
    {
        EnsureIsBaseCurrency(currency, currentCompany);
        EnsureActive(currency);
        foreach (var amount in amounts)
        {
            if (amount != decimal.Round(amount, currency.DecimalPlaces))
                throw new AmountExceedsCurrencyDecimalsException(currency.Code, currency.DecimalPlaces, amount);
        }
    }
}
