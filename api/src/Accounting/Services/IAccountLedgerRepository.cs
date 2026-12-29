using Accounting.Models;

namespace Accounting.Services;

public interface IAccountLedgerRepository
{
    /// <summary>
    /// Movimientos contabilizados de una cuenta en el rango, en orden cronológico (fecha, consecutivo,
    /// comprobante y línea), paginados sin perder el saldo acumulado: el resultado trae el saldo inicial del
    /// rango y el neto de los movimientos anteriores a la página. Solo moneda base de la empresa activa y
    /// solo datos de <paramref name="companyId"/>.
    /// </summary>
    Task<AccountLedgerData> GetAsync(
        long companyId, long accountId, DateOnly? from, DateOnly? to, int page, int pageSize,
        CancellationToken cancellationToken);
}
