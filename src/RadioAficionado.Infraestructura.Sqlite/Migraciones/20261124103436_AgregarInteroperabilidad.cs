using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RadioAficionado.Infraestructura.Sqlite.Migraciones
{
    /// <inheritdoc />
    public partial class AgregarInteroperabilidad : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_RegistrosConfirmacion_Servicio",
                table: "RegistrosConfirmacion");

            migrationBuilder.CreateTable(
                name: "CamposAdifQsos",
                columns: table => new
                {
                    QsoId = table.Column<Guid>(type: "TEXT", nullable: false),
                    CamposJson = table.Column<string>(type: "TEXT", maxLength: 8192, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CamposAdifQsos", x => x.QsoId);
                    table.ForeignKey(
                        name: "FK_CamposAdifQsos_Qsos_QsoId",
                        column: x => x.QsoId,
                        principalTable: "Qsos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "EntregasQso",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    QsoId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Destino = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Estado = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    FechaEnvio = table.Column<string>(type: "TEXT", nullable: true),
                    Motivo = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    Intentos = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EntregasQso", x => x.Id);
                    table.CheckConstraint("CK_EntregasQso_Destino", "Destino IN ('Wavelog','N1mm','AdifUdp')");
                    table.CheckConstraint("CK_EntregasQso_Estado", "Estado IN ('Pendiente','Enviado','Rechazado','Duplicado')");
                    table.CheckConstraint("CK_EntregasQso_Motivo", "Estado <> 'Rechazado' OR Motivo IS NOT NULL");
                    table.ForeignKey(
                        name: "FK_EntregasQso_Qsos_QsoId",
                        column: x => x.QsoId,
                        principalTable: "Qsos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_RegistrosConfirmacion_Servicio",
                table: "RegistrosConfirmacion",
                sql: "Servicio IN ('LoTW','EQsl','ClubLog','QslPapel','Wavelog')");

            migrationBuilder.CreateIndex(
                name: "IX_EntregasQso_Destino_Estado",
                table: "EntregasQso",
                columns: new[] { "Destino", "Estado" });

            migrationBuilder.CreateIndex(
                name: "IX_EntregasQso_QsoId_Destino",
                table: "EntregasQso",
                columns: new[] { "QsoId", "Destino" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CamposAdifQsos");

            migrationBuilder.DropTable(
                name: "EntregasQso");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RegistrosConfirmacion_Servicio",
                table: "RegistrosConfirmacion");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RegistrosConfirmacion_Servicio",
                table: "RegistrosConfirmacion",
                sql: "Servicio IN ('LoTW','EQsl','ClubLog','QslPapel')");
        }
    }
}
