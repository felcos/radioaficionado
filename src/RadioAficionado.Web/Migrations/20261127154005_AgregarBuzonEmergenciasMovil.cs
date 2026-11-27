using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RadioAficionado.Web.Migrations
{
    /// <inheritdoc />
    public partial class AgregarBuzonEmergenciasMovil : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mensajes_emergencia_movil",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<string>(type: "text", nullable: false),
                    formulario = table.Column<string>(type: "text", nullable: false),
                    campos_json = table.Column<string>(type: "text", nullable: false),
                    estado = table.Column<int>(type: "integer", nullable: false),
                    creado_en_cliente = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    recibido_en = table.Column<DateTime>(type: "timestamptz", nullable: false, defaultValueSql: "NOW()"),
                    actualizado_en = table.Column<DateTime>(type: "timestamptz", nullable: false, defaultValueSql: "NOW()"),
                    entregado_en = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    motivo_descarte = table.Column<string>(type: "text", nullable: true),
                    intentos = table.Column<int>(type: "integer", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mensajes_emergencia_movil", x => new { x.usuario_id, x.id });
                    table.CheckConstraint("ck_mensajes_emergencia_movil_cuerpo", "octet_length(campos_json) <= 16384");
                    table.CheckConstraint("ck_mensajes_emergencia_movil_estado", "estado IN (0, 1, 2)");
                    table.CheckConstraint("ck_mensajes_emergencia_movil_formulario", "char_length(formulario) BETWEEN 1 AND 32");
                    table.ForeignKey(
                        name: "FK_mensajes_emergencia_movil_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_mensajes_emergencia_movil_usuario_estado",
                table: "mensajes_emergencia_movil",
                columns: new[] { "usuario_id", "estado", "recibido_en" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mensajes_emergencia_movil");
        }
    }
}
