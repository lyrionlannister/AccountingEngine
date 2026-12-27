using Accounting.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accounting.Persistence.Migrations
{
    /// <summary>Facturación electrónica por interfaces: documentos fiscales, líneas, eventos y configuración por empresa.</summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261215180000_AddElectronicInvoicing")]
    public partial class AddElectronicInvoicing : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "documentos_fiscales",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false).Annotation("Npgsql:ValueGenerationStrategy", Npgsql.EntityFrameworkCore.PostgreSQL.Metadata.NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    id_publico = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "uuidv7()"),
                    empresa_id = table.Column<long>(type: "bigint", nullable: false),
                    pais = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    moneda = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    serie = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    consecutivo = table.Column<long>(type: "bigint", nullable: true),
                    clave_idempotencia = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    hash_contenido = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    emisor_id_fiscal = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    emisor_nombre = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    receptor_id_fiscal = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    receptor_nombre = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    emitido_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    id_externo = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    referencia_xml = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    referencia_pdf = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    error_proveedor = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    motivo_anulacion = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table => table.PrimaryKey("PK_documentos_fiscales", x => x.id));

            migrationBuilder.CreateTable(
                name: "lineas_documento_fiscal",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false).Annotation("Npgsql:ValueGenerationStrategy", Npgsql.EntityFrameworkCore.PostgreSQL.Metadata.NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    documento_fiscal_id = table.Column<long>(type: "bigint", nullable: false),
                    descripcion = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    codigo_producto = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    cantidad = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    precio_unitario = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    tasa_impuesto = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: false),
                    codigo_impuesto = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lineas_documento_fiscal", x => x.id);
                    table.ForeignKey("FK_lineas_documento_fiscal_documentos_fiscales", x => x.documento_fiscal_id,
                        "documentos_fiscales", "id", onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "eventos_documento_fiscal",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false).Annotation("Npgsql:ValueGenerationStrategy", Npgsql.EntityFrameworkCore.PostgreSQL.Metadata.NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    empresa_id = table.Column<long>(type: "bigint", nullable: false),
                    documento_fiscal_id = table.Column<long>(type: "bigint", nullable: false),
                    tipo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    actor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    detalle = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ocurrido_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_eventos_documento_fiscal", x => x.id);
                    table.ForeignKey("FK_eventos_documento_fiscal_documentos_fiscales", x => x.documento_fiscal_id,
                        "documentos_fiscales", "id", onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "configuracion_facturacion_empresa",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false).Annotation("Npgsql:ValueGenerationStrategy", Npgsql.EntityFrameworkCore.PostgreSQL.Metadata.NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    id_publico = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "uuidv7()"),
                    empresa_id = table.Column<long>(type: "bigint", nullable: false),
                    pais = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    proveedor = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    endpoint = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    credenciales_cifradas = table.Column<string>(type: "text", nullable: false),
                    ajustes_json = table.Column<string>(type: "text", nullable: false),
                    tasa_impuesto_defecto = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: false),
                    activo = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_configuracion_facturacion_empresa", x => x.id));

            migrationBuilder.CreateIndex("IX_eventos_documento_fiscal_documento_fiscal_id", "eventos_documento_fiscal", "documento_fiscal_id");
            migrationBuilder.CreateIndex("IX_lineas_documento_fiscal_documento_fiscal_id", "lineas_documento_fiscal", "documento_fiscal_id");
            migrationBuilder.CreateIndex("IX_documentos_fiscales_id_publico", "documentos_fiscales", "id_publico", unique: true);
            migrationBuilder.CreateIndex("IX_documentos_fiscales_empresa_id_clave_idempotencia", "documentos_fiscales",
                new[] { "empresa_id", "clave_idempotencia" }, unique: true);
            migrationBuilder.CreateIndex("IX_configuracion_facturacion_empresa_id_publico", "configuracion_facturacion_empresa", "id_publico", unique: true);
            migrationBuilder.CreateIndex("IX_configuracion_facturacion_empresa_empresa_id", "configuracion_facturacion_empresa", "empresa_id", unique: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable("eventos_documento_fiscal");
            migrationBuilder.DropTable("lineas_documento_fiscal");
            migrationBuilder.DropTable("documentos_fiscales");
            migrationBuilder.DropTable("configuracion_facturacion_empresa");
        }
    }
}
