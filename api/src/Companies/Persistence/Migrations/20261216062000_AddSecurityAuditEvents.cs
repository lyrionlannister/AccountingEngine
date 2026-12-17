using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Companies.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSecurityAuditEvents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "eventos_seguridad",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    empresa_id = table.Column<long>(type: "bigint", nullable: true),
                    actor_usuario_id = table.Column<long>(type: "bigint", nullable: true),
                    objetivo_usuario_id = table.Column<long>(type: "bigint", nullable: true),
                    tipo_evento = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    ip = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                    detalle = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ocurrido_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_eventos_seguridad", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_eventos_seguridad_empresa_id_ocurrido_en",
                table: "eventos_seguridad",
                columns: new[] { "empresa_id", "ocurrido_en" });

            migrationBuilder.CreateIndex(
                name: "IX_eventos_seguridad_objetivo_usuario_id_ocurrido_en",
                table: "eventos_seguridad",
                columns: new[] { "objetivo_usuario_id", "ocurrido_en" });

            // Append-only para el rol de aplicación, igual que la auditoría contable.
            migrationBuilder.Sql(
                "DO $$ BEGIN " +
                "IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'motor_contable_app') THEN " +
                "GRANT SELECT, INSERT ON TABLE eventos_seguridad TO motor_contable_app; " +
                "REVOKE UPDATE, DELETE, TRUNCATE ON TABLE eventos_seguridad FROM motor_contable_app; " +
                "END IF; END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "eventos_seguridad");
        }
    }
}
