export const SYSTEM_AUDIT_PAGE_SIZE = 25

export const SYSTEM_AUDIT_LABELS: Record<string, string> = {
  UserRegistered: 'Cuenta creada',
  LoginSucceeded: 'Ingreso',
  LoginFailed: 'Ingreso fallido',
  LoggedOut: 'Salida',
  EmailChanged: 'Correo cambiado',
  PasswordChanged: 'Contraseña cambiada',
  PasswordReset: 'Contraseña restablecida',
  MemberAdded: 'Miembro agregado',
  MemberRoleChanged: 'Rol cambiado',
  MemberRevoked: 'Acceso quitado',
  PlatformAdministratorGranted: 'Administrador de plataforma asignado',
  MfaChallengeIssued: 'Código de dos pasos solicitado',
  MfaEnabled: 'Verificación en dos pasos activada',
  MfaDisabled: 'Verificación en dos pasos desactivada',
}
