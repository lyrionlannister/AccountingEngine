using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Models;
using Accounting.Services;

namespace Accounting.Tests;

public class AccountLedgerQueryServiceTests
{
    private static Account Cash(long companyId = 1) =>
        Account.Create(companyId, "110505", "Caja general", AccountNature.Debit, AccountType.Asset, null, true).WithIds(7);

    private static AccountLedgerMovement Movement(long sequence, decimal debit, decimal credit) => new(
        Guid.NewGuid(), 1, new DateOnly(2027, 2, 10), sequence, "CC", null, null, null,
        $"Movimiento {sequence}", debit, credit);

    private static (AccountLedgerQueryService Service, FakeAccountLedgerRepository Ledger, FakeAccountRepository Accounts)
        Build(string role = "Viewer", string countryCode = "CO")
    {
        var ledger = new FakeAccountLedgerRepository();
        var accounts = new FakeAccountRepository();
        var service = new AccountLedgerQueryService(
            ledger, accounts, new FakeCurrentCompanyContext(companyId: 1, role: role, countryCode: countryCode));
        return (service, ledger, accounts);
    }

    [Fact]
    public async Task GetAsync_SecondPage_RunningBalanceContinuesFromOpeningAndPriorMovements()
    {
        var (service, ledger, accounts) = Build();
        var account = Cash();
        accounts.Accounts.Add(account);
        // Saldo inicial 1.000; en el rango van antes de la página +500 −200; la página trae +100 y −50.
        ledger.NextData = new AccountLedgerData(
            [Movement(3, 100m, 0m), Movement(4, 0m, 50m)],
            TotalItems: 4, OpeningBalance: 1000m, BalanceBeforePage: 300m, DebitTotal: 600m, CreditTotal: 250m);

        var result = await service.GetAsync(
            companyId: 1, account.PublicId, new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28),
            page: 2, pageSize: 2, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("110505", result.AccountCode);
        Assert.Equal(1400m, result.Items[0].RunningBalance);
        Assert.Equal(1350m, result.Items[1].RunningBalance);
        Assert.Equal(1000m, result.Totals.OpeningBalance);
        Assert.Equal(600m, result.Totals.DebitTotal);
        Assert.Equal(250m, result.Totals.CreditTotal);
        Assert.Equal(1350m, result.Totals.ClosingBalance);
        Assert.Equal("COP", result.Totals.CurrencyCode);
        Assert.Equal(2, result.TotalPages);
        Assert.Equal((1L, 7L, new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28), 2, 2), ledger.LastCall);
    }

    [Fact]
    public async Task GetAsync_AccountOfAnotherCompany_ReturnsNull()
    {
        var (service, ledger, accounts) = Build();
        var foreign = Cash(companyId: 2);
        accounts.Accounts.Add(foreign);

        var result = await service.GetAsync(1, foreign.PublicId, null, null, 1, 50, CancellationToken.None);

        Assert.Null(result);
        Assert.Null(ledger.LastCall);
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("Accountant")]
    [InlineData("Viewer")]
    public async Task GetAsync_ReadRolesAreAllowed(string role)
    {
        var (service, _, accounts) = Build(role);
        var account = Cash();
        accounts.Accounts.Add(account);

        var result = await service.GetAsync(1, account.PublicId, null, null, 1, 50, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Empty(result.Items);
        Assert.Equal(0m, result.Totals.ClosingBalance);
    }

    [Fact]
    public async Task GetAsync_UnknownRole_IsRejected()
    {
        var (service, _, accounts) = Build(role: "Guest");
        var account = Cash();
        accounts.Accounts.Add(account);

        await Assert.ThrowsAsync<InsufficientRoleException>(() =>
            service.GetAsync(1, account.PublicId, null, null, 1, 50, CancellationToken.None));
    }

    [Fact]
    public async Task GetAsync_InvertedRange_IsRejected()
    {
        var (service, _, accounts) = Build();
        var account = Cash();
        accounts.Accounts.Add(account);

        await Assert.ThrowsAsync<ArgumentException>(() => service.GetAsync(
            1, account.PublicId, new DateOnly(2027, 3, 1), new DateOnly(2027, 2, 1), 1, 50, CancellationToken.None));
    }
}
