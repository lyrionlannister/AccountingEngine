using Auth.DTOs;
using Companies.Domain.Enums;
using Companies.Services;
using Microsoft.Extensions.Configuration;
using Users.Services;

namespace Auth.Services;

public sealed class LoginService
{
    private readonly FindUserCredentialsService _credentials;
    private readonly ISessionStore _sessions;
    private readonly ListMembershipsForUserService _memberships;
    private readonly IUserRepository? _users;
    private readonly MfaService? _mfa;
    private readonly MfaChallengeService? _challenges;
    private readonly IPlatformAdministratorRepository? _platformAdmins;
    private readonly IConfiguration? _configuration;

    public LoginService(
        FindUserCredentialsService credentials,
        ISessionStore sessions,
        ListMembershipsForUserService memberships,
        IUserRepository? users = null,
        MfaService? mfa = null,
        MfaChallengeService? challenges = null,
        IPlatformAdministratorRepository? platformAdmins = null,
        IConfiguration? configuration = null)
    {
        _credentials = credentials;
        _sessions = sessions;
        _memberships = memberships;
        _users = users;
        _mfa = mfa;
        _challenges = challenges;
        _platformAdmins = platformAdmins;
        _configuration = configuration;
    }

    public async Task<LoginResult> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var userId = await _credentials.VerifyCredentialsAsync(request.Email, request.Password, cancellationToken);
        if (userId is null)
            throw new InvalidCredentialsException();

        var memberships = await _memberships.ListActiveAsync(userId.Value, cancellationToken);

        if (_users is not null && _mfa is not null && _challenges is not null)
        {
            var user = await _users.FindByIdAsync(userId.Value, cancellationToken);
            if (user is not null && user.IsMfaEnabled)
            {
                return new LoginResult(
                    userId.Value, Guid.Empty, memberships,
                    MfaChallenge: _challenges.Issue(userId.Value, MfaChallengeService.VerifyPurpose));
            }

            if (user is not null && await MfaRequiredForAsync(userId.Value, memberships, cancellationToken))
            {
                return new LoginResult(
                    userId.Value, Guid.Empty, memberships,
                    MfaChallenge: _challenges.Issue(userId.Value, MfaChallengeService.EnrollPurpose),
                    MfaEnrollmentRequired: true);
            }
        }

        var session = await _sessions.CreateAsync(userId.Value, request.Ip, cancellationToken);
        return new LoginResult(userId.Value, session.SessionId, memberships);
    }

    public async Task<LoginResult> CompleteMfaAsync(
        string challenge, string code, string ip, CancellationToken cancellationToken)
    {
        var userId = RequireChallenge(challenge, MfaChallengeService.VerifyPurpose);
        if (!await _mfa!.VerifyCodeAsync(userId, code, cancellationToken))
            throw new InvalidMfaCodeException();

        return await CreateSessionResultAsync(userId, ip, cancellationToken);
    }

    public async Task<MfaEnrollment> BeginMfaEnrollmentAsync(string challenge, CancellationToken cancellationToken)
    {
        var userId = PeekChallengeUserId(challenge);
        return await _mfa!.BeginEnrollmentAsync(userId, cancellationToken);
    }

    public async Task<(LoginResult Result, IReadOnlyList<string> RecoveryCodes)> ConfirmMfaEnrollmentAsync(
        string challenge, string code, string ip, CancellationToken cancellationToken)
    {
        var userId = RequireChallenge(challenge, MfaChallengeService.EnrollPurpose);
        var recoveryCodes = await _mfa!.ConfirmEnrollmentAsync(userId, code, cancellationToken)
            ?? throw new InvalidMfaCodeException();

        var result = await CreateSessionResultAsync(userId, ip, cancellationToken);
        return (result, recoveryCodes);
    }

    private async Task<bool> MfaRequiredForAsync(
        long userId,
        IReadOnlyList<Companies.DTOs.MembershipSummary> memberships,
        CancellationToken cancellationToken)
    {
        if (!SecurityOptions.RequireMfaForAdmins(_configuration))
            return false;

        if (memberships.Any(m => m.Role == CompanyMembershipRole.Admin))
            return true;

        return _platformAdmins is not null
               && await _platformAdmins.IsPlatformAdministratorAsync(userId, cancellationToken);
    }

    private async Task<LoginResult> CreateSessionResultAsync(
        long userId, string ip, CancellationToken cancellationToken)
    {
        var session = await _sessions.CreateAsync(userId, ip, cancellationToken);
        var memberships = await _memberships.ListActiveAsync(userId, cancellationToken);
        return new LoginResult(userId, session.SessionId, memberships);
    }

    private long RequireChallenge(string challenge, string purpose)
    {
        if (_challenges is null || _mfa is null)
            throw new InvalidMfaCodeException();

        return _challenges.Consume(challenge, purpose) ?? throw new InvalidMfaCodeException();
    }

    private long PeekChallengeUserId(string challenge)
    {
        if (_challenges is null || _mfa is null)
            throw new InvalidMfaCodeException();

        return _challenges.Peek(challenge, MfaChallengeService.EnrollPurpose)
               ?? throw new InvalidMfaCodeException();
    }
}
