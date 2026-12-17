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
    /// Alta de la apertura de la empresa (D-C3): todos sus saldos iniciales en una operación, en una moneda. Solo
    /// <c>Admin</c>. Período y cuentas deben ser de la empresa; cada cuenta debe admitir movimientos y aparecer una
    /// sola vez; la apertura debe cuadrar (§5.1). La empresa tiene una sola apertura y el período debe estar
    /// abierto: ambas cosas se verifican en el repositorio con los períodos bloqueados. Cada saldo se audita en la
    /// misma transacción.
    /// </summary>
    public async Task<IReadOnlyList<OpeningBalanceDto>> CreateAsync(long companyId, CreateOpeningRequest request, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");

        if (request.Lines.Count == 0)
            throw new ArgumentException("An opening needs at least one line.", nameof(request));
        var accountPublicIds = request.Lines.Select(l => l.AccountPublicId).ToList();
        if (accountPublicIds.Distinct().Count() != accountPublicIds.Count)
            throw new ArgumentException("Each account can appear only once in an opening.", nameof(request));

        var period = await periods.FindByPublicIdAsync(companyId, request.AccountingPeriodPublicId, cancellationToken)
            ?? throw new OpeningBalanceReferenceNotFoundException(OpeningBalanceReference.AccountingPeriod);
        var currency = await currencies.FindByCodeAsync(CurrencyCodes.Normalize(request.CurrencyCode), cancellationToken)
            ?? throw new OpeningBalanceReferenceNotFoundException(OpeningBalanceReference.Currency);
        BaseCurrencyGuard.EnsureUsableForAmounts(
            currency, currentCompany, request.Lines.SelectMany(l => new[] { l.DebitAmount, l.CreditAmount }));
        var accountsByPublicId = (await accounts.FindManyByPublicIdAsync(companyId, accountPublicIds, cancellationToken))
            .ToDictionary(a => a.PublicId);

        var opening = new List<(OpeningBalance Balance, Account Account)>(request.Lines.Count);
        foreach (var line in request.Lines)
        {
            if (!accountsByPublicId.TryGetValue(line.AccountPublicId, out var account))
                throw new OpeningBalanceReferenceNotFoundException(OpeningBalanceReference.Account);
            if (!account.AllowsPosting)
                throw new AccountDoesNotAllowPostingException(account.Id);

            opening.Add((OpeningBalance.Create(companyId, period.Id, account.Id, currency.Id, line.DebitAmount, line.CreditAmount), account));
        }

        var balances = opening.Select(o => o.Balance).ToList();
        OpeningBalance.EnsureBalanced(balances);

        var now = DateTimeOffset.UtcNow;
        foreach (var balance in balances)
            auditTrail.Record(AuditOperation.OpeningBalanceCreated, companyId, request.Actor, balance, now);
        await openingBalances.AddOpeningAsync(companyId, period.Id, balances, cancellationToken);

        return opening.Select(o => new OpeningBalanceDto(
            period.PublicId, o.Account.PublicId, o.Account.Code, o.Account.Name, currency.Code,
            o.Balance.DebitAmount, o.Balance.CreditAmount)).ToList();
    }

    public async Task<(IReadOnlyList<OpeningBalanceDto> Items, int TotalItems)> ListByPeriodAsync(
        long companyId, AccountingPeriod period, int page, int pageSize, CancellationToken cancellationToken)
    {
        var (items, totalItems) = await openingBalances.ListByPeriodAsync(companyId, period.Id, page, pageSize, cancellationToken);
        return (items.Select(i => new OpeningBalanceDto(
            period.PublicId, i.AccountPublicId, i.AccountCode, i.AccountName, i.CurrencyCode, i.DebitAmount, i.CreditAmount)).ToList(), totalItems);
    }
}
