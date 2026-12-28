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
    /// Alta de la apertura de la empresa (D-C3): todos sus saldos iniciales en una operación, en la moneda base.
    /// Solo <c>Admin</c> y solo antes de contabilizar el primer asiento. Período y cuentas deben ser de la
    /// empresa; cada cuenta debe admitir movimientos y aparecer una sola vez; la apertura debe cuadrar (§5.1).
    /// La empresa tiene una sola apertura vigente y el período debe estar abierto: ambas cosas se verifican en el
    /// repositorio con los períodos bloqueados. Cada saldo se audita en la misma transacción.
    /// </summary>
    public async Task<IReadOnlyList<OpeningBalanceDto>> CreateAsync(long companyId, CreateOpeningRequest request, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");

        var (period, currency, opening) = await BuildOpeningAsync(
            companyId, request.AccountingPeriodPublicId, request.CurrencyCode, request.Lines, cancellationToken);
        var balances = opening.Select(o => o.Balance).ToList();

        var now = DateTimeOffset.UtcNow;
        foreach (var balance in balances)
            auditTrail.Record(AuditOperation.OpeningBalanceCreated, companyId, request.Actor, balance, now);
        await openingBalances.AddOpeningAsync(companyId, period.Id, balances, cancellationToken);

        return ToDtos(period, currency, opening);
    }

    /// <summary>
    /// Corrección de la apertura ya cargada: reemplaza sus saldos por los nuevos, solo <c>Admin</c>, solo antes
    /// de contabilizar el primer asiento y con motivo obligatorio. Las filas anteriores quedan no vigentes (no se
    /// borran) y cada saldo nuevo se audita como <see cref="AuditOperation.OpeningBalanceCorrected"/> con el
    /// motivo en las notas, en la misma transacción.
    /// </summary>
    public async Task<IReadOnlyList<OpeningBalanceDto>> CorrectAsync(long companyId, CorrectOpeningRequest request, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new ArgumentException("El motivo de la corrección de la apertura es obligatorio.", nameof(request));

        var (period, currency, opening) = await BuildOpeningAsync(
            companyId, request.AccountingPeriodPublicId, request.CurrencyCode, request.Lines, cancellationToken);
        var balances = opening.Select(o => o.Balance).ToList();

        var now = DateTimeOffset.UtcNow;
        foreach (var balance in balances)
            auditTrail.Record(
                AuditOperation.OpeningBalanceCorrected, companyId, request.Actor, balance, now, request.Reason.Trim());
        await openingBalances.ReplaceOpeningAsync(companyId, period.Id, balances, cancellationToken);

        return ToDtos(period, currency, opening);
    }

    public async Task<(IReadOnlyList<OpeningBalanceDto> Items, int TotalItems)> ListByPeriodAsync(
        long companyId, AccountingPeriod period, int page, int pageSize, CancellationToken cancellationToken)
    {
        var (items, totalItems) = await openingBalances.ListByPeriodAsync(companyId, period.Id, page, pageSize, cancellationToken);
        return (items.Select(i => new OpeningBalanceDto(
            period.PublicId, i.AccountPublicId, i.AccountCode, i.AccountName, i.CurrencyCode, i.DebitAmount, i.CreditAmount)).ToList(), totalItems);
    }

    private async Task<(AccountingPeriod Period, Currency Currency, List<(OpeningBalance Balance, Account Account)> Opening)>
        BuildOpeningAsync(
            long companyId, Guid periodPublicId, string currencyCode,
            IReadOnlyList<OpeningLineRequest> lines, CancellationToken cancellationToken)
    {
        if (lines.Count == 0)
            throw new ArgumentException("An opening needs at least one line.", nameof(lines));
        var accountPublicIds = lines.Select(l => l.AccountPublicId).ToList();
        if (accountPublicIds.Distinct().Count() != accountPublicIds.Count)
            throw new ArgumentException("Each account can appear only once in an opening.", nameof(lines));

        var period = await periods.FindByPublicIdAsync(companyId, periodPublicId, cancellationToken)
            ?? throw new OpeningBalanceReferenceNotFoundException(OpeningBalanceReference.AccountingPeriod);
        var currency = await currencies.FindByCodeAsync(CurrencyCodes.Normalize(currencyCode), cancellationToken)
            ?? throw new OpeningBalanceReferenceNotFoundException(OpeningBalanceReference.Currency);
        BaseCurrencyGuard.EnsureUsableForAmounts(
            currency, currentCompany, lines.SelectMany(l => new[] { l.DebitAmount, l.CreditAmount }));
        var accountsByPublicId = (await accounts.FindManyByPublicIdAsync(companyId, accountPublicIds, cancellationToken))
            .ToDictionary(a => a.PublicId);

        var opening = new List<(OpeningBalance Balance, Account Account)>(lines.Count);
        foreach (var line in lines)
        {
            if (!accountsByPublicId.TryGetValue(line.AccountPublicId, out var account))
                throw new OpeningBalanceReferenceNotFoundException(OpeningBalanceReference.Account);
            if (!account.AllowsPosting)
                throw new AccountDoesNotAllowPostingException(account.Id);
            // La apertura no lleva centro de costo ni tercero: aquí no se exigen las dimensiones de la cuenta.
            if (!account.IsActive)
                throw new InactivePostingReferenceException("La cuenta", account.Code);

            opening.Add((OpeningBalance.Create(companyId, period.Id, account.Id, currency.Id, line.DebitAmount, line.CreditAmount), account));
        }

        OpeningBalance.EnsureBalanced(opening.Select(o => o.Balance).ToList());
        return (period, currency, opening);
    }

    private static List<OpeningBalanceDto> ToDtos(
        AccountingPeriod period, Currency currency, List<(OpeningBalance Balance, Account Account)> opening) =>
        opening.Select(o => new OpeningBalanceDto(
            period.PublicId, o.Account.PublicId, o.Account.Code, o.Account.Name, currency.Code,
            o.Balance.DebitAmount, o.Balance.CreditAmount)).ToList();
}
