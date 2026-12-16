namespace Users.Services;

/// <summary>
/// Envío de correo transaccional. La implementación real es SMTP configurable
/// por entorno (Email:SmtpHost...). Sin proveedor configurado, en desarrollo
/// se registra el enlace en el log y en producción solo se registra el error,
/// nunca el token.
/// </summary>
public interface IEmailSender
{
    Task SendAsync(string toEmail, string subject, string body, CancellationToken cancellationToken);
}
