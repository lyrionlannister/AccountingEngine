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

public sealed class MembershipRuleException : Exception
{
    public MembershipRuleException(string message) : base(message)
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

/// <summary>El usuario ya tiene una membresía activa en la empresa.</summary>
public sealed class MembershipAlreadyExistsException : Exception
{
    public MembershipAlreadyExistsException(long userId, long companyId)
        : base($"El usuario {userId} ya es miembro de la empresa {companyId}.")
    {
    }
}

/// <summary>No hay un usuario registrado con ese correo o identificador para invitarlo.</summary>
public sealed class MembershipTargetUserNotFoundException : Exception
{
    public MembershipTargetUserNotFoundException()
        : base("No hay un usuario registrado con ese correo o identificador.")
    {
    }
}

/// <summary>Crear otra empresa exige ser Admin de alguna empresa: de ahí sale el tenant.</summary>
public sealed class NoAdminTenantException : Exception
{
    public NoAdminTenantException(long userId)
        : base($"El usuario {userId} no es Admin de ninguna empresa, así que no tiene tenant donde crear otra.")
    {
    }
}

/// <summary>El usuario es Admin en varios tenants: debe decir en cuál crear la empresa.</summary>
public sealed class AmbiguousTenantException : Exception
{
    public AmbiguousTenantException(long userId)
        : base($"El usuario {userId} es Admin en varios tenants; indica la empresa de referencia para elegir el tenant.")
    {
    }
}

public sealed class CompanyMemberNotFoundException : Exception
{
    public CompanyMemberNotFoundException(Guid membershipPublicId, long companyId)
        : base($"Membership {membershipPublicId} not found in company {companyId}.")
    {
    }
}

public sealed class LastCompanyAdminException : Exception
{
    public LastCompanyAdminException(long companyId)
        : base($"Company {companyId} must keep at least one active admin.")
    {
    }
}
