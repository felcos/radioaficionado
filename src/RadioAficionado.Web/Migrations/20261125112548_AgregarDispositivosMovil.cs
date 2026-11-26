using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RadioAficionado.Web.Migrations
{
    /// <inheritdoc />
    public partial class AgregarDispositivosMovil : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dispositivos_movil",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    usuario_id = table.Column<string>(type: "text", nullable: false),
                    nombre = table.Column<string>(type: "text", nullable: false),
                    plataforma = table.Column<string>(type: "text", nullable: false),
                    hash_renovacion = table.Column<string>(type: "text", nullable: false),
                    hash_renovacion_anterior = table.Column<string>(type: "text", nullable: true),
                    rotado_en = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    creado_en = table.Column<DateTime>(type: "timestamptz", nullable: false, defaultValueSql: "NOW()"),
                    ultimo_uso = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    caduca_en = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    revocado_en = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    version_app = table.Column<string>(type: "text", nullable: true),
                    token_push_cifrado = table.Column<string>(type: "text", nullable: true),
                    primer_uso_avisado = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    sello_seguridad = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dispositivos_movil", x => x.id);
                    table.CheckConstraint("ck_dispositivos_movil_nombre", "char_length(nombre) BETWEEN 1 AND 60");
                    table.CheckConstraint("ck_dispositivos_movil_plataforma", "plataforma IN ('android', 'ios')");
                    table.ForeignKey(
                        name: "FK_dispositivos_movil_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_dispositivos_movil_usuario_id",
                table: "dispositivos_movil",
                column: "usuario_id");

            migrationBuilder.CreateIndex(
                name: "ux_dispositivos_movil_hash_renovacion",
                table: "dispositivos_movil",
                column: "hash_renovacion",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_dispositivos_movil_hash_renovacion_anterior",
                table: "dispositivos_movil",
                column: "hash_renovacion_anterior",
                unique: true,
                filter: "hash_renovacion_anterior IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dispositivos_movil");
        }
    }
}
