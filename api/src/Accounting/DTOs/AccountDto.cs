namespace Accounting.DTOs;

public sealed record AccountDto(
    Guid PublicId,
    string Code,
    string Name,
    string Nature,
    string Type,
    Guid? ParentPublicId,
    bool AllowsPosting,
    bool RequiresCostCenter,
    bool RequiresParty,
    bool IsActive);
