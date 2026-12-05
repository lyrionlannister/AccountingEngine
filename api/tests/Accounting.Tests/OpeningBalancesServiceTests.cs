using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Services;

namespace Accounting.Tests;

public class OpeningBalancesServiceTests
{
    private const long CompanyId = 1;

    private sealed record Setup(
        OpeningBalancesService Service, FakeOpeningBalanceRepository OpeningBalances, FakeAuditTrailWriter AuditTrail,
        AccountingPeriod Period, Account Account);

    private static Setup Build(string role = "Admin", bool accountAllowsPosting = true)
    {
        var periods = new FakeAccountingPeriodRepository();
        var period = AccountingPeriod.Create(CompanyId, "Enero 2027", new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31));
        periods.Periods.Add(period);
        var accounts = new FakeAccountRepository();
        var account = Account.Create(CompanyId, "1105", "Caja", AccountNature.Debit, AccountType.Asset, null, accountAllowsPosting);
        accounts.Accounts.Add(account);
        var currencies = new FakeCurrencyRepository();
        currencies.Currencies.Add(Currency.Create("MXN", "Peso mexicano", 2));
        var openingBalances = new FakeOpeningBalanceRepository();
        var auditTrail = new FakeAuditTrailWriter();
        var service = new OpeningBalancesService(
            openingBalances, periods, accounts, currencies, auditTrail, new FakeCurrentCompanyContext(CompanyId, role));
        return new Setup(service, openingBalances, auditTrail, period, account);
    }

    private static CreateOpeningBalanceRequest Request(Setup setup, string currencyCode = "MXN", Guid? periodPublicId = null, Guid? accountPublicId = null) =>
        new(periodPublicId ?? setup.Period.PublicId, accountPublicId ?? setup.Account.PublicId, currencyCode, 1500.50m, 0m, "user-1");

    [Fact]
    public async Task CreateAsync_AsAdmin_PersistsAndAudits()
    {
        var setup = Build();

        var dto = await setup.Service.CreateAsync(CompanyId, Request(setup), CancellationToken.None);

        var saved = Assert.Single(setup.OpeningBalances.OpeningBalances);
        Assert.Equal(1500.50m, saved.DebitAmount);
        Assert.Equal("MXN", dto.CurrencyCode);
        Assert.Equal("1105", dto.AccountCode);
        var record = Assert.Single(setup.AuditTrail.Records);
        Assert.Equal(AuditOperation.OpeningBalanceCreated, record.Operation);
        Assert.Same(saved, record.AuditedEntity);
    }

    [Fact]
    public async Task CreateAsync_UnknownPeriod_ThrowsReferenceNotFound()
    {
        var setup = Build();
        var ex = await Assert.ThrowsAsync<OpeningBalanceReferenceNotFoundException>(() =>
            setup.Service.CreateAsync(CompanyId, Request(setup, periodPublicId: Guid.NewGuid()), CancellationToken.None));
        Assert.Equal(OpeningBalanceReference.AccountingPeriod, ex.Reference);
    }

    [Fact]
    public async Task CreateAsync_UnknownAccount_ThrowsReferenceNotFound()
    {
        var setup = Build();
        var ex = await Assert.ThrowsAsync<OpeningBalanceReferenceNotFoundException>(() =>
            setup.Service.CreateAsync(CompanyId, Request(setup, accountPublicId: Guid.NewGuid()), CancellationToken.None));
        Assert.Equal(OpeningBalanceReference.Account, ex.Reference);
    }

    [Fact]
    public async Task CreateAsync_UnknownCurrency_ThrowsReferenceNotFound()
    {
        var setup = Build();
        var ex = await Assert.ThrowsAsync<OpeningBalanceReferenceNotFoundException>(() =>
            setup.Service.CreateAsync(CompanyId, Request(setup, currencyCode: "XXX"), CancellationToken.None));
        Assert.Equal(OpeningBalanceReference.Currency, ex.Reference);
    }

    [Fact]
    public async Task CreateAsync_GroupingAccount_ThrowsAccountDoesNotAllowPosting()
    {
        var setup = Build(accountAllowsPosting: false);
        await Assert.ThrowsAsync<AccountDoesNotAllowPostingException>(() =>
            setup.Service.CreateAsync(CompanyId, Request(setup), CancellationToken.None));
        Assert.Empty(setup.OpeningBalances.OpeningBalances);
    }

    [Theory]
    [InlineData("Accountant")]
    [InlineData("Viewer")]
    public async Task CreateAsync_WithoutAdminRole_ThrowsInsufficientRole(string role)
    {
        var setup = Build(role);
        await Assert.ThrowsAsync<InsufficientRoleException>(() =>
            setup.Service.CreateAsync(CompanyId, Request(setup), CancellationToken.None));
        Assert.Empty(setup.OpeningBalances.OpeningBalances);
    }
}
