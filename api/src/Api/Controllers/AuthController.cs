using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Api.RateLimiting;
using Api.Security;
using Auth.DTOs;
using Auth.Services;
using Companies.DTOs;
using Companies.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Users.Services;

namespace Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly LoginService _login;
    private readonly LogoutService _logout;
    private readonly JwtTokenIssuer _tokens;
    private readonly LoginAccountRateLimiter _accountRateLimiter;
    private readonly MfaService _mfa;
    private readonly ISecurityAuditWriter _audit;

    public AuthController(
        LoginService login,
        LogoutService logout,
        JwtTokenIssuer tokens,
        LoginAccountRateLimiter accountRateLimiter,
        MfaService mfa,
        ISecurityAuditWriter audit)
    {
        _login = login;
        _logout = logout;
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

    public sealed record LoginResponse(
        string AccessToken,
        IReadOnlyList<MembershipSummary> Memberships,
        string? MfaChallenge = null,
        bool MfaEnrollmentRequired = false,
        IReadOnlyList<string>? RecoveryCodes = null);

    public sealed record MfaVerifyBody(
        [Required] [MaxLength(500)] string Challenge,
        [Required] [MaxLength(32)] string Code);

    public sealed record MfaEnrollStartBody([Required] [MaxLength(500)] string Challenge);

    public sealed record MfaEnrollStartResponse(string Secret, string OtpAuthUri);

    public sealed record MfaCodeBody([Required] [MaxLength(32)] string Code);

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
                new LoginRequest(body.Email, body.Password, RemoteIp()), cancellationToken);
            _accountRateLimiter.RecordSuccess(body.Email);
            await _audit.WriteAsync(
                result.RequiresMfa ? "login.mfa_challenge" : "login.success",
                result.UserId, result.UserId, null, RemoteIp(), null, cancellationToken);
            return Ok(ToResponse(result));
        }
        catch (InvalidCredentialsException)
        {
            _accountRateLimiter.RecordFailure(body.Email);
            await _audit.WriteAsync(
                "login.failure", null, null, null, RemoteIp(), body.Email, cancellationToken);
            throw;
        }
    }

    [HttpPost("mfa/verify")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    public async Task<ActionResult<LoginResponse>> VerifyMfa(
        [FromBody] MfaVerifyBody body, CancellationToken cancellationToken)
    {
        var result = await _login.CompleteMfaAsync(body.Challenge, body.Code, RemoteIp(), cancellationToken);
        await _audit.WriteAsync("login.mfa_success", result.UserId, result.UserId, null, RemoteIp(), null, cancellationToken);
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
            body.Challenge, body.Code, RemoteIp(), cancellationToken);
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
        return Ok(recoveryCodes);
    }

    [HttpPost("mfa/disable")]
    [Authorize]
    public async Task<IActionResult> DisableMfa([FromBody] MfaCodeBody body, CancellationToken cancellationToken)
    {
        await _mfa.DisableAsync(UserIdFromToken(), body.Code, cancellationToken);
        await _audit.WriteAsync(
            "mfa.disabled", UserIdFromToken(), UserIdFromToken(), null, RemoteIp(), null, cancellationToken);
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

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        var userId = UserIdFromToken();
        var sessionId = Guid.Parse(User.FindFirstValue(SessionClaims.SessionId)!);

        await _logout.LogoutAsync(userId, sessionId, cancellationToken);

        return NoContent();
    }

    private LoginResponse ToResponse(LoginResult result, IReadOnlyList<string>? recoveryCodes = null) =>
        result.RequiresMfa
            ? new LoginResponse(string.Empty, result.Memberships, result.MfaChallenge, result.MfaEnrollmentRequired)
            : new LoginResponse(
                _tokens.IssueAccessToken(result.UserId, result.SessionId),
                result.Memberships,
                RecoveryCodes: recoveryCodes);

    private long UserIdFromToken() => long.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    private string RemoteIp()
    {
        var remoteIp = HttpContext.Connection.RemoteIpAddress
            ?? throw new InvalidOperationException("Request has no RemoteIpAddress.");
        return (remoteIp.IsIPv4MappedToIPv6 ? remoteIp.MapToIPv4() : remoteIp).ToString();
    }
}
