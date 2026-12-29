using Microsoft.EntityFrameworkCore;
using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Repositories;

namespace Accounting.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class AccountLedgerRepositoryTests : IAsyncLifetime
{
    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public AccountLedgerRepositoryTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>
    /// Caja con apertura vigente de 1.000 (y una reemplazada que no debe contar), dos movimientos
    /// contabilizados en enero (+500 con tercero, −200), uno en febrero (+100) y un borrador que no cuenta.
    /// </summary>
    private async Task<(Accounting.Persistence.AppDbContext Context, Account Cash)> SeedAsync(TestDatabase database)
    {
        const long companyId = 1;
        var context = database.NewContext(companyId);
        var currency = await context.Currencies.SingleAsync(c => c.Code == "MXN");

        var cash = Account.Create(companyId, "110505", "Caja general", AccountNature.Debit, AccountType.Asset, null, true);
        var revenue = Account.Create(companyId, "4135", "Ingresos", AccountNature.Credit, AccountType.Revenue, null, true);
        var january = AccountingPeriod.Create(companyId, "2027-01", new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31));
        var february = AccountingPeriod.Create(companyId, "2027-02", new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28));
        var voucherType = VoucherType.Create(companyId, "CC", "Comprobante de contabilidad", VoucherNumberingMode.Manual);
        var party = Party.Create(companyId, "900123", "Cliente Mostrador");
        context.Accounts.AddRange(cash, revenue);
        context.AccountingPeriods.AddRange(january, february);
        context.VoucherTypes.Add(voucherType);
        context.Parties.Add(party);
        await context.SaveChangesAsync();

        var superseded = OpeningBalance.Create(companyId, january.Id, cash.Id, currency.Id, 0m, 777m);
        superseded.MarkSuperseded();
        context.OpeningBalances.AddRange(
            OpeningBalance.Create(companyId, january.Id, cash.Id, currency.Id, 1000m, 0m), superseded);

        JournalEntry Entry(AccountingPeriod period, DateOnly date, long sequence, string description,
            decimal cashDebit, decimal cashCredit, bool post, long? partyId = null, string? lineDescription = null)
        {
            var entry = JournalEntry.Create(companyId, voucherType.Id, period.Id, date, description);
            entry.AddLine(cash.Id, null, partyId, currency.Id, cashDebit, cashCredit, lineDescription);
            entry.AddLine(revenue.Id, null, null, currency.Id, cashCredit, cashDebit);
            entry.AssignSequenceNumber(sequence);
            if (post)
                entry.Post(DateTimeOffset.UtcNow, "contador");
            return entry;
        }

        context.JournalEntries.AddRange(
            Entry(january, new DateOnly(2027, 1, 10), 1, "Venta del día", 500m, 0m, post: true,
                partyId: party.Id, lineDescription: "Venta mostrador"),
            Entry(january, new DateOnly(2027, 1, 20), 2, "Pago de arriendo", 0m, 200m, post: true),
            Entry(february, new DateOnly(2027, 2, 5), 3, "Venta de febrero", 100m, 0m, post: true),
            Entry(february, new DateOnly(2027, 2, 6), 4, "Borrador sin contabilizar", 999m, 0m, post: false));
        await context.SaveChangesAsync();

        return (context, cash);
    }

    [Fact]
    public async Task GetAsync_RangeStartsAfterPriorMovements_OpeningCarriesOpeningBalanceAndPriorPosted()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        var (context, cash) = await SeedAsync(database);
        var repository = new AccountLedgerRepository(context);

        var data = await repository.GetAsync(
            companyId: 1, cash.Id, new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28),
            page: 1, pageSize: 50, CancellationToken.None);

        // Apertura 1.000 + enero (+500 −200) = 1.300; en febrero solo el contabilizado de +100.
        Assert.Equal(1300m, data.OpeningBalance);
        Assert.Equal(1, data.TotalItems);
        Assert.Equal(100m, data.DebitTotal);
        Assert.Equal(0m, data.CreditTotal);
        var movement = Assert.Single(data.Items);
        Assert.Equal(3, movement.SequenceNumber);
        Assert.Equal("CC", movement.VoucherTypeCode);
        Assert.Equal("Venta de febrero", movement.Description);

        await context.DisposeAsync();
    }

    [Fact]
    public async Task GetAsync_SecondPage_BalanceBeforePageKeepsTheRunningBalance()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        var (context, cash) = await SeedAsync(database);
        var repository = new AccountLedgerRepository(context);

        var firstPage = await repository.GetAsync(
            1, cash.Id, new DateOnly(2027, 1, 1), new DateOnly(2027, 2, 28), 1, 2, CancellationToken.None);
        Assert.Equal(1000m, firstPage.OpeningBalance);
        Assert.Equal(0m, firstPage.BalanceBeforePage);
        Assert.Equal(3, firstPage.TotalItems);
        Assert.Equal(600m, firstPage.DebitTotal);
        Assert.Equal(200m, firstPage.CreditTotal);
        Assert.Equal("Venta mostrador", firstPage.Items[0].Description);
        Assert.Equal("Cliente Mostrador", firstPage.Items[0].PartyName);
        Assert.Equal("900123", firstPage.Items[0].PartyCode);
        Assert.Null(firstPage.Items[1].PartyName);

        var secondPage = await repository.GetAsync(
            1, cash.Id, new DateOnly(2027, 1, 1), new DateOnly(2027, 2, 28), 2, 2, CancellationToken.None);
        // Antes de la página van +500 −200: el acumulado de febrero parte de 1.000 + 300.
        Assert.Equal(300m, secondPage.BalanceBeforePage);
        Assert.Equal(100m, Assert.Single(secondPage.Items).Debit);

        await context.DisposeAsync();
    }

    [Fact]
    public async Task GetAsync_OtherCompany_SeesNoMovementsNorOpening()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        var (context, cash) = await SeedAsync(database);

        await using var otherContext = database.NewContext(companyId: 2);
        var repository = new AccountLedgerRepository(otherContext);
        var data = await repository.GetAsync(2, cash.Id, null, null, 1, 50, CancellationToken.None);

        Assert.Equal(0, data.TotalItems);
        Assert.Equal(0m, data.OpeningBalance);
        Assert.Empty(data.Items);

        await context.DisposeAsync();
    }
}
