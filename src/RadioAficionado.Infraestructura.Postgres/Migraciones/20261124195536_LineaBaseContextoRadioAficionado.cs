using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RadioAficionado.Infraestructura.Postgres.Migraciones
{
    /// <inheritdoc />
    public partial class LineaBaseContextoRadioAficionado : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "activaciones",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo_activacion = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    referencia = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    indicativo_activador = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    fecha_inicio = table.Column<string>(type: "text", nullable: false),
                    fecha_fin = table.Column<string>(type: "text", nullable: true),
                    localizador = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    notas = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    estado_activacion = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    fecha_creacion = table.Column<string>(type: "text", nullable: false),
                    fecha_modificacion = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_activaciones", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "qsos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    indicativo_propio = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    indicativo_contacto = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    fecha_hora_inicio = table.Column<string>(type: "text", nullable: false),
                    fecha_hora_fin = table.Column<string>(type: "text", nullable: true),
                    frecuencia = table.Column<long>(type: "bigint", nullable: false),
                    modo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    senal_enviada = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    senal_recibida = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    potencia = table.Column<double>(type: "double precision", nullable: true),
                    localizador_contacto = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    notas = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    fecha_creacion = table.Column<string>(type: "text", nullable: false),
                    fecha_modificacion = table.Column<string>(type: "text", nullable: true),
                    sincronizado = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    activacion_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_qsos", x => x.id);
                    table.ForeignKey(
                        name: "fk_qsos_activaciones_activacion_id",
                        column: x => x.activacion_id,
                        principalTable: "activaciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "campos_adif_qsos",
                columns: table => new
                {
                    qso_id = table.Column<Guid>(type: "uuid", nullable: false),
                    campos_json = table.Column<string>(type: "character varying(8192)", maxLength: 8192, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_campos_adif_qsos", x => x.qso_id);
                    table.ForeignKey(
                        name: "fk_campos_adif_qsos_qsos_qso_id",
                        column: x => x.qso_id,
                        principalTable: "qsos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "entregas_qso",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    qso_id = table.Column<Guid>(type: "uuid", nullable: false),
                    destino = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fecha_envio = table.Column<string>(type: "text", nullable: true),
                    motivo = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    intentos = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_entregas_qso", x => x.id);
                    table.CheckConstraint("CK_EntregasQso_Destino", "Destino IN ('Wavelog','N1mm','AdifUdp')");
                    table.CheckConstraint("CK_EntregasQso_Estado", "Estado IN ('Pendiente','Enviado','Rechazado','Duplicado')");
                    table.CheckConstraint("CK_EntregasQso_Motivo", "Estado <> 'Rechazado' OR Motivo IS NOT NULL");
                    table.ForeignKey(
                        name: "fk_entregas_qso_qsos_qso_id",
                        column: x => x.qso_id,
                        principalTable: "qsos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "registros_confirmacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    qso_id = table.Column<Guid>(type: "uuid", nullable: false),
                    servicio = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fecha_envio = table.Column<string>(type: "text", nullable: true),
                    fecha_confirmacion = table.Column<string>(type: "text", nullable: true),
                    motivo = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_registros_confirmacion", x => x.id);
                    table.CheckConstraint("CK_RegistrosConfirmacion_Estado", "Estado IN ('SinEnviar','Enviado','Confirmado','Rechazado')");
                    table.CheckConstraint("CK_RegistrosConfirmacion_Motivo", "Estado <> 'Rechazado' OR Motivo IS NOT NULL");
                    table.CheckConstraint("CK_RegistrosConfirmacion_Servicio", "Servicio IN ('LoTW','EQsl','ClubLog','QslPapel','Wavelog')");
                    table.ForeignKey(
                        name: "fk_registros_confirmacion_qsos_qso_id",
                        column: x => x.qso_id,
                        principalTable: "qsos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_activaciones_estado_activacion",
                table: "activaciones",
                column: "estado_activacion");

            migrationBuilder.CreateIndex(
                name: "ix_activaciones_fecha_inicio",
                table: "activaciones",
                column: "fecha_inicio");

            migrationBuilder.CreateIndex(
                name: "ix_activaciones_indicativo_activador",
                table: "activaciones",
                column: "indicativo_activador");

            migrationBuilder.CreateIndex(
                name: "ix_activaciones_referencia",
                table: "activaciones",
                column: "referencia");

            migrationBuilder.CreateIndex(
                name: "ix_activaciones_tipo_activacion",
                table: "activaciones",
                column: "tipo_activacion");

            migrationBuilder.CreateIndex(
                name: "ix_entregas_qso_destino_estado",
                table: "entregas_qso",
                columns: new[] { "destino", "estado" });

            migrationBuilder.CreateIndex(
                name: "ix_entregas_qso_qso_id_destino",
                table: "entregas_qso",
                columns: new[] { "qso_id", "destino" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_qsos_activacion_id",
                table: "qsos",
                column: "activacion_id");

            migrationBuilder.CreateIndex(
                name: "ix_qsos_fecha_hora_inicio",
                table: "qsos",
                column: "fecha_hora_inicio");

            migrationBuilder.CreateIndex(
                name: "ix_qsos_frecuencia",
                table: "qsos",
                column: "frecuencia");

            migrationBuilder.CreateIndex(
                name: "ix_qsos_indicativo_contacto",
                table: "qsos",
                column: "indicativo_contacto");

            migrationBuilder.CreateIndex(
                name: "ix_qsos_indicativo_propio",
                table: "qsos",
                column: "indicativo_propio");

            migrationBuilder.CreateIndex(
                name: "ix_qsos_sincronizado",
                table: "qsos",
                column: "sincronizado");

            migrationBuilder.CreateIndex(
                name: "ix_registros_confirmacion_qso_id_servicio",
                table: "registros_confirmacion",
                columns: new[] { "qso_id", "servicio" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_registros_confirmacion_servicio_estado",
                table: "registros_confirmacion",
                columns: new[] { "servicio", "estado" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "campos_adif_qsos");

            migrationBuilder.DropTable(
                name: "entregas_qso");

            migrationBuilder.DropTable(
                name: "registros_confirmacion");

            migrationBuilder.DropTable(
                name: "qsos");

            migrationBuilder.DropTable(
                name: "activaciones");
        }
    }
}
