using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Shared;

namespace Accounting.Services;

public sealed class OpeningBalancesService(
    IOpeningBalanceRepository openingBalances,
    IAccountingPeriodRepository periods,
    IAccountRepository accounts,
    ICurrencyRepository currencies,
    IAuditTrailWriter auditTrail,
    ICurrentCompanyContext currentCompany)
{
    /// <summary>
    /// Alta del saldo inicial de una cuenta en un período. Solo <c>Admin</c>. Período y cuenta deben ser de la
    /// empresa; la cuenta debe admitir movimientos; un solo saldo por cuenta y período (D-08); solo en período
    /// abierto (P-02, verificado con el período bloqueado en el repositorio). Se audita en la misma transacción.
    /// </summary>
    public async Task<OpeningBalanceDto> CreateAsync(long companyId, CreateOpeningBalanceRequest request, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");

        var period = await periods.FindByPublicIdAsync(companyId, request.AccountingPeriodPublicId, cancellationToken)
            ?? throw new OpeningBalanceReferenceNotFoundException(OpeningBalanceReference.AccountingPeriod);
        var account = await accounts.FindByPublicIdAsync(companyId, request.AccountPublicId, cancellationToken)
            ?? throw new OpeningBalanceReferenceNotFoundException(OpeningBalanceReference.Account);
        var currency = await currencies.FindByCodeAsync(request.CurrencyCode.Trim().ToUpperInvariant(), cancellationToken)
            ?? throw new OpeningBalanceReferenceNotFoundException(OpeningBalanceReference.Currency);

        if (!account.AllowsPosting)
            throw new AccountDoesNotAllowPostingException(account.Id);

        var openingBalance = OpeningBalance.Create(
            companyId, period.Id, account.Id, currency.Id, request.DebitAmount, request.CreditAmount);
        auditTrail.Record(AuditOperation.OpeningBalanceCreated, companyId, request.Actor, openingBalance, DateTimeOffset.UtcNow);
        await openingBalances.AddAsync(openingBalance, cancellationToken);

        return new OpeningBalanceDto(
            period.PublicId, account.PublicId, account.Code, account.Name, currency.Code,
            openingBalance.DebitAmount, openingBalance.CreditAmount);
    }

    public async Task<(IReadOnlyList<OpeningBalanceDto> Items, int TotalItems)> ListByPeriodAsync(
        long companyId, AccountingPeriod period, int page, int pageSize, CancellationToken cancellationToken)
    {
        var (items, totalItems) = await openingBalances.ListByPeriodAsync(companyId, period.Id, page, pageSize, cancellationToken);
        return (items.Select(i => new OpeningBalanceDto(
            period.PublicId, i.AccountPublicId, i.AccountCode, i.AccountName, i.CurrencyCode, i.DebitAmount, i.CreditAmount)).ToList(), totalItems);
    }
}
