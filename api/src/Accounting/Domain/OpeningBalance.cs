namespace Accounting.Domain;

public sealed class OpeningBalance
{
    public long Id { get; private set; }
    public long CompanyId { get; private set; }
    public long AccountingPeriodId { get; private set; }
    public long AccountId { get; private set; }
    public long CurrencyId { get; private set; }
    public decimal DebitAmount { get; private set; }
    public decimal CreditAmount { get; private set; }

    /// <summary>
    /// Si es la apertura vigente de la empresa. Al corregir la apertura (solo antes de contabilizar, con motivo
    /// auditado) las filas anteriores quedan no vigentes pero no se borran: la auditoría las sigue referenciando.
    /// </summary>
    public bool IsCurrent { get; private set; }

    private OpeningBalance()
    {
    }

    public static OpeningBalance Create(long companyId, long accountingPeriodId, long accountId, long currencyId, decimal debitAmount, decimal creditAmount)
    {
        if (debitAmount < 0 || creditAmount < 0)
            throw new ArgumentException("Amounts cannot be negative.");
        if (debitAmount > 0 == creditAmount > 0)
            throw new ArgumentException("Exactly one of debit or credit amount must be greater than zero.");

        return new OpeningBalance
        {
            CompanyId = companyId,
            AccountingPeriodId = accountingPeriodId,
            AccountId = accountId,
            CurrencyId = currencyId,
            DebitAmount = debitAmount,
            CreditAmount = creditAmount,
            IsCurrent = true
        };
    }

    public void MarkSuperseded() => IsCurrent = false;

    /// <summary>
    /// Una apertura es la foto de un balance: la suma de sus débitos debe ser igual a la de sus créditos (§5.1).
    /// </summary>
    public static void EnsureBalanced(IReadOnlyCollection<OpeningBalance> opening)
    {
        if (opening.Sum(o => o.DebitAmount) != opening.Sum(o => o.CreditAmount))
            throw new OpeningNotBalancedException();
    }
}
