using Accounting.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accounting.Persistence.Migrations
{
    /// <summary>
    /// Capa comercial: suscripción por empresa, cobros, auditoría y eventos webhook procesados.
    /// Migración manual verificada contra el modelo EF el 2026-12-26 (columnas e índices);
    /// snapshot regenerado en AddRemindersNotifications; Designer intermedio pendiente (solo afecta ef migrations script).
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261226170000_AddBillingSubscriptions")]
    public partial class AddBillingSubscriptions : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "suscripciones",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false).Annotation("Npgsql:ValueGenerationStrategy", Npgsql.EntityFrameworkCore.PostgreSQL.Metadata.NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    id_publico = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "uuidv7()"),
                    empresa_id = table.Column<long>(type: "bigint", nullable: false),
                    pais = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    moneda = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    plan_clave = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    plan_nombre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    precio = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    periodo_meses = table.Column<int>(type: "integer", nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    proveedor = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ambiente_proveedor = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fuente_pago_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    fuente_pago_estado = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    tarjeta_marca = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    tarjeta_ultimos4 = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: true),
                    tarjeta_vence_mes = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    tarjeta_vence_anio = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: true),
                    correo_pagador = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    prueba_termina_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    periodo_inicio = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    periodo_fin = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    proximo_cobro_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    gracia_termina_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancela_al_fin_periodo = table.Column<bool>(type: "boolean", nullable: false),
                    cancelada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    creada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_suscripciones", x => x.id));

            migrationBuilder.CreateTable(
                name: "cobros_suscripcion",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false).Annotation("Npgsql:ValueGenerationStrategy", Npgsql.EntityFrameworkCore.PostgreSQL.Metadata.NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    id_publico = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "uuidv7()"),
                    empresa_id = table.Column<long>(type: "bigint", nullable: false),
                    suscripcion_id = table.Column<long>(type: "bigint", nullable: false),
                    referencia = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    monto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    moneda = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    transaccion_proveedor_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    motivo_fallo = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    resuelto_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cobros_suscripcion", x => x.id);
                    table.ForeignKey("FK_cobros_suscripcion_suscripciones", x => x.suscripcion_id,
                        "suscripciones", "id", onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "eventos_suscripcion",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false).Annotation("Npgsql:ValueGenerationStrategy", Npgsql.EntityFrameworkCore.PostgreSQL.Metadata.NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    empresa_id = table.Column<long>(type: "bigint", nullable: false),
                    suscripcion_id = table.Column<long>(type: "bigint", nullable: false),
                    tipo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    actor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    detalle = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ocurrido_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_eventos_suscripcion", x => x.id);
                    table.ForeignKey("FK_eventos_suscripcion_suscripciones", x => x.suscripcion_id,
                        "suscripciones", "id", onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "eventos_webhook_pago",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false).Annotation("Npgsql:ValueGenerationStrategy", Npgsql.EntityFrameworkCore.PostgreSQL.Metadata.NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    proveedor = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ambiente = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    clave_evento = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    transaccion_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    referencia = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    resultado = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    recibido_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_eventos_webhook_pago", x => x.id));

            migrationBuilder.CreateIndex("IX_suscripciones_id_publico", "suscripciones", "id_publico", unique: true);
            migrationBuilder.CreateIndex("IX_suscripciones_empresa_id", "suscripciones", "empresa_id", unique: true);
            migrationBuilder.CreateIndex("IX_suscripciones_estado_proximo_cobro_en", "suscripciones",
                new[] { "estado", "proximo_cobro_en" });
            migrationBuilder.CreateIndex("IX_cobros_suscripcion_id_publico", "cobros_suscripcion", "id_publico", unique: true);
            migrationBuilder.CreateIndex("IX_cobros_suscripcion_referencia", "cobros_suscripcion", "referencia", unique: true);
            migrationBuilder.CreateIndex("IX_cobros_suscripcion_transaccion_proveedor_id", "cobros_suscripcion",
                "transaccion_proveedor_id", unique: true);
            migrationBuilder.CreateIndex("IX_cobros_suscripcion_empresa_id_creado_en", "cobros_suscripcion",
                new[] { "empresa_id", "creado_en" });
            migrationBuilder.CreateIndex("IX_eventos_suscripcion_empresa_id_suscripcion_id_ocurrido_en", "eventos_suscripcion",
                new[] { "empresa_id", "suscripcion_id", "ocurrido_en" });
            migrationBuilder.CreateIndex("IX_cobros_suscripcion_suscripcion_id", "cobros_suscripcion", "suscripcion_id");
            migrationBuilder.CreateIndex("IX_eventos_suscripcion_suscripcion_id", "eventos_suscripcion", "suscripcion_id");
            migrationBuilder.CreateIndex("IX_eventos_webhook_pago_proveedor_ambiente_clave_evento", "eventos_webhook_pago",
                new[] { "proveedor", "ambiente", "clave_evento" }, unique: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable("eventos_webhook_pago");
            migrationBuilder.DropTable("eventos_suscripcion");
            migrationBuilder.DropTable("cobros_suscripcion");
            migrationBuilder.DropTable("suscripciones");
        }
    }
}
