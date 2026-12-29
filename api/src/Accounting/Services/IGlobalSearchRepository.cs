using Accounting.Models;

namespace Accounting.Services;

public interface IGlobalSearchRepository
{
    /// <summary>
    /// Busca <paramref name="pattern"/> (patrón LIKE ya escapado por el servicio, con comodines de
    /// «contiene») en comprobantes, cuentas, terceros y facturas de <paramref name="companyId"/>, en un
    /// número fijo de consultas acotadas: a lo sumo <paramref name="limitPerGroup"/> filas por grupo,
    /// proyectadas en servidor y sin N+1. El filtro por empresa va explícito en cada consulta; ningún
    /// grupo puede traer filas de otra empresa.
    /// </summary>
    Task<GlobalSearchData> SearchAsync(
        long companyId, string pattern, int limitPerGroup, CancellationToken cancellationToken);
}
