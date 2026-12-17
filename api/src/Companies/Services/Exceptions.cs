namespace Companies.Services;

public sealed class CompanyMembershipNotFoundException : Exception
{
    public CompanyMembershipNotFoundException(long userId, long companyId)
        : base($"No active membership found for user {userId} in company {companyId}.")
    {
    }
}

public sealed class NotCompanyAdminException : Exception
{
    public NotCompanyAdminException(long userId, long companyId)
        : base($"User {userId} does not have an Admin membership in company {companyId}.")
    {
    }
}

public sealed class NotPlatformAdministratorException : Exception
{
    public NotPlatformAdministratorException(long userId)
        : base($"User {userId} is not a platform administrator.")
    {
    }
}

/// <summary>País fuera de los soportados (solo México y Colombia): no hay moneda base para esa empresa.</summary>
public sealed class UnsupportedCountryException : Exception
{
    public string CountryCode { get; }

    public UnsupportedCountryException(string? countryCode)
        : base($"El país '{countryCode}' no está soportado: solo se admiten México (MX) y Colombia (CO).")
    {
        CountryCode = countryCode ?? string.Empty;
    }
}
