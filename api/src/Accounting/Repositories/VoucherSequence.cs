using Accounting.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Accounting.Repositories;

/// <summary>
/// Numeración automática por tipo de comprobante: bloquea la fila del tipo (<c>FOR UPDATE</c>) y devuelve el último
/// número usado. Con el tipo bloqueado, el llamador asigna los siguientes números sin competir con otra
/// contabilización del mismo tipo.
/// </summary>
internal static class VoucherSequence
{
    public static async Task<long> LockAndGetLastAsync(
        AppDbContext context, long companyId, long voucherTypeId, CancellationToken cancellationToken)
    {
        await context.VoucherTypes
            .FromSqlInterpolated($"SELECT * FROM tipos_comprobante WHERE id = {voucherTypeId} AND empresa_id = {companyId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

        return await context.JournalEntries
            .Where(e => e.CompanyId == companyId && e.VoucherTypeId == voucherTypeId)
            .Select(e => e.SequenceNumber)
            .MaxAsync(cancellationToken) ?? 0;
    }
}
