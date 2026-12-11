using Companies.Domain;
using Companies.DTOs;
using Shared;
using Shared.Auditing;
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

    public CompanyMembersService(IMembershipRepository memberships, IUserRepository users, ISystemAuditWriter audit)
    {
        _memberships = memberships;
        _users = users;
        _audit = audit;
    }

    public async Task<IReadOnlyList<CompanyMemberDto>> ListAsync(ICurrentCompanyContext company, CancellationToken cancellationToken)
    {
        RequireAdmin(company);

        var memberships = await _memberships.ListActiveByCompanyAsync(company.CompanyId, cancellationToken);
        var users = await _users.ListByIdsAsync(memberships.Select(m => m.UserId).ToList(), cancellationToken);
        var emails = users.ToDictionary(u => u.Id, u => u.Email);

        return memberships
            .Where(m => emails.ContainsKey(m.UserId))
            .Select(m => ToDto(m, emails[m.UserId]))
            .ToList();
    }

    public async Task<CompanyMemberDto> AddAsync(
        ICurrentCompanyContext company, AddCompanyMemberRequest request, CancellationToken cancellationToken)
    {
        RequireAdmin(company);

        var target = await _users.FindByEmailAsync(request.Email, cancellationToken);
        if (target is null || !target.IsActive)
            throw new MemberUserNotFoundException();

        var now = DateTimeOffset.UtcNow;
        var membership = await _memberships.FindAsync(target.Id, company.CompanyId, cancellationToken);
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

        return ToDto(membership, target.Email);
    }

    private static void RequireAdmin(ICurrentCompanyContext company)
    {
        if (company.Role != nameof(Domain.Enums.CompanyMembershipRole.Admin))
            throw new NotCompanyAdminException(0, company.CompanyId);
    }

    private static CompanyMemberDto ToDto(Membership membership, string email) =>
        new(membership.PublicId, membership.UserId, email, membership.Role.ToString(), membership.GrantedAt);
}
