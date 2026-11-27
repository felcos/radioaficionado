START TRANSACTION;
CREATE TABLE mensajes_emergencia_movil (
    id uuid NOT NULL,
    usuario_id text NOT NULL,
    formulario text NOT NULL,
    campos_json text NOT NULL,
    estado integer NOT NULL,
    creado_en_cliente timestamptz NOT NULL,
    recibido_en timestamptz NOT NULL DEFAULT (NOW()),
    actualizado_en timestamptz NOT NULL DEFAULT (NOW()),
    entregado_en timestamptz,
    motivo_descarte text,
    intentos integer NOT NULL DEFAULT 0,
    CONSTRAINT pk_mensajes_emergencia_movil PRIMARY KEY (usuario_id, id),
    CONSTRAINT ck_mensajes_emergencia_movil_cuerpo CHECK (octet_length(campos_json) <= 16384),
    CONSTRAINT ck_mensajes_emergencia_movil_estado CHECK (estado IN (0, 1, 2)),
    CONSTRAINT ck_mensajes_emergencia_movil_formulario CHECK (char_length(formulario) BETWEEN 1 AND 32),
    CONSTRAINT "FK_mensajes_emergencia_movil_usuarios_usuario_id" FOREIGN KEY (usuario_id) REFERENCES usuarios ("Id") ON DELETE CASCADE
);

CREATE INDEX ix_mensajes_emergencia_movil_usuario_estado ON mensajes_emergencia_movil (usuario_id, estado, recibido_en);

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261127154005_AgregarBuzonEmergenciasMovil', '10.0.8');

COMMIT;

