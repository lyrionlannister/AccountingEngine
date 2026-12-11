using Shared.Auditing;
using Users.Services;

namespace Auth.Services;

public sealed class LogoutService
{
    private readonly ISessionStore _sessions;
    private readonly ISystemAuditWriter _audit;
    private readonly FindUserEmailService _emails;

    public LogoutService(ISessionStore sessions, ISystemAuditWriter audit, FindUserEmailService emails)
    {
        _sessions = sessions;
        _audit = audit;
        _emails = emails;
    }

    public async Task LogoutAsync(long userId, Guid sessionId, string? ip, CancellationToken cancellationToken)
    {
        await _sessions.RevokeAsync(userId, sessionId, cancellationToken);

        var email = await _emails.FindActiveEmailAsync(userId, cancellationToken);
        await _audit.WriteAsync(
            new SystemAuditEvent(SystemAuditEventType.LoggedOut, userId, email, userId, email, null, ip),
            cancellationToken);
    }
}
