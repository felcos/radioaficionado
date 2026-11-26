using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RadioAficionado.Infraestructura.Sqlite.Migraciones
{
    /// <inheritdoc />
    public partial class AgregarMemoriasRadio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MemoriasRadio",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Grupo = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Nombre = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    FrecuenciaHz = table.Column<long>(type: "INTEGER", nullable: false),
                    Duplex = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                    SeparacionHz = table.Column<long>(type: "INTEGER", nullable: true),
                    Modo = table.Column<string>(type: "TEXT", maxLength: 12, nullable: false),
                    TipoTono = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                    TonoRxHz10 = table.Column<int>(type: "INTEGER", nullable: true),
                    TonoTxHz10 = table.Column<int>(type: "INTEGER", nullable: true),
                    CodigoDtcs = table.Column<int>(type: "INTEGER", nullable: true),
                    PotenciaVatios = table.Column<double>(type: "REAL", nullable: true),
                    Orden = table.Column<int>(type: "INTEGER", nullable: false),
                    Notas = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    FechaCreacion = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MemoriasRadio", x => x.Id);
                    table.CheckConstraint("CK_MemoriasRadio_Duplex", "Duplex IN ('Ninguno','Mas','Menos','Split')");
                    table.CheckConstraint("CK_MemoriasRadio_Frecuencia", "FrecuenciaHz > 0");
                    table.CheckConstraint("CK_MemoriasRadio_TipoTono", "TipoTono IN ('Ninguno','Tono','TSQL','DTCS','Cruzado')");
                });

            migrationBuilder.CreateIndex(
                name: "IX_MemoriasRadio_Grupo_Nombre_FrecuenciaHz_Modo",
                table: "MemoriasRadio",
                columns: new[] { "Grupo", "Nombre", "FrecuenciaHz", "Modo" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MemoriasRadio");
        }
    }
}
