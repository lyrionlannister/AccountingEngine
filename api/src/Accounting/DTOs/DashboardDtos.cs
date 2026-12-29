namespace Accounting.DTOs;

/// <summary>
/// Período abierto actual del panel. <see cref="DaysToClose"/> es negativo cuando el período ya venció y
/// sigue abierto (pendiente de cierre); cero el día en que termina.
/// </summary>
public sealed record DashboardPeriodDto(
    Guid PublicId, string Name, DateOnly StartDate, DateOnly EndDate, int DaysToClose);

/// <summary>
/// Saldos héroe del panel, en la moneda base de la empresa. Disponible y por cobrar son saldos deudores
/// (débito − crédito, apertura incluida, hasta hoy); por pagar se expresa positivo cuando se debe
/// (crédito − débito). Ingresos y gastos son el flujo del mes calendario en curso, con su signo natural:
/// ingresos = crédito − débito de la clase de ingresos, gastos = débito − crédito de gastos y costos.
/// Qué cuentas entran en cada grupo lo fija la parametrización por país (PUC en Colombia).
/// </summary>
public sealed record DashboardHeroBalancesDto(
    decimal CashAndBanks,
    decimal AccountsReceivable,
    decimal AccountsPayable,
    decimal RevenueThisMonth,
    decimal ExpensesThisMonth,
    decimal ResultThisMonth);

/// <summary>
/// Tarea derivada de datos reales de la empresa (no un recordatorio creado a mano): qué hay pendiente, cuántos
/// son, qué tan urgente y a qué pantalla se va a resolverla. Solo aparecen las tareas con pendientes; una
/// empresa al día devuelve la lista vacía. <see cref="Severity"/> es high, medium o low.
/// </summary>
public sealed record DashboardTaskDto(
    string Kind, string Title, string Detail, int Count, string Severity, string Link);

/// <summary>Recordatorio próximo del usuario (dueño o asignado) dentro de la empresa activa.</summary>
public sealed record DashboardReminderDto(Guid PublicId, string Title, DateTimeOffset DueAtUtc, bool Urgent);

/// <summary>Aviso reciente del usuario en la empresa activa; <see cref="Link"/> es la ruta interna si la trae.</summary>
public sealed record DashboardNoticeDto(
    Guid PublicId, string Kind, string Title, string? Body, string? Link, bool IsRead, DateTimeOffset CreatedAt);

/// <summary>Ingresos contra gastos de un mes calendario, para la gráfica del panel. Mes sin movimientos: ceros.</summary>
public sealed record DashboardMonthFlowDto(int Year, int Month, decimal Revenue, decimal Expenses);

/// <summary>
/// Panel del día de una empresa en una sola respuesta: período abierto actual (o null si no hay ninguno
/// abierto), saldos héroe, tareas derivadas, recordatorios próximos, avisos recientes y la serie de ingresos
/// contra gastos de los últimos seis meses calendario incluido el actual. <see cref="Date"/> es hoy en la zona
/// horaria del país de la empresa. Todo sale de la empresa activa; recordatorios y avisos, del usuario.
/// </summary>
public sealed record DashboardTodayDto(
    DateOnly Date,
    string CurrencyCode,
    DashboardPeriodDto? CurrentPeriod,
    DashboardHeroBalancesDto Balances,
    IReadOnlyList<DashboardTaskDto> Tasks,
    IReadOnlyList<DashboardReminderDto> UpcomingReminders,
    IReadOnlyList<DashboardNoticeDto> Notices,
    int UnreadNotifications,
    IReadOnlyList<DashboardMonthFlowDto> MonthlyFlow);
