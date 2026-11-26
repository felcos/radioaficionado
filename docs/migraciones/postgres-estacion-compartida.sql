START TRANSACTION;
CREATE TABLE estaciones_compartidas (
    id uuid NOT NULL DEFAULT (gen_random_uuid()),
    propietario_id text NOT NULL,
    habilitada boolean NOT NULL DEFAULT FALSE,
    modo_estricto boolean NOT NULL DEFAULT TRUE,
    corte_activo boolean NOT NULL DEFAULT FALSE,
    zona_horaria text NOT NULL,
    max_oyentes_audio integer NOT NULL DEFAULT 3,
    texto_legal_version text,
    texto_legal_aceptado_en timestamptz,
    reglas_de_la_casa text NOT NULL,
    retencion_dias integer NOT NULL DEFAULT 365,
    umbral_swr double precision NOT NULL DEFAULT 3.0,
    turno_maximo_segundos integer NOT NULL DEFAULT 600,
    inactividad_maxima_segundos integer NOT NULL DEFAULT 60,
    permite_sin_licencia_comprobada boolean NOT NULL DEFAULT FALSE,
    creada_en timestamptz NOT NULL,
    CONSTRAINT "PK_estaciones_compartidas" PRIMARY KEY (id),
    CONSTRAINT ck_estaciones_compartidas_max_oyentes_audio CHECK (max_oyentes_audio >= 0 AND max_oyentes_audio <= 20),
    CONSTRAINT "FK_estaciones_compartidas_usuarios_propietario_id" FOREIGN KEY (propietario_id) REFERENCES usuarios ("Id") ON DELETE CASCADE
);

CREATE TABLE invitaciones_estacion (
    id uuid NOT NULL DEFAULT (gen_random_uuid()),
    estacion_id uuid NOT NULL,
    hash_codigo text NOT NULL,
    salt text NOT NULL,
    prefijo character varying(8) NOT NULL,
    rol text NOT NULL,
    plantilla_id uuid,
    limites jsonb NOT NULL,
    limites_sdr jsonb,
    mensaje_bienvenida text NOT NULL,
    usos_maximos integer NOT NULL,
    usos_realizados integer NOT NULL,
    caduca_en timestamptz NOT NULL,
    revocada boolean NOT NULL DEFAULT FALSE,
    creada_en timestamptz NOT NULL,
    emergencia boolean NOT NULL DEFAULT FALSE,
    etiqueta character varying(60) NOT NULL,
    CONSTRAINT "PK_invitaciones_estacion" PRIMARY KEY (id),
    CONSTRAINT ck_invitaciones_estacion_rol CHECK (rol IN ('Operador', 'Invitado', 'SoloEscucha', 'Personalizado')),
    CONSTRAINT ck_invitaciones_estacion_usos CHECK (usos_realizados <= usos_maximos AND usos_maximos >= 1 AND usos_realizados >= 0),
    CONSTRAINT "FK_invitaciones_estacion_estaciones_compartidas_estacion_id" FOREIGN KEY (estacion_id) REFERENCES estaciones_compartidas (id) ON DELETE CASCADE
);

CREATE TABLE plantillas_rol (
    id uuid NOT NULL DEFAULT (gen_random_uuid()),
    estacion_id uuid NOT NULL,
    nombre character varying(60) NOT NULL,
    permisos jsonb NOT NULL,
    limites jsonb NOT NULL,
    CONSTRAINT "PK_plantillas_rol" PRIMARY KEY (id),
    CONSTRAINT "FK_plantillas_rol_estaciones_compartidas_estacion_id" FOREIGN KEY (estacion_id) REFERENCES estaciones_compartidas (id) ON DELETE CASCADE
);

CREATE TABLE registro_actividad_estacion (
    id uuid NOT NULL DEFAULT (gen_random_uuid()),
    secuencia bigint NOT NULL,
    estacion_id uuid NOT NULL,
    usuario_id text,
    actor_huella text NOT NULL,
    tipo text NOT NULL,
    fecha timestamptz NOT NULL,
    banda text,
    modo text,
    frecuencia_hz bigint,
    potencia_w numeric,
    duracion_s integer,
    detalle jsonb NOT NULL,
    hash_previo text NOT NULL,
    hash text NOT NULL,
    CONSTRAINT "PK_registro_actividad_estacion" PRIMARY KEY (id),
    CONSTRAINT ck_registro_actividad_estacion_tipo CHECK (tipo IN ('EstacionHabilitada', 'EstacionDeshabilitada', 'AvisoLegalAceptado', 'ModoEstrictoCambiado', 'CorteGeneral', 'CorteLevantado', 'InvitacionCreada', 'InvitacionRevocada', 'InvitacionUsada', 'InvitacionRechazada', 'MiembroAlta', 'MiembroAprobado', 'MiembroSuspendido', 'MiembroReanudado', 'MiembroRevocado', 'MiembroRolCambiado', 'AprobacionRechazadaRemota', 'SesionEntrada', 'SesionSalida', 'TurnoPedido', 'TurnoConcedido', 'TurnoTerminado', 'TurnoSuspendido', 'TransmisionInicio', 'TransmisionFin', 'OrdenAceptada', 'OrdenDenegada', 'Expulsion', 'ProteccionSwr', 'CuotaAviso', 'CuotaAgotada', 'IdentificacionRecordada', 'ReservaCreada', 'ReservaCancelada', 'RegistroAnonimizado', 'LicenciaCaducada', 'PropietarioTomaRadio', 'LicenciaComprobada')),
    CONSTRAINT "FK_registro_actividad_estacion_estaciones_compartidas_estacion~" FOREIGN KEY (estacion_id) REFERENCES estaciones_compartidas (id) ON DELETE CASCADE
);

CREATE TABLE reservas_estacion (
    id uuid NOT NULL DEFAULT (gen_random_uuid()),
    estacion_id uuid NOT NULL,
    usuario_id text NOT NULL,
    inicio timestamptz NOT NULL,
    fin timestamptz NOT NULL,
    CONSTRAINT "PK_reservas_estacion" PRIMARY KEY (id),
    CONSTRAINT ck_reservas_estacion_fin CHECK (fin > inicio),
    CONSTRAINT "FK_reservas_estacion_estaciones_compartidas_estacion_id" FOREIGN KEY (estacion_id) REFERENCES estaciones_compartidas (id) ON DELETE CASCADE,
    CONSTRAINT "FK_reservas_estacion_usuarios_usuario_id" FOREIGN KEY (usuario_id) REFERENCES usuarios ("Id") ON DELETE CASCADE
);

CREATE TABLE miembros_estacion (
    id uuid NOT NULL DEFAULT (gen_random_uuid()),
    estacion_id uuid NOT NULL,
    usuario_id text NOT NULL,
    indicativo text NOT NULL,
    rol text NOT NULL,
    plantilla_id uuid,
    invitacion_id uuid,
    estado text NOT NULL,
    limites jsonb NOT NULL,
    nivel_licencia_declarado text,
    pais_declarado text,
    licencia_caduca_en date,
    licencia_comprobada_en timestamptz,
    texto_legal_version text,
    reglas_aceptadas_en timestamptz,
    alta_en timestamptz NOT NULL,
    caduca_en timestamptz,
    revocado_en timestamptz,
    CONSTRAINT "PK_miembros_estacion" PRIMARY KEY (id),
    CONSTRAINT ck_miembros_estacion_estado CHECK (estado IN ('Pendiente', 'Activo', 'Suspendido', 'Revocado', 'Caducado')),
    CONSTRAINT ck_miembros_estacion_nivel_licencia CHECK (nivel_licencia_declarado IS NULL OR nivel_licencia_declarado IN ('Basico', 'Intermedio', 'Avanzado')),
    CONSTRAINT ck_miembros_estacion_rol CHECK (rol IN ('Operador', 'Invitado', 'SoloEscucha', 'Personalizado')),
    CONSTRAINT "FK_miembros_estacion_estaciones_compartidas_estacion_id" FOREIGN KEY (estacion_id) REFERENCES estaciones_compartidas (id) ON DELETE CASCADE,
    CONSTRAINT "FK_miembros_estacion_plantillas_rol_plantilla_id" FOREIGN KEY (plantilla_id) REFERENCES plantillas_rol (id) ON DELETE SET NULL,
    CONSTRAINT "FK_miembros_estacion_usuarios_usuario_id" FOREIGN KEY (usuario_id) REFERENCES usuarios ("Id") ON DELETE CASCADE
);

CREATE UNIQUE INDEX ux_estaciones_compartidas_propietario_id ON estaciones_compartidas (propietario_id);

CREATE INDEX ix_invitaciones_estacion_estacion_id ON invitaciones_estacion (estacion_id);

CREATE INDEX ix_invitaciones_estacion_prefijo ON invitaciones_estacion (prefijo);

CREATE INDEX "IX_miembros_estacion_plantilla_id" ON miembros_estacion (plantilla_id);

CREATE INDEX ix_miembros_estacion_usuario_id ON miembros_estacion (usuario_id);

CREATE UNIQUE INDEX ux_miembros_estacion_estacion_usuario ON miembros_estacion (estacion_id, usuario_id);

CREATE INDEX ix_plantillas_rol_estacion_id ON plantillas_rol (estacion_id);

CREATE INDEX ix_registro_actividad_estacion_estacion_fecha ON registro_actividad_estacion (estacion_id, fecha);

CREATE INDEX ix_registro_actividad_estacion_usuario_fecha ON registro_actividad_estacion (usuario_id, fecha);

CREATE UNIQUE INDEX ux_registro_actividad_estacion_estacion_secuencia ON registro_actividad_estacion (estacion_id, secuencia);

CREATE INDEX ix_reservas_estacion_estacion_inicio ON reservas_estacion (estacion_id, inicio);

CREATE INDEX "IX_reservas_estacion_usuario_id" ON reservas_estacion (usuario_id);

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261126002958_AgregarEstacionCompartida', '10.0.8');

COMMIT;

