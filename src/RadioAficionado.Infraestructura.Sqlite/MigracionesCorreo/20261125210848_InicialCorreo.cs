using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RadioAficionado.Infraestructura.Sqlite.MigracionesCorreo
{
    /// <inheritdoc />
    public partial class InicialCorreo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ContactosCorreo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Nombre = table.Column<string>(type: "TEXT", nullable: false),
                    Direccion = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContactosCorreo", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MensajesCorreo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Mid = table.Column<string>(type: "TEXT", maxLength: 12, nullable: true),
                    Carpeta = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Estado = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Origen = table.Column<string>(type: "TEXT", nullable: false),
                    Destinos = table.Column<string>(type: "TEXT", nullable: false),
                    Copia = table.Column<string>(type: "TEXT", nullable: true),
                    Asunto = table.Column<string>(type: "TEXT", nullable: false),
                    Cuerpo = table.Column<byte[]>(type: "BLOB", nullable: false),
                    Cifrado = table.Column<bool>(type: "INTEGER", nullable: false),
                    Leido = table.Column<bool>(type: "INTEGER", nullable: false),
                    Tamano = table.Column<int>(type: "INTEGER", nullable: false),
                    NumAdjuntos = table.Column<int>(type: "INTEGER", nullable: false),
                    Fecha = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    SesionId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Motivo = table.Column<string>(type: "TEXT", nullable: true),
                    OrigenModulo = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MensajesCorreo", x => x.Id);
                    table.CheckConstraint("CK_MensajesCorreo_Carpeta", "\"Carpeta\" IN ('Entrada','Salida','Enviados','Borradores','Archivo','Papelera')");
                    table.CheckConstraint("CK_MensajesCorreo_Estado", "\"Estado\" IN ('Borrador','EnCola','Enviando','Enviado','Recibido','Error')");
                });

            migrationBuilder.CreateTable(
                name: "PlantillasCorreo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Nombre = table.Column<string>(type: "TEXT", nullable: false),
                    Categoria = table.Column<string>(type: "TEXT", nullable: false),
                    Asunto = table.Column<string>(type: "TEXT", nullable: false),
                    Cuerpo = table.Column<string>(type: "TEXT", nullable: false),
                    DeFabrica = table.Column<bool>(type: "INTEGER", nullable: false),
                    Oculta = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlantillasCorreo", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SesionesCorreo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Inicio = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    Fin = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true),
                    Transporte = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Destino = table.Column<string>(type: "TEXT", nullable: false),
                    Resultado = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Enviados = table.Column<int>(type: "INTEGER", nullable: false),
                    Recibidos = table.Column<int>(type: "INTEGER", nullable: false),
                    BytesEnviados = table.Column<long>(type: "INTEGER", nullable: false),
                    BytesRecibidos = table.Column<long>(type: "INTEGER", nullable: false),
                    Resumen = table.Column<string>(type: "TEXT", nullable: true),
                    Causa = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SesionesCorreo", x => x.Id);
                    table.CheckConstraint("CK_SesionesCorreo_Resultado", "\"Resultado\" IN ('Correcta','Parcial','Fallida')");
                    table.CheckConstraint("CK_SesionesCorreo_Transporte", "\"Transporte\" IN ('Internet','Packet','Ardop')");
                });

            migrationBuilder.CreateTable(
                name: "AdjuntosCorreo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    MensajeId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Nombre = table.Column<string>(type: "TEXT", nullable: false),
                    Tamano = table.Column<int>(type: "INTEGER", nullable: false),
                    Contenido = table.Column<byte[]>(type: "BLOB", nullable: false),
                    Huella = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdjuntosCorreo", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AdjuntosCorreo_MensajesCorreo_MensajeId",
                        column: x => x.MensajeId,
                        principalTable: "MensajesCorreo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AdjuntosCorreo_MensajeId",
                table: "AdjuntosCorreo",
                column: "MensajeId");

            migrationBuilder.CreateIndex(
                name: "IX_ContactosCorreo_Direccion",
                table: "ContactosCorreo",
                column: "Direccion",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MensajesCorreo_Carpeta_Fecha",
                table: "MensajesCorreo",
                columns: new[] { "Carpeta", "Fecha" });

            migrationBuilder.CreateIndex(
                name: "IX_MensajesCorreo_Estado",
                table: "MensajesCorreo",
                column: "Estado");

            migrationBuilder.CreateIndex(
                name: "IX_MensajesCorreo_Mid",
                table: "MensajesCorreo",
                column: "Mid",
                unique: true,
                filter: "\"Mid\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SesionesCorreo_Inicio",
                table: "SesionesCorreo",
                column: "Inicio");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AdjuntosCorreo");

            migrationBuilder.DropTable(
                name: "ContactosCorreo");

            migrationBuilder.DropTable(
                name: "PlantillasCorreo");

            migrationBuilder.DropTable(
                name: "SesionesCorreo");

            migrationBuilder.DropTable(
                name: "MensajesCorreo");
        }
    }
}
