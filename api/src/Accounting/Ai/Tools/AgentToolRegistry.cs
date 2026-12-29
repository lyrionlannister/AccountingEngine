using System.Text.Json;
using System.Text.RegularExpressions;

namespace Accounting.Ai.Tools;

/// <summary>
/// Catálogo de herramientas del agente: se arma desde las implementaciones
/// registradas en DI (agregar una herramienta es una clase nueva más su
/// registro, sin tocar el ejecutor). Valida al arrancar que el catálogo sea
/// sano: nombres estables sin repetir, riesgo coherente con la interfaz
/// (lectura declara lectura; escritura declara escritura) y esquema JSON de
/// objeto cerrado (<c>additionalProperties: false</c>), para que el modelo
/// no pueda mandar parámetros que la herramienta no declara.
/// </summary>
public sealed partial class AgentToolRegistry
{
    private readonly IReadOnlyDictionary<string, IReadAgentTool> _readTools;
    private readonly IReadOnlyDictionary<string, IWriteAgentTool> _writeTools;

    public AgentToolRegistry(IEnumerable<IReadAgentTool> readTools, IEnumerable<IWriteAgentTool> writeTools)
    {
        _readTools = Index(readTools, tool => tool.Definition, AgentToolRisk.Read);
        _writeTools = Index(writeTools, tool => tool.Definition, null);

        foreach (var name in _writeTools.Keys)
        {
            if (_readTools.ContainsKey(name))
                throw new InvalidOperationException(
                    $"La herramienta '{name}' está registrada como lectura y como escritura a la vez.");
        }
    }

    /// <summary>Fichas de todo el catálogo, lectura y escritura, ordenadas por nombre.</summary>
    public IReadOnlyList<AgentToolDefinition> Definitions =>
        _readTools.Values.Select(t => t.Definition)
            .Concat(_writeTools.Values.Select(t => t.Definition))
            .OrderBy(d => d.Name, StringComparer.Ordinal)
            .ToList();

    /// <summary>Solo lectura, para quien necesite el catálogo de consulta.</summary>
    public IReadOnlyList<LlmToolDefinition> ReadToolDefinitionsForModel() =>
        _readTools.Values
            .OrderBy(t => t.Definition.Name, StringComparer.Ordinal)
            .Select(t => t.Definition.ToLlmToolDefinition())
            .ToList();

    /// <summary>
    /// Lo que se le ofrece al modelo según el rol: lectura que puede ver y
    /// escritura que puede proponer. A Viewer no se le ofrecen herramientas
    /// de escritura (y el ejecutor igual las denegaría si las pidiera).
    /// </summary>
    public IReadOnlyList<LlmToolDefinition> ToolDefinitionsForModel(string? role) =>
        Definitions
            .Where(d => AgentToolPermissions.IsAllowed(d.Permission, role))
            .Select(d => d.ToLlmToolDefinition())
            .ToList();

    public bool TryGetReadTool(string name, out IReadAgentTool tool) =>
        _readTools.TryGetValue(name, out tool!);

    public bool TryGetWriteTool(string name, out IWriteAgentTool tool) =>
        _writeTools.TryGetValue(name, out tool!);

    public bool IsWriteTool(string name) => _writeTools.ContainsKey(name);

    private static IReadOnlyDictionary<string, TTool> Index<TTool>(
        IEnumerable<TTool> tools, Func<TTool, AgentToolDefinition> definitionOf, AgentToolRisk? requiredRisk)
    {
        var byName = new Dictionary<string, TTool>(StringComparer.Ordinal);
        foreach (var tool in tools)
        {
            var definition = definitionOf(tool);
            Validate(definition, requiredRisk);
            if (!byName.TryAdd(definition.Name, tool))
                throw new InvalidOperationException(
                    $"Hay dos herramientas del agente registradas con el nombre '{definition.Name}'.");
        }
        return byName;
    }

    private static void Validate(AgentToolDefinition definition, AgentToolRisk? requiredRisk)
    {
        if (!ToolNamePattern().IsMatch(definition.Name))
            throw new InvalidOperationException(
                $"El nombre de herramienta '{definition.Name}' no es válido: minúsculas, dígitos y guion bajo, empezando por letra.");
        if (string.IsNullOrWhiteSpace(definition.Description))
            throw new InvalidOperationException($"La herramienta '{definition.Name}' no declara descripción.");
        if (requiredRisk is not null && definition.Risk != requiredRisk.Value)
            throw new InvalidOperationException(
                $"La herramienta de lectura '{definition.Name}' declara riesgo {definition.Risk}; debe declarar Read.");
        if (requiredRisk is null && definition.Risk != AgentToolRisk.WriteWithApproval)
            throw new InvalidOperationException(
                $"La herramienta de escritura '{definition.Name}' declara riesgo {definition.Risk}; " +
                "toda escritura del agente exige aprobación humana (WriteWithApproval), nunca directa.");
        ValidateSchema(definition);
    }

    private static void ValidateSchema(AgentToolDefinition definition)
    {
        var schema = definition.ParametersSchema;
        if (schema.ValueKind != JsonValueKind.Object
            || !schema.TryGetProperty("type", out var type)
            || type.ValueKind != JsonValueKind.String
            || type.GetString() != "object"
            || !schema.TryGetProperty("additionalProperties", out var additional)
            || additional.ValueKind != JsonValueKind.False)
        {
            throw new InvalidOperationException(
                $"El esquema de '{definition.Name}' debe ser un objeto JSON cerrado (type object, additionalProperties false).");
        }

        var properties = schema.TryGetProperty("properties", out var props) && props.ValueKind == JsonValueKind.Object
            ? props.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal)
            : [];
        if (schema.TryGetProperty("required", out var required) && required.ValueKind == JsonValueKind.Array)
        {
            foreach (var entry in required.EnumerateArray())
            {
                var name = entry.ValueKind == JsonValueKind.String ? entry.GetString() : null;
                if (name is null || !properties.Contains(name))
                    throw new InvalidOperationException(
                        $"El esquema de '{definition.Name}' exige '{name}' pero no lo declara en properties.");
            }
        }
    }

    [GeneratedRegex("^[a-z][a-z0-9_]{0,63}$")]
    private static partial Regex ToolNamePattern();
}
