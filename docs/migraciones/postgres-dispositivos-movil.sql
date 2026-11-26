START TRANSACTION;
CREATE TABLE dispositivos_movil (
    id uuid NOT NULL DEFAULT (gen_random_uuid()),
    usuario_id text NOT NULL,
    nombre text NOT NULL,
    plataforma text NOT NULL,
    hash_renovacion text NOT NULL,
    hash_renovacion_anterior text,
    rotado_en timestamptz,
    creado_en timestamptz NOT NULL DEFAULT (NOW()),
    ultimo_uso timestamptz,
    caduca_en timestamptz NOT NULL,
    revocado_en timestamptz,
    version_app text,
    token_push_cifrado text,
    primer_uso_avisado boolean NOT NULL DEFAULT FALSE,
    sello_seguridad text,
    CONSTRAINT "PK_dispositivos_movil" PRIMARY KEY (id),
    CONSTRAINT ck_dispositivos_movil_nombre CHECK (char_length(nombre) BETWEEN 1 AND 60),
    CONSTRAINT ck_dispositivos_movil_plataforma CHECK (plataforma IN ('android', 'ios')),
    CONSTRAINT "FK_dispositivos_movil_usuarios_usuario_id" FOREIGN KEY (usuario_id) REFERENCES usuarios ("Id") ON DELETE CASCADE
);

CREATE INDEX ix_dispositivos_movil_usuario_id ON dispositivos_movil (usuario_id);

CREATE UNIQUE INDEX ux_dispositivos_movil_hash_renovacion ON dispositivos_movil (hash_renovacion);

CREATE UNIQUE INDEX ux_dispositivos_movil_hash_renovacion_anterior ON dispositivos_movil (hash_renovacion_anterior) WHERE hash_renovacion_anterior IS NOT NULL;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261125112548_AgregarDispositivosMovil', '10.0.8');

COMMIT;

