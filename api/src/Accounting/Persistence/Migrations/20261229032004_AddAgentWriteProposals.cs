using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Accounting.Persistence.Migrations
{
    /// <summary>
    /// Tarjetas de aprobación de escritura del agente (pieza 4): propuesta
    /// pendiente por empresa+usuario con contenido editable, vencimiento,
    /// reclamo de ejecución y resultado. Tabla nueva (expand): el código
    /// anterior no la conoce y sigue funcionando; la reversa la elimina. Con
    /// RLS por empresa como el chat: lleva empresa_id y nadie la lee sin
    /// empresa activa salvo contextos de sistema sin app.company_id.
    /// </summary>
    public partial class AddAgentWriteProposals : Migration
    {
        private const string Unrestricted =
            "current_setting('app.company_id', true) IS NULL OR current_setting('app.company_id', true) = ''";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "agente_propuestas_escritura",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    id_publico = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "uuidv7()"),
                    empresa_id = table.Column<long>(type: "bigint", nullable: false),
                    usuario_id = table.Column<long>(type: "bigint", nullable: false),
                    conversacion_id = table.Column<long>(type: "bigint", nullable: true),
                    mensaje_origen_id = table.Column<long>(type: "bigint", nullable: true),
                    tipo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    herramienta = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    contenido = table.Column<string>(type: "jsonb", nullable: false),
                    resumen = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    creada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    vence_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    editada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reclamada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    resuelta_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    resuelta_por_usuario_id = table.Column<long>(type: "bigint", nullable: true),
                    resultado_id_publico = table.Column<Guid>(type: "uuid", nullable: true),
                    ultimo_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_agente_propuestas_escritura", x => x.id);
                    table.ForeignKey(
                        name: "FK_agente_propuestas_escritura_agente_conversaciones_conversac~",
                        column: x => x.conversacion_id,
                        principalTable: "agente_conversaciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_agente_propuestas_escritura_agente_mensajes_mensaje_origen_~",
                        column: x => x.mensaje_origen_id,
                        principalTable: "agente_mensajes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_agente_propuestas_conversacion",
                table: "agente_propuestas_escritura",
                column: "conversacion_id");

            migrationBuilder.CreateIndex(
                name: "IX_agente_propuestas_empresa_usuario_estado_vence",
                table: "agente_propuestas_escritura",
                columns: new[] { "empresa_id", "usuario_id", "estado", "vence_en" });

            migrationBuilder.CreateIndex(
                name: "IX_agente_propuestas_escritura_id_publico",
                table: "agente_propuestas_escritura",
                column: "id_publico",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_agente_propuestas_mensaje_origen",
                table: "agente_propuestas_escritura",
                column: "mensaje_origen_id");

            migrationBuilder.Sql("ALTER TABLE agente_propuestas_escritura ENABLE ROW LEVEL SECURITY;");
            migrationBuilder.Sql(
                "CREATE POLICY aislamiento_empresa ON agente_propuestas_escritura " +
                $"USING ({Unrestricted} OR empresa_id = current_setting('app.company_id', true)::bigint) " +
                $"WITH CHECK ({Unrestricted} OR empresa_id = current_setting('app.company_id', true)::bigint);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "agente_propuestas_escritura");
        }
    }
}
