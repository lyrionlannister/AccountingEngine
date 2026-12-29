using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Accounting.Persistence.Migrations
{
    /// <summary>
    /// Credenciales del servidor MCP externo: una por empresa+usuario, con
    /// hash del token (nunca el token), alcance cerrado, vencimiento y
    /// revocación. Tabla nueva (expand): el código anterior no la conoce y
    /// sigue funcionando; la reversa la elimina. Sin RLS a propósito, como
    /// suscripciones: la autenticación la lee por hash exacto antes de que
    /// exista empresa activa —es la que descubre la empresa— y una política
    /// la dejaría ciega; el aislamiento lo dan el filtro global de EF, los
    /// filtros explícitos por empresa+usuario en gestión y que el hash no
    /// se puede enumerar.
    /// </summary>
    public partial class AddMcpCredentials : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "agente_credenciales_mcp",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    id_publico = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "uuidv7()"),
                    empresa_id = table.Column<long>(type: "bigint", nullable: false),
                    usuario_id = table.Column<long>(type: "bigint", nullable: false),
                    nombre = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    prefijo_token = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    hash_token = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    alcance = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    creada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    vence_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revocada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revocada_por_usuario_id = table.Column<long>(type: "bigint", nullable: true),
                    ultimo_uso_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_agente_credenciales_mcp", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_agente_credenciales_mcp_empresa_usuario_creada",
                table: "agente_credenciales_mcp",
                columns: new[] { "empresa_id", "usuario_id", "creada_en" });

            migrationBuilder.CreateIndex(
                name: "IX_agente_credenciales_mcp_hash_token",
                table: "agente_credenciales_mcp",
                column: "hash_token",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_agente_credenciales_mcp_id_publico",
                table: "agente_credenciales_mcp",
                column: "id_publico",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "agente_credenciales_mcp");
        }
    }
}
