using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Auth.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSystemAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "auditoria_sistema",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    id_publico = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "uuidv7()"),
                    tipo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ocurrido_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor_usuario_id = table.Column<long>(type: "bigint", nullable: true),
                    actor_correo = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: true),
                    usuario_afectado_id = table.Column<long>(type: "bigint", nullable: true),
                    usuario_afectado_correo = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: true),
                    empresa_id = table.Column<long>(type: "bigint", nullable: true),
                    ip = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                    detalle = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_auditoria_sistema", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_auditoria_sistema_actor_fecha",
                table: "auditoria_sistema",
                columns: new[] { "actor_usuario_id", "ocurrido_en" });

            migrationBuilder.CreateIndex(
                name: "ix_auditoria_sistema_afectado_fecha",
                table: "auditoria_sistema",
                columns: new[] { "usuario_afectado_id", "ocurrido_en" });

            migrationBuilder.CreateIndex(
                name: "ix_auditoria_sistema_empresa_fecha",
                table: "auditoria_sistema",
                columns: new[] { "empresa_id", "ocurrido_en" });

            migrationBuilder.CreateIndex(
                name: "ix_auditoria_sistema_fecha",
                table: "auditoria_sistema",
                column: "ocurrido_en");

            migrationBuilder.CreateIndex(
                name: "IX_auditoria_sistema_id_publico",
                table: "auditoria_sistema",
                column: "id_publico",
                unique: true);

            // Insert-only, por dos vías:
            // 1) Trigger que rechaza UPDATE/DELETE/TRUNCATE con 42501 para cualquier rol. No depende del orden de
            //    las migraciones: Auth migra antes que Accounting, que es quien crea motor_contable_app y le da
            //    GRANT UPDATE/DELETE sobre todas las tablas existentes.
            // 2) REVOKE al rol de la app si ya existe (base ya migrada): la misma garantía que auditoria_contable.
            // El rol propietario podría desactivar el trigger; eso queda fuera de alcance (ver plan: cadena de hashes).
            migrationBuilder.Sql(@"
CREATE FUNCTION auditoria_sistema_rechazar_cambios() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'auditoria_sistema es de solo inserción: % no está permitido', TG_OP
        USING ERRCODE = 'insufficient_privilege';
END
$$;

CREATE TRIGGER tr_auditoria_sistema_sin_cambios
    BEFORE UPDATE OR DELETE ON auditoria_sistema
    FOR EACH ROW EXECUTE FUNCTION auditoria_sistema_rechazar_cambios();

CREATE TRIGGER tr_auditoria_sistema_sin_truncate
    BEFORE TRUNCATE ON auditoria_sistema
    FOR EACH STATEMENT EXECUTE FUNCTION auditoria_sistema_rechazar_cambios();

DO $$
BEGIN
    IF EXISTS (SELECT FROM pg_catalog.pg_roles WHERE rolname = 'motor_contable_app') THEN
        GRANT SELECT, INSERT ON auditoria_sistema TO motor_contable_app;
        REVOKE UPDATE, DELETE, TRUNCATE ON auditoria_sistema FROM motor_contable_app;
    END IF;
END
$$;
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "auditoria_sistema");

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS auditoria_sistema_rechazar_cambios();");
        }
    }
}
