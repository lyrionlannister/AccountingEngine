using System.Text.Json;
using Accounting.Domain.Enums;
using Accounting.Services;

namespace Accounting.Ai.Tools;

/// <summary>
/// Busca terceros de la empresa activa por código o nombre (sin distinguir
/// mayúsculas) y estado, con el servicio de Maestros. Solo código, nombre y
/// estado: es lo que el maestro guarda y lo que la pantalla muestra.
/// </summary>
public sealed class BuscarTercerosTool(PartiesService parties) : IReadAgentTool
{
    public AgentToolDefinition Definition { get; } = new(
        "buscar_terceros",
        "Busca terceros (clientes, proveedores y demás) de la empresa activa por código o nombre, " +
        "opcionalmente solo activos o solo inactivos. Sin texto lista los primeros por código. Viene paginado.",
        AgentToolDefinition.Schema("""
            {"type":"object","additionalProperties":false,
             "properties":{
               "texto":{"type":"string","maxLength":100,"description":"Código o parte del nombre a buscar (opcional)"},
               "activo":{"type":"boolean","description":"true: solo activos; false: solo inactivos; sin mandar: todos"},
               "pagina":{"type":"integer","minimum":1,"maximum":1000,"description":"Página desde 1 (por defecto 1)"},
               "limite":{"type":"integer","minimum":1,"maximum":50,"description":"Terceros por página (por defecto 25, máximo 50)"}}}
            """),
        AgentToolPermission.MastersRead,
        AgentToolRisk.Read);

    public async Task<AgentToolOutcome> ExecuteAsync(
        AgentToolContext context, JsonElement arguments, CancellationToken cancellationToken)
    {
        var args = new AgentToolArguments(arguments);
        args.RejectUnknown("texto", "activo", "pagina", "limite");
        var page = args.Page();
        var limit = args.Limit(defaultRows: AgentToolLimits.DefaultRows, maxRows: 50);

        var (items, totalItems) = await parties.SearchAsync(
            context.CompanyId, args.OptionalText("texto"), args.OptionalBool("activo"),
            page, limit, cancellationToken);

        var data = AgentToolJson.Serialize(new
        {
            Pagina = page,
            Limite = limit,
            TotalTerceros = totalItems,
            Terceros = items.Select(p => new
            {
                p.PublicId, Codigo = p.Code, Nombre = p.Name, Activo = p.IsActive,
                Enlace = $"/maestros?tab=parties&q={Uri.EscapeDataString(p.Code)}"
            }).ToList()
        });
        return new AgentToolOutcome(
            data, new AgentToolSourceScreen("Terceros", "/maestros?tab=parties"),
            RowCount: items.Count, Truncated: totalItems > page * limit);
    }
}

/// <summary>
/// Busca cuentas del plan de cuentas (PUC en Colombia) de la empresa activa
/// por código o nombre, naturaleza, tipo y estado, con el servicio de la
/// pantalla /cuentas. Sirve para resolver el id público que piden saldos y
/// libro mayor.
/// </summary>
public sealed class BuscarCuentasTool(AccountsService accounts) : IReadAgentTool
{
    public AgentToolDefinition Definition { get; } = new(
        "buscar_cuentas",
        "Busca cuentas del plan de cuentas (PUC) de la empresa activa por código o nombre, y opcionalmente " +
        "por naturaleza (deudora o acreedora), tipo (activo, pasivo, patrimonio, ingreso o gasto) y estado. " +
        "Indica si la cuenta admite movimientos o es de agrupación. Viene paginado y ordenado por código.",
        AgentToolDefinition.Schema("""
            {"type":"object","additionalProperties":false,
             "properties":{
               "texto":{"type":"string","maxLength":100,"description":"Código o parte del nombre a buscar, por ejemplo 1105 o caja (opcional)"},
               "naturaleza":{"type":"string","enum":["deudora","acreedora"],"description":"Naturaleza de la cuenta (opcional)"},
               "tipo":{"type":"string","enum":["activo","pasivo","patrimonio","ingreso","gasto"],"description":"Tipo de cuenta (opcional)"},
               "activa":{"type":"boolean","description":"true: solo activas; false: solo inactivas; sin mandar: todas"},
               "pagina":{"type":"integer","minimum":1,"maximum":1000,"description":"Página desde 1 (por defecto 1)"},
               "limite":{"type":"integer","minimum":1,"maximum":50,"description":"Cuentas por página (por defecto 25, máximo 50)"}}}
            """),
        AgentToolPermission.MastersRead,
        AgentToolRisk.Read);

    public async Task<AgentToolOutcome> ExecuteAsync(
        AgentToolContext context, JsonElement arguments, CancellationToken cancellationToken)
    {
        var args = new AgentToolArguments(arguments);
        args.RejectUnknown("texto", "naturaleza", "tipo", "activa", "pagina", "limite");
        var nature = args.OptionalChoice("naturaleza", "deudora", "acreedora") switch
        {
            "deudora" => AccountNature.Debit,
            "acreedora" => AccountNature.Credit,
            _ => (AccountNature?)null
        };
        var type = args.OptionalChoice("tipo", "activo", "pasivo", "patrimonio", "ingreso", "gasto") switch
        {
            "activo" => AccountType.Asset,
            "pasivo" => AccountType.Liability,
            "patrimonio" => AccountType.Equity,
            "ingreso" => AccountType.Revenue,
            "gasto" => AccountType.Expense,
            _ => (AccountType?)null
        };
        var page = args.Page();
        var limit = args.Limit(defaultRows: AgentToolLimits.DefaultRows, maxRows: 50);

        var (items, totalItems) = await accounts.SearchAsync(
            context.CompanyId, args.OptionalText("texto"), nature, type, args.OptionalBool("activa"),
            page, limit, cancellationToken);

        var data = AgentToolJson.Serialize(new
        {
            Pagina = page,
            Limite = limit,
            TotalCuentas = totalItems,
            Cuentas = items.Select(a => new
            {
                a.PublicId,
                Codigo = a.Code,
                Nombre = a.Name,
                Naturaleza = a.Nature == nameof(AccountNature.Debit) ? "deudora" : "acreedora",
                Tipo = a.Type switch
                {
                    nameof(AccountType.Asset) => "activo",
                    nameof(AccountType.Liability) => "pasivo",
                    nameof(AccountType.Equity) => "patrimonio",
                    nameof(AccountType.Revenue) => "ingreso",
                    nameof(AccountType.Expense) => "gasto",
                    _ => a.Type
                },
                AdmiteMovimientos = a.AllowsPosting,
                Activa = a.IsActive,
                Enlace = a.AllowsPosting
                    ? $"/libro-mayor?account={a.PublicId}"
                    : $"/cuentas?q={Uri.EscapeDataString(a.Code)}"
            }).ToList()
        });
        return new AgentToolOutcome(
            data, new AgentToolSourceScreen("Plan de cuentas", "/cuentas"),
            RowCount: items.Count, Truncated: totalItems > page * limit);
    }
}

/// <summary>
/// Resumen del panel del día de la empresa activa (período abierto, saldos
/// héroe, tareas pendientes y flujo de seis meses), del mismo servicio de
/// la pantalla /panel. Los recordatorios y avisos son los del usuario que
/// invoca, porque el contexto ya viene validado contra su sesión.
/// </summary>
public sealed class ResumenPanelTool(DashboardTodayQueryService dashboard) : IReadAgentTool
{
    public AgentToolDefinition Definition { get; } = new(
        "resumen_panel",
        "Resumen del panel de la empresa activa hoy: período abierto y días para cerrarlo, disponible en " +
        "caja y bancos, por cobrar, por pagar, ingresos, gastos y resultado del mes, tareas pendientes " +
        "y flujo de ingresos contra gastos de los últimos seis meses. Sin parámetros.",
        AgentToolDefinition.Schema("""
            {"type":"object","additionalProperties":false,"properties":{}}
            """),
        AgentToolPermission.DashboardRead,
        AgentToolRisk.Read);

    public async Task<AgentToolOutcome> ExecuteAsync(
        AgentToolContext context, JsonElement arguments, CancellationToken cancellationToken)
    {
        new AgentToolArguments(arguments).RejectUnknown();

        var panel = await dashboard.GetAsync(context.CompanyId, cancellationToken);

        var data = AgentToolJson.Serialize(new
        {
            Fecha = panel.Date,
            Moneda = panel.CurrencyCode,
            PeriodoActual = panel.CurrentPeriod is null
                ? null
                : new
                {
                    panel.CurrentPeriod.PublicId,
                    Nombre = panel.CurrentPeriod.Name,
                    Desde = panel.CurrentPeriod.StartDate,
                    Hasta = panel.CurrentPeriod.EndDate,
                    DiasParaCerrar = panel.CurrentPeriod.DaysToClose
                },
            Saldos = new
            {
                CajaYBancos = panel.Balances.CashAndBanks,
                PorCobrar = panel.Balances.AccountsReceivable,
                PorPagar = panel.Balances.AccountsPayable,
                IngresosDelMes = panel.Balances.RevenueThisMonth,
                GastosDelMes = panel.Balances.ExpensesThisMonth,
                ResultadoDelMes = panel.Balances.ResultThisMonth
            },
            TareasPendientes = panel.Tasks.Select(t => new
            {
                Titulo = t.Title, Detalle = t.Detail, Cantidad = t.Count,
                Urgencia = t.Severity, Enlace = t.Link
            }).ToList(),
            RecordatoriosProximos = panel.UpcomingReminders.Select(r => new
            {
                Titulo = r.Title, VenceEn = r.DueAtUtc, Urgente = r.Urgent
            }).ToList(),
            AvisosSinLeer = panel.UnreadNotifications,
            FlujoMensual = panel.MonthlyFlow.Select(m => new
            {
                Anio = m.Year, Mes = m.Month, Ingresos = m.Revenue, Gastos = m.Expenses
            }).ToList()
        });
        return new AgentToolOutcome(
            data, new AgentToolSourceScreen("Panel", "/panel"), RowCount: 1);
    }
}
