using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Models;
using Accounting.Services;
using Shared;

namespace Accounting.Tests;

internal sealed class FakeCurrentCompanyContext(long companyId = 1, string role = "Admin", string countryCode = "MX", long userId = 10)
    : ICurrentCompanyContext
{
    public long CompanyId => companyId;
    public long UserId => userId;
    public string Role => role;
    public string CountryCode => countryCode;
    public string BaseCurrencyCode => CompanyCountry.BaseCurrencyCodeFor(countryCode);
}

internal sealed class FakeJournalEntryRepository : IJournalEntryRepository
{
    public List<JournalEntry> Entries { get; } = new();

    public Task<JournalEntry?> FindByIdAsync(long companyId, long id, CancellationToken cancellationToken) =>
        Task.FromResult(Entries.FirstOrDefault(e => e.CompanyId == companyId && e.Id == id));

    public Task<JournalEntry?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken) =>
        Task.FromResult(Entries.FirstOrDefault(e => e.CompanyId == companyId && e.PublicId == publicId));

    public Task<JournalEntry?> FindBySourceAsync(long companyId, string? sourceModule, string sourceReference, CancellationToken cancellationToken) =>
        Task.FromResult(Entries.FirstOrDefault(e =>
            e.CompanyId == companyId && e.SourceModule == sourceModule && e.SourceReference == sourceReference));

    public Task<bool> HasDraftEntriesAsync(long companyId, long accountingPeriodId, CancellationToken cancellationToken) =>
        Task.FromResult(Entries.Any(e =>
            e.CompanyId == companyId && e.AccountingPeriodId == accountingPeriodId && e.Status == JournalEntryStatus.Draft));

    public Task<(IReadOnlyList<JournalEntryListItem> Items, int TotalItems)> ListAsync(
        long companyId, long? periodId, long? voucherTypeId, JournalEntryStatus? status, DateOnly? from, DateOnly? to,
        long? accountId, string? q, int page, int pageSize, CancellationToken cancellationToken)
    {
        var filtered = Entries
            .Where(e => e.CompanyId == companyId)
            .Where(e => periodId == null || e.AccountingPeriodId == periodId.Value)
            .Where(e => voucherTypeId == null || e.VoucherTypeId == voucherTypeId.Value)
            .Where(e => status == null || e.Status == status.Value)
            .Where(e => from == null || e.EntryDate >= from.Value)
            .Where(e => to == null || e.EntryDate <= to.Value)
            .Where(e => accountId == null || e.Lines.Any(l => l.AccountId == accountId.Value))
            .Where(e => string.IsNullOrWhiteSpace(q) || e.Description.Contains(q) || (e.SourceReference?.Contains(q) ?? false))
            .OrderByDescending(e => e.EntryDate).ThenByDescending(e => e.SequenceNumber)
            .ToList();
        var paged = filtered.Skip((page - 1) * pageSize).Take(pageSize)
            .Select(e => new JournalEntryListItem(e.PublicId, string.Empty, e.EntryDate, e.SequenceNumber, e.Status, e.Description, e.SourceModule, e.SourceReference))
            .ToList();
        return Task.FromResult<(IReadOnlyList<JournalEntryListItem>, int)>((paged, filtered.Count));
    }

    public Task AddAsync(JournalEntry entry, CancellationToken cancellationToken)
    {
        Entries.Add(entry);
        return Task.CompletedTask;
    }

    public Task AddWithAutomaticSequenceAsync(JournalEntry entry, Action<long> onSequenceReserved, CancellationToken cancellationToken)
    {
        var next = Entries
            .Where(e => e.CompanyId == entry.CompanyId && e.VoucherTypeId == entry.VoucherTypeId)
            .Select(e => e.SequenceNumber ?? 0)
            .DefaultIfEmpty(0)
            .Max() + 1;

        onSequenceReserved(next);
        Entries.Add(entry);
        return Task.CompletedTask;
    }

    public Task AddDraftAsync(JournalEntry entry, CancellationToken cancellationToken)
    {
        Entries.Add(entry);
        return Task.CompletedTask;
    }

    public List<JournalEntryLine> LastRemovedDraftLines { get; private set; } = new();

    public Task UpdateDraftAsync(
        JournalEntry entry, IReadOnlyList<JournalEntryLine> removedLines, CancellationToken cancellationToken)
    {
        LastRemovedDraftLines = removedLines.ToList();
        return Task.CompletedTask;
    }

    public Task PostDraftAsync(JournalEntry entry, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task PostDraftWithAutomaticSequenceAsync(
        JournalEntry entry, Action<long> onSequenceReserved, CancellationToken cancellationToken)
    {
        var next = Entries
            .Where(e => e.CompanyId == entry.CompanyId && e.VoucherTypeId == entry.VoucherTypeId && e.Id != entry.Id)
            .Select(e => e.SequenceNumber ?? 0)
            .DefaultIfEmpty(0)
            .Max() + 1;

        onSequenceReserved(next);
        return Task.CompletedTask;
    }

    public Task<bool> VoidDraftAsync(JournalEntry entry, CancellationToken cancellationToken) =>
        Task.FromResult(true);
}

internal sealed class FakeAccountingPeriodRepository : IAccountingPeriodRepository
{
    public Task AddAsync(AccountingPeriod period, CancellationToken cancellationToken)
    {
        Periods.Add(period);
        return Task.CompletedTask;
    }

    public List<AccountingPeriod> Periods { get; } = new();

    public Task<AccountingPeriod?> FindByIdAsync(long companyId, long id, CancellationToken cancellationToken) =>
        Task.FromResult(Periods.FirstOrDefault(p => p.CompanyId == companyId && p.Id == id));

    public Task<AccountingPeriod?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken) =>
        Task.FromResult(Periods.FirstOrDefault(p => p.CompanyId == companyId && p.PublicId == publicId));

    public Task UpdateAsync(AccountingPeriod period, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<AccountingPeriod> LockByIdAsync(long companyId, long id, CancellationToken cancellationToken) =>
        Task.FromResult(Periods.FirstOrDefault(p => p.CompanyId == companyId && p.Id == id)
            ?? throw new InvalidOperationException($"Accounting period {id} not found."));

    public Task<(IReadOnlyList<AccountingPeriod> Items, int TotalItems)> ListAsync(
        long companyId, PeriodStatus? status, int page, int pageSize, CancellationToken cancellationToken)
    {
        var filtered = Periods
            .Where(p => p.CompanyId == companyId && (status == null || p.Status == status.Value))
            .OrderBy(p => p.StartDate).ToList();
        var paged = filtered.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return Task.FromResult<(IReadOnlyList<AccountingPeriod>, int)>((paged, filtered.Count));
    }

    public Task<bool> HasClosedPeriodEndingOnOrAfterAsync(
        long companyId, DateOnly date, long exceptPeriodId, CancellationToken cancellationToken) =>
        Task.FromResult(Periods.Any(p => p.CompanyId == companyId && p.Id != exceptPeriodId
            && p.Status == PeriodStatus.Closed && p.EndDate >= date));

    public Task<IReadOnlyList<string>> ListOpenPeriodNamesStartingBeforeAsync(
        long companyId, DateOnly startDate, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>(Periods
            .Where(p => p.CompanyId == companyId && p.Status == PeriodStatus.Open && p.StartDate < startDate)
            .OrderBy(p => p.StartDate).Select(p => p.Name).ToList());

    public async Task<AccountingPeriod> CloseAsync(
        long companyId, long accountingPeriodId, Func<AccountingPeriod, CancellationToken, Task> closeAction, CancellationToken cancellationToken)
    {
        var period = Periods.FirstOrDefault(p => p.CompanyId == companyId && p.Id == accountingPeriodId)
            ?? throw new InvalidOperationException($"Accounting period {accountingPeriodId} not found.");
        await closeAction(period, cancellationToken);
        return period;
    }
}

internal sealed class FakeVoucherTypeRepository : IVoucherTypeRepository
{
    public List<VoucherType> VoucherTypes { get; } = new();
    public int DraftEntries { get; set; }
    public bool HasEntries { get; set; }

    public Task<VoucherType?> FindForUpdateAsync(long companyId, Guid publicId, CancellationToken cancellationToken) =>
        Task.FromResult(VoucherTypes.FirstOrDefault(v => v.CompanyId == companyId && v.PublicId == publicId));

    public Task SaveAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<int> CountDraftEntriesAsync(long companyId, long voucherTypeId, CancellationToken cancellationToken) =>
        Task.FromResult(DraftEntries);

    public Task<bool> HasEntriesAsync(long companyId, long voucherTypeId, CancellationToken cancellationToken) =>
        Task.FromResult(HasEntries);

    public Task AddAsync(VoucherType entity, CancellationToken cancellationToken)
    {
        VoucherTypes.Add(entity);
        return Task.CompletedTask;
    }

    public Task<VoucherType?> FindByIdAsync(long companyId, long id, CancellationToken cancellationToken) =>
        Task.FromResult(VoucherTypes.FirstOrDefault(v => v.CompanyId == companyId && v.Id == id));

    public Task<VoucherType?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken) =>
        Task.FromResult(VoucherTypes.FirstOrDefault(v => v.CompanyId == companyId && v.PublicId == publicId));

    public Task<(IReadOnlyList<VoucherType> Items, int TotalItems)> ListAsync(
        long companyId, bool? isActive, int page, int pageSize, CancellationToken cancellationToken)
    {
        var filtered = VoucherTypes
            .Where(v => v.CompanyId == companyId && (isActive == null || v.IsActive == isActive.Value))
            .OrderBy(v => v.Code).ToList();
        var paged = filtered.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return Task.FromResult<(IReadOnlyList<VoucherType>, int)>((paged, filtered.Count));
    }
}

internal sealed class FakeAccountRepository : IAccountRepository
{
    public List<Account> Accounts { get; } = new();
    public int DraftReferences { get; set; }
    public bool HasMovements { get; set; }

    public Task<Account?> FindForUpdateAsync(long companyId, Guid publicId, CancellationToken cancellationToken) =>
        Task.FromResult(Accounts.FirstOrDefault(a => a.CompanyId == companyId && a.PublicId == publicId));

    public Task SaveAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<int> CountActiveChildrenAsync(long companyId, long accountId, CancellationToken cancellationToken) =>
        Task.FromResult(Accounts.Count(a => a.CompanyId == companyId && a.ParentAccountId == accountId && a.IsActive));

    public Task<int> CountDraftReferencesAsync(long companyId, long accountId, CancellationToken cancellationToken) =>
        Task.FromResult(DraftReferences);

    public Task<bool> HasMovementsAsync(long companyId, long accountId, CancellationToken cancellationToken) =>
        Task.FromResult(HasMovements);

    public Task<IReadOnlyList<long>> ListAncestorIdsAsync(long companyId, long accountId, CancellationToken cancellationToken)
    {
        var ancestors = new List<long>();
        var current = Accounts.FirstOrDefault(a => a.CompanyId == companyId && a.Id == accountId);
        while (current?.ParentAccountId is { } parentId && !ancestors.Contains(parentId))
        {
            ancestors.Add(parentId);
            current = Accounts.FirstOrDefault(a => a.CompanyId == companyId && a.Id == parentId);
        }
        return Task.FromResult<IReadOnlyList<long>>(ancestors);
    }

    public Task AddAsync(Account account, CancellationToken cancellationToken)
    {
        Accounts.Add(account);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Account>> FindManyByIdAsync(long companyId, IReadOnlyCollection<long> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Account>>(
            Accounts.Where(a => a.CompanyId == companyId && ids.Contains(a.Id)).ToList());

    public Task<Account?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken) =>
        Task.FromResult(Accounts.FirstOrDefault(a => a.CompanyId == companyId && a.PublicId == publicId));

    public Task<IReadOnlyList<Account>> FindAllByCompanyAsync(long companyId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Account>>(Accounts.Where(a => a.CompanyId == companyId).ToList());

    private long _nextId = 1000;

    public Task<IReadOnlyList<Account>> AddMissingByCodeAsync(
        long companyId, IReadOnlyList<Account> accounts, Action<IReadOnlyList<Account>> onInserted,
        CancellationToken cancellationToken)
    {
        var existingCodes = Accounts.Where(a => a.CompanyId == companyId).Select(a => a.Code).ToHashSet();
        var missing = accounts.Where(a => !existingCodes.Contains(a.Code)).ToList();
        foreach (var account in missing)
            account.WithIds(_nextId++);
        Accounts.AddRange(missing);
        onInserted(missing);
        return Task.FromResult<IReadOnlyList<Account>>(missing);
    }

    public Task<IReadOnlyList<Account>> FindManyByPublicIdAsync(long companyId, IReadOnlyCollection<Guid> publicIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Account>>(
            Accounts.Where(a => a.CompanyId == companyId && publicIds.Contains(a.PublicId)).ToList());

    public Task<(IReadOnlyList<AccountListItem> Items, int TotalItems)> ListAsync(
        long companyId, long? parentAccountId, AccountNature? nature, AccountType? type, bool? isActive,
        string? searchPattern, int page, int pageSize, CancellationToken cancellationToken)
    {
        var filtered = Accounts
            .Where(a => a.CompanyId == companyId)
            .Where(a => parentAccountId == null || a.ParentAccountId == parentAccountId.Value)
            .Where(a => nature == null || a.Nature == nature.Value)
            .Where(a => type == null || a.Type == type.Value)
            .Where(a => isActive == null || a.IsActive == isActive.Value)
            .Where(a => FakeSearchPattern.Matches(searchPattern, a.Code, a.Name))
            .OrderBy(a => a.Code)
            .ToList();
        var paged = filtered.Skip((page - 1) * pageSize).Take(pageSize)
            .Select(a => new AccountListItem(
                a.PublicId, a.Code, a.Name, a.Nature, a.Type,
                Accounts.FirstOrDefault(p => p.Id == a.ParentAccountId)?.PublicId,
                a.AllowsPosting, a.RequiresCostCenter, a.RequiresParty, a.IsActive))
            .ToList();
        return Task.FromResult<(IReadOnlyList<AccountListItem>, int)>((paged, filtered.Count));
    }
}

internal sealed class FakeCostCenterRepository : ICostCenterRepository
{
    public List<CostCenter> CostCenters { get; } = new();
    public int DraftReferences { get; set; }

    public Task<CostCenter?> FindForUpdateAsync(long companyId, Guid publicId, CancellationToken cancellationToken) =>
        Task.FromResult(CostCenters.FirstOrDefault(x => x.CompanyId == companyId && x.PublicId == publicId));

    public Task SaveAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<int> CountDraftReferencesAsync(long companyId, long id, CancellationToken cancellationToken) =>
        Task.FromResult(DraftReferences);

    public Task AddAsync(CostCenter entity, CancellationToken cancellationToken)
    {
        CostCenters.Add(entity);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<CostCenter>> FindManyByIdAsync(long companyId, IReadOnlyCollection<long> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CostCenter>>(
            CostCenters.Where(c => c.CompanyId == companyId && ids.Contains(c.Id)).ToList());

    public Task<CostCenter?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken) =>
        Task.FromResult(CostCenters.FirstOrDefault(c => c.CompanyId == companyId && c.PublicId == publicId));

    public Task<IReadOnlyList<CostCenter>> FindManyByPublicIdAsync(long companyId, IReadOnlyCollection<Guid> publicIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CostCenter>>(
            CostCenters.Where(c => c.CompanyId == companyId && publicIds.Contains(c.PublicId)).ToList());

    public Task<(IReadOnlyList<CostCenter> Items, int TotalItems)> ListAsync(
        long companyId, bool? isActive, int page, int pageSize, CancellationToken cancellationToken)
    {
        var filtered = CostCenters
            .Where(c => c.CompanyId == companyId && (isActive == null || c.IsActive == isActive.Value))
            .OrderBy(c => c.Code).ToList();
        var paged = filtered.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return Task.FromResult<(IReadOnlyList<CostCenter>, int)>((paged, filtered.Count));
    }
}

internal sealed class FakePartyRepository : IPartyRepository
{
    public List<Party> Parties { get; } = new();
    public int DraftReferences { get; set; }

    public Task<Party?> FindForUpdateAsync(long companyId, Guid publicId, CancellationToken cancellationToken) =>
        Task.FromResult(Parties.FirstOrDefault(x => x.CompanyId == companyId && x.PublicId == publicId));

    public Task SaveAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<int> CountDraftReferencesAsync(long companyId, long id, CancellationToken cancellationToken) =>
        Task.FromResult(DraftReferences);

    public Task AddAsync(Party entity, CancellationToken cancellationToken)
    {
        // Espeja el índice único (empresa, código) de la BD y su traducción a
        // MasterDataCodeAlreadyExistsException en el repositorio real.
        if (Parties.Any(p => p.CompanyId == entity.CompanyId && p.Code == entity.Code))
            throw new MasterDataCodeAlreadyExistsException(MasterDataKind.Party, entity.Code);
        Parties.Add(entity);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Party>> FindManyByIdAsync(long companyId, IReadOnlyCollection<long> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Party>>(
            Parties.Where(p => p.CompanyId == companyId && ids.Contains(p.Id)).ToList());

    public Task<Party?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken) =>
        Task.FromResult(Parties.FirstOrDefault(p => p.CompanyId == companyId && p.PublicId == publicId));

    public Task<IReadOnlyList<Party>> FindManyByPublicIdAsync(long companyId, IReadOnlyCollection<Guid> publicIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Party>>(
            Parties.Where(p => p.CompanyId == companyId && publicIds.Contains(p.PublicId)).ToList());

    public Task<(IReadOnlyList<Party> Items, int TotalItems)> ListAsync(
        long companyId, bool? isActive, string? searchPattern, int page, int pageSize, CancellationToken cancellationToken)
    {
        var filtered = Parties
            .Where(p => p.CompanyId == companyId && (isActive == null || p.IsActive == isActive.Value))
            .Where(p => FakeSearchPattern.Matches(searchPattern, p.Code, p.Name))
            .OrderBy(p => p.Code).ToList();
        var paged = filtered.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return Task.FromResult<(IReadOnlyList<Party>, int)>((paged, filtered.Count));
    }
}

internal sealed class FakeCurrencyRepository : ICurrencyRepository
{
    public List<Currency> Currencies { get; } = new();

    public Task<Currency?> FindByCodeAsync(string code, CancellationToken cancellationToken) =>
        Task.FromResult(Currencies.FirstOrDefault(c => c.Code == CurrencyCodes.Normalize(code)));

    public Task<IReadOnlyList<Currency>> FindManyByCodeAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken)
    {
        var normalized = codes.Select(CurrencyCodes.Normalize).ToList();
        return Task.FromResult<IReadOnlyList<Currency>>(Currencies.Where(c => normalized.Contains(c.Code)).ToList());
    }

    public Task<IReadOnlyList<Currency>> FindManyByIdAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Currency>>(Currencies.Where(c => ids.Contains(c.Id)).ToList());

    public Task<(IReadOnlyList<Currency> Items, int TotalItems)> ListAsync(
        bool? isActive, int page, int pageSize, CancellationToken cancellationToken)
    {
        var filtered = Currencies.Where(c => isActive == null || c.IsActive == isActive.Value).OrderBy(c => c.Code).ToList();
        var paged = filtered.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return Task.FromResult<(IReadOnlyList<Currency>, int)>((paged, filtered.Count));
    }
}

internal sealed class FakeExchangeRateRepository : IExchangeRateRepository
{
    public List<ExchangeRateListItem> Rates { get; } = new();

    public Task<(IReadOnlyList<ExchangeRateListItem> Items, int TotalItems)> ListAsync(
        string? fromCurrencyCode, string? toCurrencyCode, DateOnly? effectiveDate, int page, int pageSize, CancellationToken cancellationToken)
    {
        var filtered = Rates
            .Where(r => fromCurrencyCode == null || r.FromCurrencyCode == CurrencyCodes.Normalize(fromCurrencyCode))
            .Where(r => toCurrencyCode == null || r.ToCurrencyCode == CurrencyCodes.Normalize(toCurrencyCode))
            .Where(r => effectiveDate == null || r.EffectiveDate == effectiveDate.Value)
            .OrderByDescending(r => r.EffectiveDate)
            .ToList();
        var paged = filtered.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return Task.FromResult<(IReadOnlyList<ExchangeRateListItem>, int)>((paged, filtered.Count));
    }
}

internal sealed class FakePeriodReopenRequestRepository : IPeriodReopenRequestRepository
{
    public List<PeriodReopenRequest> Requests { get; } = new();

    public Task AddAsync(PeriodReopenRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.CompletedTask;
    }

    public Task<PeriodReopenRequest?> FindByIdAsync(long companyId, long id, CancellationToken cancellationToken) =>
        Task.FromResult(Requests.FirstOrDefault(r => r.CompanyId == companyId && r.Id == id));

    public Task<PeriodReopenRequest?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken) =>
        Task.FromResult(Requests.FirstOrDefault(r => r.CompanyId == companyId && r.PublicId == publicId));

    public Task UpdateAsync(PeriodReopenRequest request, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task SaveResolutionAsync(Func<CancellationToken, Task>? beforeSave, CancellationToken cancellationToken) =>
        beforeSave?.Invoke(cancellationToken) ?? Task.CompletedTask;
}

internal sealed class FakeAuditTrailWriter : IAuditTrailWriter
{
    public List<(AuditOperation Operation, long CompanyId, string Actor, object AuditedEntity, string? Notes)> Records { get; } = new();

    public void Record(AuditOperation operation, long companyId, string actor, object auditedEntity, DateTimeOffset occurredAt, string? notes = null) =>
        Records.Add((operation, companyId, actor, auditedEntity, notes));
}

internal sealed class FakeAccountBalanceSnapshotRepository : IAccountBalanceSnapshotRepository
{
    public List<AccountBalanceSnapshot> Snapshots { get; } = new();
    public (decimal DebitTotal, decimal CreditTotal) NextSum { get; set; }
    public Dictionary<long, decimal> OpeningNets { get; } = new();
    public IReadOnlyList<TrialBalanceLine> TrialBalanceItems { get; set; } = [];
    public TrialBalanceTotals TrialBalanceTotals { get; set; } = new(0m, 0m, 0m, 0m);

    public Task<IReadOnlyDictionary<long, decimal>> GetOpeningNetsAsync(
        long companyId, long accountingPeriodId, IReadOnlyCollection<long> accountIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<long, decimal>>(
            OpeningNets.Where(n => accountIds.Contains(n.Key)).ToDictionary(n => n.Key, n => n.Value));

    public Task<AccountBalanceSnapshot?> FindByIdAsync(long companyId, long accountingPeriodId, long accountId, CancellationToken cancellationToken) =>
        Task.FromResult(Snapshots.FirstOrDefault(s => s.CompanyId == companyId && s.AccountingPeriodId == accountingPeriodId && s.AccountId == accountId));

    public Task<TrialBalanceTotals> GetTrialBalanceTotalsAsync(long companyId, long accountingPeriodId, CancellationToken cancellationToken) =>
        Task.FromResult(TrialBalanceTotals);

    public Task<(IReadOnlyList<TrialBalanceLine> Items, int TotalItems)> ListTrialBalanceAsync(
        long companyId, long accountingPeriodId, int page, int pageSize, CancellationToken cancellationToken) =>
        Task.FromResult<(IReadOnlyList<TrialBalanceLine>, int)>(
            (TrialBalanceItems.Skip((page - 1) * pageSize).Take(pageSize).ToList(), TrialBalanceItems.Count));

    public Task<AccountBalanceSnapshot> RecalculateAsync(
        long companyId, long accountingPeriodId, long accountId, Action<AccountBalanceSnapshot> onRecalculated, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var snapshot = Snapshots.FirstOrDefault(s => s.CompanyId == companyId && s.AccountingPeriodId == accountingPeriodId && s.AccountId == accountId);
        if (snapshot is null)
        {
            snapshot = AccountBalanceSnapshot.Create(companyId, accountingPeriodId, accountId, currencyId: 1, NextSum.DebitTotal, NextSum.CreditTotal, now);
            Snapshots.Add(snapshot);
        }
        else
        {
            snapshot.Recalculate(currencyId: 1, NextSum.DebitTotal, NextSum.CreditTotal, now);
        }
        onRecalculated(snapshot);
        return Task.FromResult(snapshot);
    }
}

internal sealed class FakeAuditTrailRepository : IAuditTrailRepository
{
    public List<AuditTrailListItem> Items { get; } = new();
    public int Calls { get; private set; }
    public (long CompanyId, long? JournalEntryId, AuditOperation? Operation, DateOnly? From, DateOnly? To)? LastCall { get; private set; }

    public Task<(IReadOnlyList<AuditTrailListItem> Items, int TotalItems)> ListAsync(
        long companyId, long? journalEntryId, AuditOperation? operation, DateOnly? from, DateOnly? to,
        int page, int pageSize, CancellationToken cancellationToken)
    {
        Calls++;
        LastCall = (companyId, journalEntryId, operation, from, to);
        IReadOnlyList<AuditTrailListItem> page1 = Items.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return Task.FromResult((page1, Items.Count));
    }
}

internal sealed class FakeOpeningBalanceRepository : IOpeningBalanceRepository
{
    public List<OpeningBalance> OpeningBalances { get; } = new();
    public bool HasPostedEntries { get; set; }

    public Task AddOpeningAsync(long companyId, long accountingPeriodId, IReadOnlyList<OpeningBalance> opening, CancellationToken cancellationToken)
    {
        if (HasPostedEntries)
            throw new OpeningAfterPostingException();
        if (OpeningBalances.Any(o => o.CompanyId == companyId && o.IsCurrent))
            throw new CompanyOpeningAlreadyLoadedException(companyId);
        OpeningBalances.AddRange(opening);
        return Task.CompletedTask;
    }

    public Task ReplaceOpeningAsync(long companyId, long accountingPeriodId, IReadOnlyList<OpeningBalance> opening, CancellationToken cancellationToken)
    {
        if (HasPostedEntries)
            throw new OpeningAfterPostingException();
        var current = OpeningBalances.Where(o => o.CompanyId == companyId && o.IsCurrent).ToList();
        if (current.Count == 0)
            throw new OpeningNotLoadedException();
        foreach (var superseded in current)
            superseded.MarkSuperseded();
        OpeningBalances.AddRange(opening);
        return Task.CompletedTask;
    }

    public Task<(IReadOnlyList<OpeningBalanceListItem> Items, int TotalItems)> ListByPeriodAsync(
        long companyId, long accountingPeriodId, int page, int pageSize, CancellationToken cancellationToken) =>
        Task.FromResult<(IReadOnlyList<OpeningBalanceListItem>, int)>((Array.Empty<OpeningBalanceListItem>(), 0));
}

internal sealed class FakeFiscalYearClosingRepository : IFiscalYearClosingRepository
{
    public FiscalYearState State { get; set; } = new([], new HashSet<long>(), false, []);
    public FiscalYearClosePlan? LastPlan { get; private set; }
    public (long CompanyId, int Year)? LastCall { get; private set; }

    public Task<FiscalYearClosePlan> CloseAsync(
        long companyId, int year, Func<FiscalYearState, FiscalYearClosePlan> plan, CancellationToken cancellationToken)
    {
        LastCall = (companyId, year);
        var result = plan(State);
        var sequence = 100L;
        foreach (var entry in result.Entries)
            result.OnSequenceReserved(entry, ++sequence);
        LastPlan = result;
        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<FiscalYearClosingListItem>> ListAsync(long companyId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FiscalYearClosingListItem>>([]);

    public HashSet<int> ClosedYears { get; } = new();

    public Task<int?> FindClosedYearAsync(long companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        Task.FromResult(ClosedYears.Where(y => y >= from.Year && y <= to.Year).Order().Select(y => (int?)y).FirstOrDefault());
}

internal sealed class FakeAccountLedgerRepository : IAccountLedgerRepository
{
    public AccountLedgerData NextData { get; set; } = new([], 0, 0m, 0m, 0m, 0m);
    public (long CompanyId, long AccountId, DateOnly? From, DateOnly? To, int Page, int PageSize)? LastCall { get; private set; }

    public Task<AccountLedgerData> GetAsync(
        long companyId, long accountId, DateOnly? from, DateOnly? to, int page, int pageSize,
        CancellationToken cancellationToken)
    {
        LastCall = (companyId, accountId, from, to, page, pageSize);
        return Task.FromResult(NextData);
    }
}

internal sealed class FakeDashboardRepository : IDashboardRepository
{
    public DashboardData NextData { get; set; } = new([], [], [], 0, 0, 0, 0, 0, 0, 0, [], []);
    public (long CompanyId, long UserId, DateOnly Today, DateTimeOffset NowUtc,
        DateTimeOffset DayStartUtc, DateTimeOffset DayEndUtc, DateOnly FlowFrom)? LastCall { get; private set; }

    public Task<DashboardData> GetAsync(
        long companyId, long userId, DateOnly today, DateTimeOffset nowUtc,
        DateTimeOffset dayStartUtc, DateTimeOffset dayEndUtc, DateOnly flowFrom,
        CancellationToken cancellationToken)
    {
        LastCall = (companyId, userId, today, nowUtc, dayStartUtc, dayEndUtc, flowFrom);
        return Task.FromResult(NextData);
    }
}

internal sealed class FakeGlobalSearchRepository : IGlobalSearchRepository
{
    public GlobalSearchData NextData { get; set; } = new([], [], [], []);
    public (long CompanyId, string Pattern, int LimitPerGroup)? LastCall { get; private set; }
    public int CallCount { get; private set; }

    public Task<GlobalSearchData> SearchAsync(
        long companyId, string pattern, int limitPerGroup, CancellationToken cancellationToken)
    {
        CallCount++;
        LastCall = (companyId, pattern, limitPerGroup);
        return Task.FromResult(NextData);
    }
}


internal sealed class FakePeriodCloseChecklistRepository : IPeriodCloseChecklistRepository
{
    public PeriodCloseChecklistData Data { get; set; } = new([], 0, 0, 0, 0, 0, 0);

    public Task<PeriodCloseChecklistData> GetAsync(
        long companyId, long accountingPeriodId, DateOnly startDate, DateOnly endDate, CancellationToken cancellationToken) =>
        Task.FromResult(Data);
}

/// <summary>Desescapa el patrón ILIKE (%texto% con \\% y \\_ literales) para filtrar los fakes en memoria.</summary>
internal static class FakeSearchPattern
{
    public static bool Matches(string? pattern, params string[] fields)
    {
        if (pattern is null)
            return true;
        var text = pattern.Trim('%').Replace("\\\\", "\u0001").Replace("\\%", "%").Replace("\\_", "_").Replace("\u0001", "\\");
        return fields.Any(f => f.Contains(text, StringComparison.OrdinalIgnoreCase));
    }
}
