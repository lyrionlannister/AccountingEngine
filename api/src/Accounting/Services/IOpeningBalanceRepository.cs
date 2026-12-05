using Accounting.Domain;
using Accounting.Models;

namespace Accounting.Services;

public interface IOpeningBalanceRepository
{
    /// <summary>
    /// Persiste un saldo inicial bloqueando el período (<c>FOR UPDATE</c>) para que un cierre concurrente no se
    /// cuele entre la verificación y la inserción. Período cerrado → <see cref="OpeningBalancePeriodClosedException"/>;
    /// segundo saldo para la misma cuenta y período → <see cref="OpeningBalanceAlreadyExistsException"/>.
    /// </summary>
    Task AddAsync(OpeningBalance openingBalance, CancellationToken cancellationToken);

    Task<OpeningBalance?> FindAsync(long companyId, long accountingPeriodId, long accountId, CancellationToken cancellationToken);

    Task<(IReadOnlyList<OpeningBalanceListItem> Items, int TotalItems)> ListByPeriodAsync(
        long companyId, long accountingPeriodId, int page, int pageSize, CancellationToken cancellationToken);
}
