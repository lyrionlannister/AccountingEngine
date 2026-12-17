namespace Companies.DTOs;

public sealed record CompanyMembershipDto(Guid CompanyPublicId, string CompanyName, string Role, string CountryCode, string BaseCurrencyCode);
