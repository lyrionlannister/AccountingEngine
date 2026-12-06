using Accounting.Domain;
using Accounting.Models;

namespace Accounting.Services;

public interface IOpeningBalanceRepository
{
    /// <summary>
    /// Persiste la apertura de la empresa en una sola transacción. Bloquea con <c>FOR UPDATE</c> todos los períodos
    /// de la empresa, en orden de id, para que dos aperturas concurrentes (o una apertura y un cierre) se
    /// serialicen. Período cerrado → <see cref="OpeningBalancePeriodClosedException"/>; la empresa ya tiene
    /// apertura en cualquier período → <see cref="CompanyOpeningAlreadyLoadedException"/>.
    /// </summary>
    Task AddOpeningAsync(long companyId, long accountingPeriodId, IReadOnlyList<OpeningBalance> opening, CancellationToken cancellationToken);

    Task<(IReadOnlyList<OpeningBalanceListItem> Items, int TotalItems)> ListByPeriodAsync(
        long companyId, long accountingPeriodId, int page, int pageSize, CancellationToken cancellationToken);
}
