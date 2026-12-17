using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Models;
using Shared;

namespace Accounting.Services;

/// <summary>
/// Cierre de un ejercicio (año calendario, D-C4). Lleva a cero las cuentas de ingresos y gastos del año con una
/// póliza en la moneda base de la empresa, pasa el resultado a la cuenta de utilidad acumulada y cierra el período que termina el 31 de
/// diciembre, todo en una transacción (D-C5).
/// </summary>
public sealed class CloseFiscalYearService(
    IFiscalYearClosingRepository closings,
    IAccountRepository accounts,
    IVoucherTypeRepository voucherTypes,
    ICurrencyRepository currencies,
    IAuditTrailWriter auditTrail,
    ICurrentCompanyContext currentCompany)
{
    public async Task<FiscalYearClosingDto> CloseAsync(long companyId, CloseFiscalYearRequest request, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");

        var retained = await accounts.FindByPublicIdAsync(companyId, request.RetainedEarningsAccountPublicId, cancellationToken)
            ?? throw new FiscalYearClosingReferenceNotFoundException(FiscalYearClosingReference.RetainedEarningsAccount);
        if (retained.Type != AccountType.Equity || !retained.AllowsPosting)
            throw new RetainedEarningsAccountInvalidException(retained.Id);

        var voucherType = await voucherTypes.FindByPublicIdAsync(companyId, request.VoucherTypePublicId, cancellationToken)
            ?? throw new FiscalYearClosingReferenceNotFoundException(FiscalYearClosingReference.VoucherType);
        if (voucherType.NumberingMode != VoucherNumberingMode.Automatic)
            throw new FiscalYearClosingVoucherTypeNotAutomaticException(voucherType.Id);

        var baseCurrency = await currencies.FindByCodeAsync(currentCompany.BaseCurrencyCode, cancellationToken)
            ?? throw new BaseCurrencyNotConfiguredException(currentCompany.BaseCurrencyCode);
        BaseCurrencyGuard.EnsureActive(baseCurrency);

        AccountingPeriod? closingPeriod = null;
        var plan = await closings.CloseAsync(companyId, request.Year, state =>
        {
            closingPeriod = RequireClosingPeriod(state, request.Year);
            return Plan(companyId, request, retained.Id, voucherType.Id, closingPeriod, state.Balances, baseCurrency);
        }, cancellationToken);

        return new FiscalYearClosingDto(
            plan.Closing.PublicId, plan.Closing.Year, retained.PublicId, retained.Code, closingPeriod!.PublicId,
            plan.Closing.ClosedAt, plan.Closing.ClosedBy, plan.Entries.Select(e => e.PublicId).ToList());
    }

    public async Task<IReadOnlyList<FiscalYearClosingDto>> ListAsync(long companyId, CancellationToken cancellationToken) =>
        (await closings.ListAsync(companyId, cancellationToken))
            .Select(i => new FiscalYearClosingDto(
                i.PublicId, i.Year, i.RetainedEarningsAccountPublicId, i.RetainedEarningsAccountCode,
                i.AccountingPeriodPublicId, i.ClosedAt, i.ClosedBy, i.JournalEntryPublicIds))
            .ToList();

    // Condiciones del cierre, verificadas con los períodos del año bloqueados: año sin cerrar, ningún período
    // cruza el cambio de año, los ejercicios se cierran en orden (ningún año anterior con períodos sin cerrar),
    // los períodos cubren el año sin huecos (desde el 1 de enero si la empresa ya tenía períodos antes; el primer
    // año puede arrancar a mitad de año), existe el período que termina el 31/12, está abierto, los demás ya
    // están cerrados y no queda ningún borrador en el año.
    private static AccountingPeriod RequireClosingPeriod(FiscalYearState state, int year)
    {
        if (state.AlreadyClosed)
            throw new FiscalYearAlreadyClosedException(year);

        var firstDay = new DateOnly(year, 1, 1);
        var lastDay = new DateOnly(year, 12, 31);
        var crossing = state.Periods.FirstOrDefault(p => p.StartDate < firstDay || p.EndDate > lastDay);
        if (crossing is not null)
            throw new FiscalYearPeriodCrossesYearException(crossing.Name, year);

        if (state.PriorUnclosedYear is { } priorYear)
            throw new FiscalYearPriorYearNotClosedException(year, priorYear);

        var ordered = state.Periods.OrderBy(p => p.StartDate).ToList();
        var closingPeriod = ordered.SingleOrDefault(p => p.EndDate == lastDay)
            ?? throw new FiscalYearWithoutClosingPeriodException(year);

        if (state.HasPriorPeriods && ordered[0].StartDate != firstDay)
            throw new FiscalYearPeriodCoverageGapException(year, firstDay, ordered[0].StartDate.AddDays(-1));
        for (var i = 1; i < ordered.Count; i++)
        {
            var expectedStart = ordered[i - 1].EndDate.AddDays(1);
            if (ordered[i].StartDate != expectedStart)
                throw new FiscalYearPeriodCoverageGapException(year, expectedStart, ordered[i].StartDate.AddDays(-1));
        }

        if (closingPeriod.Status != PeriodStatus.Open)
            throw new FiscalYearClosingPeriodClosedException(closingPeriod.Id);

        var stillOpen = ordered
            .Where(p => p.Id != closingPeriod.Id && p.Status == PeriodStatus.Open)
            .Select(p => p.Name)
            .ToList();
        if (stillOpen.Count > 0)
            throw new FiscalYearHasOpenPeriodsException(stillOpen);

        var draftPeriod = ordered.FirstOrDefault(p => state.PeriodIdsWithDrafts.Contains(p.Id));
        if (draftPeriod is not null)
            throw new AccountingPeriodHasDraftEntriesException(draftPeriod.Id);

        return closingPeriod;
    }

    private FiscalYearClosePlan Plan(
        long companyId, CloseFiscalYearRequest request, long retainedAccountId, long voucherTypeId,
        AccountingPeriod closingPeriod, IReadOnlyList<ProfitAndLossBalance> balances, Currency baseCurrency)
    {
        foreach (var balance in balances)
            BaseCurrencyGuard.EnsureIsBaseCurrency(balance.CurrencyCode, currentCompany);
        BaseCurrencyGuard.EnsureUsableForAmounts(baseCurrency, currentCompany, balances.Select(b => Math.Abs(b.Net)));

        var now = DateTimeOffset.UtcNow;
        var entries = FiscalYearClosingEntries.Build(
            companyId, request.Year, voucherTypeId, closingPeriod.Id, retainedAccountId, balances);
        foreach (var entry in entries)
            auditTrail.Record(AuditOperation.JournalEntryPosted, companyId, request.ClosedBy, entry, now);

        closingPeriod.Close(request.ClosedBy, now);
        auditTrail.Record(AuditOperation.PeriodClosed, companyId, request.ClosedBy, closingPeriod, now);

        var closing = FiscalYearClosing.Create(companyId, request.Year, retainedAccountId, closingPeriod.Id, request.ClosedBy, now);
        auditTrail.Record(AuditOperation.FiscalYearClosed, companyId, request.ClosedBy, closing, now);

        return new FiscalYearClosePlan(closing, voucherTypeId, entries, (entry, sequenceNumber) =>
        {
            entry.AssignSequenceNumber(sequenceNumber);
            entry.Post(now, request.ClosedBy);
        });
    }
}
