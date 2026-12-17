using Companies.Domain.Enums;

namespace Companies.DTOs;

public sealed record AddMembershipRequest(
    long InvokerUserId,
    long TargetUserId,
    long CompanyId,
    CompanyMembershipRole Role);

public sealed record AddMembershipResult(
    Guid PublicId,
    CompanyMembershipRole Role);
