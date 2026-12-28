using Companies.Domain;
using Companies.Domain.Enums;
using Companies.DTOs;

namespace Companies.Services;

public sealed class AddMembershipService
{
    private readonly IMembershipRepository _memberships;

    public AddMembershipService(IMembershipRepository memberships) => _memberships = memberships;

    public async Task<AddMembershipResult> AddAsync(AddMembershipRequest request, CancellationToken cancellationToken)
    {
        var invokerMembership = await _memberships.FindActiveAsync(request.InvokerUserId, request.CompanyId, cancellationToken);
        if (invokerMembership is null || invokerMembership.Role != CompanyMembershipRole.Admin)
            throw new NotCompanyAdminException(request.InvokerUserId, request.CompanyId);

        var existing = await _memberships.FindByUserAndCompanyAsync(request.TargetUserId, request.CompanyId, cancellationToken);
        if (existing is not null)
        {
            if (existing.IsActive)
                throw new MembershipAlreadyExistsException(request.TargetUserId, request.CompanyId);

            existing.Reactivate(request.Role, DateTimeOffset.UtcNow);
            await _memberships.SaveAsync(existing, cancellationToken);
            return new AddMembershipResult(existing.PublicId, existing.Role);
        }

        var membership = Membership.Create(request.TargetUserId, request.CompanyId, request.Role, DateTimeOffset.UtcNow);
        await _memberships.AddAsync(membership, cancellationToken);

        return new AddMembershipResult(membership.PublicId, membership.Role);
    }
}
