namespace Accounting.DTOs;

/// <summary>
/// Estado de una precondición de cierre: <c>Ok</c> cumplida, <c>Warning</c> aviso que no impide cerrar y
/// <c>Blocking</c> impide cerrar (las mismas reglas que aplica el cierre mismo).
/// </summary>
public sealed record PeriodCloseChecklistItemDto(string Key, string Status, int Count, string? Detail);

/// <summary>
/// Checklist guiado previo al cierre de un período. <see cref="CanClose"/> es true solo si ninguna
/// precondición bloqueante falla; los avisos (facturas en borrador o rechazadas del rango, reaperturas
/// pendientes, borradores descuadrados) se muestran para resolverlos, pero no traban el cierre.
/// </summary>
public sealed record PeriodCloseChecklistDto(
    Guid PeriodPublicId,
    string PeriodName,
    string PeriodStatus,
    bool CanClose,
    IReadOnlyList<PeriodCloseChecklistItemDto> Items);
