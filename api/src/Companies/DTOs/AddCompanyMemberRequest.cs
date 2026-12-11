using Companies.Domain.Enums;

namespace Companies.DTOs;

public sealed record AddCompanyMemberRequest(long InvokerUserId, string Email, CompanyMembershipRole Role, string? Ip);
