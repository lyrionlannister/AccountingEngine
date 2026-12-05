using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Models;
using Accounting.Persistence;
using Accounting.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Accounting.Repositories;

public sealed class JournalEntryRepository : IJournalEntryRepository
{
    private readonly AppDbContext _context;

    public JournalEntryRepository(AppDbContext context) => _context = context;

    public Task<JournalEntry?> FindByIdAsync(long companyId, long id, CancellationToken cancellationToken) =>
        _context.JournalEntries
            .Include(e => e.Lines)
            .FirstOrDefaultAsync(e => e.CompanyId == companyId && e.Id == id, cancellationToken);

    public Task<JournalEntry?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken) =>
        _context.JournalEntries
            .Include(e => e.Lines)
            .FirstOrDefaultAsync(e => e.CompanyId == companyId && e.PublicId == publicId, cancellationToken);

    public Task<JournalEntry?> FindBySourceAsync(long companyId, string? sourceModule, string sourceReference, CancellationToken cancellationToken) =>
        _context.JournalEntries
            .Include(e => e.Lines)
            .FirstOrDefaultAsync(e => e.CompanyId == companyId && e.SourceModule == sourceModule && e.SourceReference == sourceReference, cancellationToken);

    public async Task<(IReadOnlyList<JournalEntryListItem> Items, int TotalItems)> ListAsync(
        long companyId, long? periodId, long? voucherTypeId, JournalEntryStatus? status, DateOnly? from, DateOnly? to,
        long? accountId, string? q, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = _context.JournalEntries.AsNoTracking().Where(e => e.CompanyId == companyId);

        if (periodId is not null)
            query = query.Where(e => e.AccountingPeriodId == periodId.Value);
        if (voucherTypeId is not null)
            query = query.Where(e => e.VoucherTypeId == voucherTypeId.Value);
        if (status is not null)
            query = query.Where(e => e.Status == status.Value);
        if (from is not null)
            query = query.Where(e => e.EntryDate >= from.Value);
        if (to is not null)
            query = query.Where(e => e.EntryDate <= to.Value);
        if (accountId is not null)
            query = query.Where(e => e.Lines.Any(l => l.AccountId == accountId.Value));
        if (!string.IsNullOrWhiteSpace(q))
            query = query.Where(e => e.Description.Contains(q) || (e.SourceReference != null && e.SourceReference.Contains(q)));

        var joined = query.Join(_context.VoucherTypes.AsNoTracking(), e => e.VoucherTypeId, v => v.Id, (e, v) => new { e, v.Code });

        var totalItems = await joined.CountAsync(cancellationToken);
        var items = await joined
            .OrderByDescending(x => x.e.EntryDate).ThenByDescending(x => x.e.SequenceNumber)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new JournalEntryListItem(
                x.e.PublicId, x.Code, x.e.EntryDate, x.e.SequenceNumber, x.e.Status,
                x.e.Description, x.e.SourceModule, x.e.SourceReference))
            .ToListAsync(cancellationToken);

        return (items, totalItems);
    }

    public Task<bool> HasDraftEntriesAsync(long companyId, long accountingPeriodId, CancellationToken cancellationToken) =>
        _context.JournalEntries.AnyAsync(
            e => e.CompanyId == companyId && e.AccountingPeriodId == accountingPeriodId && e.Status == JournalEntryStatus.Draft,
            cancellationToken);

    public async Task AddAsync(JournalEntry entry, CancellationToken cancellationToken)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        await LockAndRequirePeriodOpenAsync(entry.CompanyId, entry.AccountingPeriodId, cancellationToken);

        _context.JournalEntries.Add(entry);
        await SaveChangesTranslatingConflictsAsync(entry, cancellationToken);
        await RefreshBalancesAsync(entry, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task AddWithAutomaticSequenceAsync(JournalEntry entry, Action<long> onSequenceReserved, CancellationToken cancellationToken)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        await LockAndRequirePeriodOpenAsync(entry.CompanyId, entry.AccountingPeriodId, cancellationToken);

        await _context.VoucherTypes
            .FromSqlInterpolated($"SELECT * FROM tipos_comprobante WHERE id = {entry.VoucherTypeId} AND empresa_id = {entry.CompanyId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

        var maxSequence = await _context.JournalEntries
            .Where(e => e.CompanyId == entry.CompanyId && e.VoucherTypeId == entry.VoucherTypeId)
            .Select(e => e.SequenceNumber)
            .MaxAsync(cancellationToken);

        onSequenceReserved((maxSequence ?? 0) + 1);

        _context.JournalEntries.Add(entry);
        await SaveChangesTranslatingConflictsAsync(entry, cancellationToken);
        await RefreshBalancesAsync(entry, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    // Los saldos de las cuentas tocadas se recalculan en la misma transacción del asiento, con el período ya
    // bloqueado: la balanza nunca queda atrás de los movimientos contabilizados (§5.7). No se audita aparte: el
    // asiento ya quedó auditado.
    private async Task RefreshBalancesAsync(JournalEntry entry, CancellationToken cancellationToken)
    {
        if (entry.Status != JournalEntryStatus.Posted)
            return;

        var accountIds = entry.Lines.Select(l => l.AccountId).Distinct().ToList();
        await BalanceSnapshotRefresher.RefreshAsync(
            _context, entry.CompanyId, entry.AccountingPeriodId, accountIds, DateTimeOffset.UtcNow, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
    }

    private async Task SaveChangesTranslatingConflictsAsync(JournalEntry entry, CancellationToken cancellationToken)
    {
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "ix_asientos_contables_idempotencia_origen"
        })
        {
            throw new JournalEntryIdempotencyConflictException(entry.SourceModule, entry.SourceReference!);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "ix_asientos_contables_empresa_comprobante_secuencia"
        })
        {
            throw new JournalEntrySequenceConflictException(entry.CompanyId, entry.VoucherTypeId, entry.SequenceNumber!.Value);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "ix_asientos_contables_reversion_unica"
        })
        {
            throw new JournalEntryAlreadyReversedException(entry.ReversalOfEntryId!.Value);
        }
    }

    private async Task LockAndRequirePeriodOpenAsync(long companyId, long accountingPeriodId, CancellationToken cancellationToken)
    {
        var period = await _context.AccountingPeriods
            .FromSqlInterpolated($"SELECT * FROM periodos_contables WHERE id = {accountingPeriodId} AND empresa_id = {companyId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException($"Accounting period {accountingPeriodId} not found.");

        if (period.Status != PeriodStatus.Open)
            throw new AccountingPeriodClosedException(accountingPeriodId);
    }
}
