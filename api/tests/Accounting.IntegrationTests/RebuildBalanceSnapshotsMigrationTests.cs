using Accounting.Domain;
using Accounting.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Accounting.IntegrationTests;

/// <summary>
/// La migración de reconstrucción deja cada snapshot igual a la suma de las líneas contabilizadas de su cuenta y
/// período: corrige los desactualizados, crea los que faltan y pone en cero los que no tienen movimientos. El
/// arrastre de saldos se calcula desde los snapshots, así que un snapshot viejo no puede sobrevivir (§5.7).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class RebuildBalanceSnapshotsMigrationTests : IAsyncLifetime
{
    private const long CompanyId = 1;
    private const string MigrationBeforeRebuild = "20261205202315_SeedInitialCurrencies";
    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public RebuildBalanceSnapshotsMigrationTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Migrate_RebuildsSnapshotsFromPostedLines()
    {
        await using var database = await TestDatabase.CreateUpToAsync(_postgres, MigrationBeforeRebuild);
        long period, cash, revenue, idle;
        await using (var setup = database.NewContext())
        {
            var cashAccount = Account.Create(CompanyId, "1105", "Caja", AccountNature.Debit, AccountType.Asset, null, true);
            var revenueAccount = Account.Create(CompanyId, "4105", "Ventas", AccountNature.Credit, AccountType.Revenue, null, true);
            var idleAccount = Account.Create(CompanyId, "1110", "Bancos", AccountNature.Debit, AccountType.Asset, null, true);
            var accountingPeriod = AccountingPeriod.Create(CompanyId, "2027-01", new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31));
            var voucherType = VoucherType.Create(CompanyId, "DIA", "Diario", VoucherNumberingMode.Automatic);
            setup.AddRange(cashAccount, revenueAccount, idleAccount, accountingPeriod, voucherType);
            await setup.SaveChangesAsync();
            var currency = await setup.Currencies.SingleAsync(c => c.Code == "MXN");

            var posted = JournalEntry.Create(CompanyId, voucherType.Id, accountingPeriod.Id, new DateOnly(2027, 1, 10), "Venta");
            posted.AddLine(cashAccount.Id, null, null, currency.Id, 300m, 0m);
            posted.AddLine(revenueAccount.Id, null, null, currency.Id, 0m, 300m);
            posted.AssignSequenceNumber(1);
            posted.Post(DateTimeOffset.UtcNow, "tester");

            var draft = JournalEntry.Create(CompanyId, voucherType.Id, accountingPeriod.Id, new DateOnly(2027, 1, 11), "Borrador");
            draft.AddLine(cashAccount.Id, null, null, currency.Id, 999m, 0m);
            draft.AddLine(revenueAccount.Id, null, null, currency.Id, 0m, 999m);

            var stamp = DateTimeOffset.UtcNow.AddDays(-30);
            setup.AddRange(posted, draft);
            await setup.SaveChangesAsync();
            // Snapshots legados con el esquema de esa migración (sin moneda_id): SQL crudo, porque el modelo
            // actual ya lleva la columna y EF la incluiría en el INSERT.
            await setup.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO saldos_cuenta (empresa_id, periodo_contable_id, cuenta_id, total_debito, total_credito, calculado_en) VALUES ({CompanyId}, {accountingPeriod.Id}, {cashAccount.Id}, {100m}, {0m}, {stamp}), ({CompanyId}, {accountingPeriod.Id}, {idleAccount.Id}, {50m}, {0m}, {stamp})");
            (period, cash, revenue, idle) = (accountingPeriod.Id, cashAccount.Id, revenueAccount.Id, idleAccount.Id);
        }

        await using (var migrate = database.NewContext())
            await migrate.Database.MigrateAsync();

        await using var verify = database.NewContext();
        var mxn = await verify.Currencies.SingleAsync(c => c.Code == "MXN");
        var snapshots = await verify.AccountBalanceSnapshots.AsNoTracking()
            .Where(s => s.AccountingPeriodId == period)
            .ToDictionaryAsync(s => s.AccountId, s => (s.DebitTotal, s.CreditTotal, s.CurrencyId));
        // La migración de moneda base rellena la moneda desde las líneas; la cuenta sin movimientos queda nula.
        Assert.Equal((300m, 0m, (long?)mxn.Id), snapshots[cash]);
        Assert.Equal((0m, 300m, (long?)mxn.Id), snapshots[revenue]);
        Assert.Equal((0m, 0m, (long?)null), snapshots[idle]);
    }
}
