using Accounting.Domain;
using Accounting.Models;

namespace Accounting.Services;

public interface IAccountBalanceSnapshotRepository
{
    Task<AccountBalanceSnapshot?> FindByIdAsync(long companyId, long accountingPeriodId, long accountId, CancellationToken cancellationToken);

    Task<(IReadOnlyList<TrialBalanceLine> Items, int TotalItems)> ListTrialBalanceAsync(
        long companyId, long accountingPeriodId, int page, int pageSize, CancellationToken cancellationToken);

    Task<TrialBalanceTotals> GetTrialBalanceTotalsAsync(long companyId, long accountingPeriodId, CancellationToken cancellationToken);

    /// <summary>
    /// Saldo inicial neto (débito − crédito) de cada cuenta pedida al empezar el período: la apertura cargada en
    /// períodos que empiezan hasta ese día más los movimientos de los períodos anteriores (arrastre calculado). Las
    /// cuentas sin saldo no aparecen en el resultado.
    /// </summary>
    Task<IReadOnlyDictionary<long, decimal>> GetOpeningNetsAsync(
        long companyId, long accountingPeriodId, IReadOnlyCollection<long> accountIds, CancellationToken cancellationToken);

    /// <summary>
    /// Recalcula el snapshot de una cuenta con el período bloqueado (el mismo bloqueo que contabilizar), para no
    /// competir con una contabilización concurrente. <paramref name="onRecalculated"/> corre antes de guardar, para
    /// registrar la auditoría en la misma transacción.
    /// </summary>
    Task<AccountBalanceSnapshot> RecalculateAsync(
        long companyId, long accountingPeriodId, long accountId, Action<AccountBalanceSnapshot> onRecalculated, CancellationToken cancellationToken);
}
