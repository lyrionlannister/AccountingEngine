using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Domain.Invoicing;
using Accounting.Domain.Notifications;
using Accounting.Models;
using Accounting.Persistence;
using Accounting.Services;
using Microsoft.EntityFrameworkCore;

namespace Accounting.Repositories;

/// <summary>
/// Agregador del panel del día. Todo se resuelve con consultas agregadas acotadas sobre la empresa activa
/// (y el usuario, en recordatorios y avisos): un número fijo de consultas, sin N+1 y sin traer movimientos
/// para sumar en memoria. Saldos y flujo se agrupan por código de cuenta en SQL —a lo sumo una fila por
/// código, y en el flujo una por código y día dentro de seis meses— y el servicio clasifica cada código en
/// su grupo según el país. Solo movimientos contabilizados en moneda base, como la balanza y el libro mayor,
/// para que el panel cuadre con ellos. Se apoya en los índices existentes por empresa (asientos por
/// empresa/fecha y empresa/período/estado, recordatorios por empresa/dueño/estado/vencimiento); no necesita
/// migración.
/// </summary>
public sealed class DashboardRepository : IDashboardRepository
{
    private const int UpcomingRemindersLimit = 5;
    private const int NoticesLimit = 5;

    private readonly AppDbContext _context;

    public DashboardRepository(AppDbContext context) => _context = context;

    public async Task<DashboardData> GetAsync(
        long companyId, long userId, DateOnly today, DateTimeOffset nowUtc,
        DateTimeOffset dayStartUtc, DateTimeOffset dayEndUtc, DateOnly flowFrom,
        CancellationToken cancellationToken)
    {
        var baseCurrencyId = await BalanceSnapshotRefresher.BaseCurrencyIdAsync(_context, cancellationToken);

        var openPeriods = await _context.AccountingPeriods.AsNoTracking()
            .Where(p => p.CompanyId == companyId && p.Status == PeriodStatus.Open)
            .OrderBy(p => p.StartDate)
            .Select(p => new DashboardPeriodRow(p.PublicId, p.Name, p.StartDate, p.EndDate))
            .ToListAsync(cancellationToken);

        var balancesByCode = await BalancesByCodeAsync(companyId, baseCurrencyId, today, cancellationToken);
        var flowByCodeMonth = await FlowByCodeMonthAsync(companyId, baseCurrencyId, flowFrom, today, cancellationToken);

        var draftEntries = await _context.JournalEntries.AsNoTracking()
            .CountAsync(e => e.CompanyId == companyId && e.Status == JournalEntryStatus.Draft, cancellationToken);

        var rejectedInvoices = await _context.FiscalDocuments.AsNoTracking()
            .CountAsync(d => d.CompanyId == companyId && d.Status == FiscalDocumentStatus.Rejected, cancellationToken);
        var draftInvoices = await _context.FiscalDocuments.AsNoTracking()
            .CountAsync(d => d.CompanyId == companyId && d.Status == FiscalDocumentStatus.Draft, cancellationToken);

        var pendingReopenRequests = await _context.PeriodReopenRequests.AsNoTracking()
            .CountAsync(r => r.CompanyId == companyId && r.Status == PeriodReopenRequestStatus.Pending, cancellationToken);

        // Recordatorios abiertos visibles para quien consulta: dueño o asignado, nunca los personales ajenos.
        var openReminders = _context.Reminders.AsNoTracking()
            .Where(r => r.CompanyId == companyId
                        && (r.OwnerUserId == userId || r.AssignedUserId == userId)
                        && (r.Status == ReminderStatus.Scheduled
                            || r.Status == ReminderStatus.Snoozed
                            || r.Status == ReminderStatus.Notified));
        var overdueReminders = await openReminders
            .CountAsync(r => r.DueAtUtc < dayStartUtc, cancellationToken);
        var dueTodayReminders = await openReminders
            .CountAsync(r => r.DueAtUtc >= dayStartUtc && r.DueAtUtc < dayEndUtc, cancellationToken);
        var upcomingReminders = await openReminders
            .Where(r => r.DueAtUtc >= nowUtc)
            .OrderBy(r => r.DueAtUtc)
            .Take(UpcomingRemindersLimit)
            .Select(r => new DashboardReminderRow(r.PublicId, r.Title, r.DueAtUtc, r.Urgent))
            .ToListAsync(cancellationToken);

        var unreadNotifications = await _context.UserNotifications.AsNoTracking()
            .CountAsync(n => n.CompanyId == companyId && n.UserId == userId && !n.IsRead, cancellationToken);
        var notices = await _context.UserNotifications.AsNoTracking()
            .Where(n => n.CompanyId == companyId && n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt)
            .Take(NoticesLimit)
            .Select(n => new DashboardNoticeRow(
                n.PublicId, n.Kind.ToString(), n.Title, n.Body, n.Link, n.IsRead, n.CreatedAt))
            .ToListAsync(cancellationToken);

        return new DashboardData(
            openPeriods, balancesByCode, flowByCodeMonth,
            draftEntries, rejectedInvoices, draftInvoices, pendingReopenRequests,
            overdueReminders, dueTodayReminders, unreadNotifications,
            upcomingReminders, notices);
    }

    /// <summary>
    /// Saldo neto por código hasta hoy: movimientos contabilizados más apertura vigente, agrupados en SQL.
    /// Los códigos sin movimiento ni apertura no aparecen (saldo cero).
    /// </summary>
    private async Task<IReadOnlyList<DashboardCodeBalance>> BalancesByCodeAsync(
        long companyId, long baseCurrencyId, DateOnly today, CancellationToken cancellationToken)
    {
        var movements = await PostedLines(companyId, baseCurrencyId)
            .Where(l => l.EntryDate <= today)
            .GroupBy(l => new { l.Code, l.Type })
            .Select(g => new { g.Key.Code, g.Key.Type, Net = g.Sum(l => l.Debit - l.Credit) })
            .ToListAsync(cancellationToken);

        var opening = await (
            from balance in _context.OpeningBalances.AsNoTracking()
                .Where(o => o.CompanyId == companyId && o.IsCurrent && o.CurrencyId == baseCurrencyId)
            join account in _context.Accounts.AsNoTracking().Where(a => a.CompanyId == companyId)
                on balance.AccountId equals account.Id
            select new { account.Code, account.Type, Net = balance.DebitAmount - balance.CreditAmount })
            .GroupBy(o => new { o.Code, o.Type })
            .Select(g => new { g.Key.Code, g.Key.Type, Net = g.Sum(o => o.Net) })
            .ToListAsync(cancellationToken);

        return movements.Concat(opening)
            .GroupBy(b => (b.Code, b.Type))
            .Select(g => new DashboardCodeBalance(g.Key.Code, g.Key.Type, g.Sum(b => b.Net)))
            .ToList();
    }

    /// <summary>
    /// Flujo por código y mes de la ventana de la serie. Se agrupa por día en SQL (una fila por código y día
    /// con movimiento, acotado por la ventana de seis meses) y se suma al mes aquí, sin depender de que el
    /// proveedor traduzca el año/mes de una fecha.
    /// </summary>
    private async Task<IReadOnlyList<DashboardCodeMonthFlow>> FlowByCodeMonthAsync(
        long companyId, long baseCurrencyId, DateOnly flowFrom, DateOnly today, CancellationToken cancellationToken)
    {
        var byDay = await PostedLines(companyId, baseCurrencyId)
            .Where(l => l.EntryDate >= flowFrom && l.EntryDate <= today)
            .GroupBy(l => new { l.EntryDate, l.Code, l.Type })
            .Select(g => new
            {
                g.Key.EntryDate,
                g.Key.Code,
                g.Key.Type,
                Debit = g.Sum(l => l.Debit),
                Credit = g.Sum(l => l.Credit)
            })
            .ToListAsync(cancellationToken);

        return byDay
            .GroupBy(d => (d.EntryDate.Year, d.EntryDate.Month, d.Code, d.Type))
            .Select(g => new DashboardCodeMonthFlow(
                g.Key.Year, g.Key.Month, g.Key.Code, g.Key.Type, g.Sum(d => d.Debit), g.Sum(d => d.Credit)))
            .ToList();
    }

    /// <summary>Líneas contabilizadas de la empresa en moneda base, con el código y tipo de su cuenta.</summary>
    private IQueryable<PostedLine> PostedLines(long companyId, long baseCurrencyId) =>
        from entry in _context.JournalEntries.AsNoTracking()
            .Where(e => e.CompanyId == companyId && e.Status == JournalEntryStatus.Posted)
        join line in _context.Set<JournalEntryLine>().AsNoTracking()
                .Where(l => l.CurrencyId == baseCurrencyId)
            on entry.Id equals line.JournalEntryId
        join account in _context.Accounts.AsNoTracking().Where(a => a.CompanyId == companyId)
            on line.AccountId equals account.Id
        select new PostedLine
        {
            EntryDate = entry.EntryDate,
            Code = account.Code,
            Type = account.Type,
            Debit = line.DebitAmount,
            Credit = line.CreditAmount
        };

    private sealed class PostedLine
    {
        public DateOnly EntryDate { get; init; }
        public string Code { get; init; } = string.Empty;
        public AccountType Type { get; init; }
        public decimal Debit { get; init; }
        public decimal Credit { get; init; }
    }
}
