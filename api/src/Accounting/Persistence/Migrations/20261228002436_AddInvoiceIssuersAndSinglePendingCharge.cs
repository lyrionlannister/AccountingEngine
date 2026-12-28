using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Accounting.Persistence.Migrations
{
    /// <summary>
    /// Emisores del servicio de facturación y un solo cobro de suscripción en curso. <c>emisores_facturacion</c> queda
    /// sin RLS a propósito: el aviso del proveedor llega sin empresa activa y esta tabla es la que dice cuál es. No
    /// guarda credenciales y el resto de lecturas pasa por el filtro global de EF.
    /// </summary>
    public partial class AddInvoiceIssuersAndSinglePendingCharge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "codigo_unico",
                table: "documentos_fiscales",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "id_externo_anulacion",
                table: "documentos_fiscales",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "intento_envio",
                table: "documentos_fiscales",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<string>(
                name: "numero_oficial",
                table: "documentos_fiscales",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "pago_credito",
                table: "documentos_fiscales",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pago_medio",
                table: "documentos_fiscales",
                type: "character varying(5)",
                maxLength: 5,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "pago_vencimiento",
                table: "documentos_fiscales",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "receptor_correo",
                table: "documentos_fiscales",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "receptor_direccion",
                table: "documentos_fiscales",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "receptor_municipio",
                table: "documentos_fiscales",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "receptor_persona_juridica",
                table: "documentos_fiscales",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "receptor_tipo_documento",
                table: "documentos_fiscales",
                type: "character varying(5)",
                maxLength: 5,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "emisores_facturacion",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    id_publico = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "uuidv7()"),
                    empresa_id = table.Column<long>(type: "bigint", nullable: false),
                    id_externo = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    id_fiscal = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    razon_social = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    rango_factura_id = table.Column<long>(type: "bigint", nullable: true),
                    rango_nota_credito_id = table.Column<long>(type: "bigint", nullable: true),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    creado_por = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_emisores_facturacion", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_documentos_fiscales_id_externo",
                table: "documentos_fiscales",
                column: "id_externo");

            migrationBuilder.CreateIndex(
                name: "IX_documentos_fiscales_id_externo_anulacion",
                table: "documentos_fiscales",
                column: "id_externo_anulacion");

            // Si ya hay varios cobros en curso para una suscripción, se conserva el más reciente. Los demás quedan en
            // error, estado desde el que un aviso aprobado de la pasarela todavía se puede aplicar.
            migrationBuilder.Sql("""
                UPDATE cobros_suscripcion c
                SET estado = 'Error', resuelto_en = now(),
                    motivo_fallo = 'Cobro duplicado en curso cerrado al exigir uno solo por suscripción.'
                WHERE c.estado = 'Pending' AND EXISTS (
                    SELECT 1 FROM cobros_suscripcion r
                    WHERE r.suscripcion_id = c.suscripcion_id AND r.estado = 'Pending' AND r.id > c.id);
                """);

            migrationBuilder.CreateIndex(
                name: "ux_cobros_suscripcion_pendiente",
                table: "cobros_suscripcion",
                column: "suscripcion_id",
                unique: true,
                filter: "estado = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_emisores_facturacion_id_externo",
                table: "emisores_facturacion",
                column: "id_externo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_emisores_facturacion_id_publico",
                table: "emisores_facturacion",
                column: "id_publico",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_emisores_facturacion_empresa_activo",
                table: "emisores_facturacion",
                column: "empresa_id",
                unique: true,
                filter: "activo");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "emisores_facturacion");

            migrationBuilder.DropIndex(
                name: "IX_documentos_fiscales_id_externo",
                table: "documentos_fiscales");

            migrationBuilder.DropIndex(
                name: "IX_documentos_fiscales_id_externo_anulacion",
                table: "documentos_fiscales");

            migrationBuilder.DropIndex(
                name: "ux_cobros_suscripcion_pendiente",
                table: "cobros_suscripcion");

            migrationBuilder.DropColumn(
                name: "codigo_unico",
                table: "documentos_fiscales");

            migrationBuilder.DropColumn(
                name: "id_externo_anulacion",
                table: "documentos_fiscales");

            migrationBuilder.DropColumn(
                name: "intento_envio",
                table: "documentos_fiscales");

            migrationBuilder.DropColumn(
                name: "numero_oficial",
                table: "documentos_fiscales");

            migrationBuilder.DropColumn(
                name: "pago_credito",
                table: "documentos_fiscales");

            migrationBuilder.DropColumn(
                name: "pago_medio",
                table: "documentos_fiscales");

            migrationBuilder.DropColumn(
                name: "pago_vencimiento",
                table: "documentos_fiscales");

            migrationBuilder.DropColumn(
                name: "receptor_correo",
                table: "documentos_fiscales");

            migrationBuilder.DropColumn(
                name: "receptor_direccion",
                table: "documentos_fiscales");

            migrationBuilder.DropColumn(
                name: "receptor_municipio",
                table: "documentos_fiscales");

            migrationBuilder.DropColumn(
                name: "receptor_persona_juridica",
                table: "documentos_fiscales");

            migrationBuilder.DropColumn(
                name: "receptor_tipo_documento",
                table: "documentos_fiscales");
        }
    }
}
