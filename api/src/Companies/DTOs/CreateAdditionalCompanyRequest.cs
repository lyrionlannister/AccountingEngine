namespace Companies.DTOs;

/// <summary>
/// Empresa adicional en el tenant del usuario: debe ser Admin de alguna empresa de ese tenant.
/// <paramref name="BasedOnCompanyPublicId"/> elige el tenant cuando es Admin en varios.
/// </summary>
public sealed record CreateAdditionalCompanyRequest(
    long CreatorUserId,
    string Name,
    string CountryCode,
    Guid? BasedOnCompanyPublicId = null);

public sealed record CreateAdditionalCompanyResult(
    Guid CompanyPublicId,
    string Name,
    string CountryCode,
    string BaseCurrencyCode,
    Guid MembershipPublicId,
    long CompanyId);
