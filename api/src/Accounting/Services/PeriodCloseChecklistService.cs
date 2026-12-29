using Accounting.Domain.Enums;
using Accounting.DTOs;

namespace Accounting.Services;

/// <summary>
/// Checklist guiado previo al cierre de un período. Las precondiciones bloqueantes son exactamente las que
/// aplica <see cref="CloseAccountingPeriodService"/> (período abierto, anteriores cerrados, sin borradores),
/// así que <c>CanClose</c> nunca promete un cierre que el cierre mismo rechace. El resto son avisos:
/// borradores descuadrados, facturas en borrador o rechazadas del rango y reaperturas pendientes; se
/// muestran para resolverlos antes, pero no traban el cierre (una factura rechazada abandonada no debe
/// dejar el período abierto para siempre).
/// </summary>
public sealed class PeriodCloseChecklistService(
    IAccountingPeriodRepository periods, IPeriodCloseChecklistRepository checklist)
{
    public async Task<PeriodCloseChecklistDto?> GetAsync(
        long companyId, Guid periodPublicId, CancellationToken cancellationToken)
    {
        var period = await periods.FindByPublicIdAsync(companyId, periodPublicId, cancellationToken);
        if (period is null)
            return null;

        var data = await checklist.GetAsync(companyId, period.Id, period.StartDate, period.EndDate, cancellationToken);
        var isOpen = period.Status == PeriodStatus.Open;

        var items = new List<PeriodCloseChecklistItemDto>
        {
            new("periodOpen", isOpen ? "Ok" : "Blocking", isOpen ? 0 : 1,
                isOpen ? null : "El período ya está cerrado."),
            new("earlierPeriodsClosed", data.EarlierOpenPeriodNames.Count == 0 ? "Ok" : "Blocking",
                data.EarlierOpenPeriodNames.Count,
                data.EarlierOpenPeriodNames.Count == 0
                    ? null
                    : $"Cierra primero: {string.Join(", ", data.EarlierOpenPeriodNames)}."),
            new("noDraftEntries", data.DraftEntries == 0 ? "Ok" : "Blocking", data.DraftEntries,
                data.DraftEntries == 0
                    ? null
                    : "Contabiliza o descarta los borradores del período antes de cerrarlo."),
            new("draftsBalanced", data.UnbalancedDraftEntries == 0 ? "Ok" : "Warning", data.UnbalancedDraftEntries,
                data.UnbalancedDraftEntries == 0
                    ? null
                    : "Hay borradores descuadrados o con menos de dos líneas: no se podrán contabilizar así."),
            new("postedBalanced", data.UnbalancedPostedEntries == 0 ? "Ok" : "Warning", data.UnbalancedPostedEntries,
                data.UnbalancedPostedEntries == 0
                    ? null
                    : "Hay comprobantes contabilizados descuadrados: revisa el balance antes de cerrar."),
            new("noDraftInvoices", data.DraftInvoices == 0 ? "Ok" : "Warning", data.DraftInvoices,
                data.DraftInvoices == 0
                    ? null
                    : "Facturas en borrador con fecha en el período: emítelas o déjalas fuera del cierre a conciencia."),
            new("noRejectedInvoices", data.RejectedInvoices == 0 ? "Ok" : "Warning", data.RejectedInvoices,
                data.RejectedInvoices == 0
                    ? null
                    : "Facturas rechazadas con fecha en el período: corrige y reemite si deben entrar en este período."),
            new("noPendingReopenRequests", data.PendingReopenRequests == 0 ? "Ok" : "Warning", data.PendingReopenRequests,
                data.PendingReopenRequests == 0
                    ? null
                    : "Hay solicitudes de reapertura pendientes de este período o de uno anterior.")
        };

        return new PeriodCloseChecklistDto(
            period.PublicId, period.Name, period.Status.ToString(),
            items.All(i => i.Status != "Blocking"), items);
    }
}
