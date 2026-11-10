using Accounting.Domain.Enums;

namespace Accounting.Models;

public sealed record AccountListItem(
    Guid PublicId,
    string Code,
    string Name,
    AccountNature Nature,
    AccountType Type,
    Guid? ParentPublicId,
    bool AllowsPosting,
    bool RequiresCostCenter,
    bool RequiresParty,
    bool IsActive);
