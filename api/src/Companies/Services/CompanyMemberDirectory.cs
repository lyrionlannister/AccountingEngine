using Companies.Domain.Enums;
using Shared;
using Users.Services;

namespace Companies.Services;

public sealed class CompanyMemberDirectory(IMembershipRepository memberships, IUserRepository users) : ICompanyMemberDirectory
{
    public async Task<bool> IsActiveMemberAsync(long companyId, long userId, CancellationToken cancellationToken) =>
        await memberships.FindActiveAsync(userId, companyId, cancellationToken) is not null;

    public async Task<IReadOnlyList<long>> ListUserIdsByRoleAsync(
        long companyId, string role, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<CompanyMembershipRole>(role, ignoreCase: true, out var parsed))
            return Array.Empty<long>();
        var members = await memberships.ListActiveByCompanyAsync(companyId, cancellationToken);
        return members.Where(m => m.Role == parsed).Select(m => m.UserId).ToList();
    }

    public async Task<long?> ResolveActiveMemberIdAsync(long companyId, Guid userPublicId, CancellationToken cancellationToken)
    {
        var user = await users.FindByPublicIdAsync(userPublicId, cancellationToken);
        if (user is null) return null;
        return await memberships.FindActiveAsync(user.Id, companyId, cancellationToken) is null ? null : user.Id;
    }
}
