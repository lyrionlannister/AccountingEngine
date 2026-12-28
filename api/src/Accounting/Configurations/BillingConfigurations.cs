using Accounting.Domain.Billing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Accounting.Configurations;

public sealed class SubscriptionConfiguration : IEntityTypeConfiguration<Subscription>
{
    public void Configure(EntityTypeBuilder<Subscription> b)
    {
        b.ToTable("suscripciones");
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        b.Property(e => e.PublicId).HasColumnName("id_publico").HasDefaultValueSql("uuidv7()").ValueGeneratedOnAdd().IsRequired();
        b.Property(e => e.CompanyId).HasColumnName("empresa_id").IsRequired();
        b.Property(e => e.CountryCode).HasColumnName("pais").HasMaxLength(2).IsRequired();
        b.Property(e => e.CurrencyCode).HasColumnName("moneda").HasMaxLength(3).IsRequired();
        b.Property(e => e.PlanKey).HasColumnName("plan_clave").HasMaxLength(50).IsRequired();
        b.Property(e => e.PlanName).HasColumnName("plan_nombre").HasMaxLength(100).IsRequired();
        b.Property(e => e.Price).HasColumnName("precio").HasPrecision(18, 2).IsRequired();
        b.Property(e => e.PeriodMonths).HasColumnName("periodo_meses").IsRequired();
        b.Property(e => e.Status).HasColumnName("estado").HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(e => e.ProviderKey).HasColumnName("proveedor").HasMaxLength(50).IsRequired();
        b.Property(e => e.ProviderEnvironment).HasColumnName("ambiente_proveedor").HasMaxLength(20).IsRequired();
        b.Property(e => e.PaymentSourceId).HasColumnName("fuente_pago_id").HasMaxLength(100);
        b.Property(e => e.PaymentSourceStatus).HasColumnName("fuente_pago_estado").HasMaxLength(30);
        b.Property(e => e.CardBrand).HasColumnName("tarjeta_marca").HasMaxLength(30);
        b.Property(e => e.CardLastFour).HasColumnName("tarjeta_ultimos4").HasMaxLength(4);
        b.Property(e => e.CardExpMonth).HasColumnName("tarjeta_vence_mes").HasMaxLength(2);
        b.Property(e => e.CardExpYear).HasColumnName("tarjeta_vence_anio").HasMaxLength(4);
        b.Property(e => e.CustomerEmail).HasColumnName("correo_pagador").HasMaxLength(300);
        b.Property(e => e.TrialEndsAt).HasColumnName("prueba_termina_en");
        b.Property(e => e.CurrentPeriodStart).HasColumnName("periodo_inicio");
        b.Property(e => e.CurrentPeriodEnd).HasColumnName("periodo_fin");
        b.Property(e => e.NextChargeAt).HasColumnName("proximo_cobro_en");
        b.Property(e => e.GraceEndsAt).HasColumnName("gracia_termina_en");
        b.Property(e => e.CancelAtPeriodEnd).HasColumnName("cancela_al_fin_periodo").IsRequired();
        b.Property(e => e.CancelledAt).HasColumnName("cancelada_en");
        b.Property(e => e.CreatedAt).HasColumnName("creada_en").IsRequired();
        b.Property(e => e.UpdatedAt).HasColumnName("actualizada_en").IsRequired();
        b.HasIndex(e => e.PublicId).IsUnique();
        b.HasIndex(e => e.CompanyId).IsUnique();
        b.HasIndex(e => new { e.Status, e.NextChargeAt });
        b.HasMany(e => e.Events).WithOne().HasForeignKey(ev => ev.SubscriptionId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(e => e.Charges).WithOne().HasForeignKey(c => c.SubscriptionId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class SubscriptionChargeConfiguration : IEntityTypeConfiguration<SubscriptionCharge>
{
    internal const string SinglePendingIndexName = "ux_cobros_suscripcion_pendiente";

    public void Configure(EntityTypeBuilder<SubscriptionCharge> b)
    {
        b.ToTable("cobros_suscripcion");
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        b.Property(e => e.PublicId).HasColumnName("id_publico").HasDefaultValueSql("uuidv7()").ValueGeneratedOnAdd().IsRequired();
        b.Property(e => e.CompanyId).HasColumnName("empresa_id").IsRequired();
        b.Property(e => e.SubscriptionId).HasColumnName("suscripcion_id").IsRequired();
        b.Property(e => e.Reference).HasColumnName("referencia").HasMaxLength(120).IsRequired();
        b.Property(e => e.Amount).HasColumnName("monto").HasPrecision(18, 2).IsRequired();
        b.Property(e => e.CurrencyCode).HasColumnName("moneda").HasMaxLength(3).IsRequired();
        b.Property(e => e.Status).HasColumnName("estado").HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(e => e.ProviderTransactionId).HasColumnName("transaccion_proveedor_id").HasMaxLength(120);
        b.Property(e => e.FailureReason).HasColumnName("motivo_fallo").HasMaxLength(2000);
        b.Property(e => e.CreatedAt).HasColumnName("creado_en").IsRequired();
        b.Property(e => e.ResolvedAt).HasColumnName("resuelto_en");
        b.HasIndex(e => e.PublicId).IsUnique();
        b.HasIndex(e => e.Reference).IsUnique();
        b.HasIndex(e => e.ProviderTransactionId).IsUnique();
        b.HasIndex(e => new { e.CompanyId, e.CreatedAt });
        // Dos solicitudes simultáneas no pueden dejar dos cobros en curso para la misma suscripción.
        b.HasIndex(e => e.SubscriptionId, SinglePendingIndexName).IsUnique().HasFilter("estado = 'Pending'");
        b.HasIndex(e => e.SubscriptionId);
    }
}

public sealed class SubscriptionEventConfiguration : IEntityTypeConfiguration<SubscriptionEvent>
{
    public void Configure(EntityTypeBuilder<SubscriptionEvent> b)
    {
        b.ToTable("eventos_suscripcion");
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        b.Property(e => e.CompanyId).HasColumnName("empresa_id").IsRequired();
        b.Property(e => e.SubscriptionId).HasColumnName("suscripcion_id").IsRequired();
        b.Property(e => e.Kind).HasColumnName("tipo").HasMaxLength(40).IsRequired();
        b.Property(e => e.Actor).HasColumnName("actor").HasMaxLength(200).IsRequired();
        b.Property(e => e.Detail).HasColumnName("detalle").HasMaxLength(2000);
        b.Property(e => e.OccurredAt).HasColumnName("ocurrido_en").IsRequired();
        b.HasIndex(e => new { e.CompanyId, e.SubscriptionId, e.OccurredAt });
    }
}

public sealed class PaymentWebhookEventConfiguration : IEntityTypeConfiguration<PaymentWebhookEvent>
{
    public void Configure(EntityTypeBuilder<PaymentWebhookEvent> b)
    {
        b.ToTable("eventos_webhook_pago");
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        b.Property(e => e.ProviderKey).HasColumnName("proveedor").HasMaxLength(50).IsRequired();
        b.Property(e => e.Environment).HasColumnName("ambiente").HasMaxLength(20).IsRequired();
        b.Property(e => e.EventKey).HasColumnName("clave_evento").HasMaxLength(200).IsRequired();
        b.Property(e => e.TransactionId).HasColumnName("transaccion_id").HasMaxLength(120);
        b.Property(e => e.Reference).HasColumnName("referencia").HasMaxLength(120);
        b.Property(e => e.Outcome).HasColumnName("resultado").HasMaxLength(60).IsRequired();
        b.Property(e => e.ReceivedAt).HasColumnName("recibido_en").IsRequired();
        b.HasIndex(e => new { e.ProviderKey, e.Environment, e.EventKey }).IsUnique();
    }
}
