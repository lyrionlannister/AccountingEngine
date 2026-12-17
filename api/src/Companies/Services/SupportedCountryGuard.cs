using Shared;

namespace Companies.Services;

/// <summary>Normaliza el país de una empresa nueva y rechaza cualquiera fuera de MX/CO con error en español.</summary>
internal static class SupportedCountryGuard
{
    public static string NormalizeOrThrow(string? countryCode)
    {
        if (!CompanyCountry.IsSupported(countryCode))
            throw new UnsupportedCountryException(countryCode);
        return CompanyCountry.Normalize(countryCode);
    }
}
