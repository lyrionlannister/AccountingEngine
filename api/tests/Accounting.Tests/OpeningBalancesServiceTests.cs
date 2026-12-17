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
        AccountingPeriod Period, Account Cash, Account Capital, Account Grouping);

    private static Setup Build(string role = "Admin")
    {
        var periods = new FakeAccountingPeriodRepository();
        var period = AccountingPeriod.Create(CompanyId, "Enero 2027", new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31)).WithIds(10);
        periods.Periods.Add(period);
        var accounts = new FakeAccountRepository();
        var cash = Account.Create(CompanyId, "1105", "Caja", AccountNature.Debit, AccountType.Asset, null, true).WithIds(1);
        var capital = Account.Create(CompanyId, "3105", "Capital", AccountNature.Credit, AccountType.Equity, null, true).WithIds(2);
        var grouping = Account.Create(CompanyId, "11", "Disponible", AccountNature.Debit, AccountType.Asset, null, false).WithIds(3);
        accounts.Accounts.AddRange([cash, capital, grouping]);
        var currencies = new FakeCurrencyRepository();
        currencies.Currencies.Add(Currency.Create("MXN", "Peso mexicano", 2));
        currencies.Currencies.Add(Currency.Create("COP", "Peso colombiano", 2));
        var openingBalances = new FakeOpeningBalanceRepository();
        var auditTrail = new FakeAuditTrailWriter();
        var service = new OpeningBalancesService(
            openingBalances, periods, accounts, currencies, auditTrail, new FakeCurrentCompanyContext(CompanyId, role));
        return new Setup(service, openingBalances, auditTrail, period, cash, capital, grouping);
    }

    private static CreateOpeningRequest Request(
        Setup setup, IReadOnlyList<OpeningLineRequest>? lines = null, string currencyCode = "MXN", Guid? periodPublicId = null) =>
        new(periodPublicId ?? setup.Period.PublicId, currencyCode,
            lines ?? [new(setup.Cash.PublicId, 1500.50m, 0m), new(setup.Capital.PublicId, 0m, 1500.50m)], "user-1");

    [Fact]
    public async Task CreateAsync_BalancedOpening_PersistsEveryLineAndAuditsEach()
    {
        var setup = Build();

        var created = await setup.Service.CreateAsync(CompanyId, Request(setup), CancellationToken.None);

        Assert.Equal(2, setup.OpeningBalances.OpeningBalances.Count);
        Assert.All(setup.OpeningBalances.OpeningBalances, o => Assert.Equal(setup.Period.Id, o.AccountingPeriodId));
        Assert.Contains(created, c => c.AccountCode == "1105" && c.DebitAmount == 1500.50m && c.CurrencyCode == "MXN");
        Assert.Contains(created, c => c.AccountCode == "3105" && c.CreditAmount == 1500.50m);
        Assert.Equal(2, setup.AuditTrail.Records.Count);
        Assert.All(setup.AuditTrail.Records, r => Assert.Equal(AuditOperation.OpeningBalanceCreated, r.Operation));
    }

    [Fact]
    public async Task CreateAsync_UnbalancedOpening_ThrowsAndSavesNothing()
    {
        var setup = Build();

        await Assert.ThrowsAsync<OpeningNotBalancedException>(() => setup.Service.CreateAsync(CompanyId,
            Request(setup, [new(setup.Cash.PublicId, 100m, 0m), new(setup.Capital.PublicId, 0m, 99.99m)]), CancellationToken.None));

        Assert.Empty(setup.OpeningBalances.OpeningBalances);
        Assert.Empty(setup.AuditTrail.Records);
    }

    [Fact]
    public async Task CreateAsync_RepeatedAccount_ThrowsArgumentException()
    {
        var setup = Build();

        await Assert.ThrowsAsync<ArgumentException>(() => setup.Service.CreateAsync(CompanyId,
            Request(setup, [new(setup.Cash.PublicId, 10m, 0m), new(setup.Cash.PublicId, 0m, 10m)]), CancellationToken.None));
        Assert.Empty(setup.OpeningBalances.OpeningBalances);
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
        var ex = await Assert.ThrowsAsync<OpeningBalanceReferenceNotFoundException>(() => setup.Service.CreateAsync(CompanyId,
            Request(setup, [new(Guid.NewGuid(), 10m, 0m), new(setup.Capital.PublicId, 0m, 10m)]), CancellationToken.None));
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
        var setup = Build();
        await Assert.ThrowsAsync<AccountDoesNotAllowPostingException>(() => setup.Service.CreateAsync(CompanyId,
            Request(setup, [new(setup.Grouping.PublicId, 10m, 0m), new(setup.Capital.PublicId, 0m, 10m)]), CancellationToken.None));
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

    [Fact]
    public async Task CreateAsync_InNonBaseCurrency_ThrowsAndSavesNothing()
    {
        var setup = Build();

        var ex = await Assert.ThrowsAsync<CurrencyNotBaseCurrencyException>(() =>
            setup.Service.CreateAsync(CompanyId, Request(setup, currencyCode: "COP"), CancellationToken.None));
        Assert.Equal("COP", ex.CurrencyCode);
        Assert.Equal("MXN", ex.BaseCurrencyCode);
        Assert.Empty(setup.OpeningBalances.OpeningBalances);
        Assert.Empty(setup.AuditTrail.Records);
    }

    [Fact]
    public async Task CreateAsync_WithLowercaseCurrencyCodeWithSpaces_NormalizesAndAccepts()
    {
        var setup = Build();

        var created = await setup.Service.CreateAsync(
            CompanyId, Request(setup, currencyCode: "  mxn "), CancellationToken.None);

        Assert.All(created, c => Assert.Equal("MXN", c.CurrencyCode));
    }

    [Fact]
    public async Task CreateAsync_WithMoreDecimalsThanTheCurrencyAdmits_ThrowsAndSavesNothing()
    {
        var setup = Build();

        await Assert.ThrowsAsync<AmountExceedsCurrencyDecimalsException>(() => setup.Service.CreateAsync(CompanyId,
            Request(setup, [new(setup.Cash.PublicId, 10.001m, 0m), new(setup.Capital.PublicId, 0m, 10.001m)]),
            CancellationToken.None));
        Assert.Empty(setup.OpeningBalances.OpeningBalances);
    }
}
