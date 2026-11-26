using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RadioAficionado.Infraestructura.Postgres.Migraciones
{
    /// <inheritdoc />
    public partial class FechasATimestamptz : Migration
    {
        /// <summary>Columnas de fecha convertidas: tabla y columna (las 8 de <c>qsos</c> y <c>activaciones</c>).</summary>
        private static readonly (string Tabla, string Columna)[] ColumnasDeFecha =
        {
            ("qsos", "fecha_hora_inicio"),
            ("qsos", "fecha_hora_fin"),
            ("qsos", "fecha_creacion"),
            ("qsos", "fecha_modificacion"),
            ("activaciones", "fecha_inicio"),
            ("activaciones", "fecha_fin"),
            ("activaciones", "fecha_creacion"),
            ("activaciones", "fecha_modificacion")
        };

        /// <summary>
        /// Convierte el texto ISO "O" a <c>timestamptz</c>. EF genera <c>ALTER COLUMN ... TYPE</c> SIN <c>USING</c> y PostgreSQL rechaza el
        /// cambio automatico de <c>text</c> a <c>timestamptz</c>, por eso se escribe a mano. La cadena con desfase (<c>+02:00</c>) se interpreta
        /// con su desfase: se conserva el INSTANTE (en UTC), no el desfase. NO SE EJECUTA EN PRODUCCION durante la construccion (runbook diferido).
        /// </summary>
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach ((string tabla, string columna) in ColumnasDeFecha)
            {
                migrationBuilder.Sql(
                    $"ALTER TABLE {tabla} ALTER COLUMN {columna} TYPE timestamp with time zone USING {columna}::timestamp with time zone;");
            }
        }

        /// <summary>Vuelta atras: <c>timestamptz</c> a texto ISO "O" en UTC (el desfase original no se recupera).</summary>
        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach ((string tabla, string columna) in ColumnasDeFecha)
            {
                migrationBuilder.Sql(
                    $"ALTER TABLE {tabla} ALTER COLUMN {columna} TYPE text USING to_char({columna} AT TIME ZONE 'UTC', 'YYYY-MM-DD\"T\"HH24:MI:SS.US0\"+00:00\"');");
            }
        }
    }
}
