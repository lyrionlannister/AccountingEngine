namespace Accounting.Domain;

public sealed class Currency
{
    public long Id { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public int DecimalPlaces { get; private set; }
    public bool IsActive { get; private set; }

    private Currency()
    {
    }

    public static Currency Create(string code, string name, int decimalPlaces)
    {
        var normalizedCode = string.IsNullOrWhiteSpace(code) ? string.Empty : code.Trim().ToUpperInvariant();
        if (normalizedCode.Length != 3 || !normalizedCode.All(char.IsAsciiLetterUpper))
            throw new ArgumentException("El código de moneda debe tener 3 letras (ISO 4217).", nameof(code));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Name is required.", nameof(name));
        if (decimalPlaces is < 0 or > 6)
            throw new ArgumentOutOfRangeException(nameof(decimalPlaces), "Los decimales de la moneda deben estar entre 0 y 6.");

        return new Currency
        {
            Code = normalizedCode,
            Name = name.Trim(),
            DecimalPlaces = decimalPlaces,
            IsActive = true
        };
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;
}
