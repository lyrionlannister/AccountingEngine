using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Api.Security;
using Auth.DTOs;
using Auth.Services;
using Companies.DTOs;
using Companies.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Api.Controllers;

[ApiController]
[Route("api/users")]
public sealed class UsersController : ControllerBase
{
    private readonly RegisterTenantWithOwnerService _register;
    private readonly LoginService _login;
    private readonly JwtTokenIssuer _tokens;
    private readonly ILogger<UsersController> _logger;

    public UsersController(
        RegisterTenantWithOwnerService register,
        LoginService login,
        JwtTokenIssuer tokens,
        ILogger<UsersController> logger)
    {
        _register = register;
        _login = login;
        _tokens = tokens;
        _logger = logger;
    }

    public sealed record RegisterBody(
        [Required(ErrorMessage = "El correo es obligatorio.")]
        [EmailAddress(ErrorMessage = "El correo no tiene un formato válido.")]
        string Email,
        [Required(ErrorMessage = "La contraseña es obligatoria.")] string Password,
        [Required(ErrorMessage = "El nombre de la empresa matriz (tenant) es obligatorio.")] string TenantName,
        [Required(ErrorMessage = "El nombre de la empresa es obligatorio.")] string CompanyName,
        [Required(ErrorMessage = "El código de país es obligatorio.")]
        [RegularExpression("^[A-Z]{2}$", ErrorMessage = "El código de país debe tener 2 letras mayúsculas (ISO 3166-1 alpha-2).")]
        string CountryCode);

    // SessionStarted: el registro abrió sesión (cookie puesta). AccessToken solo para el cliente de escritorio.
    public sealed record RegisterResponse(
        Guid OwnerPublicId,
        Guid TenantPublicId,
        Guid CompanyPublicId,
        Guid MembershipPublicId,
        bool SessionStarted,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AccessToken);

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("register")]
    public async Task<ActionResult<RegisterResponse>> Register([FromBody] RegisterBody body, CancellationToken cancellationToken)
    {
        var result = await _register.RegisterAsync(
            new RegisterTenantWithOwnerRequest(
                body.Email, body.Password, body.TenantName, body.CompanyName, body.CountryCode, ClientIp.From(HttpContext)),
            cancellationToken);

        var accessToken = await TryOpenSessionAsync(body, cancellationToken);

        return StatusCode(StatusCodes.Status201Created, new RegisterResponse(
            result.OwnerPublicId, result.TenantPublicId, result.CompanyPublicId, result.MembershipPublicId,
            SessionStarted: accessToken is not null,
            AccessToken: accessToken is not null && AuthCookie.IsDesktopClient(Request) ? accessToken : null));
    }

    // La cuenta ya quedó confirmada en su propia transacción: si abrir la sesión falla (almacén de sesiones caído,
    // regla de IP...), el registro no se revierte ni responde error — reintentarlo daría 409 — y el cliente manda
    // al login. Por eso aquí se atrapa cualquier fallo salvo la cancelación.
    private async Task<string?> TryOpenSessionAsync(RegisterBody body, CancellationToken cancellationToken)
    {
        try
        {
            var login = await _login.LoginAsync(
                new LoginRequest(body.Email, body.Password, ClientIp.From(HttpContext)), cancellationToken);
            var accessToken = _tokens.IssueAccessToken(login.UserId, login.SessionId);
            AuthCookie.Append(Response, accessToken);
            return accessToken;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Registro completado sin sesión: no se pudo abrir la sesión del usuario nuevo.");
            return null;
        }
    }
}
