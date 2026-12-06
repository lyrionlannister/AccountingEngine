using Accounting.Models;

namespace Accounting.Services;

public interface IFiscalYearClosingRepository
{
    /// <summary>
    /// Cierra un ejercicio en una sola transacción. Bloquea con <c>FOR UPDATE</c>, en orden de id, los períodos que
    /// tocan el año; con ellos bloqueados lee el estado y llama a <paramref name="plan"/>. Después numera y
    /// contabiliza las pólizas, guarda el cierre y recalcula los saldos de las cuentas tocadas. Si otro cierre del
    /// mismo año se adelanta → <see cref="FiscalYearAlreadyClosedException"/>.
    /// </summary>
    Task<FiscalYearClosePlan> CloseAsync(
        long companyId, int year, Func<FiscalYearState, FiscalYearClosePlan> plan, CancellationToken cancellationToken);

    Task<IReadOnlyList<FiscalYearClosingListItem>> ListAsync(long companyId, CancellationToken cancellationToken);
}
