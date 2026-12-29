namespace Shared;

/// <summary>
/// Resuelve la empresa activa de la petición contra la membresía vigente del
/// usuario, para entradas que no traen la empresa en la ruta (p. ej. una
/// credencial MCP, que ya dice empresa y usuario). Devuelve false —sin
/// fijar contexto— si no hay membresía activa o la empresa no está activa;
/// quien llama responde genérico, sin confirmar qué parte falló.
/// </summary>
public interface ICompanyContextResolver
{
    Task<bool> TryResolveAsync(long userId, long companyId, CancellationToken cancellationToken);
}
