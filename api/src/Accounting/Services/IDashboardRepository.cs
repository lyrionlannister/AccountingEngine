using Accounting.Models;

namespace Accounting.Services;

public interface IDashboardRepository
{
    /// <summary>
    /// Agregados del panel del día para <paramref name="companyId"/> y el usuario que consulta, en un número
    /// fijo de consultas agregadas en servidor (sin N+1 ni traer filas para sumar en memoria): saldos y flujo
    /// salen agrupados por código de cuenta, y las listas de recordatorios y avisos vienen acotadas.
    /// <paramref name="today"/> es hoy en la zona del país; <paramref name="dayStartUtc"/> y
    /// <paramref name="dayEndUtc"/> delimitan ese día en UTC para clasificar recordatorios vencidos y de hoy;
    /// <paramref name="flowFrom"/> es el primer día del mes más viejo de la serie.
    /// </summary>
    Task<DashboardData> GetAsync(
        long companyId, long userId, DateOnly today, DateTimeOffset nowUtc,
        DateTimeOffset dayStartUtc, DateTimeOffset dayEndUtc, DateOnly flowFrom,
        CancellationToken cancellationToken);
}
