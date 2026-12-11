using Auth.DTOs;
using Companies.Services;
using Shared.Auditing;
using Users.Services;

namespace Auth.Services;

public sealed class LoginService
{
    private readonly FindUserCredentialsService _credentials;
    private readonly ISessionStore _sessions;
    private readonly ListMembershipsForUserService _memberships;
    private readonly ISystemAuditWriter _audit;

    public LoginService(
        FindUserCredentialsService credentials,
        ISessionStore sessions,
        ListMembershipsForUserService memberships,
        ISystemAuditWriter audit)
    {
        _credentials = credentials;
        _sessions = sessions;
        _memberships = memberships;
        _audit = audit;
    }

    public async Task<LoginResult> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var userId = await _credentials.VerifyCredentialsAsync(request.Email, request.Password, cancellationToken);
        if (userId is null)
        {
            // No se distingue "correo inexistente" de "contraseña incorrecta": se guarda el correo intentado.
            await AuditFailureAsync(request, null, "credenciales_invalidas", cancellationToken);
            throw new InvalidCredentialsException();
        }

        Auth.Domain.UserSession session;
        try
        {
            session = await _sessions.CreateAsync(userId.Value, request.Ip, cancellationToken);
        }
        catch (SessionConflictException)
        {
            await AuditFailureAsync(request, userId.Value, "sesion_activa_en_otra_ip", cancellationToken);
            throw;
        }

        await _audit.WriteAsync(
            new SystemAuditEvent(
                SystemAuditEventType.LoginSucceeded, userId.Value, request.Email, userId.Value, request.Email, null, request.Ip),
            cancellationToken);

        var memberships = await _memberships.ListActiveAsync(userId.Value, cancellationToken);

        return new LoginResult(userId.Value, session.SessionId, memberships);
    }

    private Task AuditFailureAsync(LoginRequest request, long? userId, string reason, CancellationToken cancellationToken) =>
        _audit.WriteAsync(
            new SystemAuditEvent(
                SystemAuditEventType.LoginFailed, null, null, userId, request.Email, null, request.Ip,
                new Dictionary<string, string> { ["motivo"] = reason }),
            cancellationToken);
}
