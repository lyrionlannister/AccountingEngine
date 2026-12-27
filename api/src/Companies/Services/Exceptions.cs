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

public sealed class MembershipTargetNotFoundException : Exception
{
    public MembershipTargetNotFoundException(string target)
        : base($"No se encontró la cuenta o membresía '{target}'.")
    {
    }
}

public sealed class MembershipRuleException : Exception
{
    public MembershipRuleException(string message) : base(message)
    {
    }
}
