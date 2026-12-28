using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Services;

namespace Accounting.Tests;

public class PostJournalEntryServiceTests
{
    private const long CompanyId = 1;

    private static PostJournalEntryRequest BuildRequest(
        string? sourceReference = "REF-1",
        decimal debit = 100m,
        string description = "Entry") => new(
        CompanyId,
        VoucherTypeId: 0,
        AccountingPeriodId: 0,
        EntryDate: new DateOnly(2026, 1, 15),
        description,
        PostedBy: "tester",
        Lines: new List<JournalEntryLineRequest>
        {
            new(AccountId: 0, null, null, CurrencyId: 1, debit, 0m),
            new(AccountId: 0, null, null, CurrencyId: 1, 0m, debit)
        },
        SourceModule: null,
        SourceReference: sourceReference);

    private static (PostJournalEntryService Service, FakeJournalEntryRepository Entries, FakeAuditTrailWriter AuditTrail) CreateService(
        PeriodStatus periodStatus, VoucherNumberingMode numberingMode, bool seedAccount = true, bool accountAllowsPosting = true, string role = "Admin", bool inactiveBaseCurrency = false)
    {
        var entries = new FakeJournalEntryRepository();
        var periods = new FakeAccountingPeriodRepository();
        var voucherTypes = new FakeVoucherTypeRepository();
        var accounts = new FakeAccountRepository();
        var currencies = new FakeCurrencyRepository();
        var mxn = Currency.Create("MXN", "Peso mexicano", 2).WithIds(1);
        if (inactiveBaseCurrency)
            mxn.Deactivate();
        currencies.Currencies.Add(mxn);
        currencies.Currencies.Add(Currency.Create("USD", "Dólar estadounidense", 2).WithIds(2));
        var auditTrail = new FakeAuditTrailWriter();

        var period = AccountingPeriod.Create(CompanyId, "2026-01", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
        if (periodStatus == PeriodStatus.Closed)
            period.Close("closer", DateTimeOffset.UtcNow);
        periods.Periods.Add(period);

        voucherTypes.VoucherTypes.Add(VoucherType.Create(CompanyId, "GEN", "General", numberingMode));
        if (seedAccount)
            accounts.Accounts.Add(Account.Create(CompanyId, "1000", "Cash", AccountNature.Debit, AccountType.Asset, null, accountAllowsPosting));

        return (new PostJournalEntryService(
            entries, periods, voucherTypes, accounts, new FakeCostCenterRepository(), new FakePartyRepository(), currencies, auditTrail,
            new FakeCurrentCompanyContext(CompanyId, role)), entries, auditTrail);
    }

    [Fact]
    public async Task PostAsync_WhenPeriodClosed_ThrowsAccountingPeriodClosedException()
    {
        var (service, _, _) = CreateService(PeriodStatus.Closed, VoucherNumberingMode.Automatic);

        await Assert.ThrowsAsync<AccountingPeriodClosedException>(
            () => service.PostAsync(BuildRequest(), CancellationToken.None));
    }

    [Fact]
    public async Task PostAsync_RetriedWithSameContent_DoesNotCreateASecondEntry()
    {
        var (service, entries, auditTrail) = CreateService(PeriodStatus.Open, VoucherNumberingMode.Automatic);

        var first = await service.PostAsync(BuildRequest(), CancellationToken.None);
        var second = await service.PostAsync(BuildRequest(), CancellationToken.None);

        Assert.Single(entries.Entries);
        Assert.Equal(first.SequenceNumber, second.SequenceNumber);
        Assert.Equal("Posted", second.Status);
    }

    [Fact]
    public async Task PostAsync_RetriedWithDifferentContent_ThrowsIdempotencyConflict()
    {
        var (service, _, _) = CreateService(PeriodStatus.Open, VoucherNumberingMode.Automatic);

        await service.PostAsync(BuildRequest(debit: 100m), CancellationToken.None);

        await Assert.ThrowsAsync<JournalEntryIdempotencyConflictException>(
            () => service.PostAsync(BuildRequest(debit: 200m), CancellationToken.None));
    }

    [Fact]
    public async Task PostAsync_WithAccountNotBelongingToCompany_ThrowsReferenceNotFound()
    {
        var (service, _, _) = CreateService(PeriodStatus.Open, VoucherNumberingMode.Automatic, seedAccount: false);

        await Assert.ThrowsAsync<JournalEntryLineReferenceNotFoundException>(
            () => service.PostAsync(BuildRequest(), CancellationToken.None));
    }

    [Fact]
    public async Task PostAsync_WithAccountThatDoesNotAllowPosting_ThrowsAccountDoesNotAllowPosting()
    {
        var (service, _, _) = CreateService(PeriodStatus.Open, VoucherNumberingMode.Automatic, accountAllowsPosting: false);

        await Assert.ThrowsAsync<AccountDoesNotAllowPostingException>(
            () => service.PostAsync(BuildRequest(), CancellationToken.None));
    }

    [Fact]
    public async Task PostAsync_OnSuccess_RecordsJournalEntryPostedInAuditTrail()
    {
        var (service, _, auditTrail) = CreateService(PeriodStatus.Open, VoucherNumberingMode.Automatic);

        var result = await service.PostAsync(BuildRequest(), CancellationToken.None);

        var record = Assert.Single(auditTrail.Records);
        Assert.Equal(AuditOperation.JournalEntryPosted, record.Operation);
        Assert.Equal(CompanyId, record.CompanyId);
        Assert.Equal("tester", record.Actor);
        Assert.IsType<JournalEntry>(record.AuditedEntity);
        Assert.Equal(result.PublicId, ((JournalEntry)record.AuditedEntity).PublicId);
    }

    [Fact]
    public async Task PostAsync_AsViewer_ThrowsInsufficientRole()
    {
        var (service, _, _) = CreateService(PeriodStatus.Open, VoucherNumberingMode.Automatic, role: "Viewer");

        await Assert.ThrowsAsync<InsufficientRoleException>(() => service.PostAsync(BuildRequest(), CancellationToken.None));
    }

    [Fact]
    public async Task PostAsync_WithMixedCurrencies_ThrowsBeforePersistingOrAuditing()
    {
        var (service, entries, auditTrail) = CreateService(PeriodStatus.Open, VoucherNumberingMode.Automatic);
        var request = BuildRequest() with
        {
            Lines = new List<JournalEntryLineRequest>
            {
                new(AccountId: 0, null, null, CurrencyId: 1, 100m, 0m),
                new(AccountId: 0, null, null, CurrencyId: 2, 0m, 100m)
            }
        };

        await Assert.ThrowsAsync<JournalEntryMixedCurrenciesException>(() => service.PostAsync(request, CancellationToken.None));
        Assert.Empty(entries.Entries);
        Assert.Empty(auditTrail.Records);
    }

    [Fact]
    public async Task PostAsync_InNonBaseCurrency_ThrowsAndPersistsNothing()
    {
        var (service, entries, auditTrail) = CreateService(PeriodStatus.Open, VoucherNumberingMode.Automatic);
        var request = BuildRequest() with
        {
            Lines = new List<JournalEntryLineRequest>
            {
                new(AccountId: 0, null, null, CurrencyId: 2, 100m, 0m),
                new(AccountId: 0, null, null, CurrencyId: 2, 0m, 100m)
            }
        };

        var ex = await Assert.ThrowsAsync<CurrencyNotBaseCurrencyException>(
            () => service.PostAsync(request, CancellationToken.None));
        Assert.Equal("USD", ex.CurrencyCode);
        Assert.Equal("MXN", ex.BaseCurrencyCode);
        Assert.Empty(entries.Entries);
        Assert.Empty(auditTrail.Records);
    }

    [Fact]
    public async Task PostAsync_WithMoreDecimalsThanTheCurrencyAdmits_ThrowsAndPersistsNothing()
    {
        var (service, entries, _) = CreateService(PeriodStatus.Open, VoucherNumberingMode.Automatic);

        var ex = await Assert.ThrowsAsync<AmountExceedsCurrencyDecimalsException>(
            () => service.PostAsync(BuildRequest(debit: 100.001m), CancellationToken.None));
        Assert.Equal("MXN", ex.CurrencyCode);
        Assert.Equal(2, ex.DecimalPlaces);
        Assert.Empty(entries.Entries);
    }

    [Fact]
    public async Task PostAsync_WithInactiveBaseCurrency_ThrowsAndPersistsNothing()
    {
        var (service, entries, _) = CreateService(
            PeriodStatus.Open, VoucherNumberingMode.Automatic, inactiveBaseCurrency: true);

        var ex = await Assert.ThrowsAsync<CurrencyInactiveException>(
            () => service.PostAsync(BuildRequest(), CancellationToken.None));
        Assert.Equal("MXN", ex.CurrencyCode);
        Assert.Empty(entries.Entries);
    }

    [Theory]
    [InlineData("CierreEjercicio")]
    [InlineData(" cierreEjercicio ")]
    [InlineData("CIERREEJERCICIO")]
    public async Task PostAsync_WithReservedSourceModule_ThrowsAndPersistsNothing(string sourceModule)
    {
        var (service, entries, auditTrail) = CreateService(PeriodStatus.Open, VoucherNumberingMode.Automatic);
        var request = BuildRequest(sourceReference: "2026-MXN") with { SourceModule = sourceModule };

        await Assert.ThrowsAsync<ReservedSourceModuleException>(
            () => service.PostAsync(request, CancellationToken.None));
        Assert.Empty(entries.Entries);
        Assert.Empty(auditTrail.Records);
    }

    private static (PostJournalEntryService Service, FakeJournalEntryRepository Entries) CreateServiceWith(
        Action<Account>? account = null, Action<CostCenter>? costCenter = null, Action<Party>? party = null,
        Action<VoucherType>? voucherType = null)
    {
        var entries = new FakeJournalEntryRepository();
        var periods = new FakeAccountingPeriodRepository();
        var voucherTypes = new FakeVoucherTypeRepository();
        var accounts = new FakeAccountRepository();
        var costCenters = new FakeCostCenterRepository();
        var parties = new FakePartyRepository();
        var currencies = new FakeCurrencyRepository();
        currencies.Currencies.Add(Currency.Create("MXN", "Peso mexicano", 2).WithIds(1));
        periods.Periods.Add(AccountingPeriod.Create(CompanyId, "2026-01", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31)));

        var cash = Account.Create(CompanyId, "1000", "Caja", AccountNature.Debit, AccountType.Asset, null, true);
        account?.Invoke(cash);
        accounts.Accounts.Add(cash);
        var center = CostCenter.Create(CompanyId, "CC1", "Centro").WithIds(7);
        costCenter?.Invoke(center);
        costCenters.CostCenters.Add(center);
        var third = Party.Create(CompanyId, "T1", "Tercero").WithIds(8);
        party?.Invoke(third);
        parties.Parties.Add(third);
        var voucher = VoucherType.Create(CompanyId, "GEN", "General", VoucherNumberingMode.Automatic);
        voucherType?.Invoke(voucher);
        voucherTypes.VoucherTypes.Add(voucher);

        return (new PostJournalEntryService(
            entries, periods, voucherTypes, accounts, costCenters, parties, currencies, new FakeAuditTrailWriter(),
            new FakeCurrentCompanyContext(CompanyId, "Admin")), entries);
    }

    private static PostJournalEntryRequest WithDimensions(long? costCenterId, long? partyId)
    {
        var request = BuildRequest();
        return request with
        {
            Lines = request.Lines.Select(l => l with { CostCenterId = costCenterId, PartyId = partyId }).ToList()
        };
    }

    [Fact]
    public async Task PostAsync_WithInactiveAccount_ThrowsAndPersistsNothing()
    {
        var (service, entries) = CreateServiceWith(account: a => a.Deactivate());

        var ex = await Assert.ThrowsAsync<InactivePostingReferenceException>(
            () => service.PostAsync(BuildRequest(), CancellationToken.None));
        Assert.Contains("1000", ex.Message);
        Assert.Empty(entries.Entries);
    }

    [Theory]
    [InlineData(true, false, "centro de costo")]
    [InlineData(false, true, "tercero")]
    public async Task PostAsync_WithoutTheDimensionTheAccountRequires_Throws(bool costCenter, bool party, string expected)
    {
        var (service, entries) = CreateServiceWith(account: a => a.SetPostingRequirements(costCenter, party));

        var ex = await Assert.ThrowsAsync<AccountRequiresDimensionException>(
            () => service.PostAsync(BuildRequest(), CancellationToken.None));
        Assert.Contains(expected, ex.Message);
        Assert.Empty(entries.Entries);
    }

    [Fact]
    public async Task PostAsync_WithTheRequiredDimensions_Posts()
    {
        var (service, entries) = CreateServiceWith(account: a => a.SetPostingRequirements(true, true));

        await service.PostAsync(WithDimensions(7, 8), CancellationToken.None);

        Assert.Single(entries.Entries);
    }

    [Fact]
    public async Task PostAsync_WithInactiveCostCenter_Throws()
    {
        var (service, _) = CreateServiceWith(costCenter: c => c.Deactivate());
        await Assert.ThrowsAsync<InactivePostingReferenceException>(
            () => service.PostAsync(WithDimensions(7, null), CancellationToken.None));
    }

    [Fact]
    public async Task PostAsync_WithInactiveParty_Throws()
    {
        var (service, _) = CreateServiceWith(party: p => p.Deactivate());
        await Assert.ThrowsAsync<InactivePostingReferenceException>(
            () => service.PostAsync(WithDimensions(null, 8), CancellationToken.None));
    }

    [Fact]
    public async Task PostAsync_WithInactiveVoucherType_Throws()
    {
        var (service, _) = CreateServiceWith(voucherType: v => v.Deactivate());
        await Assert.ThrowsAsync<InactivePostingReferenceException>(
            () => service.PostAsync(BuildRequest(), CancellationToken.None));
    }
}
