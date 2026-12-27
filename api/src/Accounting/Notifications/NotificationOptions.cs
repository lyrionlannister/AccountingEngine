namespace Accounting.Notifications;

/// <summary>
/// Configuración de recordatorios/notificaciones (sección "Notifications").
/// Defaults reversibles pendientes de Luis: asignar a otro exige Admin/Accountant,
/// canal solo in-app en esta fase, worker cada 30 s.
/// </summary>
public sealed class NotificationOptions
{
    public const string SectionName = "Notifications";
    public int WorkerIntervalSeconds { get; set; } = 30;
    public int WorkerBatchSize { get; set; } = 50;
    public bool WorkerEnabled { get; set; } = true;
    public string[] AssignAllowedRoles { get; set; } = ["Admin", "Accountant"];
    public string DefaultTimeZoneId { get; set; } = "America/Bogota";
}

public sealed class ReminderNotFoundException()
    : Exception("Recordatorio no encontrado en esta empresa.");

public sealed class NotificationNotFoundException()
    : Exception("Notificación no encontrada.");

public sealed class ReminderAssigneeNotMemberException()
    : Exception("La persona asignada no es miembro activo de esta empresa.");
