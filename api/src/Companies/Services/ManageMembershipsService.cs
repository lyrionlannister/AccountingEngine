using Companies.Domain;
using Companies.Domain.Enums;
using Users.Services;

namespace Companies.Services;

public sealed record MembershipAdminDto(
    Guid MembershipPublicId, string Email, CompanyMembershipRole Role, bool IsActive);

/// <summary>
/// Gestión de membresías (mínimo seguro): solo Admin de la empresa, con
/// auditoría de seguridad, sin dejar la empresa sin Admin y sin que nadie
/// se quite su propio acceso. El controlador revoca las sesiones del
/// afectado al cambiar rol o revocar.
/// </summary>
public sealed class ManageMembershipsService
{
    private readonly IMembershipRepository _memberships;
    private readonly IUserRepository _users;
    private readonly ISecurityAuditWriter? _audit;

    public ManageMembershipsService(
        IMembershipRepository memberships, IUserRepository users, ISecurityAuditWriter? audit = null)
    {
        _memberships = memberships;
        _users = users;
        _audit = audit;
    }

    public async Task<IReadOnlyList<MembershipAdminDto>> ListAsync(
        long invokerUserId, long companyId, CancellationToken cancellationToken)
    {
        await RequireAdminAsync(invokerUserId, companyId, cancellationToken);
        var memberships = await _memberships.ListByCompanyAsync(companyId, cancellationToken);
        var result = new List<MembershipAdminDto>();
        foreach (var membership in memberships)
        {
            var user = await _users.FindByIdAsync(membership.UserId, cancellationToken);
            result.Add(new MembershipAdminDto(
                membership.PublicId, user?.Email ?? string.Empty, membership.Role, membership.IsActive));
        }

        return result;
    }

    public async Task<MembershipAdminDto> AddByEmailAsync(
        long invokerUserId, long companyId, string email, CompanyMembershipRole role, string? ip,
        CancellationToken cancellationToken)
    {
        await RequireAdminAsync(invokerUserId, companyId, cancellationToken);

        var target = await _users.FindByEmailAsync(email, cancellationToken)
            ?? throw new MembershipTargetNotFoundException(email);
        if (!target.IsActive || !target.IsEmailVerified)
            throw new MembershipTargetNotFoundException(email);

        var existing = (await _memberships.ListByCompanyAsync(companyId, cancellationToken))
            .FirstOrDefault(m => m.UserId == target.Id);
        Membership membership;
        if (existing is not null)
        {
            existing.ChangeRole(role);
            existing.Activate();
            await _memberships.SaveAsync(existing, cancellationToken);
            membership = existing;
        }
        else
        {
            membership = Membership.Create(target.Id, companyId, role, DateTimeOffset.UtcNow);
            await _memberships.AddAsync(membership, cancellationToken);
        }

        await AuditAsync("membership.added", invokerUserId, target.Id, companyId, ip, role.ToString(), cancellationToken);
        return new MembershipAdminDto(membership.PublicId, target.Email, membership.Role, membership.IsActive);
    }

    public async Task<long> ChangeRoleAsync(
        long invokerUserId, long companyId, Guid membershipPublicId, CompanyMembershipRole role, string? ip,
        CancellationToken cancellationToken)
    {
        await RequireAdminAsync(invokerUserId, companyId, cancellationToken);
        var membership = await RequireMembershipInCompanyAsync(membershipPublicId, companyId, cancellationToken);

        if (membership.UserId == invokerUserId && role != CompanyMembershipRole.Admin)
            throw new MembershipRuleException("No puedes quitarte tu propio rol de administrador.");
        if (membership.Role == CompanyMembershipRole.Admin && role != CompanyMembershipRole.Admin)
            await EnsureNotLastAdminAsync(companyId, membership, cancellationToken);

        membership.ChangeRole(role);
        await _memberships.SaveAsync(membership, cancellationToken);
        await AuditAsync("membership.role_changed", invokerUserId, membership.UserId, companyId, ip, role.ToString(), cancellationToken);
        return membership.UserId;
    }

    public async Task<long> RevokeAsync(
        long invokerUserId, long companyId, Guid membershipPublicId, string? ip,
        CancellationToken cancellationToken)
    {
        await RequireAdminAsync(invokerUserId, companyId, cancellationToken);
        var membership = await RequireMembershipInCompanyAsync(membershipPublicId, companyId, cancellationToken);

        if (membership.UserId == invokerUserId)
            throw new MembershipRuleException("No puedes revocar tu propia membresía.");
        if (membership.Role == CompanyMembershipRole.Admin)
            await EnsureNotLastAdminAsync(companyId, membership, cancellationToken);

        membership.Revoke();
        await _memberships.SaveAsync(membership, cancellationToken);
        await AuditAsync("membership.revoked", invokerUserId, membership.UserId, companyId, ip, null, cancellationToken);
        return membership.UserId;
    }

    private async Task RequireAdminAsync(long invokerUserId, long companyId, CancellationToken cancellationToken)
    {
        var invoker = await _memberships.FindActiveAsync(invokerUserId, companyId, cancellationToken);
        if (invoker is null || invoker.Role != CompanyMembershipRole.Admin)
            throw new NotCompanyAdminException(invokerUserId, companyId);
    }

    private async Task<Membership> RequireMembershipInCompanyAsync(
        Guid membershipPublicId, long companyId, CancellationToken cancellationToken)
    {
        var membership = await _memberships.FindByPublicIdAsync(membershipPublicId, cancellationToken);
        if (membership is null || membership.CompanyId != companyId)
            throw new MembershipTargetNotFoundException(membershipPublicId.ToString());

        return membership;
    }

    private async Task EnsureNotLastAdminAsync(
        long companyId, Membership excluding, CancellationToken cancellationToken)
    {
        var admins = (await _memberships.ListByCompanyAsync(companyId, cancellationToken))
            .Count(m => m.IsActive && m.Role == CompanyMembershipRole.Admin && m.Id != excluding.Id);
        if (admins == 0)
            throw new MembershipRuleException("La empresa no puede quedarse sin administrador.");
    }

    private async Task AuditAsync(
        string eventType, long actor, long target, long companyId, string? ip, string? details,
        CancellationToken cancellationToken)
    {
        if (_audit is not null)
            await _audit.WriteAsync(eventType, actor, target, companyId, ip, details, cancellationToken);
    }
}
