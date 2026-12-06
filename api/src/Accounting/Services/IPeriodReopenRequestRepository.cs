using Accounting.Domain;

namespace Accounting.Services;

public interface IPeriodReopenRequestRepository
{
    Task AddAsync(PeriodReopenRequest request, CancellationToken cancellationToken);

    Task<PeriodReopenRequest?> FindByIdAsync(long companyId, long id, CancellationToken cancellationToken);

    Task<PeriodReopenRequest?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken);

    Task UpdateAsync(PeriodReopenRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Guarda la resolución en una transacción. <paramref name="beforeSave"/> corre dentro de ella antes de guardar,
    /// para que lo que bloquee y verifique siga valiendo al confirmar.
    /// </summary>
    Task SaveResolutionAsync(Func<CancellationToken, Task>? beforeSave, CancellationToken cancellationToken);
}
