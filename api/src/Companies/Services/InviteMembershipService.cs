using Companies.DTOs;
using Users.Services;

namespace Companies.Services;

/// <summary>
/// Invita a la empresa a un usuario ya registrado, buscado por correo (normalizado) o por su PublicId.
/// La autorización (invitador Admin), el duplicado y la reactivación los resuelve
/// <see cref="AddMembershipService"/>.
/// </summary>
public sealed class InviteMembershipService(IUserRepository users, AddMembershipService addMembership)
{
    public async Task<CompanyMemberDto> InviteAsync(InviteMembershipRequest request, CancellationToken cancellationToken)
    {
        var target = request.UserPublicId is { } publicId
            ? await users.FindByPublicIdAsync(publicId, cancellationToken)
            : !string.IsNullOrWhiteSpace(request.Email)
                ? await users.FindByEmailAsync(request.Email.Trim().ToLowerInvariant(), cancellationToken)
                : null;
        if (target is null || !target.IsActive)
            throw new MembershipTargetUserNotFoundException();

        var result = await addMembership.AddAsync(
            new AddMembershipRequest(request.InvokerUserId, target.Id, request.CompanyId, request.Role),
            cancellationToken);

        return new CompanyMemberDto(result.PublicId, target.PublicId, target.Email, result.Role.ToString());
    }
}
