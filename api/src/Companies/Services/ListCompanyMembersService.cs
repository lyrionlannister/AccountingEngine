using Companies.Domain.Enums;
using Companies.DTOs;
using Users.Services;

namespace Companies.Services;

/// <summary>Miembros activos de la empresa con su correo. Solo para un Admin de la empresa.</summary>
public sealed class ListCompanyMembersService(
    IMembershipRepository memberships, IUserRepository users)
{
    public async Task<IReadOnlyList<CompanyMemberDto>> ListAsync(
        long invokerUserId, long companyId, CancellationToken cancellationToken)
    {
        var invoker = await memberships.FindActiveAsync(invokerUserId, companyId, cancellationToken);
        if (invoker is null || invoker.Role != CompanyMembershipRole.Admin)
            throw new NotCompanyAdminException(invokerUserId, companyId);

        var members = await memberships.ListActiveByCompanyAsync(companyId, cancellationToken);
        var usersById = (await users.FindManyByIdAsync(members.Select(m => m.UserId).Distinct().ToList(), cancellationToken))
            .ToDictionary(u => u.Id);

        return members
            .Where(m => usersById.ContainsKey(m.UserId))
            .Select(m => new CompanyMemberDto(m.PublicId, usersById[m.UserId].PublicId, usersById[m.UserId].Email, m.Role.ToString()))
            .ToList();
    }
}
