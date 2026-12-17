namespace Accounting.Domain;

public sealed class AccountBalanceSnapshot
{
    public long Id { get; private set; }
    public long CompanyId { get; private set; }
    public long AccountingPeriodId { get; private set; }
    public long AccountId { get; private set; }

    /// <summary>
    /// Moneda de los totales: siempre la moneda base de la empresa en filas nuevas o recalculadas. Es
    /// <c>null</c> solo en filas legadas anteriores a la moneda base única cuya moneda no se pudo determinar
    /// en la migración; esas filas no entran en la balanza hasta recalcularlas.
    /// </summary>
    public long? CurrencyId { get; private set; }
    public decimal DebitTotal { get; private set; }
    public decimal CreditTotal { get; private set; }
    public DateTimeOffset CalculatedAt { get; private set; }

    private AccountBalanceSnapshot()
    {
    }

    public static AccountBalanceSnapshot Create(long companyId, long accountingPeriodId, long accountId, long? currencyId, decimal debitTotal, decimal creditTotal, DateTimeOffset calculatedAt)
    {
        var snapshot = new AccountBalanceSnapshot
        {
            CompanyId = companyId,
            AccountingPeriodId = accountingPeriodId,
            AccountId = accountId
        };
        snapshot.Recalculate(currencyId, debitTotal, creditTotal, calculatedAt);
        return snapshot;
    }

    public void Recalculate(long? currencyId, decimal debitTotal, decimal creditTotal, DateTimeOffset calculatedAt)
    {
        if (debitTotal < 0 || creditTotal < 0)
            throw new ArgumentException("Totals cannot be negative.");

        CurrencyId = currencyId;
        DebitTotal = debitTotal;
        CreditTotal = creditTotal;
        CalculatedAt = calculatedAt;
    }
}
