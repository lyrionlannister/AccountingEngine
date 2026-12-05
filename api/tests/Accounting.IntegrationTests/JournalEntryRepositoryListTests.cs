using Microsoft.EntityFrameworkCore;
using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Repositories;

namespace Accounting.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class JournalEntryRepositoryListTests : IAsyncLifetime
{
    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public JournalEntryRepositoryListTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<(Accounting.Persistence.AppDbContext Context, long CompanyId, Account Debit, Account Credit, Currency Currency,
        AccountingPeriod Period, VoucherType VoucherType)> SeedBaseAsync(TestDatabase database)
    {
        const long companyId = 1;
        var context = database.NewContext(companyId);

        var currency = await context.Currencies.SingleAsync(c => c.Code == "USD");
        var debit = Account.Create(companyId, "1000", "Caja", AccountNature.Debit, AccountType.Asset, null, true);
        var credit = Account.Create(companyId, "4000", "Ingresos", AccountNature.Credit, AccountType.Revenue, null, true);
        var period = AccountingPeriod.Create(companyId, "2026-01", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
        var voucherType = VoucherType.Create(companyId, "GEN", "General", VoucherNumberingMode.Manual);
        context.Accounts.AddRange(debit, credit);
        context.AccountingPeriods.Add(period);
        context.VoucherTypes.Add(voucherType);
        await context.SaveChangesAsync();

        return (context, companyId, debit, credit, currency, period, voucherType);
    }

    [Fact]
    public async Task ListAsync_OrdersByEntryDateThenSequenceDescending()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        var (context, companyId, debit, credit, currency, period, voucherType) = await SeedBaseAsync(database);

        var older = JournalEntry.Create(companyId, voucherType.Id, period.Id, new DateOnly(2026, 1, 5), "Más viejo");
        older.AddLine(debit.Id, null, null, currency.Id, 100m, 0m);
        older.AddLine(credit.Id, null, null, currency.Id, 0m, 100m);
        older.AssignSequenceNumber(1);

        var newer = JournalEntry.Create(companyId, voucherType.Id, period.Id, new DateOnly(2026, 1, 20), "Más nuevo");
        newer.AddLine(debit.Id, null, null, currency.Id, 50m, 0m);
        newer.AddLine(credit.Id, null, null, currency.Id, 0m, 50m);
        newer.AssignSequenceNumber(2);

        context.JournalEntries.AddRange(older, newer);
        await context.SaveChangesAsync();

        var repository = new JournalEntryRepository(context);

        var (items, totalItems) = await repository.ListAsync(
            companyId, periodId: null, voucherTypeId: null, status: null, from: null, to: null,
            accountId: null, q: null, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(2, totalItems);
        Assert.Equal(new[] { "Más nuevo", "Más viejo" }, items.Select(i => i.Description));
        Assert.Equal("GEN", items[0].VoucherTypeCode);

        await context.DisposeAsync();
    }

    [Fact]
    public async Task ListAsync_FiltersByAccountAndSearchText()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        var (context, companyId, debit, credit, currency, period, voucherType) = await SeedBaseAsync(database);

        var unrelatedAccount = Account.Create(companyId, "5000", "Gastos", AccountNature.Debit, AccountType.Expense, null, true);
        context.Accounts.Add(unrelatedAccount);
        await context.SaveChangesAsync();

        var matching = JournalEntry.Create(companyId, voucherType.Id, period.Id, new DateOnly(2026, 1, 10), "Pago a proveedor especial");
        matching.AddLine(debit.Id, null, null, currency.Id, 10m, 0m);
        matching.AddLine(credit.Id, null, null, currency.Id, 0m, 10m);
        matching.AssignSequenceNumber(1);

        var other = JournalEntry.Create(companyId, voucherType.Id, period.Id, new DateOnly(2026, 1, 11), "Otro asiento");
        other.AddLine(unrelatedAccount.Id, null, null, currency.Id, 20m, 0m);
        other.AddLine(credit.Id, null, null, currency.Id, 0m, 20m);
        other.AssignSequenceNumber(2);

        context.JournalEntries.AddRange(matching, other);
        await context.SaveChangesAsync();

        var repository = new JournalEntryRepository(context);

        var (byAccount, byAccountTotal) = await repository.ListAsync(
            companyId, null, null, null, null, null, accountId: debit.Id, q: null, page: 1, pageSize: 50, CancellationToken.None);
        Assert.Equal(1, byAccountTotal);
        Assert.Equal("Pago a proveedor especial", Assert.Single(byAccount).Description);

        var (bySearch, bySearchTotal) = await repository.ListAsync(
            companyId, null, null, null, null, null, accountId: null, q: "especial", page: 1, pageSize: 50, CancellationToken.None);
        Assert.Equal(1, bySearchTotal);
        Assert.Equal("Pago a proveedor especial", Assert.Single(bySearch).Description);

        await context.DisposeAsync();
    }
}
