namespace Users.Services;

/// <summary>
/// Política de contraseñas (OWASP ASVS 2.1): mínimo 12 caracteres, máximo 128
/// (evita DoS por hashing de entradas enormes) y rechazo de contraseñas
/// comunes o derivadas del correo. Sin reglas de composición: una frase
/// larga vale más que símbolos obligatorios.
/// </summary>
public static class PasswordPolicy
{
    public const int MinLength = 12;
    public const int MaxLength = 128;

    private static readonly HashSet<string> CommonPasswords = new(StringComparer.OrdinalIgnoreCase)
    {
        "password1234", "contrasena123", "123456789012", "qwerty123456",
        "administrador", "esquadra1234", "innoval12345", "colombia1234",
        "mexico123456", "contabilidad", "password12345", "1234567890ab"
    };

    public static void Validate(string password, string email)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < MinLength)
            throw new WeakPasswordException(
                $"La contraseña debe tener al menos {MinLength} caracteres. Una frase que recuerdes funciona bien.");

        if (password.Length > MaxLength)
            throw new WeakPasswordException($"La contraseña no puede superar {MaxLength} caracteres.");

        if (CommonPasswords.Contains(password.Trim()))
            throw new WeakPasswordException("Esa contraseña es demasiado común. Elige una frase distinta.");

        var emailLocalPart = email.Split('@')[0].Trim();
        if (emailLocalPart.Length >= 4 &&
            password.Contains(emailLocalPart, StringComparison.OrdinalIgnoreCase))
            throw new WeakPasswordException("La contraseña no puede contener tu correo.");
    }
}
