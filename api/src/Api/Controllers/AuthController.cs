using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Api.RateLimiting;
using Api.Security;
using Auth.DTOs;
using Auth.Services;
using Companies.DTOs;
using Companies.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Shared.Auditing;
using Users.Services;

namespace Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly LoginService _login;
    private readonly LogoutService _logout;
    private readonly CurrentUserService _currentUser;
    private readonly JwtTokenIssuer _tokens;
    private readonly LoginAccountRateLimiter _accountRateLimiter;
    private readonly MfaService _mfa;
    private readonly ISystemAuditWriter _audit;

    public AuthController(
        LoginService login,
        LogoutService logout,
        CurrentUserService currentUser,
        JwtTokenIssuer tokens,
        LoginAccountRateLimiter accountRateLimiter,
        MfaService mfa,
        ISystemAuditWriter audit)
    {
        _login = login;
        _logout = logout;
        _currentUser = currentUser;
        _tokens = tokens;
        _accountRateLimiter = accountRateLimiter;
        _mfa = mfa;
        _audit = audit;
    }

    public sealed record LoginBody(
        [Required(ErrorMessage = "El correo es obligatorio.")]
        [MaxLength(320)]
        string Email,
        [Required(ErrorMessage = "La contraseña es obligatoria.")]
        [MaxLength(PasswordPolicy.MaxLength)]
        string Password);

    // AccessToken solo viaja en el cuerpo para el cliente de escritorio (X-Client: desktop);
    // el navegador recibe el token únicamente en la cookie HttpOnly.
    public sealed record LoginResponse(
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AccessToken,
        IReadOnlyList<MembershipSummary> Memberships,
        string? MfaChallenge = null,
        bool MfaEnrollmentRequired = false,
        IReadOnlyList<string>? RecoveryCodes = null);

    public sealed record MfaVerifyBody(
        [Required][MaxLength(500)] string Challenge,
        [Required][MaxLength(32)] string Code);

    public sealed record MfaEnrollStartBody([Required][MaxLength(500)] string Challenge);

    public sealed record MfaEnrollStartResponse(string Secret, string OtpAuthUri);

    public sealed record MfaCodeBody([Required][MaxLength(32)] string Code);

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    public async Task<ActionResult<LoginResponse>> Login([FromBody] LoginBody body, CancellationToken cancellationToken)
    {
        if (_accountRateLimiter.IsBlocked(body.Email))
            return Problem(
                statusCode: StatusCodes.Status429TooManyRequests,
                title: "Demasiados intentos",
                detail: "Demasiados intentos fallidos para esta cuenta. Intenta de nuevo más tarde.");

        try
        {
            var result = await _login.LoginAsync(
                new LoginRequest(body.Email, body.Password, ClientIp.From(HttpContext)), cancellationToken);
            _accountRateLimiter.RecordSuccess(body.Email);
            return Ok(ToResponse(result));
        }
        catch (InvalidCredentialsException)
        {
            _accountRateLimiter.RecordFailure(body.Email);
            throw;
        }
    }

    [HttpPost("mfa/verify")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    public async Task<ActionResult<LoginResponse>> VerifyMfa(
        [FromBody] MfaVerifyBody body, CancellationToken cancellationToken)
    {
        var result = await _login.CompleteMfaAsync(body.Challenge, body.Code, ClientIp.From(HttpContext), cancellationToken);
        return Ok(ToResponse(result));
    }

    [HttpPost("mfa/enroll/start")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    public async Task<ActionResult<MfaEnrollStartResponse>> BeginMfaEnrollment(
        [FromBody] MfaEnrollStartBody body, CancellationToken cancellationToken)
    {
        var enrollment = await _login.BeginMfaEnrollmentAsync(body.Challenge, cancellationToken);
        return Ok(new MfaEnrollStartResponse(enrollment.Secret, enrollment.OtpAuthUri));
    }

    [HttpPost("mfa/enroll/confirm")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    public async Task<ActionResult<LoginResponse>> ConfirmMfaEnrollment(
        [FromBody] MfaVerifyBody body, CancellationToken cancellationToken)
    {
        var (result, recoveryCodes) = await _login.ConfirmMfaEnrollmentAsync(
            body.Challenge, body.Code, ClientIp.From(HttpContext), cancellationToken);
        return Ok(ToResponse(result, recoveryCodes));
    }

    [HttpPost("mfa/enroll/start-authenticated")]
    [Authorize]
    public async Task<ActionResult<MfaEnrollStartResponse>> BeginMfaEnrollmentAuthenticated(
        CancellationToken cancellationToken)
    {
        var enrollment = await _mfa.BeginEnrollmentAsync(UserIdFromToken(), cancellationToken);
        return Ok(new MfaEnrollStartResponse(enrollment.Secret, enrollment.OtpAuthUri));
    }

    [HttpPost("mfa/enroll/confirm-authenticated")]
    [Authorize]
    public async Task<ActionResult<IReadOnlyList<string>>> ConfirmMfaEnrollmentAuthenticated(
        [FromBody] MfaCodeBody body, CancellationToken cancellationToken)
    {
        var recoveryCodes = await _mfa.ConfirmEnrollmentAsync(UserIdFromToken(), body.Code, cancellationToken)
            ?? throw new InvalidMfaCodeException();
        await AuditOwnAccountAsync(SystemAuditEventType.MfaEnabled, cancellationToken);
        return Ok(recoveryCodes);
    }

    [HttpPost("mfa/disable")]
    [Authorize]
    public async Task<IActionResult> DisableMfa([FromBody] MfaCodeBody body, CancellationToken cancellationToken)
    {
        await _mfa.DisableAsync(UserIdFromToken(), body.Code, cancellationToken);
        await AuditOwnAccountAsync(SystemAuditEventType.MfaDisabled, cancellationToken);
        return NoContent();
    }

    public sealed record HubTicketResponse(string Ticket);

    [HttpPost("hub-ticket")]
    [Authorize]
    public ActionResult<HubTicketResponse> HubTicket()
    {
        var sessionId = Guid.Parse(User.FindFirstValue(SessionClaims.SessionId)!);
        return Ok(new HubTicketResponse(_tokens.IssueHubTicket(UserIdFromToken(), sessionId)));
    }

    public sealed record MeResponse(
        long UserId,
        string Email,
        IReadOnlyList<MembershipSummary> Memberships,
        DateTimeOffset ExpiresAt,
        bool MfaEnabled = false);

    // La web no puede leer la cookie HttpOnly: aquí obtiene quién es y cuándo vence el JWT.
    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<MeResponse>> Me(CancellationToken cancellationToken)
    {
        var userId = UserIdFromToken();
        var expiresAt = DateTimeOffset.FromUnixTimeSeconds(long.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Exp)!));

        var user = await _currentUser.FindAsync(userId, cancellationToken);
        if (user is null)
            return Unauthorized();

        return Ok(new MeResponse(user.UserId, user.Email, user.Memberships, expiresAt, user.MfaEnabled));
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        var userId = UserIdFromToken();
        var sessionId = Guid.Parse(User.FindFirstValue(SessionClaims.SessionId)!);

        await _logout.LogoutAsync(userId, sessionId, ClientIp.From(HttpContext), cancellationToken);
        AuthCookie.Clear(Response);

        return NoContent();
    }

    // Con MFA pendiente no hay sesión: ni cookie ni token, solo el reto.
    private LoginResponse ToResponse(LoginResult result, IReadOnlyList<string>? recoveryCodes = null)
    {
        if (result.RequiresMfa)
            return new LoginResponse(null, result.Memberships, result.MfaChallenge, result.MfaEnrollmentRequired);

        var accessToken = _tokens.IssueAccessToken(result.UserId, result.SessionId);
        AuthCookie.Append(Response, accessToken);

        return new LoginResponse(
            AuthCookie.IsDesktopClient(Request) ? accessToken : null, result.Memberships, RecoveryCodes: recoveryCodes);
    }

    private async Task AuditOwnAccountAsync(SystemAuditEventType type, CancellationToken cancellationToken)
    {
        var userId = UserIdFromToken();
        var email = (await _currentUser.FindAsync(userId, cancellationToken))?.Email;
        await _audit.WriteAsync(
            new SystemAuditEvent(type, userId, email, userId, email, null, ClientIp.From(HttpContext)), cancellationToken);
    }

    private long UserIdFromToken() => long.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);
}
