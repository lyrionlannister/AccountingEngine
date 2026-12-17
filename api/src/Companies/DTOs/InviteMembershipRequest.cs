using Companies.Domain.Enums;

namespace Companies.DTOs;

/// <summary>Invitar a la empresa a un usuario ya registrado, por correo o por su PublicId (uno de los dos).</summary>
public sealed record InviteMembershipRequest(
    long InvokerUserId,
    long CompanyId,
    string? Email,
    Guid? UserPublicId,
    CompanyMembershipRole Role);

public sealed record CompanyMemberDto(Guid MembershipPublicId, Guid UserPublicId, string Email, string Role);
