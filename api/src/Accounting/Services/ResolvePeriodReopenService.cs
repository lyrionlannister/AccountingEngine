using Accounting.Domain.Enums;
using Accounting.DTOs;
using Shared;

namespace Accounting.Services;

public sealed class ResolvePeriodReopenService
{
    private readonly IPeriodReopenRequestRepository _reopenRequests;
    private readonly IAccountingPeriodRepository _periods;
    private readonly IAuditTrailWriter _auditTrail;
    private readonly IFiscalYearClosingRepository _fiscalYearClosings;
    private readonly ICurrentCompanyContext _currentCompany;

    public ResolvePeriodReopenService(
        IPeriodReopenRequestRepository reopenRequests, IAccountingPeriodRepository periods, IAuditTrailWriter auditTrail,
        IFiscalYearClosingRepository fiscalYearClosings, ICurrentCompanyContext currentCompany)
    {
        _reopenRequests = reopenRequests;
        _periods = periods;
        _auditTrail = auditTrail;
        _fiscalYearClosings = fiscalYearClosings;
        _currentCompany = currentCompany;
    }

    public async Task<PeriodReopenRequestResult> ResolveAsync(ResolvePeriodReopenRequest request, CancellationToken cancellationToken)
    {
        RoleGuard.Require(_currentCompany.Role, "Admin");

        var reopenRequest = await _reopenRequests.FindByIdAsync(request.CompanyId, request.PeriodReopenRequestId, cancellationToken)
            ?? throw new InvalidOperationException($"Period reopen request {request.PeriodReopenRequestId} not found.");

        if (string.Equals(reopenRequest.RequestedBy, request.ResolvedBy, StringComparison.Ordinal))
            throw new SelfApprovalNotAllowedException();

        Func<CancellationToken, Task>? reopenPeriod = null;
        if (request.Approve)
        {
            reopenRequest.Approve(request.ResolvedBy, DateTimeOffset.UtcNow, request.Notes);

            // Con el período bloqueado (el mismo bloqueo que el cierre del ejercicio), un año cerrado no se reabre.
            reopenPeriod = async ct =>
            {
                var period = await _periods.LockByIdAsync(request.CompanyId, reopenRequest.AccountingPeriodId, ct);
                var closedYear = await _fiscalYearClosings.FindClosedYearAsync(request.CompanyId, period.StartDate, period.EndDate, ct);
                if (closedYear is not null)
                    throw new PeriodInClosedFiscalYearException(closedYear.Value);
                period.Reopen();
            };
        }
        else
        {
            reopenRequest.Reject(request.ResolvedBy, DateTimeOffset.UtcNow, request.Notes);
        }

        _auditTrail.Record(AuditOperation.PeriodReopenResolved, request.CompanyId, request.ResolvedBy, reopenRequest, DateTimeOffset.UtcNow, request.Notes);

        await _reopenRequests.SaveResolutionAsync(reopenPeriod, cancellationToken);

        return RequestPeriodReopenService.ToResult(reopenRequest);
    }
}
