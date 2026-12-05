using Accounting.Domain;
using Accounting.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Accounting.Repositories;

/// <summary>
/// Inserción de un maestro con su registro de auditoría pendiente en un solo <c>SaveChanges</c>. Si se viola una
/// restricción de unicidad o de exclusión que <paramref name="translateConflict"/> reconoce por nombre, la entidad y
/// su auditoría se sueltan del contexto y se lanza la excepción de dominio que devuelve; cualquier otra se propaga.
/// </summary>
internal static class MasterDataInsert
{
    public static async Task AddAsync<TEntity>(
        AppDbContext context, TEntity entity, Func<string?, Exception?> translateConflict,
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
            SqlState: PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ExclusionViolation
        } postgres && translateConflict(postgres.ConstraintName) is { } conflict)
        {
            foreach (var audit in context.ChangeTracker.Entries<AuditTrailEntry>()
                         .Where(e => e.State == EntityState.Added && ReferencesEntity(e.Entity, entity)).ToList())
                audit.State = EntityState.Detached;
            context.Entry(entity).State = EntityState.Detached;
            throw conflict;
        }
    }

    private static bool ReferencesEntity(AuditTrailEntry audit, object entity) =>
        ReferenceEquals(audit.Account, entity) || ReferenceEquals(audit.CostCenter, entity)
        || ReferenceEquals(audit.Party, entity) || ReferenceEquals(audit.VoucherType, entity)
        || ReferenceEquals(audit.AccountingPeriod, entity) || ReferenceEquals(audit.OpeningBalance, entity);
}
