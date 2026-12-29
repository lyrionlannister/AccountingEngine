using System.Text.Json;
using Accounting.Domain.Enums;
using Accounting.Services;

namespace Accounting.Ai.Tools;

/// <summary>Estados de comprobante en español, como los nombra la pantalla, y su valor de dominio.</summary>
internal static class JournalEntryStatusNames
{
    public static readonly string[] Choices = ["borrador", "contabilizado", "anulado"];

    public static JournalEntryStatus? Parse(string? choice) => choice switch
    {
        "borrador" => JournalEntryStatus.Draft,
        "contabilizado" => JournalEntryStatus.Posted,
        "anulado" => JournalEntryStatus.Voided,
        _ => null
    };

    public static string ToSpanish(string status) => status switch
    {
        nameof(JournalEntryStatus.Draft) => "borrador",
        nameof(JournalEntryStatus.Posted) => "contabilizado",
        nameof(JournalEntryStatus.Voided) => "anulado",
        _ => status
    };
}

/// <summary>
/// Busca comprobantes de la empresa activa por texto, estado, fechas, cuenta
/// o período, con el mismo servicio de la pantalla /polizas. Un filtro con
/// id de otra empresa devuelve vacío, como en la pantalla: no confirma que
/// ese registro exista en otra parte.
/// </summary>
public sealed class BuscarComprobantesTool(JournalEntriesQueryService journalEntries) : IReadAgentTool
{
    public AgentToolDefinition Definition { get; } = new(
        "buscar_comprobantes",
        "Busca comprobantes contables de la empresa activa por texto (descripción o referencia), estado " +
        "(borrador, contabilizado o anulado), rango de fechas, cuenta del PUC o período. " +
        "Viene paginado y ordenado del más reciente al más antiguo.",
        AgentToolDefinition.Schema("""
            {"type":"object","additionalProperties":false,
             "properties":{
               "texto":{"type":"string","maxLength":100,"description":"Texto a buscar en descripción o referencia (opcional)"},
               "estado":{"type":"string","enum":["borrador","contabilizado","anulado"],"description":"Estado del comprobante (opcional)"},
               "desde":{"type":"string","format":"date","description":"Fecha inicial yyyy-MM-dd (opcional)"},
               "hasta":{"type":"string","format":"date","description":"Fecha final yyyy-MM-dd (opcional)"},
               "cuentaPublicId":{"type":"string","format":"uuid","description":"Solo comprobantes que mueven esta cuenta (opcional)"},
               "periodoPublicId":{"type":"string","format":"uuid","description":"Solo comprobantes de este período (opcional)"},
               "pagina":{"type":"integer","minimum":1,"maximum":1000,"description":"Página desde 1 (por defecto 1)"},
               "limite":{"type":"integer","minimum":1,"maximum":50,"description":"Comprobantes por página (por defecto 25, máximo 50)"}}}
            """),
        AgentToolPermission.AccountingRead,
        AgentToolRisk.Read);

    public async Task<AgentToolOutcome> ExecuteAsync(
        AgentToolContext context, JsonElement arguments, CancellationToken cancellationToken)
    {
        var args = new AgentToolArguments(arguments);
        args.RejectUnknown("texto", "estado", "desde", "hasta", "cuentaPublicId", "periodoPublicId", "pagina", "limite");
        var text = args.OptionalText("texto");
        var status = JournalEntryStatusNames.Parse(args.OptionalChoice("estado", JournalEntryStatusNames.Choices));
        var from = args.OptionalDate("desde");
        var to = args.OptionalDate("hasta");
        if (from is not null && to is not null && from.Value > to.Value)
            throw AgentToolException.InvalidArguments(
                "La fecha inicial del rango no puede ser posterior a la fecha final.");
        var page = args.Page();
        var limit = args.Limit(defaultRows: AgentToolLimits.DefaultRows, maxRows: 50);

        var (items, totalItems) = await journalEntries.ListAsync(
            context.CompanyId, args.OptionalGuid("periodoPublicId"), voucherTypePublicId: null, status,
            from, to, args.OptionalGuid("cuentaPublicId"), text, page, limit, cancellationToken);

        var data = AgentToolJson.Serialize(new
        {
            Pagina = page,
            Limite = limit,
            TotalComprobantes = totalItems,
            Comprobantes = items.Select(e => new
            {
                e.PublicId,
                TipoComprobante = e.VoucherTypeCode,
                Fecha = e.EntryDate,
                Numero = e.SequenceNumber,
                Estado = JournalEntryStatusNames.ToSpanish(e.Status),
                Descripcion = e.Description,
                Enlace = $"/polizas/{e.PublicId}"
            }).ToList()
        });
        return new AgentToolOutcome(
            data, new AgentToolSourceScreen("Comprobantes", "/polizas"),
            RowCount: items.Count, Truncated: totalItems > page * limit);
    }
}

/// <summary>
/// Detalle de un comprobante de la empresa activa con sus líneas y totales,
/// del mismo servicio de la pantalla de detalle. Las líneas se acotan y el
/// recorte se declara; los totales siempre son del comprobante completo.
/// </summary>
public sealed class DetalleComprobanteTool(JournalEntriesQueryService journalEntries) : IReadAgentTool
{
    public AgentToolDefinition Definition { get; } = new(
        "detalle_comprobante",
        "Detalle de un comprobante contable de la empresa activa: tipo, fecha, número, estado, período y " +
        "sus líneas (cuenta, tercero, débito y crédito) con los totales. " +
        "Si el comprobante tiene muchísimas líneas, se muestran las primeras y se indica el recorte.",
        AgentToolDefinition.Schema("""
            {"type":"object","additionalProperties":false,
             "properties":{
               "comprobantePublicId":{"type":"string","format":"uuid","description":"Identificador público del comprobante"}},
             "required":["comprobantePublicId"]}
            """),
        AgentToolPermission.AccountingRead,
        AgentToolRisk.Read);

    public async Task<AgentToolOutcome> ExecuteAsync(
        AgentToolContext context, JsonElement arguments, CancellationToken cancellationToken)
    {
        var args = new AgentToolArguments(arguments);
        args.RejectUnknown("comprobantePublicId");
        var publicId = args.RequiredGuid("comprobantePublicId");

        var detail = await journalEntries.GetDetailByPublicIdAsync(context.CompanyId, publicId, cancellationToken)
            ?? throw AgentToolException.NotFound("No se encontró el comprobante en esta empresa.");

        var shownLines = detail.Lines.Take(AgentToolLimits.MaxDetailLines).ToList();
        var data = AgentToolJson.Serialize(new
        {
            detail.PublicId,
            TipoComprobante = detail.VoucherTypeCode,
            Periodo = detail.AccountingPeriodName,
            Fecha = detail.EntryDate,
            Numero = detail.SequenceNumber,
            Estado = JournalEntryStatusNames.ToSpanish(detail.Status),
            Descripcion = detail.Description,
            ReversaDePublicId = detail.ReversalOfEntryPublicId,
            TotalDebitos = detail.Lines.Sum(l => l.DebitAmount),
            TotalCreditos = detail.Lines.Sum(l => l.CreditAmount),
            TotalLineas = detail.Lines.Count,
            LineasMostradas = shownLines.Count,
            Lineas = shownLines.Select(l => new
            {
                CuentaPublicId = l.AccountPublicId,
                CodigoCuenta = l.AccountCode,
                NombreCuenta = l.AccountName,
                TerceroPublicId = l.PartyPublicId,
                Moneda = l.CurrencyCode,
                Debito = l.DebitAmount,
                Credito = l.CreditAmount,
                Descripcion = l.Description
            }).ToList()
        });
        return new AgentToolOutcome(
            data, new AgentToolSourceScreen("Detalle del comprobante", $"/polizas/{publicId}"),
            RowCount: shownLines.Count, Truncated: detail.Lines.Count > shownLines.Count);
    }
}
