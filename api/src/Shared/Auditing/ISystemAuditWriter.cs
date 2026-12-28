using System.Data.Common;

namespace Shared.Auditing;

/// <summary>
/// Escribe en la auditoría del sistema (tabla insert-only del módulo Auth). Declarado aquí para que Companies y
/// Users auditen sus cambios sin depender de Auth.
/// </summary>
public interface ISystemAuditWriter
{
    /// <summary>Evento suelto (login, logout): se confirma solo.</summary>
    Task WriteAsync(SystemAuditEvent auditEvent, CancellationToken cancellationToken);

    /// <summary>
    /// Evento que acompaña un cambio: se escribe en la conexión y transacción del llamador, así que se confirma o
    /// se revierte junto con ese cambio.
    /// </summary>
    Task WriteAsync(SystemAuditEvent auditEvent, DbConnection connection, DbTransaction transaction, CancellationToken cancellationToken);
}
