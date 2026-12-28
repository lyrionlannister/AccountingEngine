namespace Shared;

/// <summary>
/// Puerto para que módulos sin acceso a Companies (contabilidad, notificaciones) validen membresías
/// y encuentren usuarios por rol dentro de una empresa, sin conocer el modelo de Companies.
/// </summary>
public interface ICompanyMemberDirectory
{
    Task<bool> IsActiveMemberAsync(long companyId, long userId, CancellationToken cancellationToken);
    Task<IReadOnlyList<long>> ListUserIdsByRoleAsync(long companyId, string role, CancellationToken cancellationToken);
    /// <summary>Id interno del usuario si es miembro activo de la empresa; null si no.</summary>
    Task<long?> ResolveActiveMemberIdAsync(long companyId, Guid userPublicId, CancellationToken cancellationToken);
}
