using Companies.DTOs;

namespace Auth.DTOs;

public sealed record CurrentUserResult(long UserId, string Email, IReadOnlyList<MembershipSummary> Memberships, bool MfaEnabled);
