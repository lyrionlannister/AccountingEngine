namespace Shared.Auditing;

/// <summary>
/// Eventos de la auditoría del sistema (identidad y accesos), separada de la auditoría contable.
/// Se guarda por nombre (varchar): agregar un valor no exige migración; renombrar uno sí rompería el historial.
/// </summary>
public enum SystemAuditEventType
{
    UserRegistered,
    LoginSucceeded,
    LoginFailed,
    LoggedOut,
    EmailChanged,
    PasswordChanged,
    MemberAdded,
    MemberRoleChanged,
    MemberRevoked,
    PlatformAdministratorGranted,
    MfaChallengeIssued,
    MfaEnabled,
    MfaDisabled,
    PasswordReset
}
