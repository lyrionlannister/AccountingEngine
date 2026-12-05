using Accounting.DTOs;

namespace Api.Contracts;

/// <summary>Mismo sobre que <see cref="PagedResult{T}"/> más los totales del período completo (P-W2).</summary>
public sealed record TrialBalanceResult(
    IReadOnlyList<TrialBalanceLineDto> Items, int Page, int PageSize, int TotalItems, TrialBalanceTotalsDto Totals)
{
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalItems / (double)PageSize);
}
