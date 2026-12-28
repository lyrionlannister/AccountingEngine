using Accounting.Domain.Invoicing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Accounting.Configurations;

public sealed class FiscalDocumentConfiguration : IEntityTypeConfiguration<FiscalDocument>
{
    public void Configure(EntityTypeBuilder<FiscalDocument> b)
    {
        b.ToTable("documentos_fiscales");
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        b.Property(e => e.PublicId).HasColumnName("id_publico").HasDefaultValueSql("uuidv7()").ValueGeneratedOnAdd().IsRequired();
        b.Property(e => e.CompanyId).HasColumnName("empresa_id").IsRequired();
        b.Property(e => e.CountryCode).HasColumnName("pais").HasMaxLength(2).IsRequired();
        b.Property(e => e.CurrencyCode).HasColumnName("moneda").HasMaxLength(3).IsRequired();
        b.Property(e => e.Type).HasColumnName("tipo").HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(e => e.Status).HasColumnName("estado").HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(e => e.Series).HasColumnName("serie").HasMaxLength(20).IsRequired();
        b.Property(e => e.Consecutive).HasColumnName("consecutivo");
        b.Property(e => e.IdempotencyKey).HasColumnName("clave_idempotencia").HasMaxLength(120).IsRequired();
        b.Property(e => e.ContentHash).HasColumnName("hash_contenido").HasMaxLength(64).IsRequired();
        b.Property(e => e.IssuerTaxId).HasColumnName("emisor_id_fiscal").HasMaxLength(30).IsRequired();
        b.Property(e => e.IssuerName).HasColumnName("emisor_nombre").HasMaxLength(300).IsRequired();
        b.Property(e => e.ReceiverTaxId).HasColumnName("receptor_id_fiscal").HasMaxLength(30).IsRequired();
        b.Property(e => e.ReceiverName).HasColumnName("receptor_nombre").HasMaxLength(300).IsRequired();
        b.Property(e => e.IssuedAt).HasColumnName("emitido_en").IsRequired();
        b.Property(e => e.ExternalId).HasColumnName("id_externo").HasMaxLength(120);
        b.Property(e => e.OfficialNumber).HasColumnName("numero_oficial").HasMaxLength(60);
        b.Property(e => e.UniqueCode).HasColumnName("codigo_unico").HasMaxLength(120);
        b.Property(e => e.CancellationExternalId).HasColumnName("id_externo_anulacion").HasMaxLength(120);
        b.Property(e => e.SubmissionAttempt).HasColumnName("intento_envio").HasDefaultValue(1).IsRequired();
        b.OwnsOne(e => e.Receiver, r =>
        {
            r.Property(x => x.IdentificationType).HasColumnName("receptor_tipo_documento").HasMaxLength(5);
            r.Property(x => x.IsLegalEntity).HasColumnName("receptor_persona_juridica");
            r.Property(x => x.Email).HasColumnName("receptor_correo").HasMaxLength(300);
            r.Property(x => x.Address).HasColumnName("receptor_direccion").HasMaxLength(300);
            r.Property(x => x.MunicipalityCode).HasColumnName("receptor_municipio").HasMaxLength(10);
        });
        b.OwnsOne(e => e.Payment, r =>
        {
            r.Property(x => x.IsCredit).HasColumnName("pago_credito");
            r.Property(x => x.MethodCode).HasColumnName("pago_medio").HasMaxLength(5);
            r.Property(x => x.DueDate).HasColumnName("pago_vencimiento");
        });
        b.Property(e => e.XmlReference).HasColumnName("referencia_xml").HasMaxLength(1000);
        b.Property(e => e.PdfReference).HasColumnName("referencia_pdf").HasMaxLength(1000);
        b.Property(e => e.ProviderError).HasColumnName("error_proveedor").HasMaxLength(2000);
        b.Property(e => e.CancellationReason).HasColumnName("motivo_anulacion").HasMaxLength(500);
        b.Ignore(e => e.SubmissionKey); b.Ignore(e => e.AwaitingProvider); b.Ignore(e => e.CancellationPending);
        b.Ignore(e => e.Subtotal); b.Ignore(e => e.TaxTotal); b.Ignore(e => e.Total);
        b.HasIndex(e => e.PublicId).IsUnique();
        b.HasIndex(e => new { e.CompanyId, e.IdempotencyKey }).IsUnique();
        // El aviso del proveedor solo trae su identificador.
        b.HasIndex(e => e.ExternalId);
        b.HasIndex(e => e.CancellationExternalId);
        b.HasMany(e => e.Lines).WithOne().HasForeignKey(l => l.FiscalDocumentId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(e => e.Events).WithOne().HasForeignKey(ev => ev.FiscalDocumentId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class FiscalDocumentLineConfiguration : IEntityTypeConfiguration<FiscalDocumentLine>
{
    public void Configure(EntityTypeBuilder<FiscalDocumentLine> b)
    {
        b.ToTable("lineas_documento_fiscal");
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        b.Property(e => e.FiscalDocumentId).HasColumnName("documento_fiscal_id").IsRequired();
        b.Property(e => e.Description).HasColumnName("descripcion").HasMaxLength(500).IsRequired();
        b.Property(e => e.ProductCode).HasColumnName("codigo_producto").HasMaxLength(50);
        b.Property(e => e.Quantity).HasColumnName("cantidad").HasPrecision(18, 6).IsRequired();
        b.Property(e => e.UnitPrice).HasColumnName("precio_unitario").HasPrecision(18, 6).IsRequired();
        b.Property(e => e.TaxRate).HasColumnName("tasa_impuesto").HasPrecision(9, 6).IsRequired();
        b.Property(e => e.TaxCode).HasColumnName("codigo_impuesto").HasMaxLength(20).IsRequired();
        b.Ignore(e => e.LineSubtotal); b.Ignore(e => e.TaxAmount);
    }
}

public sealed class FiscalDocumentEventConfiguration : IEntityTypeConfiguration<FiscalDocumentEvent>
{
    public void Configure(EntityTypeBuilder<FiscalDocumentEvent> b)
    {
        b.ToTable("eventos_documento_fiscal");
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        b.Property(e => e.CompanyId).HasColumnName("empresa_id").IsRequired();
        b.Property(e => e.FiscalDocumentId).HasColumnName("documento_fiscal_id").IsRequired();
        b.Property(e => e.Kind).HasColumnName("tipo").HasMaxLength(30).IsRequired();
        b.Property(e => e.Actor).HasColumnName("actor").HasMaxLength(200).IsRequired();
        b.Property(e => e.Detail).HasColumnName("detalle").HasMaxLength(2000);
        b.Property(e => e.OccurredAt).HasColumnName("ocurrido_en").IsRequired();
    }
}

public sealed class CompanyInvoicingConfigurationConfiguration : IEntityTypeConfiguration<CompanyInvoicingConfiguration>
{
    public void Configure(EntityTypeBuilder<CompanyInvoicingConfiguration> b)
    {
        b.ToTable("configuracion_facturacion_empresa");
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        b.Property(e => e.PublicId).HasColumnName("id_publico").HasDefaultValueSql("uuidv7()").ValueGeneratedOnAdd().IsRequired();
        b.Property(e => e.CompanyId).HasColumnName("empresa_id").IsRequired();
        b.Property(e => e.CountryCode).HasColumnName("pais").HasMaxLength(2).IsRequired();
        b.Property(e => e.ProviderKey).HasColumnName("proveedor").HasMaxLength(50).IsRequired();
        b.Property(e => e.Endpoint).HasColumnName("endpoint").HasMaxLength(500).IsRequired();
        b.Property(e => e.EncryptedCredentials).HasColumnName("credenciales_cifradas").IsRequired();
        b.Property(e => e.SettingsJson).HasColumnName("ajustes_json").IsRequired();
        b.Property(e => e.DefaultTaxRate).HasColumnName("tasa_impuesto_defecto").HasPrecision(9, 6).IsRequired();
        b.Property(e => e.IsActive).HasColumnName("activo").IsRequired();
        b.HasIndex(e => e.PublicId).IsUnique();
        b.HasIndex(e => e.CompanyId).IsUnique();
    }
}

public sealed class InvoiceIssuerConfiguration : IEntityTypeConfiguration<InvoiceIssuer>
{
    public void Configure(EntityTypeBuilder<InvoiceIssuer> b)
    {
        b.ToTable("emisores_facturacion");
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        b.Property(e => e.PublicId).HasColumnName("id_publico").HasDefaultValueSql("uuidv7()").ValueGeneratedOnAdd().IsRequired();
        b.Property(e => e.CompanyId).HasColumnName("empresa_id").IsRequired();
        b.Property(e => e.ExternalId).HasColumnName("id_externo").HasMaxLength(120).IsRequired();
        b.Property(e => e.TaxId).HasColumnName("id_fiscal").HasMaxLength(30).IsRequired();
        b.Property(e => e.LegalName).HasColumnName("razon_social").HasMaxLength(200).IsRequired();
        b.Property(e => e.NumberingRangeId).HasColumnName("rango_factura_id");
        b.Property(e => e.CreditNoteRangeId).HasColumnName("rango_nota_credito_id");
        b.Property(e => e.IsActive).HasColumnName("activo").IsRequired();
        b.Property(e => e.CreatedBy).HasColumnName("creado_por").HasMaxLength(200).IsRequired();
        b.Property(e => e.CreatedAt).HasColumnName("creado_en").IsRequired();
        b.HasIndex(e => e.PublicId).IsUnique();
        b.HasIndex(e => e.ExternalId).IsUnique();
        b.HasIndex(e => e.CompanyId, "ux_emisores_facturacion_empresa_activo").IsUnique().HasFilter("activo");
    }
}
