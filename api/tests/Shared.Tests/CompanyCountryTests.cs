using Shared;

namespace Shared.Tests;

public class CompanyCountryTests
{
    [Theory]
    [InlineData("MX", "MXN")]
    [InlineData("CO", "COP")]
    [InlineData(" mx ", "MXN")]
    [InlineData("co", "COP")]
    public void BaseCurrencyCodeFor_SupportedCountry_ReturnsItsBaseCurrency(string countryCode, string expected)
    {
        Assert.Equal(expected, CompanyCountry.BaseCurrencyCodeFor(countryCode));
        Assert.True(CompanyCountry.IsSupported(countryCode));
    }

    [Theory]
    [InlineData("US")]
    [InlineData("")]
    [InlineData(null)]
    public void BaseCurrencyCodeFor_UnsupportedCountry_ThrowsInSpanish(string? countryCode)
    {
        var ex = Assert.Throws<ArgumentException>(() => CompanyCountry.BaseCurrencyCodeFor(countryCode));
        Assert.Contains("solo se admiten México (MX) y Colombia (CO)", ex.Message);
        Assert.False(CompanyCountry.IsSupported(countryCode));
    }
}
