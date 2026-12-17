using Accounting.Domain;
using Shared;

namespace Accounting.Services;

/// <summary>
/// Regla de moneda base única: todo lo que se contabiliza en una empresa va en su moneda base
/// (MX → MXN, CO → COP), sin conversión. La usan el alta de asientos, la reversa, la apertura y el cierre.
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
        if (!string.Equals(currencyCode, currentCompany.BaseCurrencyCode, StringComparison.Ordinal))
            throw new CurrencyNotBaseCurrencyException(currencyCode, currentCompany.BaseCurrencyCode);
    }
}
