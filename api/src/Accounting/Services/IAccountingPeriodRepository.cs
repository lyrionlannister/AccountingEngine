using Accounting.Domain;
using Accounting.Domain.Enums;

namespace Accounting.Services;

public interface IAccountingPeriodRepository
{
    Task<AccountingPeriod?> FindByIdAsync(long companyId, long id, CancellationToken cancellationToken);

    Task<(IReadOnlyList<AccountingPeriod> Items, int TotalItems)> ListAsync(
        long companyId, PeriodStatus? status, int page, int pageSize, CancellationToken cancellationToken);

    /// <summary>
    /// Persiste un período nuevo. Nombre repetido → <see cref="AccountingPeriodNameAlreadyExistsException"/>;
    /// fechas que se solapan con otro período de la empresa → <see cref="AccountingPeriodOverlapException"/>
    /// (lo garantiza la restricción de exclusión de la tabla, también bajo concurrencia); fechas que caen en un
    /// ejercicio cerrado → <see cref="PeriodInClosedFiscalYearException"/>.
    /// </summary>
    Task AddAsync(AccountingPeriod period, CancellationToken cancellationToken);

    Task<AccountingPeriod?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken);

    /// <summary>
    /// Carga el período con su fila bloqueada (<c>FOR UPDATE</c>). Solo tiene efecto dentro de una transacción ya
    /// abierta en el mismo contexto; el bloqueo dura hasta su commit.
    /// </summary>
    Task<AccountingPeriod> LockByIdAsync(long companyId, long id, CancellationToken cancellationToken);

    Task UpdateAsync(AccountingPeriod period, CancellationToken cancellationToken);

    Task<AccountingPeriod> CloseAsync(long companyId, long accountingPeriodId, Func<AccountingPeriod, CancellationToken, Task> closeAction, CancellationToken cancellationToken);

    /// <summary>
    /// ¿Hay un período cerrado (distinto de <paramref name="exceptPeriodId"/>) que termina en o después de
    /// <paramref name="date"/>? Es la guarda contra retrodatación tras un cierre.
    /// </summary>
    Task<bool> HasClosedPeriodEndingOnOrAfterAsync(
        long companyId, DateOnly date, long exceptPeriodId, CancellationToken cancellationToken);

    /// <summary>Nombres de los períodos abiertos que empiezan antes de <paramref name="startDate"/>, en orden.</summary>
    Task<IReadOnlyList<string>> ListOpenPeriodNamesStartingBeforeAsync(
        long companyId, DateOnly startDate, CancellationToken cancellationToken);
}
