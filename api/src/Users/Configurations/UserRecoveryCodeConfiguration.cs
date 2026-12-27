using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Users.Domain;

namespace Users.Configurations;

public sealed class UserRecoveryCodeConfiguration : IEntityTypeConfiguration<UserRecoveryCode>
{
    public void Configure(EntityTypeBuilder<UserRecoveryCode> builder)
    {
        builder.ToTable("codigos_recuperacion_usuario");

        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        builder.Property(e => e.UserId).HasColumnName("usuario_id").IsRequired();
        builder.Property(e => e.CodeHash).HasColumnName("codigo_hash").HasMaxLength(64).IsRequired();
        builder.Property(e => e.UsedAt).HasColumnName("usado_en");
        builder.Property(e => e.CreatedAt).HasColumnName("creado_en").IsRequired();

        builder.HasIndex(e => new { e.UserId, e.CodeHash });
    }
}
