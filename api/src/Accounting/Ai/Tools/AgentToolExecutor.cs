using System.Diagnostics;
using System.Text.Json;
using Accounting.Services;
using Microsoft.Extensions.Logging;
using Shared;

namespace Accounting.Ai.Tools;

/// <summary>
/// Ejecuta una llamada a herramienta en nombre de un usuario y una empresa.
/// Es la puerta única: ninguna herramienta se corre por fuera de aquí.
///
/// Aislamiento, en capas: (1) el contexto de la llamada debe coincidir con la
/// empresa activa ya resuelta contra la membresía
/// (<see cref="ICurrentCompanyContext"/>); si el agente pide otra empresa u
/// otro usuario, se deniega sin tocar datos. (2) El permiso de la
/// herramienta se cruza con el rol real de esa membresía: el agente solo
/// puede lo que el usuario que lo invoca puede. (3) La herramienta llama al
/// servicio existente con esa empresa, y el servicio/repositorio filtra por
/// ella igual que en la pantalla. Lo de otra empresa responde «no
/// encontrado», nunca confirma que existe.
///
/// Toda llamada queda auditada (quién, empresa, herramienta, nombres de
/// parámetros sin valores, filas y resultado), también las denegadas. Una
/// herramienta de escritura aquí solo PROPONE: crea la tarjeta pendiente de
/// aprobación humana y no toca ningún registro de negocio; la ejecución al
/// aprobar vive fuera del alcance del modelo.
/// </summary>
public sealed class AgentToolExecutor(
    AgentToolRegistry registry,
    ICurrentCompanyContext currentCompany,
    IAgentToolCallAuditWriter auditWriter,
    TimeProvider timeProvider,
    ILogger<AgentToolExecutor>? logger = null)
{
    public async Task<AgentToolResult> ExecuteAsync(
        AgentToolContext context, string toolName, string? argumentsJson, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var argumentNames = Array.Empty<string>();
        try
        {
            var arguments = ParseArguments(argumentsJson);
            argumentNames = ArgumentNames(arguments);

            var denied = ValidateContext(context);
            if (denied is not null)
                return Finish(context, toolName, argumentNames, stopwatch,
                    AgentToolCallOutcome.Denied, AgentToolResult.Fail(toolName, AgentToolErrorCodes.PermissionDenied, denied));

            var isWrite = registry.TryGetWriteTool(toolName, out var writeTool);
            IReadAgentTool? readTool = null;
            if (!isWrite && !registry.TryGetReadTool(toolName, out readTool))
            {
                return Finish(context, toolName, argumentNames, stopwatch, AgentToolCallOutcome.UnknownTool,
                    AgentToolResult.Fail(toolName, AgentToolErrorCodes.UnknownTool,
                        $"La herramienta '{toolName}' no existe en el catálogo de EsQuadra."));
            }

            var definition = isWrite ? writeTool.Definition : readTool!.Definition;
            if (!AgentToolPermissions.IsAllowed(definition.Permission, CurrentRole()))
            {
                return Finish(context, toolName, argumentNames, stopwatch, AgentToolCallOutcome.Denied,
                    AgentToolResult.Fail(toolName, AgentToolErrorCodes.PermissionDenied, isWrite
                        ? "Tu rol en esta empresa no tiene permiso para proponer esa escritura con el agente."
                        : "Tu rol en esta empresa no tiene permiso para consultar eso con el agente."));
            }

            var outcome = isWrite
                ? await writeTool.ProposeAsync(context, arguments, cancellationToken)
                : await readTool!.ExecuteAsync(context, arguments, cancellationToken);

            if (outcome.Data.GetRawText().Length > AgentToolLimits.MaxResponseChars)
            {
                return Finish(context, toolName, argumentNames, stopwatch, AgentToolCallOutcome.ResponseTooLarge,
                    AgentToolResult.Fail(toolName, AgentToolErrorCodes.ResponseTooLarge,
                        "La respuesta es demasiado grande. Acota los filtros (fechas, cuenta o límite) e intenta de nuevo."));
            }

            return Finish(context, toolName, argumentNames, stopwatch,
                isWrite ? AgentToolCallOutcome.Proposed : AgentToolCallOutcome.Succeeded,
                AgentToolResult.Ok(toolName, outcome));
        }
        catch (AgentToolException ex)
        {
            var outcome = ex.ErrorCode == AgentToolErrorCodes.NotFound
                ? AgentToolCallOutcome.NotFound
                : AgentToolCallOutcome.InvalidArguments;
            return Finish(context, toolName, argumentNames, stopwatch, outcome,
                AgentToolResult.Fail(toolName, ex.ErrorCode, ex.Message));
        }
        catch (InsufficientRoleException)
        {
            // Segunda capa: el servicio también exige rol. Se responde igual
            // que un permiso denegado de la herramienta, sin detalle de roles.
            return Finish(context, toolName, argumentNames, stopwatch, AgentToolCallOutcome.Denied,
                AgentToolResult.Fail(toolName, AgentToolErrorCodes.PermissionDenied,
                    "Tu rol en esta empresa no tiene permiso para hacer eso con el agente."));
        }
        catch (OperationCanceledException)
        {
            Audit(context, toolName, argumentNames, AgentToolCallOutcome.Failed, null, stopwatch);
            throw;
        }
        catch (Exception ex)
        {
            logger?.LogError(ex,
                "Herramienta del agente {ToolName} falló en la empresa {CompanyId} para el usuario {UserId}",
                toolName, context.CompanyId, context.UserId);
            return Finish(context, toolName, argumentNames, stopwatch, AgentToolCallOutcome.Failed,
                AgentToolResult.Fail(toolName, AgentToolErrorCodes.InternalError,
                    "No se pudo completar la operación. Intenta de nuevo; si sigue fallando, revisa el dato en su pantalla."));
        }
    }

    /// <summary>
    /// La llamada solo corre sobre la empresa activa resuelta por membresía y
    /// en nombre del mismo usuario. Sin contexto resuelto (o con otro) se
    /// deniega: el agente nunca elige empresa por su cuenta.
    /// </summary>
    private string? ValidateContext(AgentToolContext context)
    {
        if (context.CompanyId <= 0 || context.UserId <= 0)
            return "La consulta del agente no trae empresa y usuario válidos.";
        try
        {
            if (currentCompany.CompanyId != context.CompanyId || currentCompany.UserId != context.UserId)
                return "La consulta del agente no corresponde a la empresa activa de tu sesión.";
        }
        catch (InvalidOperationException)
        {
            return "La consulta del agente no tiene una empresa activa resuelta en tu sesión.";
        }
        return null;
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

    private static JsonElement ParseArguments(string? argumentsJson)
    {
        if (string.IsNullOrWhiteSpace(argumentsJson))
            return AgentToolDefinition.Schema("{}");
        if (argumentsJson.Length > AgentToolLimits.MaxArgumentsChars)
            throw AgentToolException.InvalidArguments(
                $"Los argumentos superan el máximo de {AgentToolLimits.MaxArgumentsChars} caracteres.");
        try
        {
            var parsed = JsonDocument.Parse(argumentsJson).RootElement.Clone();
            if (parsed.ValueKind != JsonValueKind.Object)
                throw AgentToolException.InvalidArguments("Los argumentos de la herramienta deben ser un objeto JSON.");
            return parsed;
        }
        catch (JsonException)
        {
            throw AgentToolException.InvalidArguments("Los argumentos de la herramienta no son JSON válido.");
        }
    }

    /// <summary>Solo los nombres de parámetros para la auditoría, acotados; los valores nunca se guardan.</summary>
    private static string[] ArgumentNames(JsonElement arguments) =>
        arguments.EnumerateObject()
            .Select(p => p.Name.Length <= 64 ? p.Name : p.Name[..64])
            .Take(20)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();

    private AgentToolResult Finish(
        AgentToolContext context, string toolName, string[] argumentNames, Stopwatch stopwatch,
        AgentToolCallOutcome outcome, AgentToolResult result)
    {
        Audit(context, toolName, argumentNames, outcome, result.RowCount, stopwatch);
        return result;
    }

    private void Audit(
        AgentToolContext context, string toolName, string[] argumentNames,
        AgentToolCallOutcome outcome, int? rowCount, Stopwatch stopwatch) =>
        auditWriter.Record(new AgentToolCallAudit(
            context.CompanyId, context.UserId, toolName, outcome, argumentNames, rowCount,
            stopwatch.ElapsedMilliseconds, timeProvider.GetUtcNow()));
}

/// <summary>
/// Auditoría de llamadas en log estructurado: una línea por llamada con
/// empresa, usuario, herramienta, resultado, nombres de parámetros, filas y
/// duración. Sin valores de parámetros ni datos de la respuesta.
/// </summary>
public sealed class LogAgentToolCallAuditWriter(ILogger<LogAgentToolCallAuditWriter> logger)
    : IAgentToolCallAuditWriter
{
    public void Record(AgentToolCallAudit audit) =>
        logger.LogInformation(
            "Herramienta del agente {ToolName} en empresa {CompanyId} por usuario {UserId}: {Outcome}, " +
            "parámetros [{ArgumentNames}], filas {RowCount}, {DurationMs} ms",
            audit.ToolName, audit.CompanyId, audit.UserId, audit.Outcome,
            string.Join(", ", audit.ArgumentNames), audit.RowCount, audit.DurationMs);
}
