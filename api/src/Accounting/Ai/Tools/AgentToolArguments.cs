using System.Globalization;
using System.Text.Json;

namespace Accounting.Ai.Tools;

/// <summary>
/// Lectura estricta de los argumentos que manda el modelo: lista blanca de
/// campos (uno no declarado se rechaza, nunca se ignora en silencio), tipos
/// exactos, textos acotados y límites de filas con techo. Todo rechazo es
/// <see cref="AgentToolException"/> con mensaje en español que el agente
/// puede corregir en el siguiente turno. Los ids que acepta son siempre los
/// públicos (GUID); un id interno numérico no pasa.
/// </summary>
public sealed class AgentToolArguments
{
    private readonly JsonElement _root;

    public AgentToolArguments(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
            throw AgentToolException.InvalidArguments("Los argumentos de la herramienta deben ser un objeto JSON.");
        _root = root;
    }

    /// <summary>Rechaza cualquier campo fuera de la lista declarada en el esquema de la herramienta.</summary>
    public void RejectUnknown(params string[] allowed)
    {
        foreach (var property in _root.EnumerateObject())
        {
            if (!allowed.Contains(property.Name))
                throw AgentToolException.InvalidArguments(
                    $"El parámetro '{property.Name}' no existe en esta herramienta. Parámetros válidos: {string.Join(", ", allowed)}.");
        }
    }

    public Guid RequiredGuid(string name)
    {
        if (!_root.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            throw AgentToolException.InvalidArguments($"Falta el parámetro obligatorio '{name}'.");
        return ParseGuid(name, value);
    }

    public Guid? OptionalGuid(string name) =>
        _root.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null
            ? ParseGuid(name, value)
            : null;

    /// <summary>Texto opcional recortado y acotado; vacío equivale a no mandarlo.</summary>
    public string? OptionalText(string name, int maxLength = AgentToolLimits.MaxTextLength)
    {
        if (!_root.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            return null;
        if (value.ValueKind != JsonValueKind.String)
            throw AgentToolException.InvalidArguments($"El parámetro '{name}' debe ser texto.");
        var text = value.GetString()!.Trim();
        if (text.Length == 0)
            return null;
        if (text.Length > maxLength)
            throw AgentToolException.InvalidArguments(
                $"El parámetro '{name}' admite como máximo {maxLength} caracteres.");
        return text;
    }

    public bool? OptionalBool(string name)
    {
        if (!_root.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            return null;
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw AgentToolException.InvalidArguments($"El parámetro '{name}' debe ser verdadero o falso.")
        };
    }

    /// <summary>Fecha calendario ISO (yyyy-MM-dd), sin hora ni zona: la contabilidad trabaja por día.</summary>
    public DateOnly? OptionalDate(string name)
    {
        var text = OptionalText(name, maxLength: 10);
        if (text is null)
            return null;
        if (!DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            throw AgentToolException.InvalidArguments(
                $"El parámetro '{name}' debe ser una fecha con formato yyyy-MM-dd.");
        return date;
    }

    /// <summary>Valor de una lista cerrada en español; otro valor se rechaza diciendo cuáles valen.</summary>
    public string? OptionalChoice(string name, params string[] choices)
    {
        var text = OptionalText(name, maxLength: 40)?.ToLowerInvariant();
        if (text is null)
            return null;
        if (!choices.Contains(text))
            throw AgentToolException.InvalidArguments(
                $"El parámetro '{name}' debe ser uno de: {string.Join(", ", choices)}.");
        return text;
    }

    /// <summary>Página desde 1; pedir una página absurda se rechaza en vez de paginar el vacío.</summary>
    public int Page(string name = "pagina")
    {
        var page = OptionalInt(name) ?? 1;
        if (page < 1 || page > 1000)
            throw AgentToolException.InvalidArguments($"El parámetro '{name}' debe estar entre 1 y 1000.");
        return page;
    }

    /// <summary>Filas pedidas con techo duro: pedir más del máximo se rechaza, no se recorta en silencio.</summary>
    public int Limit(int defaultRows, int maxRows, string name = "limite")
    {
        var limit = OptionalInt(name) ?? defaultRows;
        if (limit < 1 || limit > maxRows)
            throw AgentToolException.InvalidArguments(
                $"El parámetro '{name}' debe estar entre 1 y {maxRows}.");
        return limit;
    }

    private int? OptionalInt(string name)
    {
        if (!_root.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            return null;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var number))
            throw AgentToolException.InvalidArguments($"El parámetro '{name}' debe ser un número entero.");
        return number;
    }

    private static Guid ParseGuid(string name, JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String || !Guid.TryParse(value.GetString(), out var guid) || guid == Guid.Empty)
            throw AgentToolException.InvalidArguments(
                $"El parámetro '{name}' debe ser el identificador público (GUID) del registro.");
        return guid;
    }
}
