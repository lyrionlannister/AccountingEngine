using Companies.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Companies.Configurations;

public sealed class SecurityAuditEventConfiguration : IEntityTypeConfiguration<SecurityAuditEvent>
{
    public void Configure(EntityTypeBuilder<SecurityAuditEvent> builder)
    {
        builder.ToTable("eventos_seguridad");

        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        builder.Property(e => e.CompanyId).HasColumnName("empresa_id");
        builder.Property(e => e.ActorUserId).HasColumnName("actor_usuario_id");
        builder.Property(e => e.TargetUserId).HasColumnName("objetivo_usuario_id");
        builder.Property(e => e.EventType).HasColumnName("tipo_evento").HasMaxLength(60).IsRequired();
        builder.Property(e => e.Ip).HasColumnName("ip").HasMaxLength(45);
        builder.Property(e => e.Details).HasColumnName("detalle").HasMaxLength(500);
        builder.Property(e => e.OccurredAt).HasColumnName("ocurrido_en").IsRequired();

        builder.HasIndex(e => new { e.CompanyId, e.OccurredAt });
        builder.HasIndex(e => new { e.TargetUserId, e.OccurredAt });
    }
}
