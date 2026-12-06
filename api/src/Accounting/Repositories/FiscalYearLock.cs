using Accounting.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Accounting.Repositories;

/// <summary>
/// Bloqueo consultivo de transacción por empresa y ejercicio. Lo toman el cierre del ejercicio y el alta de un
/// período: así un período nuevo no puede colarse en un hueco del año mientras ese año se cierra. Los años se
/// bloquean en orden ascendente para no formar ciclos.
/// </summary>
internal static class FiscalYearLock
{
    public static async Task AcquireAsync(AppDbContext context, long companyId, IEnumerable<int> years, CancellationToken cancellationToken)
    {
        foreach (var year in years.Distinct().Order())
        {
            var key = $"cierre_ejercicio:{companyId}:{year}";
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
        }
    }

    public static IEnumerable<int> YearsBetween(DateOnly from, DateOnly to) => Enumerable.Range(from.Year, to.Year - from.Year + 1);
}
