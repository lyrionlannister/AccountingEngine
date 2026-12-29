using Accounting.DTOs;
using Accounting.Models;
using Shared;

namespace Accounting.Services;

/// <summary>
/// Panel del día: lectura para cualquier rol de la empresa (Admin, Accountant y Viewer). Compone en una sola
/// respuesta el período abierto actual, los saldos héroe, las tareas derivadas de pendientes reales, los
/// recordatorios próximos y avisos del usuario, y la serie de ingresos contra gastos de seis meses.
///
/// «Hoy» y el mes en curso se leen en la zona horaria del país de la empresa (Colombia: America/Bogota), no en
/// UTC: a las 8 p. m. en Bogotá el panel sigue siendo el de ese día aunque en UTC ya sea mañana. Qué cuentas
/// forman cada saldo héroe lo fija <see cref="DashboardAccountGroups"/> (PUC en Colombia). Las tareas no se
/// guardan: se derivan en cada consulta de los conteos del repositorio, así nunca quedan desactualizadas.
/// </summary>
public sealed class DashboardTodayQueryService(
    IDashboardRepository dashboard, ICurrentCompanyContext currentCompany, TimeProvider timeProvider)
{
    /// <summary>Meses de la serie ingresos/gastos, incluido el actual.</summary>
    public const int SeriesMonths = 6;

    /// <summary>Días antes del fin del período en que el cierre ya aparece como tarea.</summary>
    public const int ClosingSoonDays = 5;

    public async Task<DashboardTodayDto> GetAsync(long companyId, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin", "Accountant", "Viewer");

        var timeZone = TimeZoneForCountry(currentCompany.CountryCode);
        var nowUtc = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(nowUtc, timeZone).DateTime);
        var dayStartUtc = StartOfDayUtc(today, timeZone);
        var dayEndUtc = StartOfDayUtc(today.AddDays(1), timeZone);
        var flowFrom = new DateOnly(today.Year, today.Month, 1).AddMonths(-(SeriesMonths - 1));

        var data = await dashboard.GetAsync(
            companyId, currentCompany.UserId, today, nowUtc, dayStartUtc, dayEndUtc, flowFrom, cancellationToken);

        var groups = DashboardAccountGroups.ForCountry(currentCompany.CountryCode);
        var monthlyFlow = MonthlyFlow(data.FlowByCodeMonth, groups, flowFrom);
        var currentMonth = monthlyFlow[^1];

        var balances = new DashboardHeroBalancesDto(
            CashAndBanks: NetDebit(data.BalancesByCode, groups.CashAndBanks),
            AccountsReceivable: NetDebit(data.BalancesByCode, groups.AccountsReceivable),
            // Por pagar se lee positivo cuando se debe: es el saldo acreedor del grupo.
            AccountsPayable: -NetDebit(data.BalancesByCode, groups.AccountsPayable),
            RevenueThisMonth: currentMonth.Revenue,
            ExpensesThisMonth: currentMonth.Expenses,
            ResultThisMonth: currentMonth.Revenue - currentMonth.Expenses);

        var currentPeriod = CurrentPeriod(data.OpenPeriods, today);

        return new DashboardTodayDto(
            today,
            currentCompany.BaseCurrencyCode,
            currentPeriod is null
                ? null
                : new DashboardPeriodDto(
                    currentPeriod.PublicId, currentPeriod.Name, currentPeriod.StartDate, currentPeriod.EndDate,
                    currentPeriod.EndDate.DayNumber - today.DayNumber),
            balances,
            Tasks(data, currentPeriod, today),
            data.UpcomingReminders
                .Select(r => new DashboardReminderDto(r.PublicId, r.Title, r.DueAtUtc, r.Urgent))
                .ToList(),
            data.Notices
                .Select(n => new DashboardNoticeDto(n.PublicId, n.Kind, n.Title, n.Body, n.Link, n.IsRead, n.CreatedAt))
                .ToList(),
            data.UnreadNotifications,
            monthlyFlow);
    }

    private static decimal NetDebit(IReadOnlyList<DashboardCodeBalance> balances, DashboardAccountGroup group) =>
        balances.Where(b => group.Contains(b.Code, b.Type)).Sum(b => b.NetDebit);

    /// <summary>
    /// Serie de seis meses calendario terminando en el mes de hoy, con los meses sin movimiento en cero.
    /// Ingresos = crédito − débito de su grupo; gastos = débito − crédito del suyo, cada uno con su signo
    /// natural para que la gráfica compare magnitudes.
    /// </summary>
    private static IReadOnlyList<DashboardMonthFlowDto> MonthlyFlow(
        IReadOnlyList<DashboardCodeMonthFlow> flow, DashboardAccountGroups groups, DateOnly flowFrom)
    {
        var months = new List<DashboardMonthFlowDto>(SeriesMonths);
        for (var i = 0; i < SeriesMonths; i++)
        {
            var month = flowFrom.AddMonths(i);
            var rows = flow.Where(f => f.Year == month.Year && f.Month == month.Month).ToList();
            var revenue = rows.Where(f => groups.Revenue.Contains(f.Code, f.Type)).Sum(f => f.Credit - f.Debit);
            var expenses = rows.Where(f => groups.Expenses.Contains(f.Code, f.Type)).Sum(f => f.Debit - f.Credit);
            months.Add(new DashboardMonthFlowDto(month.Year, month.Month, revenue, expenses));
        }
        return months;
    }

    /// <summary>
    /// Período abierto actual: el que contiene hoy; si ninguno lo contiene, el abierto ya vencido más reciente
    /// (es el que toca cerrar); si todos empiezan en el futuro, el primero que empieza.
    /// </summary>
    private static DashboardPeriodRow? CurrentPeriod(IReadOnlyList<DashboardPeriodRow> openPeriods, DateOnly today) =>
        openPeriods.FirstOrDefault(p => p.StartDate <= today && today <= p.EndDate)
        ?? openPeriods.Where(p => p.EndDate < today).MaxBy(p => p.EndDate)
        ?? openPeriods.MinBy(p => p.StartDate);

    /// <summary>
    /// Tareas derivadas, de mayor a menor urgencia. Solo entra lo que de verdad está pendiente: sin pendientes
    /// la lista va vacía y el panel lo dice, en vez de inventar trabajo.
    /// </summary>
    private static IReadOnlyList<DashboardTaskDto> Tasks(
        DashboardData data, DashboardPeriodRow? currentPeriod, DateOnly today)
    {
        var tasks = new List<DashboardTaskDto>();

        if (data.RejectedInvoices > 0)
            tasks.Add(new DashboardTaskDto(
                "rejected-invoices", "Facturas rechazadas",
                "El proveedor las rechazó: corrige el motivo y vuelve a emitirlas.",
                data.RejectedInvoices, "high", "/facturacion"));

        if (currentPeriod is null)
            tasks.Add(new DashboardTaskDto(
                "no-open-period", "Sin período abierto",
                "Crea un período contable para poder registrar comprobantes.",
                1, "high", "/periodos"));
        else if (currentPeriod.EndDate < today)
            tasks.Add(new DashboardTaskDto(
                "period-overdue-close", $"Cerrar {currentPeriod.Name}",
                "El período ya terminó y sigue abierto.",
                1, "high", "/periodos"));

        if (data.OverdueReminders > 0)
            tasks.Add(new DashboardTaskDto(
                "overdue-reminders", "Recordatorios vencidos",
                "Pasaron de su fecha y siguen abiertos.",
                data.OverdueReminders, "high", "/recordatorios"));

        if (data.DraftEntries > 0)
            tasks.Add(new DashboardTaskDto(
                "draft-entries", "Comprobantes en borrador",
                "Están guardados sin contabilizar: revísalos y contabilízalos o descártalos.",
                data.DraftEntries, "medium", "/polizas"));

        if (data.DraftInvoices > 0)
            tasks.Add(new DashboardTaskDto(
                "draft-invoices", "Facturas en borrador",
                "Están creadas sin emitir.",
                data.DraftInvoices, "medium", "/facturacion"));

        if (currentPeriod is not null && currentPeriod.EndDate >= today
            && currentPeriod.EndDate.DayNumber - today.DayNumber <= ClosingSoonDays)
            tasks.Add(new DashboardTaskDto(
                "period-closing-soon", $"Cerrar {currentPeriod.Name}",
                currentPeriod.EndDate == today
                    ? "El período termina hoy."
                    : $"El período termina en {currentPeriod.EndDate.DayNumber - today.DayNumber} días.",
                1, "medium", "/periodos"));

        if (data.PendingReopenRequests > 0)
            tasks.Add(new DashboardTaskDto(
                "pending-reopen-requests", "Reaperturas por resolver",
                "Hay solicitudes de reapertura de período esperando decisión.",
                data.PendingReopenRequests, "medium", "/periodos"));

        if (data.DueTodayReminders > 0)
            tasks.Add(new DashboardTaskDto(
                "due-today-reminders", "Recordatorios de hoy",
                "Vencen hoy en tu zona horaria.",
                data.DueTodayReminders, "medium", "/recordatorios"));

        if (data.UnreadNotifications > 0)
            tasks.Add(new DashboardTaskDto(
                "unread-notifications", "Avisos sin leer",
                "Notificaciones nuevas de la empresa para ti.",
                data.UnreadNotifications, "low", "/recordatorios"));

        return tasks;
    }

    private static TimeZoneInfo TimeZoneForCountry(string countryCode) => countryCode switch
    {
        "CO" => TimeZoneInfo.FindSystemTimeZoneById("America/Bogota"),
        "MX" => TimeZoneInfo.FindSystemTimeZoneById("America/Mexico_City"),
        _ => TimeZoneInfo.Utc
    };

    private static DateTimeOffset StartOfDayUtc(DateOnly date, TimeZoneInfo timeZone)
    {
        var local = DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, timeZone), TimeSpan.Zero);
    }
}
