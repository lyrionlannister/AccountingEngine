namespace Companies.DTOs;

public sealed record CompanyMemberDto(
    Guid MembershipPublicId, Guid UserPublicId, string Email, string Role, DateTimeOffset GrantedAt);
