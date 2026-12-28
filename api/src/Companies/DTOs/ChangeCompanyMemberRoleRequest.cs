using Companies.Domain.Enums;

namespace Companies.DTOs;

public sealed record ChangeCompanyMemberRoleRequest(long InvokerUserId, Guid MembershipPublicId, CompanyMembershipRole Role, string? Ip);

public sealed record RevokeCompanyMemberRequest(long InvokerUserId, Guid MembershipPublicId, string? Ip);
