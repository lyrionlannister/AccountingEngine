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

public sealed class InvalidMfaCodeException : Exception
{
    public InvalidMfaCodeException() : base("El código de verificación no es válido.")
    {
    }
}

public sealed class EmailNotVerifiedException : Exception
{
    public EmailNotVerifiedException() : base("El correo aún no está verificado.")
    {
    }
}
