namespace Companies.DTOs;

public sealed record GrantPlatformAdministratorRequest(long GrantedByUserId, long TargetUserId);

public sealed record GrantPlatformAdministratorResult(Guid PublicId, DateTimeOffset GrantedAt);
