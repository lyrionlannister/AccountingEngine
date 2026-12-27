using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Shared;

namespace Accounting.Services;

public sealed class RecalculateAccountBalanceSnapshotService
{
    private readonly IAccountingPeriodRepository _periods;
    private readonly IAccountBalanceSnapshotRepository _snapshots;
    private readonly IAuditTrailWriter _auditTrail;
    private readonly ICurrentCompanyContext _currentCompany;

    public RecalculateAccountBalanceSnapshotService(
        IAccountingPeriodRepository periods, IAccountBalanceSnapshotRepository snapshots, IAuditTrailWriter auditTrail, ICurrentCompanyContext currentCompany)
    {
        _periods = periods;
        _snapshots = snapshots;
        _auditTrail = auditTrail;
        _currentCompany = currentCompany;
    }

    public async Task<AccountBalanceSnapshotResult> RecalculateAsync(RecalculateAccountBalanceSnapshotRequest request, CancellationToken cancellationToken)
    {
        RoleGuard.Require(_currentCompany.Role, "Admin", "Accountant");

        _ = await _periods.FindByIdAsync(request.CompanyId, request.AccountingPeriodId, cancellationToken)
            ?? throw new InvalidOperationException($"Accounting period {request.AccountingPeriodId} not found.");

        var snapshot = await _snapshots.RecalculateAsync(
            request.CompanyId, request.AccountingPeriodId, request.AccountId,
            recalculated => _auditTrail.Record(
                AuditOperation.AccountBalanceRecalculated, request.CompanyId, request.TriggeredBy, recalculated, recalculated.CalculatedAt),
            cancellationToken);

        return new AccountBalanceSnapshotResult(snapshot.AccountingPeriodId, snapshot.AccountId, snapshot.DebitTotal, snapshot.CreditTotal, snapshot.CalculatedAt, _currentCompany.BaseCurrencyCode);
    }
}
