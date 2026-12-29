using Accounting.Domain.Ai;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Accounting.Configurations;

public sealed class AgentConversationConfiguration : IEntityTypeConfiguration<AgentConversation>
{
    public void Configure(EntityTypeBuilder<AgentConversation> b)
    {
        b.ToTable("agente_conversaciones");
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        b.Property(e => e.PublicId).HasColumnName("id_publico").HasDefaultValueSql("uuidv7()").ValueGeneratedOnAdd().IsRequired();
        b.Property(e => e.CompanyId).HasColumnName("empresa_id").IsRequired();
        b.Property(e => e.UserId).HasColumnName("usuario_id").IsRequired();
        b.Property(e => e.Title).HasColumnName("titulo").HasMaxLength(120);
        b.Property(e => e.CreatedAt).HasColumnName("creada_en").IsRequired();
        b.Property(e => e.UpdatedAt).HasColumnName("actualizada_en").IsRequired();
        b.HasIndex(e => e.PublicId).IsUnique();
        b.HasIndex(e => new { e.CompanyId, e.UserId, e.UpdatedAt })
            .HasDatabaseName("IX_agente_conversaciones_empresa_usuario_actualizada");
    }
}

public sealed class AgentMessageConfiguration : IEntityTypeConfiguration<AgentMessage>
{
    public void Configure(EntityTypeBuilder<AgentMessage> b)
    {
        b.ToTable("agente_mensajes");
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        b.Property(e => e.PublicId).HasColumnName("id_publico").HasDefaultValueSql("uuidv7()").ValueGeneratedOnAdd().IsRequired();
        b.Property(e => e.CompanyId).HasColumnName("empresa_id").IsRequired();
        b.Property(e => e.UserId).HasColumnName("usuario_id").IsRequired();
        b.Property(e => e.ConversationId).HasColumnName("conversacion_id").IsRequired();
        b.Property(e => e.Role).HasColumnName("rol").HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(e => e.Content).HasColumnName("contenido");
        b.Property(e => e.ToolCallsJson).HasColumnName("llamadas_herramienta").HasColumnType("jsonb");
        b.Property(e => e.ToolName).HasColumnName("herramienta").HasMaxLength(80);
        b.Property(e => e.ToolCallId).HasColumnName("llamada_id").HasMaxLength(120);
        b.Property(e => e.SourceScreensJson).HasColumnName("pantallas_fuente").HasColumnType("jsonb");
        b.Property(e => e.ScreenContextJson).HasColumnName("contexto_pantalla").HasColumnType("jsonb");
        b.Property(e => e.IdempotencyKey).HasColumnName("clave_idempotencia").HasMaxLength(120);
        b.Property(e => e.ReplyToMessageId).HasColumnName("respuesta_a_id");
        b.Property(e => e.CreatedAt).HasColumnName("creado_en").IsRequired();
        b.HasOne<AgentConversation>().WithMany().HasForeignKey(e => e.ConversationId)
            .OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(e => e.PublicId).IsUnique();
        b.HasIndex(e => new { e.ConversationId, e.Id }).HasDatabaseName("IX_agente_mensajes_conversacion");
        // Última defensa de idempotencia: una clave por empresa+usuario, en BD.
        b.HasIndex(e => new { e.CompanyId, e.UserId, e.IdempotencyKey }).IsUnique()
            .HasFilter("clave_idempotencia IS NOT NULL")
            .HasDatabaseName("IX_agente_mensajes_empresa_usuario_clave");
        b.HasIndex(e => e.ReplyToMessageId).HasDatabaseName("IX_agente_mensajes_respuesta_a");
    }
}

public sealed class AgentUsageEntryConfiguration : IEntityTypeConfiguration<AgentUsageEntry>
{
    public void Configure(EntityTypeBuilder<AgentUsageEntry> b)
    {
        b.ToTable("agente_consumo");
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        b.Property(e => e.CompanyId).HasColumnName("empresa_id").IsRequired();
        b.Property(e => e.UserId).HasColumnName("usuario_id").IsRequired();
        b.Property(e => e.ConversationId).HasColumnName("conversacion_id").IsRequired();
        b.Property(e => e.ProviderKey).HasColumnName("proveedor").HasMaxLength(40).IsRequired();
        b.Property(e => e.Model).HasColumnName("modelo").HasMaxLength(120);
        b.Property(e => e.Status).HasColumnName("estado").HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(e => e.ReservedTokens).HasColumnName("tokens_reservados").IsRequired();
        b.Property(e => e.InputTokens).HasColumnName("tokens_entrada").IsRequired();
        b.Property(e => e.OutputTokens).HasColumnName("tokens_salida").IsRequired();
        b.Property(e => e.ToolCallCount).HasColumnName("llamadas_herramienta").IsRequired();
        b.Property(e => e.CreatedAt).HasColumnName("creado_en").IsRequired();
        b.Property(e => e.SettledAt).HasColumnName("liquidado_en");
        b.Ignore(e => e.CountedTokens);
        b.HasOne<AgentConversation>().WithMany().HasForeignKey(e => e.ConversationId)
            .OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(e => new { e.CompanyId, e.CreatedAt }).HasDatabaseName("IX_agente_consumo_empresa_creado");
        b.HasIndex(e => new { e.ConversationId, e.CreatedAt }).HasDatabaseName("IX_agente_consumo_conversacion_creado");
    }
}

public sealed class AgentWriteProposalConfiguration : IEntityTypeConfiguration<AgentWriteProposal>
{
    public void Configure(EntityTypeBuilder<AgentWriteProposal> b)
    {
        b.ToTable("agente_propuestas_escritura");
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        b.Property(e => e.PublicId).HasColumnName("id_publico").HasDefaultValueSql("uuidv7()").ValueGeneratedOnAdd().IsRequired();
        b.Property(e => e.CompanyId).HasColumnName("empresa_id").IsRequired();
        b.Property(e => e.UserId).HasColumnName("usuario_id").IsRequired();
        b.Property(e => e.ConversationId).HasColumnName("conversacion_id");
        b.Property(e => e.SourceMessageId).HasColumnName("mensaje_origen_id");
        b.Property(e => e.Kind).HasColumnName("tipo").HasConversion<string>().HasMaxLength(30).IsRequired();
        b.Property(e => e.ToolName).HasColumnName("herramienta").HasMaxLength(80).IsRequired();
        b.Property(e => e.PayloadJson).HasColumnName("contenido").HasColumnType("jsonb").IsRequired();
        b.Property(e => e.Summary).HasColumnName("resumen").HasMaxLength(1000).IsRequired();
        b.Property(e => e.Status).HasColumnName("estado").HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(e => e.CreatedAt).HasColumnName("creada_en").IsRequired();
        b.Property(e => e.ExpiresAt).HasColumnName("vence_en").IsRequired();
        b.Property(e => e.EditedAt).HasColumnName("editada_en");
        b.Property(e => e.ClaimedAt).HasColumnName("reclamada_en");
        b.Property(e => e.ResolvedAt).HasColumnName("resuelta_en");
        b.Property(e => e.ResolvedByUserId).HasColumnName("resuelta_por_usuario_id");
        b.Property(e => e.ResultPublicId).HasColumnName("resultado_id_publico");
        b.Property(e => e.LastError).HasColumnName("ultimo_error").HasMaxLength(500);
        b.HasOne<AgentConversation>().WithMany().HasForeignKey(e => e.ConversationId)
            .OnDelete(DeleteBehavior.SetNull);
        b.HasOne<AgentMessage>().WithMany().HasForeignKey(e => e.SourceMessageId)
            .OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(e => e.PublicId).IsUnique();
        b.HasIndex(e => new { e.CompanyId, e.UserId, e.Status, e.ExpiresAt })
            .HasDatabaseName("IX_agente_propuestas_empresa_usuario_estado_vence");
        b.HasIndex(e => e.ConversationId).HasDatabaseName("IX_agente_propuestas_conversacion");
        b.HasIndex(e => e.SourceMessageId).HasDatabaseName("IX_agente_propuestas_mensaje_origen");
    }
}
