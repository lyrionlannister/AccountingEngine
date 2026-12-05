using Accounting.Domain.Enums;

namespace Accounting.DTOs;

public sealed record CreateAccountRequest(
    string Code,
    string Name,
    AccountNature Nature,
    AccountType Type,
    Guid? ParentPublicId,
    bool AllowsPosting,
    bool RequiresCostCenter,
    bool RequiresParty,
    string Actor);
