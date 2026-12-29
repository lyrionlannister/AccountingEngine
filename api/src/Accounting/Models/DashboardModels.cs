using Accounting.Domain.Enums;

namespace Accounting.Models;

/// <summary>Período abierto tal como sale del repositorio del panel, sin decidir cuál es el actual.</summary>
public sealed record DashboardPeriodRow(Guid PublicId, string Name, DateOnly StartDate, DateOnly EndDate);

/// <summary>
/// Saldo neto acumulado (débito − crédito) de un código de cuenta: apertura vigente más movimientos
/// contabilizados en moneda base hasta hoy. Una fila por código con saldo o movimiento; el servicio clasifica
/// cada código en su grupo héroe según el país.
/// </summary>
public sealed record DashboardCodeBalance(string Code, AccountType Type, decimal NetDebit);

/// <summary>
/// Flujo de un código en un mes (débito y crédito por separado, porque ingresos y gastos se leen con signo
/// contrario). Solo meses con movimiento; el servicio completa los meses vacíos de la serie.
/// </summary>
public sealed record DashboardCodeMonthFlow(
    int Year, int Month, string Code, AccountType Type, decimal Debit, decimal Credit);

/// <summary>Recordatorio próximo visible para el usuario que consulta el panel.</summary>
public sealed record DashboardReminderRow(Guid PublicId, string Title, DateTimeOffset DueAtUtc, bool Urgent);

/// <summary>Aviso (notificación in-app) reciente del usuario que consulta el panel.</summary>
public sealed record DashboardNoticeRow(
    Guid PublicId, string Kind, string Title, string? Body, string? Link, bool IsRead, DateTimeOffset CreatedAt);

/// <summary>
/// Todo lo que el panel del día necesita, agregado en servidor: períodos abiertos, saldos por código, flujo
/// mensual por código, conteos de pendientes y las listas cortas de recordatorios y avisos. Los conteos son
/// de la empresa activa; recordatorios y avisos, del usuario que consulta dentro de esa empresa.
/// </summary>
public sealed record DashboardData(
    IReadOnlyList<DashboardPeriodRow> OpenPeriods,
    IReadOnlyList<DashboardCodeBalance> BalancesByCode,
    IReadOnlyList<DashboardCodeMonthFlow> FlowByCodeMonth,
    int DraftEntries,
    int RejectedInvoices,
    int DraftInvoices,
    int PendingReopenRequests,
    int OverdueReminders,
    int DueTodayReminders,
    int UnreadNotifications,
    IReadOnlyList<DashboardReminderRow> UpcomingReminders,
    IReadOnlyList<DashboardNoticeRow> Notices);
