namespace Companies.DTOs;

public sealed record CompanyMemberDto(Guid MembershipPublicId, long UserId, string Email, string Role, DateTimeOffset GrantedAt);
