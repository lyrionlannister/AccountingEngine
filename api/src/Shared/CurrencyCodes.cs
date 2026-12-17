namespace Shared;

/// <summary>Normalización única de códigos de moneda en todas las rutas: recorta espacios y pasa a mayúsculas.</summary>
public static class CurrencyCodes
{
    public static string Normalize(string? code) =>
        string.IsNullOrWhiteSpace(code) ? string.Empty : code.Trim().ToUpperInvariant();

    /// <summary>Como <see cref="Normalize"/>, pero blanco se trata como ausente (filtros opcionales).</summary>
    public static string? NormalizeOptional(string? code)
    {
        var normalized = Normalize(code);
        return normalized.Length == 0 ? null : normalized;
    }
}
