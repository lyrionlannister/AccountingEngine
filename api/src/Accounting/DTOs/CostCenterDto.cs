namespace Accounting.DTOs;

public sealed record CostCenterDto(Guid PublicId, string Code, string Name, bool IsActive);
