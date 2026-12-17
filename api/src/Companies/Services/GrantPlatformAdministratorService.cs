using Companies.Domain;
using Companies.DTOs;

namespace Companies.Services;

public sealed class GrantPlatformAdministratorService
{
    private readonly IPlatformAdministratorRepository _administrators;
    private readonly ISecurityAuditWriter? _audit;

    public GrantPlatformAdministratorService(
        IPlatformAdministratorRepository administrators, ISecurityAuditWriter? audit = null)
    {
        _administrators = administrators;
        _audit = audit;
    }

    public async Task<GrantPlatformAdministratorResult> GrantAsync(
        GrantPlatformAdministratorRequest request, CancellationToken cancellationToken)
    {
        if (!await _administrators.IsPlatformAdministratorAsync(request.GrantedByUserId, cancellationToken))
            throw new NotPlatformAdministratorException(request.GrantedByUserId);

        var administrator = PlatformAdministrator.Create(request.TargetUserId, DateTimeOffset.UtcNow);
        await _administrators.AddAsync(administrator, cancellationToken);
        if (_audit is not null)
            await _audit.WriteAsync(
                "platform_admin.granted", request.GrantedByUserId, request.TargetUserId,
                null, null, null, cancellationToken);

        return new GrantPlatformAdministratorResult(administrator.Id, administrator.PublicId, administrator.UserId, administrator.GrantedAt);
    }
}
