using Companies.Domain;

namespace Companies.Tests;

public class CompanyTests
{
    [Fact]
    public void Create_WithValidData_SetsProperties()
    {
        var company = Company.Create(1, "Acme Colombia", "CO");

        Assert.Equal(1, company.TenantId);
        Assert.Equal("Acme Colombia", company.Name);
        Assert.Equal("CO", company.CountryCode);
        Assert.Equal("COP", company.BaseCurrencyCode);
        Assert.True(company.IsActive);
    }

    [Theory]
    [InlineData("")]
    [InlineData("C")]
    [InlineData("COL")]
    [InlineData("US")]
    [InlineData("ES")]
    public void Create_WithInvalidCountryCode_Throws(string countryCode)
    {
        Assert.Throws<ArgumentException>(() => Company.Create(1, "Acme", countryCode));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithEmptyOrWhitespaceName_Throws(string name)
    {
        Assert.Throws<ArgumentException>(() => Company.Create(1, name, "CO"));
    }

    [Fact]
    public void Deactivate_SetsIsActiveFalse()
    {
        var company = Company.Create(1, "Acme", "MX");

        company.Deactivate();

        Assert.False(company.IsActive);
    }

    [Fact]
    public void Create_Mexico_HasMxnAsBaseCurrency()
    {
        Assert.Equal("MXN", Company.Create(1, "Acme México", "MX").BaseCurrencyCode);
    }

    [Fact]
    public void Create_WithLowercaseCountryWithSpaces_NormalizesIt()
    {
        var company = Company.Create(1, "Acme", "  co ");
        Assert.Equal("CO", company.CountryCode);
        Assert.Equal("COP", company.BaseCurrencyCode);
    }
}

public class CompanyRenameTests
{
    [Fact]
    public void Rename_TrimsAndKeepsCountryAndCurrency()
    {
        var company = Company.Create(1, "Acme", "CO");
        company.Rename("  Acme Colombia S.A.S.  ");
        Assert.Equal("Acme Colombia S.A.S.", company.Name);
        Assert.Equal("CO", company.CountryCode);
        Assert.Equal("COP", company.BaseCurrencyCode);
    }

    [Fact]
    public void Rename_WithEmptyName_Throws()
    {
        var company = Company.Create(1, "Acme", "CO");
        Assert.Throws<ArgumentException>(() => company.Rename("   "));
    }
}
