using Accounting.DTOs;
using Shared;

namespace Accounting.Services;

/// <summary>
/// Libro mayor de una cuenta: lectura para cualquier rol de la empresa (Admin, Accountant y Viewer). La cuenta
/// se resuelve dentro de la empresa activa: una cuenta de otra empresa no existe para esta consulta (404 en el
/// controlador, nunca datos de otra empresa). El saldo acumulado de cada movimiento parte del saldo inicial
/// del rango y de los movimientos anteriores a la página, así que paginar no lo reinicia.
/// </summary>
public sealed class AccountLedgerQueryService(
    IAccountLedgerRepository ledger, IAccountRepository accounts, ICurrentCompanyContext currentCompany)
{
    public async Task<AccountLedgerDto?> GetAsync(
        long companyId, Guid accountPublicId, DateOnly? from, DateOnly? to, int page, int pageSize,
        CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin", "Accountant", "Viewer");

        if (from is not null && to is not null && from.Value > to.Value)
            throw new ArgumentException("La fecha inicial del rango no puede ser posterior a la fecha final.", nameof(from));

        var account = await accounts.FindByPublicIdAsync(companyId, accountPublicId, cancellationToken);
        if (account is null)
            return null;

        var data = await ledger.GetAsync(companyId, account.Id, from, to, page, pageSize, cancellationToken);

        var runningBalance = data.OpeningBalance + data.BalanceBeforePage;
        var items = new List<AccountLedgerMovementDto>(data.Items.Count);
        foreach (var movement in data.Items)
        {
            runningBalance += movement.Debit - movement.Credit;
            items.Add(new AccountLedgerMovementDto(
                movement.JournalEntryPublicId, movement.LineNumber, movement.EntryDate, movement.SequenceNumber,
                movement.VoucherTypeCode, movement.PartyPublicId, movement.PartyCode, movement.PartyName,
                movement.Description, movement.Debit, movement.Credit, runningBalance));
        }

        var totals = new AccountLedgerTotalsDto(
            data.OpeningBalance, data.DebitTotal, data.CreditTotal,
            data.OpeningBalance + data.DebitTotal - data.CreditTotal, currentCompany.BaseCurrencyCode);

        return new AccountLedgerDto(
            account.PublicId, account.Code, account.Name, account.Nature.ToString(),
            from, to, items, page, pageSize, data.TotalItems, totals);
    }
}
