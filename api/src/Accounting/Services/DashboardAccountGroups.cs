using Accounting.Domain.Enums;

namespace Accounting.Services;

/// <summary>
/// Grupo de cuentas del panel del día: se clasifica por prefijo de código del plan de cuentas del país
/// (clase/grupo PUC en Colombia) y, cuando el país no tiene una clase única para el concepto, por tipo de
/// cuenta. Un código pertenece al grupo si empieza por alguno de los prefijos; si no hay prefijos, manda
/// <see cref="FallbackType"/>.
/// </summary>
public sealed record DashboardAccountGroup(IReadOnlyList<string> CodePrefixes, AccountType? FallbackType)
{
    public bool Contains(string code, AccountType type) =>
        CodePrefixes.Count > 0
            ? CodePrefixes.Any(prefix => code.StartsWith(prefix, StringComparison.Ordinal))
            : FallbackType is not null && type == FallbackType.Value;
}

/// <summary>
/// Parametrización de los saldos héroe y del flujo ingresos/gastos del panel, por país. Es la única fuente:
/// cambiar qué cuentas cuentan como disponible, por cobrar o por pagar es cambiar estos prefijos, sin tocar
/// consultas ni servicio.
///
/// Colombia (PUC, Decreto 2650): disponible = grupo 11 (caja 1105, bancos 1110 y subcuentas), cuentas por
/// cobrar = grupo 13 (deudores: clientes 1305 y demás), cuentas por pagar = grupos 22 (proveedores) y 23
/// (cuentas por pagar); impuestos por pagar (24) y obligaciones laborales (25) quedan fuera a propósito,
/// porque el héroe es deuda con proveedores/acreedores comerciales, no toda la clase 2. Ingresos = clase 4,
/// gastos y costos = clases 5, 6 y 7.
///
/// México (plantilla de la casa, sin clase única): caja 1010 y bancos 1020, clientes 1030, proveedores 2010;
/// ingresos y gastos por tipo de cuenta. Un país sin plantilla conocida cae a ingresos/gastos por tipo y a
/// héroes de balance en cero, porque inventar prefijos sería afirmar saldos que no son.
/// </summary>
public sealed record DashboardAccountGroups(
    DashboardAccountGroup CashAndBanks,
    DashboardAccountGroup AccountsReceivable,
    DashboardAccountGroup AccountsPayable,
    DashboardAccountGroup Revenue,
    DashboardAccountGroup Expenses)
{
    private static DashboardAccountGroup Prefixes(params string[] prefixes) => new(prefixes, null);
    private static DashboardAccountGroup ByType(AccountType type) => new([], type);

    public static DashboardAccountGroups ForCountry(string countryCode) => countryCode switch
    {
        "CO" => new DashboardAccountGroups(
            Prefixes("11"), Prefixes("13"), Prefixes("22", "23"), Prefixes("4"), Prefixes("5", "6", "7")),
        "MX" => new DashboardAccountGroups(
            Prefixes("1010", "1020"), Prefixes("1030"), Prefixes("2010"),
            ByType(AccountType.Revenue), ByType(AccountType.Expense)),
        _ => new DashboardAccountGroups(
            Prefixes(), Prefixes(), Prefixes(), ByType(AccountType.Revenue), ByType(AccountType.Expense))
    };
}
