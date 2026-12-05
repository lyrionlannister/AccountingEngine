using Accounting.Domain;
using Accounting.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Accounting.Repositories;

/// <summary>
/// Inserción de un maestro con su registro de auditoría pendiente en un solo <c>SaveChanges</c>. Si el índice
/// único indicado se viola, la entidad y su auditoría se sueltan del contexto y se lanza la excepción del caso.
/// </summary>
internal static class MasterDataInsert
{
    public static async Task AddAsync<TEntity>(
        AppDbContext context, TEntity entity, string uniqueConstraintName, Func<Exception> onConflict,
        CancellationToken cancellationToken)
        where TEntity : class
    {
        context.Add(entity);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation
        } postgres && postgres.ConstraintName == uniqueConstraintName)
        {
            foreach (var audit in context.ChangeTracker.Entries<AuditTrailEntry>()
                         .Where(e => e.State == EntityState.Added && ReferencesEntity(e.Entity, entity)).ToList())
                audit.State = EntityState.Detached;
            context.Entry(entity).State = EntityState.Detached;
            throw onConflict();
        }
    }

    private static bool ReferencesEntity(AuditTrailEntry audit, object entity) =>
        ReferenceEquals(audit.Account, entity) || ReferenceEquals(audit.CostCenter, entity)
        || ReferenceEquals(audit.Party, entity) || ReferenceEquals(audit.VoucherType, entity)
        || ReferenceEquals(audit.AccountingPeriod, entity) || ReferenceEquals(audit.OpeningBalance, entity);
}
