using System.ComponentModel.DataAnnotations;
using Accounting.Services;
using Api.Security;
using Auth.Services;
using Companies.DTOs;
using Companies.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Users.Services;

namespace Api.Controllers;

[ApiController]
[Route("api/users")]
public sealed class UsersController : ControllerBase
{
    private readonly RegisterTenantWithOwnerService _register;
    private readonly ChartOfAccountsTemplateService _chartTemplate;
    private readonly CurrentCompanyContext _currentCompany;
    private readonly ActivateAfterEmailVerificationService _verification;
    private readonly AccountSecurityService _accountSecurity;
    private readonly ISessionStore _sessions;
    private readonly TurnstileVerifier _turnstile;
    private readonly ISecurityAuditWriter _audit;

    public UsersController(
        RegisterTenantWithOwnerService register,
        ChartOfAccountsTemplateService chartTemplate,
        CurrentCompanyContext currentCompany,
        ActivateAfterEmailVerificationService verification,
        AccountSecurityService accountSecurity,
        ISessionStore sessions,
        TurnstileVerifier turnstile,
        ISecurityAuditWriter audit)
    {
        _register = register;
        _chartTemplate = chartTemplate;
        _currentCompany = currentCompany;
        _verification = verification;
        _accountSecurity = accountSecurity;
        _sessions = sessions;
        _turnstile = turnstile;
        _audit = audit;
    }

    public sealed record RegisterBody(
        [Required(ErrorMessage = "El correo es obligatorio.")]
        [EmailAddress(ErrorMessage = "El correo no tiene un formato válido.")]
        [MaxLength(320)]
        string Email,
        [Required(ErrorMessage = "La contraseña es obligatoria.")]
        [MinLength(PasswordPolicy.MinLength, ErrorMessage = "La contraseña debe tener al menos 12 caracteres.")]
        [MaxLength(PasswordPolicy.MaxLength)]
        string Password,
        [Required(ErrorMessage = "El nombre de la empresa matriz (tenant) es obligatorio.")]
        [MaxLength(200)]
        string TenantName,
        [Required(ErrorMessage = "El nombre de la empresa es obligatorio.")]
        [MaxLength(200)]
        string CompanyName,
        // Se normaliza en el servicio (trim + mayúsculas); solo se admiten MX y CO.
        [Required(ErrorMessage = "El código de país es obligatorio.")]
        string CountryCode,
        string? CaptchaToken = null);

    public sealed record RegisterResponse(string Message);

    public sealed record TokenBody([Required] [MaxLength(200)] string Token);

    public sealed record EmailBody(
        [Required] [EmailAddress] [MaxLength(320)] string Email);

    public sealed record ResetPasswordBody(
        [Required] [MaxLength(200)] string Token,
        [Required]
        [MinLength(PasswordPolicy.MinLength, ErrorMessage = "La contraseña debe tener al menos 12 caracteres.")]
        [MaxLength(PasswordPolicy.MaxLength)]
        string NewPassword);

    private const string RegisterMessage =
        "Si el correo es válido, te escribimos para verificar tu cuenta y activar tu empresa.";

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("register")]
    public async Task<ActionResult<RegisterResponse>> Register(
        [FromBody] RegisterBody body, CancellationToken cancellationToken)
    {
        if (!await _turnstile.VerifyAsync(
                body.CaptchaToken, HttpContext.Connection.RemoteIpAddress?.ToString(), cancellationToken))
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Verificación anti-abuso fallida",
                detail: "Completa la verificación de seguridad e intenta de nuevo.");

        try
        {
            var result = await _register.RegisterAsync(
                new RegisterTenantWithOwnerRequest(
                    body.Email, body.Password, body.TenantName, body.CompanyName, body.CountryCode),
                cancellationToken);

            // La empresa nace con la plantilla de cuentas de su país; si esto fallara, se puede reaplicar con
            // POST /api/companies/{id}/accounts/template (idempotente).
            _currentCompany.BeginProvisioning(result.CompanyId, result.CountryCode);
            await _chartTemplate.ApplyAsync(
                result.CompanyId, result.CountryCode, result.OwnerPublicId.ToString(), cancellationToken);
        }
        catch (DuplicateEmailException)
        {
            // Respuesta neutra: no revelar si el correo ya tiene cuenta.
        }

        return StatusCode(StatusCodes.Status202Accepted, new RegisterResponse(RegisterMessage));
    }

    [HttpPost("verify-email")]
    [AllowAnonymous]
    [EnableRateLimiting("account-recovery")]
    public async Task<IActionResult> VerifyEmail([FromBody] TokenBody body, CancellationToken cancellationToken)
    {
        var verified = await _verification.VerifyAndActivateAsync(body.Token, cancellationToken);
        return verified
            ? Ok(new RegisterResponse("Correo verificado. Ya puedes iniciar sesión."))
            : Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Enlace no válido",
                detail: "El enlace de verificación venció o ya se usó. Pide uno nuevo.");
    }

    [HttpPost("resend-verification")]
    [AllowAnonymous]
    [EnableRateLimiting("account-recovery")]
    public async Task<IActionResult> ResendVerification(
        [FromBody] EmailBody body, CancellationToken cancellationToken)
    {
        await _accountSecurity.ResendEmailVerificationAsync(body.Email, cancellationToken);
        return StatusCode(StatusCodes.Status202Accepted, new RegisterResponse(RegisterMessage));
    }

    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting("account-recovery")]
    public async Task<IActionResult> ForgotPassword(
        [FromBody] EmailBody body, CancellationToken cancellationToken)
    {
        await _accountSecurity.RequestPasswordResetAsync(body.Email, cancellationToken);
        return StatusCode(
            StatusCodes.Status202Accepted,
            new RegisterResponse("Si el correo tiene una cuenta, te escribimos para restablecer tu contraseña."));
    }

    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting("account-recovery")]
    public async Task<IActionResult> ResetPassword(
        [FromBody] ResetPasswordBody body, CancellationToken cancellationToken)
    {
        var userId = await _accountSecurity.ResetPasswordAsync(body.Token, body.NewPassword, cancellationToken);
        if (userId is null)
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Enlace no válido",
                detail: "El enlace de recuperación venció o ya se usó. Pide uno nuevo.");

        // Restablecer la contraseña cierra todas las sesiones abiertas.
        await _sessions.RevokeAllAsync(userId.Value, cancellationToken);
        await _audit.WriteAsync(
            "password.reset", userId.Value, userId.Value, null,
            HttpContext.Connection.RemoteIpAddress?.ToString(), null, cancellationToken);
        return Ok(new RegisterResponse("Contraseña restablecida. Inicia sesión de nuevo."));
    }
}
