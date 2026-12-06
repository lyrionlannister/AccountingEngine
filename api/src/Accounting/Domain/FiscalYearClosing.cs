namespace Accounting.Domain;

/// <summary>
/// Cierre de un ejercicio (año calendario) de una empresa: registra a qué cuenta de capital pasó el resultado del
/// año y en qué período se contabilizaron las pólizas de cierre. Es de solo inserción: un año cerrado no se edita.
/// </summary>
public sealed class FiscalYearClosing
{
    public long Id { get; private set; }
    public Guid PublicId { get; private set; }
    public long CompanyId { get; private set; }
    public int Year { get; private set; }
    public long RetainedEarningsAccountId { get; private set; }
    public long AccountingPeriodId { get; private set; }
    public DateTimeOffset ClosedAt { get; private set; }
    public string ClosedBy { get; private set; } = string.Empty;

    private FiscalYearClosing()
    {
    }

    public static FiscalYearClosing Create(
        long companyId, int year, long retainedEarningsAccountId, long accountingPeriodId, string closedBy, DateTimeOffset closedAt)
    {
        if (year is < 1900 or > 9999)
            throw new ArgumentOutOfRangeException(nameof(year), "Year must be between 1900 and 9999.");
        if (string.IsNullOrWhiteSpace(closedBy))
            throw new ArgumentException("ClosedBy is required.", nameof(closedBy));

        return new FiscalYearClosing
        {
            CompanyId = companyId,
            Year = year,
            RetainedEarningsAccountId = retainedEarningsAccountId,
            AccountingPeriodId = accountingPeriodId,
            ClosedBy = closedBy,
            ClosedAt = closedAt
        };
    }
}
