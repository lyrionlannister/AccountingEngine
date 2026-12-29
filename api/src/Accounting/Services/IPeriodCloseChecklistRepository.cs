namespace Accounting.Services;

/// <summary>Conteos crudos para el checklist de cierre de un período, todos dentro de la empresa activa.</summary>
public sealed record PeriodCloseChecklistData(
    IReadOnlyList<string> EarlierOpenPeriodNames,
    int DraftEntries,
    int UnbalancedDraftEntries,
    int UnbalancedPostedEntries,
    int DraftInvoices,
    int RejectedInvoices,
    int PendingReopenRequests);

public interface IPeriodCloseChecklistRepository
{
    /// <summary>
    /// Cuenta lo que el checklist necesita para el período indicado: períodos anteriores abiertos, borradores
    /// (y cuántos descuadran o tienen menos de dos líneas), contabilizados descuadrados si los hubiera,
    /// facturas en borrador o rechazadas emitidas dentro del rango del período y solicitudes de reapertura
    /// pendientes de este período o de uno anterior.
    /// </summary>
    Task<PeriodCloseChecklistData> GetAsync(
        long companyId, long accountingPeriodId, DateOnly startDate, DateOnly endDate, CancellationToken cancellationToken);
}
