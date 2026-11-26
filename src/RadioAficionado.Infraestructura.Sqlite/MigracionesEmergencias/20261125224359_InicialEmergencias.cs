using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RadioAficionado.Infraestructura.Sqlite.MigracionesEmergencias
{
    /// <inheritdoc />
    public partial class InicialEmergencias : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DispositivosAutorizados",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Nombre = table.Column<string>(type: "TEXT", nullable: false),
                    HuellaPin = table.Column<byte[]>(type: "BLOB", nullable: false),
                    Sal = table.Column<byte[]>(type: "BLOB", nullable: false),
                    Iteraciones = table.Column<int>(type: "INTEGER", nullable: false),
                    Caduca = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    Revocado = table.Column<bool>(type: "INTEGER", nullable: false),
                    Creado = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DispositivosAutorizados", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FormulariosEmergencia",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Codigo = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    Definicion = table.Column<string>(type: "TEXT", nullable: false),
                    DeFabrica = table.Column<bool>(type: "INTEGER", nullable: false),
                    Fuente = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormulariosEmergencia", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SesionesRed",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Nombre = table.Column<string>(type: "TEXT", nullable: false),
                    Canal = table.Column<string>(type: "TEXT", nullable: false),
                    Modo = table.Column<string>(type: "TEXT", nullable: false),
                    EstacionControl = table.Column<string>(type: "TEXT", nullable: false),
                    Incidente = table.Column<string>(type: "TEXT", nullable: false),
                    Inicio = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    Fin = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true),
                    Ejercicio = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SesionesRed", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CheckInsRed",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    SesionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Indicativo = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Datos = table.Column<byte[]>(type: "BLOB", nullable: false),
                    Cifrado = table.Column<bool>(type: "INTEGER", nullable: false),
                    Estado = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    TraeTrafico = table.Column<bool>(type: "INTEGER", nullable: false),
                    Hora = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    HistorialHoras = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CheckInsRed", x => x.Id);
                    table.CheckConstraint("CK_CheckInsRed_Estado", "\"Estado\" IN ('Ok','EnEspera','Prioridad','Otro')");
                    table.ForeignKey(
                        name: "FK_CheckInsRed_SesionesRed_SesionId",
                        column: x => x.SesionId,
                        principalTable: "SesionesRed",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "EntradasTrafico",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    SesionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Hora = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    Descripcion = table.Column<byte[]>(type: "BLOB", nullable: false),
                    Cifrado = table.Column<bool>(type: "INTEGER", nullable: false),
                    MensajeId = table.Column<Guid>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EntradasTrafico", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EntradasTrafico_SesionesRed_SesionId",
                        column: x => x.SesionId,
                        principalTable: "SesionesRed",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MensajesEmergencia",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Incidente = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    Numero = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    SesionId = table.Column<Guid>(type: "TEXT", nullable: true),
                    FormularioCodigo = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    Contenido = table.Column<byte[]>(type: "BLOB", nullable: false),
                    Cifrado = table.Column<bool>(type: "INTEGER", nullable: false),
                    Estado = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Direccion = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Ejercicio = table.Column<bool>(type: "INTEGER", nullable: false),
                    ConfirmadoPorOperador = table.Column<bool>(type: "INTEGER", nullable: false),
                    Canal = table.Column<string>(type: "TEXT", nullable: true),
                    Leido = table.Column<bool>(type: "INTEGER", nullable: false),
                    Creado = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    Actualizado = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MensajesEmergencia", x => x.Id);
                    table.CheckConstraint("CK_MensajesEmergencia_Direccion", "\"Direccion\" IN ('Saliente','Entrante')");
                    table.CheckConstraint("CK_MensajesEmergencia_Estado", "\"Estado\" IN ('Borrador','Pendiente','Enviando','Entregado','Fallido','Cancelado','Recibido')");
                    table.ForeignKey(
                        name: "FK_MensajesEmergencia_SesionesRed_SesionId",
                        column: x => x.SesionId,
                        principalTable: "SesionesRed",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "EntregasMensaje",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    MensajeId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Canal = table.Column<string>(type: "TEXT", nullable: false),
                    Estado = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Intentos = table.Column<int>(type: "INTEGER", nullable: false),
                    FechaIntento = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    Motivo = table.Column<string>(type: "TEXT", nullable: true),
                    Referencia = table.Column<string>(type: "TEXT", nullable: true),
                    Orden = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EntregasMensaje", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EntregasMensaje_MensajesEmergencia_MensajeId",
                        column: x => x.MensajeId,
                        principalTable: "MensajesEmergencia",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CheckInsRed_SesionId_Indicativo",
                table: "CheckInsRed",
                columns: new[] { "SesionId", "Indicativo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EntradasTrafico_SesionId_Hora",
                table: "EntradasTrafico",
                columns: new[] { "SesionId", "Hora" });

            migrationBuilder.CreateIndex(
                name: "IX_EntregasMensaje_MensajeId_Orden",
                table: "EntregasMensaje",
                columns: new[] { "MensajeId", "Orden" });

            migrationBuilder.CreateIndex(
                name: "IX_FormulariosEmergencia_Codigo",
                table: "FormulariosEmergencia",
                column: "Codigo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MensajesEmergencia_Actualizado",
                table: "MensajesEmergencia",
                column: "Actualizado");

            migrationBuilder.CreateIndex(
                name: "IX_MensajesEmergencia_Estado",
                table: "MensajesEmergencia",
                column: "Estado");

            migrationBuilder.CreateIndex(
                name: "IX_MensajesEmergencia_Incidente_Direccion_Numero",
                table: "MensajesEmergencia",
                columns: new[] { "Incidente", "Direccion", "Numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MensajesEmergencia_SesionId",
                table: "MensajesEmergencia",
                column: "SesionId");

            migrationBuilder.CreateIndex(
                name: "IX_SesionesRed_Incidente",
                table: "SesionesRed",
                column: "Incidente");

            migrationBuilder.CreateIndex(
                name: "IX_SesionesRed_Inicio",
                table: "SesionesRed",
                column: "Inicio");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CheckInsRed");

            migrationBuilder.DropTable(
                name: "DispositivosAutorizados");

            migrationBuilder.DropTable(
                name: "EntradasTrafico");

            migrationBuilder.DropTable(
                name: "EntregasMensaje");

            migrationBuilder.DropTable(
                name: "FormulariosEmergencia");

            migrationBuilder.DropTable(
                name: "MensajesEmergencia");

            migrationBuilder.DropTable(
                name: "SesionesRed");
        }
    }
}
