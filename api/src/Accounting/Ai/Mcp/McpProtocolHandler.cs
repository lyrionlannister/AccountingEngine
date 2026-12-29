using System.Text.Json;
using System.Text.Json.Nodes;
using Accounting.Ai.Tools;
using Accounting.Domain.Ai;
using Microsoft.Extensions.Logging;
using Shared;

namespace Accounting.Ai.Mcp;

/// <summary>Respuesta del adaptador MCP: código HTTP y cuerpo JSON-RPC (vacío en notificaciones).</summary>
public sealed record McpProtocolResponse(int StatusCode, string? Body);

/// <summary>
/// Adaptador de transporte MCP (Streamable HTTP sin estado) sobre el mismo
/// registro y ejecutor de herramientas del chat interno: aquí solo se
/// traduce JSON-RPC 2.0 (<c>initialize</c>, <c>ping</c>, <c>tools/list</c>,
/// <c>tools/call</c>), no hay lógica de negocio ni una segunda copia de las
/// herramientas. El dominio no conoce el protocolo.
///
/// Reglas que este adaptador hace cumplir antes de tocar el ejecutor: la
/// identidad de la credencial debe coincidir con la empresa activa resuelta
/// contra la membresía vigente; <c>tools/list</c> solo ofrece lo que el rol
/// y el alcance de la credencial permiten; una credencial de solo lectura
/// no puede llamar herramientas de propuesta aunque las nombre. La lectura
/// se ejecuta directo y la escritura solo crea la tarjeta pendiente de
/// aprobación humana, porque eso es lo único que el ejecutor sabe hacer.
/// </summary>
public sealed class McpProtocolHandler(
    AgentToolRegistry registry,
    AgentToolExecutor executor,
    ICurrentCompanyContext currentCompany,
    ILogger<McpProtocolHandler>? logger = null)
{
    /// <summary>Versiones del protocolo MCP que este servidor habla, de la más nueva a la más vieja.</summary>
    public static readonly IReadOnlyList<string> SupportedProtocolVersions =
        ["2025-06-18", "2025-03-26", "2024-11-05"];

    private const string ServerName = "esquadra";
    private const string ServerTitle = "EsQuadra (contabilidad Colombia)";
    private const string ServerVersion = "1.0.0";

    public async Task<McpProtocolResponse> HandleAsync(
        McpIdentity identity, string requestJson, CancellationToken ct)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(requestJson);
        }
        catch (JsonException)
        {
            return Error(null, -32700, "Parse error: el cuerpo no es JSON válido.");
        }

        using (document)
        {
            var root = document.RootElement;
            // Sin lotes (batch): las versiones vigentes del protocolo ya no los usan.
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("jsonrpc", out var jsonrpc)
                || jsonrpc.ValueKind != JsonValueKind.String
                || jsonrpc.GetString() != "2.0"
                || !root.TryGetProperty("method", out var methodElement)
                || methodElement.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(methodElement.GetString()))
            {
                return Error(null, -32600, "Invalid Request: se espera un objeto JSON-RPC 2.0 con method.");
            }

            var method = methodElement.GetString()!;
            var hasId = root.TryGetProperty("id", out var id)
                        && id.ValueKind is JsonValueKind.String or JsonValueKind.Number;
            var parameters = root.TryGetProperty("params", out var p) && p.ValueKind == JsonValueKind.Object
                ? p
                : default;

            // Notificaciones (sin id): se aceptan y no se responde cuerpo.
            if (!hasId)
                return new McpProtocolResponse(202, null);

            logger?.LogInformation(
                "MCP {Method} con credencial {CredentialPublicId} en empresa {CompanyId} por usuario {UserId}",
                method, identity.CredentialPublicId, identity.CompanyId, identity.UserId);

            return method switch
            {
                "initialize" => Initialize(id, parameters),
                "ping" => Result(id, new JsonObject()),
                "tools/list" => ToolsList(id, identity, parameters),
                "tools/call" => await ToolsCallAsync(id, identity, parameters, ct),
                _ => Error(id, -32601, $"Method not found: '{method}' no existe en este servidor MCP.")
            };
        }
    }

    private McpProtocolResponse Initialize(JsonElement id, JsonElement parameters)
    {
        // Negociación: si el cliente pide una versión que hablamos, esa; si
        // pide otra, se responde la más nueva que hablamos y el cliente
        // decide si puede seguir (así lo fija el protocolo).
        var requested = parameters.ValueKind == JsonValueKind.Object
                        && parameters.TryGetProperty("protocolVersion", out var version)
                        && version.ValueKind == JsonValueKind.String
            ? version.GetString()
            : null;
        var negotiated = requested is not null && SupportedProtocolVersions.Contains(requested)
            ? requested
            : SupportedProtocolVersions[0];

        return Result(id, new JsonObject
        {
            ["protocolVersion"] = negotiated,
            ["capabilities"] = new JsonObject
            {
                ["tools"] = new JsonObject { ["listChanged"] = false }
            },
            ["serverInfo"] = new JsonObject
            {
                ["name"] = ServerName,
                ["title"] = ServerTitle,
                ["version"] = ServerVersion
            },
            ["instructions"] =
                "Contabilidad de una sola empresa en Colombia, en nombre de la persona dueña de la " +
                "credencial. Las herramientas de lectura consultan directo. Las de escritura NO crean " +
                "nada: dejan una propuesta pendiente que la persona debe aprobar, editar o rechazar en " +
                "la app de EsQuadra; nunca afirmes que algo quedó creado, contabilizado o pagado. " +
                "Resuelve siempre los id públicos con las herramientas de búsqueda; no inventes id, " +
                "montos ni fechas."
        });
    }

    private McpProtocolResponse ToolsList(JsonElement id, McpIdentity identity, JsonElement parameters)
    {
        if (parameters.ValueKind == JsonValueKind.Object
            && parameters.TryGetProperty("cursor", out var cursor)
            && cursor.ValueKind != JsonValueKind.Null)
        {
            return Error(id, -32602, "Invalid params: este servidor no pagina tools/list; no mandes cursor.");
        }

        var role = CurrentRole();
        var tools = new JsonArray();
        foreach (var definition in registry.Definitions)
        {
            if (!AgentToolPermissions.IsAllowed(definition.Permission, role))
                continue;
            if (definition.Risk == AgentToolRisk.WriteWithApproval
                && identity.Scope != McpCredentialScope.ReadAndPropose)
                continue;

            var isRead = definition.Risk == AgentToolRisk.Read;
            tools.Add(new JsonObject
            {
                ["name"] = definition.Name,
                ["description"] = definition.Description,
                ["inputSchema"] = JsonNode.Parse(definition.ParametersSchema.GetRawText()),
                ["annotations"] = new JsonObject
                {
                    ["readOnlyHint"] = isRead,
                    ["destructiveHint"] = false,
                    ["idempotentHint"] = isRead,
                    ["openWorldHint"] = false
                }
            });
        }

        return Result(id, new JsonObject { ["tools"] = tools });
    }

    private async Task<McpProtocolResponse> ToolsCallAsync(
        JsonElement id, McpIdentity identity, JsonElement parameters, CancellationToken ct)
    {
        if (parameters.ValueKind != JsonValueKind.Object
            || !parameters.TryGetProperty("name", out var nameElement)
            || nameElement.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(nameElement.GetString()))
        {
            return Error(id, -32602, "Invalid params: tools/call exige params.name con el nombre de la herramienta.");
        }

        var toolName = nameElement.GetString()!;
        var argumentsJson = "{}";
        if (parameters.TryGetProperty("arguments", out var arguments)
            && arguments.ValueKind != JsonValueKind.Null)
        {
            if (arguments.ValueKind != JsonValueKind.Object)
                return Error(id, -32602, "Invalid params: params.arguments debe ser un objeto JSON.");
            argumentsJson = arguments.GetRawText();
        }

        // Alcance de la credencial: lectura no propone, aunque nombre la
        // herramienta. Se responde como error de herramienta (isError), que
        // es lo que el modelo cliente puede leer y corregir.
        if (registry.IsWriteTool(toolName) && identity.Scope != McpCredentialScope.ReadAndPropose)
        {
            return ToolError(id,
                "Esta credencial MCP es de solo lectura: no puede proponer escrituras. " +
                "La persona puede crear una credencial de lectura y propuesta en EsQuadra si quiere eso.");
        }

        // El ejecutor revalida empresa+usuario contra la membresía resuelta y
        // el permiso contra el rol vigente; aquí no se duplica esa lógica.
        var result = await executor.ExecuteAsync(
            new AgentToolContext(identity.CompanyId, identity.UserId), toolName, argumentsJson, ct);

        if (!result.IsSuccess)
        {
            if (result.ErrorCode == AgentToolErrorCodes.UnknownTool)
                return Error(id, -32602, $"Invalid params: la herramienta '{toolName}' no existe en EsQuadra.");
            return ToolError(id, result.ErrorMessage ?? "No se pudo completar la operación.");
        }

        var structured = new JsonObject
        {
            ["datos"] = result.Data is { } data ? JsonNode.Parse(data.GetRawText()) : null,
            ["fuente"] = result.Source is null
                ? null
                : new JsonObject { ["etiqueta"] = result.Source.Label, ["ruta"] = result.Source.Route },
            ["filas"] = result.RowCount,
            ["recortado"] = result.Truncated
        };
        if (result.Proposal is not null)
        {
            structured["propuesta"] = new JsonObject
            {
                ["idPublico"] = result.Proposal.PublicId.ToString(),
                ["estado"] = result.Proposal.Status,
                ["titulo"] = result.Proposal.Title,
                ["venceEn"] = result.Proposal.ExpiresAt.ToString("O")
            };
        }

        return Result(id, new JsonObject
        {
            ["content"] = new JsonArray
            {
                new JsonObject { ["type"] = "text", ["text"] = structured.ToJsonString() }
            },
            ["structuredContent"] = structured,
            ["isError"] = false
        });
    }

    private string? CurrentRole()
    {
        try
        {
            return currentCompany.Role;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static McpProtocolResponse ToolError(JsonElement id, string message) =>
        Result(id, new JsonObject
        {
            ["content"] = new JsonArray
            {
                new JsonObject { ["type"] = "text", ["text"] = message }
            },
            ["isError"] = true
        });

    private static McpProtocolResponse Result(JsonElement id, JsonObject result) =>
        new(200, new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = JsonNode.Parse(id.GetRawText()),
            ["result"] = result
        }.ToJsonString());

    private static McpProtocolResponse Error(JsonElement? id, int code, string message) =>
        new(200, new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id is { } value ? JsonNode.Parse(value.GetRawText()) : null,
            ["error"] = new JsonObject { ["code"] = code, ["message"] = message }
        }.ToJsonString());
}
