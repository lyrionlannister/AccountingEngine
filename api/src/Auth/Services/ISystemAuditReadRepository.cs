using Auth.Models;
using Shared.Auditing;

namespace Auth.Services;

/// <summary>
/// Qué filas puede ver quien consulta: las de una empresa, las de un usuario (como actor o afectado) o todas.
/// </summary>
public sealed record SystemAuditVisibility(long? CompanyId, long? UserId)
{
    public static SystemAuditVisibility ForCompany(long companyId) => new(companyId, null);

    public static SystemAuditVisibility ForUser(long userId) => new(null, userId);

    public static SystemAuditVisibility Platform { get; } = new(null, null);
}

public sealed record SystemAuditFilter(SystemAuditEventType? Type, DateOnly? From, DateOnly? To);

public interface ISystemAuditReadRepository
{
    Task<(IReadOnlyList<SystemAuditRecord> Items, int TotalItems)> ListAsync(
        SystemAuditVisibility visibility, SystemAuditFilter filter, int page, int pageSize, CancellationToken cancellationToken);
}
