using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Persistence;
using Accounting.Repositories;
using Accounting.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Accounting.IntegrationTests;

/// <summary>
/// Ciclo completo del borrador contra PostgreSQL real: guardar desbalanceado, reemplazar líneas (las
/// retiradas se borran en la misma transacción), contabilizar con consecutivo automático y descartar otro
/// borrador. Cada operación usa un contexto nuevo, como cada petición HTTP.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class JournalEntryDraftRepositoryTests : IAsyncLifetime
{
    private const long CompanyId = 1;

    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public JournalEntryDraftRepositoryTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private AppDbContext NewContext()
    {
        var dataSourceBuilder = new NpgsqlDataSourceBuilder(_postgres);
        dataSourceBuilder.MapEnum<AccountNature>("naturaleza_cuenta");
        dataSourceBuilder.MapEnum<AccountType>("tipo_cuenta");
        dataSourceBuilder.MapEnum<PeriodStatus>("estado_periodo");
        dataSourceBuilder.MapEnum<JournalEntryStatus>("estado_asiento");
        var dataSource = dataSourceBuilder.Build();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(dataSource, npgsqlOptions =>
            {
                npgsqlOptions.MapEnum<AccountNature>("naturaleza_cuenta");
                npgsqlOptions.MapEnum<AccountType>("tipo_cuenta");
                npgsqlOptions.MapEnum<PeriodStatus>("estado_periodo");
                npgsqlOptions.MapEnum<JournalEntryStatus>("estado_asiento");
            })
            .Options;

        return new AppDbContext(options, new FixedCurrentCompanyContext(CompanyId, "Admin", "CO"));
    }

    private static JournalEntryDraftsService NewService(AppDbContext context) => new(
        new JournalEntryRepository(context),
        new AccountingPeriodRepository(context),
        new VoucherTypeRepository(context),
        new AccountRepository(context),
        new CostCenterRepository(context),
        new PartyRepository(context),
        new CurrencyRepository(context),
        new AuditTrailWriter(context),
        new FixedCurrentCompanyContext(CompanyId, "Admin", "CO"));

    [Fact]
    public async Task DraftLifecycle_CreateUnbalanced_UpdateLines_PostAndVoidAnother()
    {
        long voucherTypeId, periodId, debitAccountId, creditAccountId, copId;
        await using (var seed = NewContext())
        {
            await seed.Database.MigrateAsync();
            var cop = await seed.Currencies.SingleAsync(c => c.Code == "COP");
            var debitAccount = Account.Create(CompanyId, "110505", "Caja general", AccountNature.Debit, AccountType.Asset, null, true);
            var creditAccount = Account.Create(CompanyId, "413595", "Ingresos", AccountNature.Credit, AccountType.Revenue, null, true);
            var voucherType = VoucherType.Create(CompanyId, "CE", "Comprobante de egreso", VoucherNumberingMode.Automatic);
            var period = AccountingPeriod.Create(CompanyId, "2026-01", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
            seed.Accounts.AddRange(debitAccount, creditAccount);
            seed.VoucherTypes.Add(voucherType);
            seed.AccountingPeriods.Add(period);
            await seed.SaveChangesAsync();
            (voucherTypeId, periodId, debitAccountId, creditAccountId, copId) =
                (voucherType.Id, period.Id, debitAccount.Id, creditAccount.Id, cop.Id);
        }

        SaveJournalEntryDraftRequest Draft(decimal debit, decimal credit, string description) => new(
            CompanyId, voucherTypeId, periodId, new DateOnly(2026, 1, 15), description, "tester",
            new List<JournalEntryLineRequest>
            {
                new(debitAccountId, null, null, copId, debit, 0m),
                new(creditAccountId, null, null, copId, 0m, credit)
            });

        Guid draftPublicId;
        await using (var context = NewContext())
        {
            var created = await NewService(context).CreateAsync(Draft(100m, 40m, "Venta en borrador"), CancellationToken.None);
            Assert.Equal("Draft", created.Status);
            Assert.Null(created.SequenceNumber);
            draftPublicId = created.PublicId;
        }

        await using (var context = NewContext())
        {
            var repository = new JournalEntryRepository(context);
            var entry = await repository.FindByPublicIdAsync(CompanyId, draftPublicId, CancellationToken.None);
            Assert.NotNull(entry);
            var updated = await NewService(context).UpdateAsync(
                new UpdateJournalEntryDraftRequest(CompanyId, entry!.Id, Draft(250m, 250m, "Venta corregida")),
                CancellationToken.None);
            Assert.Equal("Draft", updated.Status);
        }

        await using (var context = NewContext())
        {
            var repository = new JournalEntryRepository(context);
            var entry = await repository.FindByPublicIdAsync(CompanyId, draftPublicId, CancellationToken.None);
            Assert.NotNull(entry);
            Assert.Equal("Venta corregida", entry!.Description);
            Assert.Equal(2, entry.Lines.Count);
            Assert.Equal(250m, entry.Lines.Sum(l => l.DebitAmount));
            Assert.Equal(250m, entry.Lines.Sum(l => l.CreditAmount));

            var posted = await NewService(context).PostAsync(
                new PostJournalEntryDraftRequest(CompanyId, entry.Id, "tester"), CancellationToken.None);
            Assert.Equal("Posted", posted.Status);
            Assert.Equal(1, posted.SequenceNumber);
        }

        await using (var context = NewContext())
        {
            var discarded = await NewService(context).CreateAsync(Draft(10m, 10m, "Borrador a descartar"), CancellationToken.None);
            var repository = new JournalEntryRepository(context);
            var entry = await repository.FindByPublicIdAsync(CompanyId, discarded.PublicId, CancellationToken.None);
            var voided = await NewService(context).VoidAsync(
                new VoidJournalEntryDraftRequest(CompanyId, entry!.Id, "tester"), CancellationToken.None);
            Assert.Equal("Voided", voided.Status);
        }

        await using (var context = NewContext())
        {
            var operations = await context.AuditTrailEntries
                .OrderBy(a => a.Id)
                .Select(a => a.Operation)
                .ToListAsync();
            Assert.Equal(
                [
                    AuditOperation.JournalEntryDraftCreated,
                    AuditOperation.JournalEntryDraftUpdated,
                    AuditOperation.JournalEntryPosted,
                    AuditOperation.JournalEntryDraftCreated,
                    AuditOperation.JournalEntryDraftVoided
                ],
                operations);
            // Solo quedan las líneas vigentes: 2 del contabilizado y 2 del descartado.
            Assert.Equal(4, await context.Set<JournalEntryLine>().CountAsync());
        }
    }
}
