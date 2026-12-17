using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Services;

namespace Accounting.Tests;

public class ChartOfAccountsTemplateServiceTests
{
    private const long CompanyId = 1;

    private static (ChartOfAccountsTemplateService Service, FakeAccountRepository Accounts, FakeAuditTrailWriter Audit)
        Build(string role = "Admin", string countryCode = "MX")
    {
        var accounts = new FakeAccountRepository();
        var audit = new FakeAuditTrailWriter();
        var service = new ChartOfAccountsTemplateService(
            accounts, audit, new FakeCurrentCompanyContext(CompanyId, role, countryCode));
        return (service, accounts, audit);
    }

    [Fact]
    public async Task ApplyAsync_Mexico_CreatesBasicChartWithParentsAndAuditsEach()
    {
        var (service, accounts, audit) = Build();

        var result = await service.ApplyAsync(CompanyId, "MX", "luis", CancellationToken.None);

        Assert.Equal("MX", result.CountryCode);
        Assert.Equal("MXN", result.BaseCurrencyCode);
        Assert.Empty(result.SkippedCodes);
        Assert.Contains("1010", result.CreatedCodes);
        Assert.Contains("3020", result.CreatedCodes);

        var caja = accounts.Accounts.Single(a => a.Code == "1010");
        var activo = accounts.Accounts.Single(a => a.Code == "1000");
        Assert.Equal(activo.Id, caja.ParentAccountId);
        Assert.True(caja.AllowsPosting);
        Assert.False(activo.AllowsPosting);
        Assert.Equal(result.CreatedCodes.Count, audit.Records.Count);
        Assert.All(audit.Records, r => Assert.Equal(AuditOperation.AccountCreated, r.Operation));
    }

    [Fact]
    public async Task ApplyAsync_Colombia_CreatesPucBasics()
    {
        var (service, accounts, _) = Build(countryCode: "CO");

        var result = await service.ApplyAsync(CompanyId, "co", "luis", CancellationToken.None);

        Assert.Equal("COP", result.BaseCurrencyCode);
        Assert.Contains("1105", result.CreatedCodes);
        Assert.Contains("3605", result.CreatedCodes);
        var caja = accounts.Accounts.Single(a => a.Code == "1105");
        Assert.Equal(accounts.Accounts.Single(a => a.Code == "11").Id, caja.ParentAccountId);
    }

    [Fact]
    public async Task ApplyAsync_Twice_IsIdempotentAndDoesNotOverwriteExistingAccounts()
    {
        var (service, accounts, audit) = Build();
        var mine = Account.Create(CompanyId, "1010", "Mi caja chica", AccountNature.Debit, AccountType.Asset, null, true)
            .WithIds(55);
        accounts.Accounts.Add(mine);

        var first = await service.ApplyAsync(CompanyId, "MX", "luis", CancellationToken.None);
        var second = await service.ApplyAsync(CompanyId, "MX", "luis", CancellationToken.None);

        Assert.Contains("1010", first.SkippedCodes);
        Assert.Empty(second.CreatedCodes);
        Assert.Equal("Mi caja chica", accounts.Accounts.Single(a => a.Code == "1010").Name);
        Assert.Equal(accounts.Accounts.Count - 1, audit.Records.Count);
    }

    [Fact]
    public async Task ApplyForCurrentCompanyAsync_WithoutAdminRole_Throws()
    {
        var (service, _, _) = Build(role: "Accountant");

        await Assert.ThrowsAsync<InsufficientRoleException>(
            () => service.ApplyForCurrentCompanyAsync("luis", CancellationToken.None));
    }

    [Fact]
    public async Task ApplyAsync_UnsupportedCountry_ThrowsInSpanish()
    {
        var (service, _, _) = Build();

        var ex = await Assert.ThrowsAsync<ArgumentException>(
            () => service.ApplyAsync(CompanyId, "US", "luis", CancellationToken.None));
        Assert.Contains("solo México (MX) y Colombia (CO)", ex.Message);
    }
}
