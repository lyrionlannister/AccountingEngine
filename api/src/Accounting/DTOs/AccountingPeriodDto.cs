namespace Accounting.DTOs;

public sealed record AccountingPeriodDto(
    Guid PublicId,
    string Name,
    DateOnly StartDate,
    DateOnly EndDate,
    string Status,
    DateTimeOffset? ClosedAt,
    string? ClosedBy);
