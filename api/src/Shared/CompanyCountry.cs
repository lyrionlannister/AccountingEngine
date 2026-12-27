namespace Shared;

/// <summary>
/// Países soportados y su moneda base única obligatoria: una empresa de México contabiliza en MXN y una de
/// Colombia en COP. Es la única tabla país → moneda base para los módulos que no conocen a Companies
/// (Accounting solo ve el contexto de empresa); el dominio de Companies espeja la regla como invariante propio.
/// </summary>
public static class CompanyCountry
{
    public const string Mexico = "MX";
    public const string Colombia = "CO";

    public static bool IsSupported(string? countryCode) =>
        Normalize(countryCode) is Mexico or Colombia;

    /// <summary>Recorta espacios y pasa a mayúsculas; <c>null</c> o blanco queda vacío.</summary>
    public static string Normalize(string? countryCode) =>
        string.IsNullOrWhiteSpace(countryCode) ? string.Empty : countryCode.Trim().ToUpperInvariant();

    /// <summary>Moneda base del país. País no soportado → <see cref="ArgumentException"/> en español.</summary>
    public static string BaseCurrencyCodeFor(string? countryCode) => Normalize(countryCode) switch
    {
        Mexico => "MXN",
        Colombia => "COP",
        _ => throw new ArgumentException(
            $"El país '{countryCode}' no está soportado: solo se admiten México (MX) y Colombia (CO).",
            nameof(countryCode))
    };
}
