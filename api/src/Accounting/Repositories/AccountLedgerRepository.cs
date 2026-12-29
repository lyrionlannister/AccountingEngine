using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Models;
using Accounting.Persistence;
using Accounting.Services;
using Microsoft.EntityFrameworkCore;

namespace Accounting.Repositories;

/// <summary>
/// Libro mayor de una cuenta. Se apoya en los índices existentes: líneas por cuenta
/// (<c>JournalEntryLineConfiguration</c>) y asientos por empresa/fecha/consecutivo
/// (<c>JournalEntryConfiguration</c>); no necesita migración. Solo líneas contabilizadas en la moneda base,
/// como los snapshots de la balanza, para que mayor y balance cuadren entre sí.
/// </summary>
public sealed class AccountLedgerRepository : IAccountLedgerRepository
{
    private readonly AppDbContext _context;

    public AccountLedgerRepository(AppDbContext context) => _context = context;

    public async Task<AccountLedgerData> GetAsync(
        long companyId, long accountId, DateOnly? from, DateOnly? to, int page, int pageSize,
        CancellationToken cancellationToken)
    {
        var baseCurrencyId = await BalanceSnapshotRefresher.BaseCurrencyIdAsync(_context, cancellationToken);

        var openingBalance = await OpeningBalanceNetAsync(companyId, accountId, baseCurrencyId, cancellationToken);
        if (from is not null && from.Value > DateOnly.MinValue)
            openingBalance += await MovementsNetAsync(companyId, accountId, baseCurrencyId, null, from.Value.AddDays(-1), cancellationToken);

        var movements = MovementsQuery(companyId, accountId, baseCurrencyId, from, to);
        var totalItems = await movements.CountAsync(cancellationToken);

        var totals = await movements
            .GroupBy(_ => 1)
            .Select(g => new { Debit = g.Sum(m => m.Debit), Credit = g.Sum(m => m.Credit) })
            .SingleOrDefaultAsync(cancellationToken);

        var ordered = movements
            .OrderBy(m => m.EntryDate)
            .ThenBy(m => m.SequenceNumber)
            .ThenBy(m => m.JournalEntryId)
            .ThenBy(m => m.LineNumber);

        var offset = (page - 1) * pageSize;
        // El acumulado de la página parte del saldo inicial más todo lo que va antes en el rango: paginar no
        // reinicia el saldo. La suma corre sobre la subconsulta ordenada, sin traer los movimientos previos.
        var balanceBeforePage = offset == 0
            ? 0m
            : await ordered.Take(offset).Select(m => (decimal?)(m.Debit - m.Credit)).SumAsync(cancellationToken) ?? 0m;

        var rows = await ordered.Skip(offset).Take(pageSize).ToListAsync(cancellationToken);
        var items = rows.Select(r => new AccountLedgerMovement(
            r.JournalEntryPublicId, r.LineNumber, r.EntryDate, r.SequenceNumber, r.VoucherTypeCode,
            r.PartyPublicId, r.PartyCode, r.PartyName, r.Description, r.Debit, r.Credit)).ToList();

        return new AccountLedgerData(
            items, totalItems, openingBalance, balanceBeforePage, totals?.Debit ?? 0m, totals?.Credit ?? 0m);
    }

    /// <summary>Apertura vigente de la cuenta en moneda base, neta (débito − crédito); cero si no hay.</summary>
    private async Task<decimal> OpeningBalanceNetAsync(
        long companyId, long accountId, long baseCurrencyId, CancellationToken cancellationToken) =>
        await _context.OpeningBalances.AsNoTracking()
            .Where(o => o.CompanyId == companyId && o.AccountId == accountId && o.IsCurrent && o.CurrencyId == baseCurrencyId)
            .Select(o => (decimal?)(o.DebitAmount - o.CreditAmount))
            .SumAsync(cancellationToken) ?? 0m;

    /// <summary>Neto de los movimientos contabilizados de la cuenta hasta una fecha (para el arrastre previo al rango).</summary>
    private async Task<decimal> MovementsNetAsync(
        long companyId, long accountId, long baseCurrencyId, DateOnly? from, DateOnly? to,
        CancellationToken cancellationToken) =>
        await MovementsQuery(companyId, accountId, baseCurrencyId, from, to)
            .Select(m => (decimal?)(m.Debit - m.Credit))
            .SumAsync(cancellationToken) ?? 0m;

    private IQueryable<LedgerRow> MovementsQuery(
        long companyId, long accountId, long baseCurrencyId, DateOnly? from, DateOnly? to)
    {
        var entries = _context.JournalEntries.AsNoTracking()
            .Where(e => e.CompanyId == companyId && e.Status == JournalEntryStatus.Posted);
        if (from is not null)
            entries = entries.Where(e => e.EntryDate >= from.Value);
        if (to is not null)
            entries = entries.Where(e => e.EntryDate <= to.Value);

        return
            from entry in entries
            join line in _context.Set<JournalEntryLine>().AsNoTracking()
                    .Where(l => l.AccountId == accountId && l.CurrencyId == baseCurrencyId)
                on entry.Id equals line.JournalEntryId
            join voucherType in _context.VoucherTypes.AsNoTracking().Where(v => v.CompanyId == companyId)
                on entry.VoucherTypeId equals voucherType.Id
            join party in _context.Parties.AsNoTracking().Where(p => p.CompanyId == companyId)
                on line.PartyId equals party.Id into parties
            from party in parties.DefaultIfEmpty()
            select new LedgerRow
            {
                JournalEntryId = entry.Id,
                JournalEntryPublicId = entry.PublicId,
                EntryDate = entry.EntryDate,
                SequenceNumber = entry.SequenceNumber,
                VoucherTypeCode = voucherType.Code,
                PartyPublicId = party != null ? party.PublicId : null,
                PartyCode = party != null ? party.Code : null,
                PartyName = party != null ? party.Name : null,
                // La descripción de la línea manda; si no trae, la del comprobante.
                Description = line.Description ?? entry.Description,
                Debit = line.DebitAmount,
                Credit = line.CreditAmount,
                LineNumber = line.LineNumber
            };
    }

    private sealed class LedgerRow
    {
        public long JournalEntryId { get; init; }
        public Guid JournalEntryPublicId { get; init; }
        public DateOnly EntryDate { get; init; }
        public long? SequenceNumber { get; init; }
        public string VoucherTypeCode { get; init; } = string.Empty;
        public Guid? PartyPublicId { get; init; }
        public string? PartyCode { get; init; }
        public string? PartyName { get; init; }
        public string Description { get; init; } = string.Empty;
        public decimal Debit { get; init; }
        public decimal Credit { get; init; }
        public int LineNumber { get; init; }
    }
}
