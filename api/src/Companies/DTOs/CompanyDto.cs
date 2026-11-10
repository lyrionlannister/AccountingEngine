namespace Companies.DTOs;

public sealed record CompanyDto(Guid PublicId, string Name, string CountryCode, bool IsActive);
