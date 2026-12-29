using Accounting.Domain.Ai;
using Accounting.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Accounting.Ai.Mcp;

/// <summary>
/// Persistencia de credenciales MCP. Todo el SQL/EF vive aquí. Las consultas
/// de gestión filtran explícito por empresa+usuario (además del filtro
/// global por empresa): la credencial de otra empresa u otro usuario
/// responde no encontrada. La única consulta sin empresa es la de
/// autenticación, por hash exacto del token presentado: es la que descubre
/// a qué empresa pertenece la credencial, igual que el webhook de pagos
/// descubre su suscripción sin empresa activa; por eso esta tabla no lleva
/// RLS (una política sin empresa activa la dejaría ciega) y el aislamiento
/// lo dan el filtro global, estos filtros explícitos y que el hash no se
/// puede adivinar ni enumerar.
/// </summary>
public interface IMcpCredentialRepository
{
    Task AddAsync(McpCredential credential, CancellationToken ct);

    Task<IReadOnlyList<McpCredential>> ListForUserAsync(long companyId, long userId, CancellationToken ct);

    Task<McpCredential?> FindForUserAsync(long companyId, long userId, Guid publicId, CancellationToken ct);

    /// <summary>En la empresa activa, sea de quien sea: solo para que un Admin revoque una ajena.</summary>
    Task<McpCredential?> FindInCompanyAsync(long companyId, Guid publicId, CancellationToken ct);

    Task<int> CountActiveAsync(long companyId, long userId, DateTimeOffset now, CancellationToken ct);

    /// <summary>Autenticación: por hash exacto, sin empresa activa todavía. Nunca lista ni busca por prefijo.</summary>
    Task<McpCredential?> FindByTokenHashAsync(string tokenHash, CancellationToken ct);

    /// <summary>Marca último uso sin cargar la entidad en el rastreador de cambios.</summary>
    Task TouchLastUsedAsync(long credentialId, DateTimeOffset now, CancellationToken ct);

    Task SaveAsync(CancellationToken ct);
}

public sealed class McpCredentialRepository(AppDbContext db) : IMcpCredentialRepository
{
    public async Task AddAsync(McpCredential credential, CancellationToken ct)
    {
        db.McpCredentials.Add(credential);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<McpCredential>> ListForUserAsync(
        long companyId, long userId, CancellationToken ct) =>
        await db.McpCredentials.AsNoTracking()
            .Where(c => c.CompanyId == companyId && c.UserId == userId)
            .OrderByDescending(c => c.CreatedAt)
            .Take(50)
            .ToListAsync(ct);

    public Task<McpCredential?> FindForUserAsync(
        long companyId, long userId, Guid publicId, CancellationToken ct) =>
        db.McpCredentials.FirstOrDefaultAsync(
            c => c.CompanyId == companyId && c.UserId == userId && c.PublicId == publicId, ct);

    public Task<McpCredential?> FindInCompanyAsync(long companyId, Guid publicId, CancellationToken ct) =>
        db.McpCredentials.FirstOrDefaultAsync(
            c => c.CompanyId == companyId && c.PublicId == publicId, ct);

    public Task<int> CountActiveAsync(long companyId, long userId, DateTimeOffset now, CancellationToken ct) =>
        db.McpCredentials.CountAsync(
            c => c.CompanyId == companyId && c.UserId == userId
                 && c.RevokedAt == null && c.ExpiresAt > now, ct);

    public Task<McpCredential?> FindByTokenHashAsync(string tokenHash, CancellationToken ct) =>
        db.McpCredentials.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(c => c.TokenHash == tokenHash, ct);

    public async Task TouchLastUsedAsync(long credentialId, DateTimeOffset now, CancellationToken ct) =>
        await db.McpCredentials.IgnoreQueryFilters()
            .Where(c => c.Id == credentialId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.LastUsedAt, now), ct);

    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
