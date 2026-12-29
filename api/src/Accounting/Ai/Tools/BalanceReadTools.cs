using System.Text.Json;
using Accounting.Services;

namespace Accounting.Ai.Tools;

/// <summary>
/// Saldo de una cuenta del PUC en un período: apertura arrastrada y
/// movimientos del período por separado, en la moneda base de la empresa.
/// Reusa el mismo servicio de la pantalla de balanza; cuenta o período de
/// otra empresa responde no encontrado.
/// </summary>
public sealed class ConsultarSaldosTool(
    AccountBalanceSnapshotsQueryService snapshots,
    AccountsService accounts,
    AccountingPeriodsService periods) : IReadAgentTool
{
    public AgentToolDefinition Definition { get; } = new(
        "consultar_saldos",
        "Consulta el saldo de una cuenta del PUC en un período contable de la empresa activa: " +
        "saldo inicial arrastrado, débitos y créditos del período y saldo neto, en la moneda base. " +
        "Necesita el identificador público del período y de la cuenta (búscalos con buscar_cuentas si no los tienes).",
        AgentToolDefinition.Schema("""
            {"type":"object","additionalProperties":false,
             "properties":{
               "periodoPublicId":{"type":"string","format":"uuid","description":"Identificador público del período contable"},
               "cuentaPublicId":{"type":"string","format":"uuid","description":"Identificador público de la cuenta del PUC"}},
             "required":["periodoPublicId","cuentaPublicId"]}
            """),
        AgentToolPermission.AccountingRead,
        AgentToolRisk.Read);

    public async Task<AgentToolOutcome> ExecuteAsync(
        AgentToolContext context, JsonElement arguments, CancellationToken cancellationToken)
    {
        var args = new AgentToolArguments(arguments);
        args.RejectUnknown("periodoPublicId", "cuentaPublicId");
        var periodPublicId = args.RequiredGuid("periodoPublicId");
        var accountPublicId = args.RequiredGuid("cuentaPublicId");

        var account = await accounts.GetByPublicIdAsync(context.CompanyId, accountPublicId, cancellationToken);
        var period = await periods.GetByPublicIdAsync(context.CompanyId, periodPublicId, cancellationToken);
        var snapshot = account is null || period is null
            ? null
            : await snapshots.GetSnapshotByPublicIdsAsync(
                context.CompanyId, periodPublicId, accountPublicId, cancellationToken);
        if (account is null || period is null || snapshot is null)
            throw AgentToolException.NotFound("No se encontró la cuenta o el período en esta empresa.");

        var openingNet = snapshot.OpeningDebit - snapshot.OpeningCredit;
        var periodNet = snapshot.DebitTotal - snapshot.CreditTotal;
        var data = AgentToolJson.Serialize(new
        {
            Cuenta = new { account.PublicId, Codigo = account.Code, Nombre = account.Name, Naturaleza = account.Nature },
            Periodo = new { period.PublicId, Nombre = period.Name, Desde = period.StartDate, Hasta = period.EndDate, Estado = period.Status },
            SaldoInicialDebito = snapshot.OpeningDebit,
            SaldoInicialCredito = snapshot.OpeningCredit,
            DebitosDelPeriodo = snapshot.DebitTotal,
            CreditosDelPeriodo = snapshot.CreditTotal,
            SaldoNeto = openingNet + periodNet,
            Moneda = snapshot.CurrencyCode,
            CalculadoEn = snapshot.CalculatedAt
        });
        return new AgentToolOutcome(
            data, new AgentToolSourceScreen("Balance de comprobación", "/balanza"), RowCount: 1);
    }
}

/// <summary>
/// Balance de comprobación de un período: página de cuentas con apertura y
/// movimientos, más los totales del período completo. Mismo servicio que la
/// pantalla /balanza, con límite de filas propio del agente.
/// </summary>
public sealed class BalanceComprobacionTool(AccountBalanceSnapshotsQueryService snapshots) : IReadAgentTool
{
    public AgentToolDefinition Definition { get; } = new(
        "balance_comprobacion",
        "Balance de comprobación de un período contable de la empresa activa: por cuenta, saldo inicial, " +
        "débitos y créditos del período, con los totales del período completo en la moneda base. " +
        "Viene paginado; pide la siguiente página si necesitas más cuentas.",
        AgentToolDefinition.Schema("""
            {"type":"object","additionalProperties":false,
             "properties":{
               "periodoPublicId":{"type":"string","format":"uuid","description":"Identificador público del período contable"},
               "pagina":{"type":"integer","minimum":1,"maximum":1000,"description":"Página desde 1 (por defecto 1)"},
               "limite":{"type":"integer","minimum":1,"maximum":100,"description":"Cuentas por página (por defecto 50, máximo 100)"}},
             "required":["periodoPublicId"]}
            """),
        AgentToolPermission.AccountingRead,
        AgentToolRisk.Read);

    public async Task<AgentToolOutcome> ExecuteAsync(
        AgentToolContext context, JsonElement arguments, CancellationToken cancellationToken)
    {
        var args = new AgentToolArguments(arguments);
        args.RejectUnknown("periodoPublicId", "pagina", "limite");
        var periodPublicId = args.RequiredGuid("periodoPublicId");
        var page = args.Page();
        var limit = args.Limit(defaultRows: 50, maxRows: AgentToolLimits.MaxRows);

        var result = await snapshots.GetTrialBalanceByPeriodPublicIdAsync(
            context.CompanyId, periodPublicId, page, limit, cancellationToken)
            ?? throw AgentToolException.NotFound("No se encontró el período en esta empresa.");
        var (items, totalItems, totals) = result;

        var data = AgentToolJson.Serialize(new
        {
            PeriodoPublicId = periodPublicId,
            Pagina = page,
            Limite = limit,
            TotalCuentas = totalItems,
            Totales = new
            {
                SaldoInicialDebito = totals.OpeningDebit,
                SaldoInicialCredito = totals.OpeningCredit,
                DebitosDelPeriodo = totals.DebitTotal,
                CreditosDelPeriodo = totals.CreditTotal,
                Moneda = totals.CurrencyCode
            },
            Cuentas = items.Select(l => new
            {
                CuentaPublicId = l.AccountPublicId,
                Codigo = l.AccountCode,
                Nombre = l.AccountName,
                Naturaleza = l.Nature,
                Tipo = l.Type,
                SaldoInicialDebito = l.OpeningDebit,
                SaldoInicialCredito = l.OpeningCredit,
                DebitosDelPeriodo = l.DebitTotal,
                CreditosDelPeriodo = l.CreditTotal,
                SaldoNeto = l.OpeningDebit - l.OpeningCredit + l.DebitTotal - l.CreditTotal
            }).ToList()
        });
        return new AgentToolOutcome(
            data, new AgentToolSourceScreen("Balance de comprobación", "/balanza"),
            RowCount: items.Count, Truncated: totalItems > page * limit);
    }
}

/// <summary>
/// Libro mayor de una cuenta en un rango de fechas: movimientos
/// contabilizados con saldo acumulado y totales del rango. Mismo servicio
/// que la pantalla /libro-mayor (cualquier rol de lectura).
/// </summary>
public sealed class LibroMayorTool(AccountLedgerQueryService ledger) : IReadAgentTool
{
    public AgentToolDefinition Definition { get; } = new(
        "libro_mayor",
        "Libro mayor de una cuenta del PUC de la empresa activa: movimientos contabilizados en un rango " +
        "de fechas con saldo acumulado, más saldo inicial, débitos, créditos y saldo final del rango. " +
        "Viene paginado; acota las fechas o pide la siguiente página si hay muchos movimientos.",
        AgentToolDefinition.Schema("""
            {"type":"object","additionalProperties":false,
             "properties":{
               "cuentaPublicId":{"type":"string","format":"uuid","description":"Identificador público de la cuenta del PUC"},
               "desde":{"type":"string","format":"date","description":"Fecha inicial yyyy-MM-dd (opcional)"},
               "hasta":{"type":"string","format":"date","description":"Fecha final yyyy-MM-dd (opcional)"},
               "pagina":{"type":"integer","minimum":1,"maximum":1000,"description":"Página desde 1 (por defecto 1)"},
               "limite":{"type":"integer","minimum":1,"maximum":100,"description":"Movimientos por página (por defecto 50, máximo 100)"}},
             "required":["cuentaPublicId"]}
            """),
        AgentToolPermission.AccountingRead,
        AgentToolRisk.Read);

    public async Task<AgentToolOutcome> ExecuteAsync(
        AgentToolContext context, JsonElement arguments, CancellationToken cancellationToken)
    {
        var args = new AgentToolArguments(arguments);
        args.RejectUnknown("cuentaPublicId", "desde", "hasta", "pagina", "limite");
        var accountPublicId = args.RequiredGuid("cuentaPublicId");
        var from = args.OptionalDate("desde");
        var to = args.OptionalDate("hasta");
        if (from is not null && to is not null && from.Value > to.Value)
            throw AgentToolException.InvalidArguments(
                "La fecha inicial del rango no puede ser posterior a la fecha final.");
        var page = args.Page();
        var limit = args.Limit(defaultRows: 50, maxRows: AgentToolLimits.MaxRows);

        var result = await ledger.GetAsync(context.CompanyId, accountPublicId, from, to, page, limit, cancellationToken)
            ?? throw AgentToolException.NotFound("No se encontró la cuenta en esta empresa.");

        var data = AgentToolJson.Serialize(new
        {
            Cuenta = new
            {
                result.AccountPublicId, Codigo = result.AccountCode, Nombre = result.AccountName,
                Naturaleza = result.Nature
            },
            Desde = result.From,
            Hasta = result.To,
            Pagina = result.Page,
            Limite = result.PageSize,
            TotalMovimientos = result.TotalItems,
            Totales = new
            {
                SaldoInicial = result.Totals.OpeningBalance,
                Debitos = result.Totals.DebitTotal,
                Creditos = result.Totals.CreditTotal,
                SaldoFinal = result.Totals.ClosingBalance,
                Moneda = result.Totals.CurrencyCode
            },
            Movimientos = result.Items.Select(m => new
            {
                ComprobantePublicId = m.JournalEntryPublicId,
                Fecha = m.EntryDate,
                Numero = m.SequenceNumber,
                TipoComprobante = m.VoucherTypeCode,
                Tercero = m.PartyName,
                Descripcion = m.Description,
                Debito = m.Debit,
                Credito = m.Credit,
                SaldoAcumulado = m.RunningBalance,
                Enlace = $"/polizas/{m.JournalEntryPublicId}"
            }).ToList()
        });
        return new AgentToolOutcome(
            data, new AgentToolSourceScreen("Libro mayor", $"/libro-mayor?account={accountPublicId}"),
            RowCount: result.Items.Count, Truncated: result.TotalItems > page * limit);
    }
}
