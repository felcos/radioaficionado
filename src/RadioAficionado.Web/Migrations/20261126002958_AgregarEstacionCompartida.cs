using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RadioAficionado.Web.Migrations
{
    /// <inheritdoc />
    public partial class AgregarEstacionCompartida : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "estaciones_compartidas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    propietario_id = table.Column<string>(type: "text", nullable: false),
                    habilitada = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    modo_estricto = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    corte_activo = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    zona_horaria = table.Column<string>(type: "text", nullable: false),
                    max_oyentes_audio = table.Column<int>(type: "integer", nullable: false, defaultValue: 3),
                    texto_legal_version = table.Column<string>(type: "text", nullable: true),
                    texto_legal_aceptado_en = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    reglas_de_la_casa = table.Column<string>(type: "text", nullable: false),
                    retencion_dias = table.Column<int>(type: "integer", nullable: false, defaultValue: 365),
                    umbral_swr = table.Column<double>(type: "double precision", nullable: false, defaultValue: 3.0),
                    turno_maximo_segundos = table.Column<int>(type: "integer", nullable: false, defaultValue: 600),
                    inactividad_maxima_segundos = table.Column<int>(type: "integer", nullable: false, defaultValue: 60),
                    permite_sin_licencia_comprobada = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    creada_en = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_estaciones_compartidas", x => x.id);
                    table.CheckConstraint("ck_estaciones_compartidas_max_oyentes_audio", "max_oyentes_audio >= 0 AND max_oyentes_audio <= 20");
                    table.ForeignKey(
                        name: "FK_estaciones_compartidas_usuarios_propietario_id",
                        column: x => x.propietario_id,
                        principalTable: "usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "invitaciones_estacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    estacion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    hash_codigo = table.Column<string>(type: "text", nullable: false),
                    salt = table.Column<string>(type: "text", nullable: false),
                    prefijo = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    rol = table.Column<string>(type: "text", nullable: false),
                    plantilla_id = table.Column<Guid>(type: "uuid", nullable: true),
                    limites = table.Column<string>(type: "jsonb", nullable: false),
                    limites_sdr = table.Column<string>(type: "jsonb", nullable: true),
                    mensaje_bienvenida = table.Column<string>(type: "text", nullable: false),
                    usos_maximos = table.Column<int>(type: "integer", nullable: false),
                    usos_realizados = table.Column<int>(type: "integer", nullable: false),
                    caduca_en = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    revocada = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    creada_en = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    emergencia = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    etiqueta = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_invitaciones_estacion", x => x.id);
                    table.CheckConstraint("ck_invitaciones_estacion_rol", "rol IN ('Operador', 'Invitado', 'SoloEscucha', 'Personalizado')");
                    table.CheckConstraint("ck_invitaciones_estacion_usos", "usos_realizados <= usos_maximos AND usos_maximos >= 1 AND usos_realizados >= 0");
                    table.ForeignKey(
                        name: "FK_invitaciones_estacion_estaciones_compartidas_estacion_id",
                        column: x => x.estacion_id,
                        principalTable: "estaciones_compartidas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "plantillas_rol",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    estacion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    permisos = table.Column<string>(type: "jsonb", nullable: false),
                    limites = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_plantillas_rol", x => x.id);
                    table.ForeignKey(
                        name: "FK_plantillas_rol_estaciones_compartidas_estacion_id",
                        column: x => x.estacion_id,
                        principalTable: "estaciones_compartidas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "registro_actividad_estacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    secuencia = table.Column<long>(type: "bigint", nullable: false),
                    estacion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<string>(type: "text", nullable: true),
                    actor_huella = table.Column<string>(type: "text", nullable: false),
                    tipo = table.Column<string>(type: "text", nullable: false),
                    fecha = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    banda = table.Column<string>(type: "text", nullable: true),
                    modo = table.Column<string>(type: "text", nullable: true),
                    frecuencia_hz = table.Column<long>(type: "bigint", nullable: true),
                    potencia_w = table.Column<decimal>(type: "numeric", nullable: true),
                    duracion_s = table.Column<int>(type: "integer", nullable: true),
                    detalle = table.Column<string>(type: "jsonb", nullable: false),
                    hash_previo = table.Column<string>(type: "text", nullable: false),
                    hash = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_registro_actividad_estacion", x => x.id);
                    table.CheckConstraint("ck_registro_actividad_estacion_tipo", "tipo IN ('EstacionHabilitada', 'EstacionDeshabilitada', 'AvisoLegalAceptado', 'ModoEstrictoCambiado', 'CorteGeneral', 'CorteLevantado', 'InvitacionCreada', 'InvitacionRevocada', 'InvitacionUsada', 'InvitacionRechazada', 'MiembroAlta', 'MiembroAprobado', 'MiembroSuspendido', 'MiembroReanudado', 'MiembroRevocado', 'MiembroRolCambiado', 'AprobacionRechazadaRemota', 'SesionEntrada', 'SesionSalida', 'TurnoPedido', 'TurnoConcedido', 'TurnoTerminado', 'TurnoSuspendido', 'TransmisionInicio', 'TransmisionFin', 'OrdenAceptada', 'OrdenDenegada', 'Expulsion', 'ProteccionSwr', 'CuotaAviso', 'CuotaAgotada', 'IdentificacionRecordada', 'ReservaCreada', 'ReservaCancelada', 'RegistroAnonimizado', 'LicenciaCaducada', 'PropietarioTomaRadio', 'LicenciaComprobada')");
                    table.ForeignKey(
                        name: "FK_registro_actividad_estacion_estaciones_compartidas_estacion~",
                        column: x => x.estacion_id,
                        principalTable: "estaciones_compartidas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "reservas_estacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    estacion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<string>(type: "text", nullable: false),
                    inicio = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    fin = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reservas_estacion", x => x.id);
                    table.CheckConstraint("ck_reservas_estacion_fin", "fin > inicio");
                    table.ForeignKey(
                        name: "FK_reservas_estacion_estaciones_compartidas_estacion_id",
                        column: x => x.estacion_id,
                        principalTable: "estaciones_compartidas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_reservas_estacion_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "miembros_estacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    estacion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<string>(type: "text", nullable: false),
                    indicativo = table.Column<string>(type: "text", nullable: false),
                    rol = table.Column<string>(type: "text", nullable: false),
                    plantilla_id = table.Column<Guid>(type: "uuid", nullable: true),
                    invitacion_id = table.Column<Guid>(type: "uuid", nullable: true),
                    estado = table.Column<string>(type: "text", nullable: false),
                    limites = table.Column<string>(type: "jsonb", nullable: false),
                    nivel_licencia_declarado = table.Column<string>(type: "text", nullable: true),
                    pais_declarado = table.Column<string>(type: "text", nullable: true),
                    licencia_caduca_en = table.Column<DateOnly>(type: "date", nullable: true),
                    licencia_comprobada_en = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    texto_legal_version = table.Column<string>(type: "text", nullable: true),
                    reglas_aceptadas_en = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    alta_en = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    caduca_en = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    revocado_en = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_miembros_estacion", x => x.id);
                    table.CheckConstraint("ck_miembros_estacion_estado", "estado IN ('Pendiente', 'Activo', 'Suspendido', 'Revocado', 'Caducado')");
                    table.CheckConstraint("ck_miembros_estacion_nivel_licencia", "nivel_licencia_declarado IS NULL OR nivel_licencia_declarado IN ('Basico', 'Intermedio', 'Avanzado')");
                    table.CheckConstraint("ck_miembros_estacion_rol", "rol IN ('Operador', 'Invitado', 'SoloEscucha', 'Personalizado')");
                    table.ForeignKey(
                        name: "FK_miembros_estacion_estaciones_compartidas_estacion_id",
                        column: x => x.estacion_id,
                        principalTable: "estaciones_compartidas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_miembros_estacion_plantillas_rol_plantilla_id",
                        column: x => x.plantilla_id,
                        principalTable: "plantillas_rol",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_miembros_estacion_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ux_estaciones_compartidas_propietario_id",
                table: "estaciones_compartidas",
                column: "propietario_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_invitaciones_estacion_estacion_id",
                table: "invitaciones_estacion",
                column: "estacion_id");

            migrationBuilder.CreateIndex(
                name: "ix_invitaciones_estacion_prefijo",
                table: "invitaciones_estacion",
                column: "prefijo");

            migrationBuilder.CreateIndex(
                name: "IX_miembros_estacion_plantilla_id",
                table: "miembros_estacion",
                column: "plantilla_id");

            migrationBuilder.CreateIndex(
                name: "ix_miembros_estacion_usuario_id",
                table: "miembros_estacion",
                column: "usuario_id");

            migrationBuilder.CreateIndex(
                name: "ux_miembros_estacion_estacion_usuario",
                table: "miembros_estacion",
                columns: new[] { "estacion_id", "usuario_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_plantillas_rol_estacion_id",
                table: "plantillas_rol",
                column: "estacion_id");

            migrationBuilder.CreateIndex(
                name: "ix_registro_actividad_estacion_estacion_fecha",
                table: "registro_actividad_estacion",
                columns: new[] { "estacion_id", "fecha" });

            migrationBuilder.CreateIndex(
                name: "ix_registro_actividad_estacion_usuario_fecha",
                table: "registro_actividad_estacion",
                columns: new[] { "usuario_id", "fecha" });

            migrationBuilder.CreateIndex(
                name: "ux_registro_actividad_estacion_estacion_secuencia",
                table: "registro_actividad_estacion",
                columns: new[] { "estacion_id", "secuencia" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_reservas_estacion_estacion_inicio",
                table: "reservas_estacion",
                columns: new[] { "estacion_id", "inicio" });

            migrationBuilder.CreateIndex(
                name: "IX_reservas_estacion_usuario_id",
                table: "reservas_estacion",
                column: "usuario_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "invitaciones_estacion");

            migrationBuilder.DropTable(
                name: "miembros_estacion");

            migrationBuilder.DropTable(
                name: "registro_actividad_estacion");

            migrationBuilder.DropTable(
                name: "reservas_estacion");

            migrationBuilder.DropTable(
                name: "plantillas_rol");

            migrationBuilder.DropTable(
                name: "estaciones_compartidas");
        }
    }
}
