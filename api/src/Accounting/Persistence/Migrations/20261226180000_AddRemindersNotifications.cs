using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accounting.Persistence.Migrations
{
    /// <summary>
    /// Fase 1 agente: recordatorios, notificaciones in-app y preferencias por usuario.
    /// Migración manual verificada contra el modelo EF el 2026-12-26; Designer y snapshot
    /// regenerados con dotnet ef (has-pending-model-changes: sin cambios).
    /// </summary>
    public partial class AddRemindersNotifications : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "recordatorios",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false).Annotation("Npgsql:ValueGenerationStrategy", Npgsql.EntityFrameworkCore.PostgreSQL.Metadata.NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    id_publico = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "uuidv7()"),
                    empresa_id = table.Column<long>(type: "bigint", nullable: false),
                    usuario_dueno_id = table.Column<long>(type: "bigint", nullable: false),
                    usuario_asignado_id = table.Column<long>(type: "bigint", nullable: true),
                    titulo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    detalle = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    vence_en_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    zona_horaria = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    recurrencia = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    urgente = table.Column<bool>(type: "boolean", nullable: false),
                    origen = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    serie_id = table.Column<Guid>(type: "uuid", nullable: false),
                    avisado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_recordatorios", x => x.id));

            migrationBuilder.CreateTable(
                name: "notificaciones",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false).Annotation("Npgsql:ValueGenerationStrategy", Npgsql.EntityFrameworkCore.PostgreSQL.Metadata.NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    id_publico = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "uuidv7()"),
                    empresa_id = table.Column<long>(type: "bigint", nullable: false),
                    usuario_id = table.Column<long>(type: "bigint", nullable: false),
                    tipo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    titulo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    cuerpo = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    enlace = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    clave_deduplicacion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    leida = table.Column<bool>(type: "boolean", nullable: false),
                    creada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    leida_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table => table.PrimaryKey("PK_notificaciones", x => x.id));

            migrationBuilder.CreateTable(
                name: "preferencias_notificacion",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false).Annotation("Npgsql:ValueGenerationStrategy", Npgsql.EntityFrameworkCore.PostgreSQL.Metadata.NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    empresa_id = table.Column<long>(type: "bigint", nullable: false),
                    usuario_id = table.Column<long>(type: "bigint", nullable: false),
                    zona_horaria = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    silencio_desde = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    silencio_hasta = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    recordatorios_activos = table.Column<bool>(type: "boolean", nullable: false),
                    sistema_activo = table.Column<bool>(type: "boolean", nullable: false),
                    actualizada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_preferencias_notificacion", x => x.id));

            migrationBuilder.CreateIndex("IX_recordatorios_id_publico", "recordatorios", "id_publico", unique: true);
            migrationBuilder.CreateIndex("IX_recordatorios_empresa_dueno_estado_vence", "recordatorios",
                new[] { "empresa_id", "usuario_dueno_id", "estado", "vence_en_utc" });
            migrationBuilder.CreateIndex("IX_recordatorios_empresa_asignado_estado_vence", "recordatorios",
                new[] { "empresa_id", "usuario_asignado_id", "estado", "vence_en_utc" });
            migrationBuilder.CreateIndex("IX_recordatorios_estado_vence", "recordatorios",
                new[] { "estado", "vence_en_utc" });
            migrationBuilder.CreateIndex("IX_recordatorios_empresa_serie_vence", "recordatorios",
                new[] { "empresa_id", "serie_id", "vence_en_utc" }, unique: true);
            migrationBuilder.CreateIndex("IX_notificaciones_id_publico", "notificaciones", "id_publico", unique: true);
            migrationBuilder.CreateIndex("IX_notificaciones_empresa_usuario_clave", "notificaciones",
                new[] { "empresa_id", "usuario_id", "clave_deduplicacion" }, unique: true);
            migrationBuilder.CreateIndex("IX_notificaciones_empresa_usuario_leida_creada", "notificaciones",
                new[] { "empresa_id", "usuario_id", "leida", "creada_en" });
            migrationBuilder.CreateIndex("IX_preferencias_empresa_usuario", "preferencias_notificacion",
                new[] { "empresa_id", "usuario_id" }, unique: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "preferencias_notificacion");
            migrationBuilder.DropTable(name: "notificaciones");
            migrationBuilder.DropTable(name: "recordatorios");
        }
    }
}
