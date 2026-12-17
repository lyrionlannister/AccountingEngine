using Shared;

namespace Accounting.IntegrationTests;

internal sealed class FixedCurrentCompanyContext(long companyId, string role = "Admin", string countryCode = "MX")
    : ICurrentCompanyContext
{
    public long CompanyId => companyId;
    public string Role => role;
    public string CountryCode => countryCode;
    public string BaseCurrencyCode => CompanyCountry.BaseCurrencyCodeFor(countryCode);
}
