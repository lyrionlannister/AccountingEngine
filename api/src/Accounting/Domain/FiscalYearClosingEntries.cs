namespace Accounting.Domain;

/// <summary>
/// Saldo neto (débito − crédito) de una cuenta de resultados en el ejercicio, por moneda, centro de costo y tercero.
/// </summary>
public sealed record ProfitAndLossBalance(
    long AccountId, long CurrencyId, string CurrencyCode, long? CostCenterId, long? PartyId, decimal Net);

/// <summary>
/// Pólizas de cierre de un ejercicio: llevan a cero cada saldo de ingresos y gastos y pasan la diferencia (el
/// resultado del año) a la cuenta de utilidad acumulada. Los saldos ya vienen filtrados a la moneda base de la
/// empresa, así que sale una sola póliza; el agrupado por moneda se mantiene como defensa y cada póliza cuadra
/// por construcción.
/// </summary>
public static class FiscalYearClosingEntries
{
    public const string SourceModule = "CierreEjercicio";

    public static string SourceReference(int year, string currencyCode) => $"{year}-{currencyCode}";

    public static IReadOnlyList<JournalEntry> Build(
        long companyId, int year, long voucherTypeId, long accountingPeriodId, long retainedEarningsAccountId,
        IReadOnlyCollection<ProfitAndLossBalance> balances)
    {
        var closingDate = new DateOnly(year, 12, 31);
        var entries = new List<JournalEntry>();

        var byCurrency = balances
            .Where(b => b.Net != 0m)
            .GroupBy(b => (b.CurrencyId, b.CurrencyCode))
            .OrderBy(g => g.Key.CurrencyCode, StringComparer.Ordinal);

        foreach (var currency in byCurrency)
        {
            var entry = JournalEntry.Create(
                companyId, voucherTypeId, accountingPeriodId, closingDate, $"Cierre del ejercicio {year}",
                SourceModule, SourceReference(year, currency.Key.CurrencyCode));

            foreach (var balance in currency.OrderBy(b => b.AccountId).ThenBy(b => b.CostCenterId).ThenBy(b => b.PartyId))
            {
                entry.AddLine(
                    balance.AccountId, balance.CostCenterId, balance.PartyId, balance.CurrencyId,
                    debitAmount: balance.Net < 0m ? -balance.Net : 0m,
                    creditAmount: balance.Net > 0m ? balance.Net : 0m,
                    "Cierre de resultados");
            }

            // Neto deudor de los resultados = pérdida (se carga a la utilidad acumulada); acreedor = utilidad.
            var result = currency.Sum(b => b.Net);
            if (result != 0m)
            {
                entry.AddLine(
                    retainedEarningsAccountId, null, null, currency.Key.CurrencyId,
                    debitAmount: result > 0m ? result : 0m,
                    creditAmount: result < 0m ? -result : 0m,
                    result < 0m ? "Utilidad del ejercicio" : "Pérdida del ejercicio");
            }

            entries.Add(entry);
        }

        return entries;
    }
}
