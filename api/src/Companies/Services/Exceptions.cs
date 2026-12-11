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

public sealed class MemberUserNotFoundException : Exception
{
    public MemberUserNotFoundException() : base("No active user found with the given email.")
    {
    }
}

public sealed class MembershipAlreadyExistsException : Exception
{
    public MembershipAlreadyExistsException(long userId, long companyId)
        : base($"User {userId} already has an active membership in company {companyId}.")
    {
    }
}
