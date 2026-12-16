using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Users.Services;

namespace Users.Mail;

public sealed class SmtpEmailSender : IEmailSender
{
    private readonly IConfiguration _configuration;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<SmtpEmailSender> _logger;

    public SmtpEmailSender(
        IConfiguration configuration, IHostEnvironment environment, ILogger<SmtpEmailSender> logger)
    {
        _configuration = configuration;
        _environment = environment;
        _logger = logger;
    }

    public async Task SendAsync(string toEmail, string subject, string body, CancellationToken cancellationToken)
    {
        var host = _configuration["Email:SmtpHost"];
        if (string.IsNullOrWhiteSpace(host))
        {
            if (_environment.IsDevelopment())
            {
                // Solo desarrollo: permite probar el flujo sin proveedor.
                _logger.LogWarning(
                    "Email:SmtpHost sin configurar. Correo para {Email} asunto '{Subject}': {Body}",
                    toEmail, subject, body);
            }
            else
            {
                // Nunca registrar el cuerpo (trae el token) fuera de desarrollo.
                _logger.LogError(
                    "Email:SmtpHost sin configurar: no se envió el correo '{Subject}' a {Email}. " +
                    "Configura el proveedor de correo antes de desplegar.",
                    subject, toEmail);
            }

            return;
        }

        var from = _configuration["Email:From"] ?? "no-responder@esquadra.local";
        var port = int.TryParse(_configuration["Email:SmtpPort"], out var parsed) ? parsed : 587;
        var useSsl = !bool.TryParse(_configuration["Email:SmtpUseSsl"], out var ssl) || ssl;

        using var client = new SmtpClient(host, port) { EnableSsl = useSsl };
        var user = _configuration["Email:SmtpUser"];
        var password = _configuration["Email:SmtpPassword"];
        if (!string.IsNullOrWhiteSpace(user))
            client.Credentials = new NetworkCredential(user, password);

        using var message = new MailMessage(from, toEmail, subject, body);
        await client.SendMailAsync(message, cancellationToken);
    }
}
