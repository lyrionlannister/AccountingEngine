using System.Text.Json;
using Accounting.Ai.Proposals;
using Accounting.Domain.Ai;

namespace Accounting.Ai.Tools;

/// <summary>
/// Base de las herramientas de escritura con aprobación: proponen la tarjeta
/// pendiente en el servicio de propuestas y devuelven su contenido para que
/// el modelo le diga a la persona qué debe revisar. El resultado deja claro
/// que todavía no se creó nada; la creación ocurre solo si la persona
/// aprueba la tarjeta en pantalla. Un contenido inválido vuelve como error
/// de argumentos en español para que el modelo lo corrija o pregunte.
/// </summary>
public abstract class WriteProposalToolBase(AgentWriteProposalService proposals) : IWriteAgentTool
{
    public abstract AgentToolDefinition Definition { get; }

    protected abstract AgentWriteProposalKind Kind { get; }

    protected abstract AgentToolSourceScreen Source { get; }

    public async Task<AgentToolOutcome> ProposeAsync(
        AgentToolContext context, JsonElement arguments, CancellationToken cancellationToken)
    {
        AgentWriteProposalCardDto card;
        try
        {
            card = await proposals.ProposeAsync(
                Kind, Definition.Name, arguments,
                context.ConversationId, context.SourceMessageId, cancellationToken);
        }
        catch (AgentWriteProposalValidationException ex)
        {
            throw AgentToolException.InvalidArguments(ex.Message);
        }

        var data = AgentToolJson.Serialize(new
        {
            Estado = "pendiente_de_aprobacion",
            Creado = false,
            Nota = "Todavía no se creó nada. La persona debe revisar la tarjeta y aprobarla, " +
                   "editarla o rechazarla; no afirmes que ya quedó creado.",
            Propuesta = new
            {
                card.PublicId,
                Tipo = card.Kind,
                Titulo = card.Title,
                Resumen = card.Summary,
                Contenido = card.Payload,
                VenceEn = card.ExpiresAt
            }
        });
        return new AgentToolOutcome(data, Source, RowCount: 1, Proposal: card);
    }
}

/// <summary>
/// Propone un borrador de comprobante. Nunca contabiliza: ni la propuesta ni
/// la aprobación contabilizan; el borrador aprobado se contabiliza después,
/// por una persona en su pantalla.
/// </summary>
public sealed class CrearComprobanteBorradorTool(AgentWriteProposalService proposals)
    : WriteProposalToolBase(proposals)
{
    protected override AgentWriteProposalKind Kind => AgentWriteProposalKind.JournalEntryDraft;

    protected override AgentToolSourceScreen Source => new("Comprobantes", "/polizas");

    public override AgentToolDefinition Definition { get; } = new(
        "crear_comprobante_borrador",
        "Propone un borrador de comprobante contable para aprobación de la persona; NO lo crea ni lo " +
        "contabiliza. Úsala cuando pidan registrar un movimiento: primero resuelve con las herramientas " +
        "de lectura los id públicos de tipo de comprobante, periodo, cuentas PUC, terceros y centros de " +
        "costo; nunca inventes un id. Cada línea lleva débito o crédito en COP. Al aprobarse queda en " +
        "borrador y una persona lo contabiliza después en su pantalla.",
        AgentToolDefinition.Schema("""
            {"type":"object","additionalProperties":false,
             "required":["tipoComprobanteId","periodoId","fecha","descripcion","lineas"],
             "properties":{
               "tipoComprobanteId":{"type":"string","format":"uuid","description":"Id público del tipo de comprobante"},
               "periodoId":{"type":"string","format":"uuid","description":"Id público del periodo contable abierto"},
               "fecha":{"type":"string","description":"Fecha del comprobante, formato yyyy-MM-dd, dentro del periodo"},
               "descripcion":{"type":"string","maxLength":500,"description":"Descripción del movimiento"},
               "lineas":{"type":"array","minItems":1,"maxItems":100,"description":"Líneas del borrador",
                 "items":{"type":"object","additionalProperties":false,"required":["cuentaId"],
                   "properties":{
                     "cuentaId":{"type":"string","format":"uuid","description":"Id público de la cuenta PUC"},
                     "centroCostoId":{"type":"string","format":"uuid","description":"Id público del centro de costo (opcional)"},
                     "terceroId":{"type":"string","format":"uuid","description":"Id público del tercero (opcional)"},
                     "moneda":{"type":"string","maxLength":3,"description":"Código ISO de moneda; Colombia COP (por defecto COP)"},
                     "debito":{"type":"number","minimum":0,"description":"Valor débito en COP (0 si la línea es crédito)"},
                     "credito":{"type":"number","minimum":0,"description":"Valor crédito en COP (0 si la línea es débito)"},
                     "descripcion":{"type":"string","maxLength":500,"description":"Descripción de la línea (opcional)"}}}}}}
            """),
        AgentToolPermission.AccountingWrite,
        AgentToolRisk.WriteWithApproval);
}

/// <summary>Propone crear un tercero; solo Admin puede proponerlo y aprobarlo, igual que su pantalla.</summary>
public sealed class CrearTerceroTool(AgentWriteProposalService proposals)
    : WriteProposalToolBase(proposals)
{
    protected override AgentWriteProposalKind Kind => AgentWriteProposalKind.Party;

    protected override AgentToolSourceScreen Source => new("Terceros", "/maestros?tab=parties");

    public override AgentToolDefinition Definition { get; } = new(
        "crear_tercero",
        "Propone crear un tercero (cliente, proveedor u otro) para aprobación de la persona; NO lo crea " +
        "todavía. Antes busca con buscar_terceros que el código no exista. Solo un Admin puede aprobarlo.",
        AgentToolDefinition.Schema("""
            {"type":"object","additionalProperties":false,
             "required":["codigo","nombre"],
             "properties":{
               "codigo":{"type":"string","maxLength":50,"description":"Código único del tercero en la empresa"},
               "nombre":{"type":"string","maxLength":200,"description":"Nombre o razón social del tercero"}}}
            """),
        AgentToolPermission.MastersWrite,
        AgentToolRisk.WriteWithApproval);
}

/// <summary>
/// Propone programar un recordatorio con la fecha/hora ya interpretada. La
/// tarjeta muestra la interpretación en palabras y aprobarla la confirma;
/// una hora ambigua o ya pasada se rechaza, nunca se programa en silencio.
/// </summary>
public sealed class ProgramarRecordatorioTool(AgentWriteProposalService proposals)
    : WriteProposalToolBase(proposals)
{
    protected override AgentWriteProposalKind Kind => AgentWriteProposalKind.Reminder;

    protected override AgentToolSourceScreen Source => new("Recordatorios", "/recordatorios");

    public override AgentToolDefinition Definition { get; } = new(
        "programar_recordatorio",
        "Propone programar un recordatorio para aprobación de la persona; NO lo programa todavía. " +
        "Interpreta la fecha y hora completas en la zona horaria del usuario (America/Bogota por " +
        "defecto): si dicen «a las 4» y ya pasaron, propone mañana y dilo; nunca propongas una fecha " +
        "pasada ni ambigua sin preguntar antes. La tarjeta muestra la interpretación para confirmarla.",
        AgentToolDefinition.Schema("""
            {"type":"object","additionalProperties":false,
             "required":["titulo","fechaHoraLocal"],
             "properties":{
               "titulo":{"type":"string","maxLength":200,"description":"Qué recordar, por ejemplo Pagar nómina"},
               "detalle":{"type":"string","maxLength":2000,"description":"Detalle opcional"},
               "fechaHoraLocal":{"type":"string","description":"Fecha y hora local interpretadas, formato yyyy-MM-ddTHH:mm, sin offset"},
               "zonaHoraria":{"type":"string","maxLength":60,"description":"Zona IANA; por defecto America/Bogota"},
               "recurrencia":{"type":"string","enum":["ninguna","diaria","semanal","mensual","anual"],"description":"Repetición (por defecto ninguna)"},
               "urgente":{"type":"boolean","description":"true si es urgente (por defecto false)"}}}
            """),
        AgentToolPermission.RemindersWrite,
        AgentToolRisk.WriteWithApproval);
}
