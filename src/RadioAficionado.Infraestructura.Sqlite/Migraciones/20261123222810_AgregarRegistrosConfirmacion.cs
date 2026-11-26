using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RadioAficionado.Infraestructura.Sqlite.Migraciones
{
    /// <inheritdoc />
    public partial class AgregarRegistrosConfirmacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RegistrosConfirmacion",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    QsoId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Servicio = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Estado = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    FechaEnvio = table.Column<string>(type: "TEXT", nullable: true),
                    FechaConfirmacion = table.Column<string>(type: "TEXT", nullable: true),
                    Motivo = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RegistrosConfirmacion", x => x.Id);
                    table.CheckConstraint("CK_RegistrosConfirmacion_Estado", "Estado IN ('SinEnviar','Enviado','Confirmado','Rechazado')");
                    table.CheckConstraint("CK_RegistrosConfirmacion_Motivo", "Estado <> 'Rechazado' OR Motivo IS NOT NULL");
                    table.CheckConstraint("CK_RegistrosConfirmacion_Servicio", "Servicio IN ('LoTW','EQsl','ClubLog','QslPapel')");
                    table.ForeignKey(
                        name: "FK_RegistrosConfirmacion_Qsos_QsoId",
                        column: x => x.QsoId,
                        principalTable: "Qsos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RegistrosConfirmacion_QsoId_Servicio",
                table: "RegistrosConfirmacion",
                columns: new[] { "QsoId", "Servicio" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RegistrosConfirmacion_Servicio_Estado",
                table: "RegistrosConfirmacion",
                columns: new[] { "Servicio", "Estado" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RegistrosConfirmacion");
        }
    }
}
