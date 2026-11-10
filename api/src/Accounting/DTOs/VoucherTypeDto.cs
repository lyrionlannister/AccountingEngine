namespace Accounting.DTOs;

public sealed record VoucherTypeDto(Guid PublicId, string Code, string Name, string NumberingMode, bool IsActive);
