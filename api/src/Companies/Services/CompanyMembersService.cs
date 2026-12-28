using Companies.Domain;
using Companies.Domain.Enums;
using Companies.DTOs;
using Microsoft.Extensions.Configuration;
using Shared;
using Shared.Auditing;
using Users.Domain;
using Users.Services;

namespace Companies.Services;

/// <summary>
/// Gestión de miembros de una empresa por su admin. La empresa y el rol del invocador vienen ya resueltos por
/// <see cref="ICurrentCompanyContext"/> (un no miembro nunca llega aquí: 404 antes).
/// </summary>
public sealed class CompanyMembersService
{
    private readonly IMembershipRepository _memberships;
    private readonly IUserRepository _users;
    private readonly ISystemAuditWriter _audit;
    private readonly bool _requireVerifiedEmail;

    public CompanyMembersService(
        IMembershipRepository memberships, IUserRepository users, ISystemAuditWriter audit, IConfiguration? configuration = null)
    {
        _requireVerifiedEmail = SecurityOptions.RequireEmailVerification(configuration);
        _memberships = memberships;
        _users = users;
        _audit = audit;
    }

    public async Task<IReadOnlyList<CompanyMemberDto>> ListAsync(ICurrentCompanyContext company, CancellationToken cancellationToken)
    {
        RequireAdmin(company);

        var memberships = await _memberships.ListActiveByCompanyAsync(company.CompanyId, cancellationToken);
        var users = await _users.FindManyByIdAsync(memberships.Select(m => m.UserId).ToList(), cancellationToken);
        var byId = users.ToDictionary(u => u.Id);

        return memberships
            .Where(m => byId.ContainsKey(m.UserId))
            .Select(m => ToDto(m, byId[m.UserId]))
            .ToList();
    }

    public async Task<CompanyMemberDto> AddAsync(
        ICurrentCompanyContext company, AddCompanyMemberRequest request, CancellationToken cancellationToken)
    {
        RequireAdmin(company);

        var target = request.UserPublicId is { } publicId
            ? await _users.FindByPublicIdAsync(publicId, cancellationToken)
            : !string.IsNullOrWhiteSpace(request.Email)
                ? await _users.FindByEmailAsync(request.Email, cancellationToken)
                : null;
        if (target is null || !target.IsActive || (_requireVerifiedEmail && !target.IsEmailVerified))
            throw new MembershipTargetUserNotFoundException();

        var now = DateTimeOffset.UtcNow;
        var membership = await _memberships.FindByUserAndCompanyAsync(target.Id, company.CompanyId, cancellationToken);
        if (membership is { IsActive: true })
            throw new MembershipAlreadyExistsException(target.Id, company.CompanyId);

        if (membership is null)
            membership = Membership.Create(target.Id, company.CompanyId, request.Role, now);
        else
            membership.Reactivate(request.Role, now);

        var invoker = await _users.FindByIdAsync(request.InvokerUserId, cancellationToken);

        await _memberships.SaveAsync(
            membership,
            (connection, transaction, ct) => _audit.WriteAsync(
                new SystemAuditEvent(
                    SystemAuditEventType.MemberAdded,
                    request.InvokerUserId, invoker?.Email,
                    target.Id, target.Email,
                    company.CompanyId, request.Ip,
                    new Dictionary<string, string> { ["rol"] = request.Role.ToString() }),
                connection, transaction, ct),
            cancellationToken);

        return ToDto(membership, target);
    }

    /// <summary>Cambia el rol y devuelve el usuario afectado, para que el llamador cierre sus sesiones.</summary>
    public async Task<long> ChangeRoleAsync(
        ICurrentCompanyContext company, ChangeCompanyMemberRoleRequest request, CancellationToken cancellationToken)
    {
        RequireAdmin(company);

        var previousRole = default(CompanyMembershipRole);
        var membership = await _memberships.ChangeUnderCompanyLockAsync(
            company.CompanyId,
            request.MembershipPublicId,
            (membership, activeAdmins) =>
            {
                previousRole = membership.Role;
                if (IsLastAdmin(membership, activeAdmins) && request.Role != CompanyMembershipRole.Admin)
                    throw new LastCompanyAdminException(company.CompanyId);
                if (membership.UserId == request.InvokerUserId && request.Role != CompanyMembershipRole.Admin)
                    throw new MembershipRuleException("No puedes quitarte tu propio rol de administrador.");
                membership.ChangeRole(request.Role);
            },
            (connection, transaction, membership, ct) => AuditAsync(
                SystemAuditEventType.MemberRoleChanged, company, request.InvokerUserId, membership, request.Ip,
                new Dictionary<string, string> { ["rol_anterior"] = previousRole.ToString(), ["rol_nuevo"] = request.Role.ToString() },
                connection, transaction, ct),
            cancellationToken);

        return membership.UserId;
    }

    /// <summary>Revoca el acceso y devuelve el usuario afectado, para que el llamador cierre sus sesiones.</summary>
    public async Task<long> RevokeAsync(
        ICurrentCompanyContext company, RevokeCompanyMemberRequest request, CancellationToken cancellationToken)
    {
        RequireAdmin(company);

        var revoked = await _memberships.ChangeUnderCompanyLockAsync(
            company.CompanyId,
            request.MembershipPublicId,
            (membership, activeAdmins) =>
            {
                if (IsLastAdmin(membership, activeAdmins))
                    throw new LastCompanyAdminException(company.CompanyId);
                if (membership.UserId == request.InvokerUserId)
                    throw new MembershipRuleException("No puedes revocar tu propia membresía.");
                membership.Revoke();
            },
            (connection, transaction, membership, ct) => AuditAsync(
                SystemAuditEventType.MemberRevoked, company, request.InvokerUserId, membership, request.Ip,
                new Dictionary<string, string> { ["rol"] = membership.Role.ToString() },
                connection, transaction, ct),
            cancellationToken);
        return revoked.UserId;
    }

    private static bool IsLastAdmin(Membership membership, int activeAdmins) =>
        membership.Role == CompanyMembershipRole.Admin && activeAdmins <= 1;

    private async Task AuditAsync(
        SystemAuditEventType type, ICurrentCompanyContext company, long invokerUserId, Membership membership, string? ip,
        Dictionary<string, string> detail, System.Data.Common.DbConnection connection, System.Data.Common.DbTransaction transaction,
        CancellationToken cancellationToken)
    {
        var users = await _users.FindManyByIdAsync([invokerUserId, membership.UserId], cancellationToken);
        var emails = users.ToDictionary(u => u.Id, u => u.Email);

        await _audit.WriteAsync(
            new SystemAuditEvent(
                type,
                invokerUserId, emails.GetValueOrDefault(invokerUserId),
                membership.UserId, emails.GetValueOrDefault(membership.UserId),
                company.CompanyId, ip, detail),
            connection, transaction, cancellationToken);
    }

    private static void RequireAdmin(ICurrentCompanyContext company)
    {
        if (company.Role != nameof(CompanyMembershipRole.Admin))
            throw new NotCompanyAdminException(0, company.CompanyId);
    }

    private static CompanyMemberDto ToDto(Membership membership, User user) =>
        new(membership.PublicId, user.PublicId, user.Email, membership.Role.ToString(), membership.GrantedAt);
}
