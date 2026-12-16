using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Users.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEmailVerificationMfaAndSecurityTokens : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "correo_verificado_en",
                table: "usuarios",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "mfa_secreto_cifrado",
                table: "usuarios",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "mfa_activado_en",
                table: "usuarios",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "tokens_seguridad_usuario",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    usuario_id = table.Column<long>(type: "bigint", nullable: false),
                    proposito = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    expira_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    usado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tokens_seguridad_usuario", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "codigos_recuperacion_usuario",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    usuario_id = table.Column<long>(type: "bigint", nullable: false),
                    codigo_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    usado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_codigos_recuperacion_usuario", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_tokens_seguridad_usuario_token_hash",
                table: "tokens_seguridad_usuario",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tokens_seguridad_usuario_usuario_id_proposito",
                table: "tokens_seguridad_usuario",
                columns: new[] { "usuario_id", "proposito" });

            migrationBuilder.CreateIndex(
                name: "IX_codigos_recuperacion_usuario_usuario_id_codigo_hash",
                table: "codigos_recuperacion_usuario",
                columns: new[] { "usuario_id", "codigo_hash" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "tokens_seguridad_usuario");
            migrationBuilder.DropTable(name: "codigos_recuperacion_usuario");
            migrationBuilder.DropColumn(name: "correo_verificado_en", table: "usuarios");
            migrationBuilder.DropColumn(name: "mfa_secreto_cifrado", table: "usuarios");
            migrationBuilder.DropColumn(name: "mfa_activado_en", table: "usuarios");
        }
    }
}
