namespace Accounting.DTOs;

public sealed record CreateAccountingPeriodRequest(string Name, DateOnly StartDate, DateOnly EndDate, string Actor);
