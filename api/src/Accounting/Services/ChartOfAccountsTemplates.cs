using Accounting.Domain.Enums;

namespace Accounting.Services;

/// <summary>Una cuenta de la plantilla: código, nombre, naturaleza, tipo, padre (por código) y si admite movimientos.</summary>
internal sealed record ChartTemplateAccount(
    string Code, string Name, AccountNature Nature, AccountType Type, string? ParentCode, bool AllowsPosting);

/// <summary>
/// Plantillas básicas de plan de cuentas por país: agrupaciones y cuentas de movimiento esenciales para arrancar
/// (caja, bancos, clientes, proveedores, impuestos, capital, utilidad acumulada, ventas, costo y gastos).
/// No sustituyen el catálogo completo de cada país: la empresa puede agregar las suyas.
/// </summary>
internal static class ChartOfAccountsTemplates
{
    public static IReadOnlyList<ChartTemplateAccount> ForCountry(string countryCode) => countryCode switch
    {
        "MX" => Mexico,
        "CO" => Colombia,
        _ => throw new ArgumentException(
            $"No hay plantilla de plan de cuentas para el país '{countryCode}': solo México (MX) y Colombia (CO).",
            nameof(countryCode))
    };

    private static readonly ChartTemplateAccount[] Mexico =
    [
        new("1000", "Activo", AccountNature.Debit, AccountType.Asset, null, false),
        new("1010", "Caja", AccountNature.Debit, AccountType.Asset, "1000", true),
        new("1020", "Bancos", AccountNature.Debit, AccountType.Asset, "1000", true),
        new("1030", "Clientes", AccountNature.Debit, AccountType.Asset, "1000", true),
        new("1040", "Inventario", AccountNature.Debit, AccountType.Asset, "1000", true),
        new("1050", "IVA acreditable", AccountNature.Debit, AccountType.Asset, "1000", true),
        new("2000", "Pasivo", AccountNature.Credit, AccountType.Liability, null, false),
        new("2010", "Proveedores", AccountNature.Credit, AccountType.Liability, "2000", true),
        new("2020", "Impuestos por pagar", AccountNature.Credit, AccountType.Liability, "2000", true),
        new("2030", "IVA trasladado", AccountNature.Credit, AccountType.Liability, "2000", true),
        new("3000", "Capital", AccountNature.Credit, AccountType.Equity, null, false),
        new("3010", "Capital social", AccountNature.Credit, AccountType.Equity, "3000", true),
        new("3020", "Utilidad acumulada", AccountNature.Credit, AccountType.Equity, "3000", true),
        new("4000", "Ingresos", AccountNature.Credit, AccountType.Revenue, null, false),
        new("4010", "Ventas", AccountNature.Credit, AccountType.Revenue, "4000", true),
        new("5000", "Gastos", AccountNature.Debit, AccountType.Expense, null, false),
        new("5010", "Costo de ventas", AccountNature.Debit, AccountType.Expense, "5000", true),
        new("5020", "Gastos de operación", AccountNature.Debit, AccountType.Expense, "5000", true)
    ];

    private static readonly ChartTemplateAccount[] Colombia =
    [
        new("1", "Activo", AccountNature.Debit, AccountType.Asset, null, false),
        new("11", "Disponible", AccountNature.Debit, AccountType.Asset, "1", false),
        new("1105", "Caja", AccountNature.Debit, AccountType.Asset, "11", true),
        new("1110", "Bancos", AccountNature.Debit, AccountType.Asset, "11", true),
        new("13", "Deudores", AccountNature.Debit, AccountType.Asset, "1", false),
        new("1305", "Clientes", AccountNature.Debit, AccountType.Asset, "13", true),
        new("14", "Inventarios", AccountNature.Debit, AccountType.Asset, "1", false),
        new("1435", "Mercancías no fabricadas por la empresa", AccountNature.Debit, AccountType.Asset, "14", true),
        new("2", "Pasivo", AccountNature.Credit, AccountType.Liability, null, false),
        new("22", "Proveedores", AccountNature.Credit, AccountType.Liability, "2", false),
        new("2205", "Proveedores nacionales", AccountNature.Credit, AccountType.Liability, "22", true),
        new("24", "Impuestos, gravámenes y tasas", AccountNature.Credit, AccountType.Liability, "2", false),
        new("2408", "Impuesto sobre las ventas por pagar", AccountNature.Credit, AccountType.Liability, "24", true),
        new("3", "Patrimonio", AccountNature.Credit, AccountType.Equity, null, false),
        new("31", "Capital social", AccountNature.Credit, AccountType.Equity, "3", false),
        new("3105", "Capital suscrito y pagado", AccountNature.Credit, AccountType.Equity, "31", true),
        new("36", "Resultados del ejercicio", AccountNature.Credit, AccountType.Equity, "3", false),
        new("3605", "Utilidad acumulada", AccountNature.Credit, AccountType.Equity, "36", true),
        new("4", "Ingresos", AccountNature.Credit, AccountType.Revenue, null, false),
        new("41", "Operacionales", AccountNature.Credit, AccountType.Revenue, "4", false),
        new("4135", "Comercio al por mayor y al por menor", AccountNature.Credit, AccountType.Revenue, "41", true),
        new("5", "Gastos", AccountNature.Debit, AccountType.Expense, null, false),
        new("51", "Operacionales de administración", AccountNature.Debit, AccountType.Expense, "5", false),
        new("5105", "Gastos de personal", AccountNature.Debit, AccountType.Expense, "51", true),
        new("6", "Costos de ventas", AccountNature.Debit, AccountType.Expense, null, false),
        new("61", "Costo de ventas y de prestación de servicios", AccountNature.Debit, AccountType.Expense, "6", false),
        new("6135", "Comercio al por mayor y al por menor", AccountNature.Debit, AccountType.Expense, "61", true)
    ];
}
