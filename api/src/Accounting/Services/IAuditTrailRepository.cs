using Accounting.Domain.Enums;
using Accounting.Models;

namespace Accounting.Services;

/// <summary>
/// Lectura de la auditoría contable. La escritura sigue exclusivamente en <see cref="IAuditTrailWriter"/>.
/// </summary>
public interface IAuditTrailRepository
{
    /// <param name="from">Fecha inicial inclusiva, interpretada en UTC.</param>
    /// <param name="to">Fecha final inclusiva (hasta el fin del día), interpretada en UTC.</param>
    Task<(IReadOnlyList<AuditTrailListItem> Items, int TotalItems)> ListAsync(
        long companyId, long? journalEntryId, AuditOperation? operation, DateOnly? from, DateOnly? to,
        int page, int pageSize, CancellationToken cancellationToken);
}
