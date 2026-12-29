using Accounting.Domain.Ai;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Accounting.Configurations;

public sealed class McpCredentialConfiguration : IEntityTypeConfiguration<McpCredential>
{
    public void Configure(EntityTypeBuilder<McpCredential> b)
    {
        b.ToTable("agente_credenciales_mcp");
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        b.Property(e => e.PublicId).HasColumnName("id_publico").HasDefaultValueSql("uuidv7()").ValueGeneratedOnAdd().IsRequired();
        b.Property(e => e.CompanyId).HasColumnName("empresa_id").IsRequired();
        b.Property(e => e.UserId).HasColumnName("usuario_id").IsRequired();
        b.Property(e => e.Name).HasColumnName("nombre").HasMaxLength(80).IsRequired();
        b.Property(e => e.TokenPrefix).HasColumnName("prefijo_token").HasMaxLength(32).IsRequired();
        b.Property(e => e.TokenHash).HasColumnName("hash_token").HasMaxLength(64).IsRequired();
        b.Property(e => e.Scope).HasColumnName("alcance").HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(e => e.CreatedAt).HasColumnName("creada_en").IsRequired();
        b.Property(e => e.ExpiresAt).HasColumnName("vence_en").IsRequired();
        b.Property(e => e.RevokedAt).HasColumnName("revocada_en");
        b.Property(e => e.RevokedByUserId).HasColumnName("revocada_por_usuario_id");
        b.Property(e => e.LastUsedAt).HasColumnName("ultimo_uso_en");
        b.HasIndex(e => e.PublicId).IsUnique();
        // Autenticación por hash exacto y unicidad como última defensa: dos
        // credenciales nunca comparten token.
        b.HasIndex(e => e.TokenHash).IsUnique()
            .HasDatabaseName("IX_agente_credenciales_mcp_hash_token");
        b.HasIndex(e => new { e.CompanyId, e.UserId, e.CreatedAt })
            .HasDatabaseName("IX_agente_credenciales_mcp_empresa_usuario_creada");
    }
}
