using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Accounting.Persistence.Migrations
{
    /// <summary>
    /// Chat del agente de IA: conversaciones y mensajes por empresa+usuario y
    /// consumo medido por empresa. Tablas nuevas (expand): el código anterior
    /// no las conoce y sigue funcionando; la reversa las elimina. Con RLS por
    /// empresa como la facturación: las tres llevan empresa_id y nadie las lee
    /// sin empresa activa salvo contextos de sistema sin app.company_id.
    /// </summary>
    public partial class AddAgentChat : Migration
    {
        private static readonly string[] CompanyTables =
            ["agente_conversaciones", "agente_mensajes", "agente_consumo"];

        private const string Unrestricted =
            "current_setting('app.company_id', true) IS NULL OR current_setting('app.company_id', true) = ''";
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "agente_conversaciones",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    id_publico = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "uuidv7()"),
                    empresa_id = table.Column<long>(type: "bigint", nullable: false),
                    usuario_id = table.Column<long>(type: "bigint", nullable: false),
                    titulo = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    creada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_agente_conversaciones", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "agente_consumo",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    empresa_id = table.Column<long>(type: "bigint", nullable: false),
                    usuario_id = table.Column<long>(type: "bigint", nullable: false),
                    conversacion_id = table.Column<long>(type: "bigint", nullable: false),
                    proveedor = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    modelo = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    tokens_reservados = table.Column<int>(type: "integer", nullable: false),
                    tokens_entrada = table.Column<int>(type: "integer", nullable: false),
                    tokens_salida = table.Column<int>(type: "integer", nullable: false),
                    llamadas_herramienta = table.Column<int>(type: "integer", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    liquidado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_agente_consumo", x => x.id);
                    table.ForeignKey(
                        name: "FK_agente_consumo_agente_conversaciones_conversacion_id",
                        column: x => x.conversacion_id,
                        principalTable: "agente_conversaciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "agente_mensajes",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    id_publico = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "uuidv7()"),
                    empresa_id = table.Column<long>(type: "bigint", nullable: false),
                    usuario_id = table.Column<long>(type: "bigint", nullable: false),
                    conversacion_id = table.Column<long>(type: "bigint", nullable: false),
                    rol = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    contenido = table.Column<string>(type: "text", nullable: true),
                    llamadas_herramienta = table.Column<string>(type: "jsonb", nullable: true),
                    herramienta = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    llamada_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    pantallas_fuente = table.Column<string>(type: "jsonb", nullable: true),
                    contexto_pantalla = table.Column<string>(type: "jsonb", nullable: true),
                    clave_idempotencia = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    respuesta_a_id = table.Column<long>(type: "bigint", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_agente_mensajes", x => x.id);
                    table.ForeignKey(
                        name: "FK_agente_mensajes_agente_conversaciones_conversacion_id",
                        column: x => x.conversacion_id,
                        principalTable: "agente_conversaciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_agente_consumo_conversacion_creado",
                table: "agente_consumo",
                columns: new[] { "conversacion_id", "creado_en" });

            migrationBuilder.CreateIndex(
                name: "IX_agente_consumo_empresa_creado",
                table: "agente_consumo",
                columns: new[] { "empresa_id", "creado_en" });

            migrationBuilder.CreateIndex(
                name: "IX_agente_conversaciones_empresa_usuario_actualizada",
                table: "agente_conversaciones",
                columns: new[] { "empresa_id", "usuario_id", "actualizada_en" });

            migrationBuilder.CreateIndex(
                name: "IX_agente_conversaciones_id_publico",
                table: "agente_conversaciones",
                column: "id_publico",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_agente_mensajes_conversacion",
                table: "agente_mensajes",
                columns: new[] { "conversacion_id", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_agente_mensajes_empresa_usuario_clave",
                table: "agente_mensajes",
                columns: new[] { "empresa_id", "usuario_id", "clave_idempotencia" },
                unique: true,
                filter: "clave_idempotencia IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_agente_mensajes_id_publico",
                table: "agente_mensajes",
                column: "id_publico",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_agente_mensajes_respuesta_a",
                table: "agente_mensajes",
                column: "respuesta_a_id");

            foreach (var table in CompanyTables)
            {
                migrationBuilder.Sql($"ALTER TABLE {table} ENABLE ROW LEVEL SECURITY;");
                migrationBuilder.Sql(
                    $"CREATE POLICY aislamiento_empresa ON {table} " +
                    $"USING ({Unrestricted} OR empresa_id = current_setting('app.company_id', true)::bigint) " +
                    $"WITH CHECK ({Unrestricted} OR empresa_id = current_setting('app.company_id', true)::bigint);");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "agente_consumo");

            migrationBuilder.DropTable(
                name: "agente_mensajes");

            migrationBuilder.DropTable(
                name: "agente_conversaciones");
        }
    }
}
