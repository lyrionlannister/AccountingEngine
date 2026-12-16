namespace Users.Services;

public sealed class DuplicateEmailException : Exception
{
    public DuplicateEmailException(string email) : base($"A user with email '{email}' already exists.")
    {
    }
}

public sealed class WeakPasswordException : Exception
{
    public WeakPasswordException(string message) : base(message)
    {
    }
}
