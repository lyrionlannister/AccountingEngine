namespace Accounting.DTOs;

public sealed record PartyDto(Guid PublicId, string Code, string Name, bool IsActive);
