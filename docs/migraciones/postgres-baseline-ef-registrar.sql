-- ============================================================================
-- postgres-baseline-ef-registrar.sql      ESTADO: PREPARADO, NO EJECUTADO EN PRODUCCION
-- PRP saneamiento-tecnico, Fase 2. Ver docs/migraciones/postgres-baseline-ef.md
--
-- Que hace (todo en UNA transaccion; si algo falla, no queda nada):
--   1. Comprueba que existen qsos y activaciones (si no, aborta).
--   2. Crea la tabla de historial propia __ef_historial_radioaficionado.
--   3. Crea SOLO las tablas que el modelo tiene y produccion aun no (campos_adif_qsos, entregas_qso, registros_confirmacion)
--      con sus indices. NO toca qsos ni activaciones (ya existen, con datos).
--   4. Registra la linea base como YA APLICADA, sin ejecutar su creacion de qsos/activaciones.
--
-- Generado a partir de: dotnet ef migrations script --idempotent (migracion 20261124195536_LineaBaseContextoRadioAficionado),
-- quitando los CREATE de las tablas que ya existen. Revisar contra la base real ANTES de ejecutar (Paso 0 del runbook).
-- ============================================================================

BEGIN;

-- 1. Comprobacion previa: las tablas de la linea base ya deben existir (nomenclatura ADR-008 aplicada el 2026-06-13).
DO $comprobacion$
BEGIN
    IF to_regclass('public.qsos') IS NULL OR to_regclass('public.activaciones') IS NULL THEN
        RAISE EXCEPTION 'Faltan qsos o activaciones: no es el esquema esperado. Abortando sin cambios.';
    END IF;
    -- Dos IF anidados: PostgreSQL no garantiza el cortocircuito de AND y fallaria al consultar una tabla que aun no existe.
    IF to_regclass('public.__ef_historial_radioaficionado') IS NOT NULL THEN
        IF EXISTS (SELECT 1 FROM __ef_historial_radioaficionado WHERE migration_id = '20261124195536_LineaBaseContextoRadioAficionado') THEN
            RAISE EXCEPTION 'La linea base ya esta registrada. Abortando sin cambios.';
        END IF;
    END IF;
END
$comprobacion$;

-- 2. Historial propio (distinto de __EFMigrationsHistory del contexto de identidad).
CREATE TABLE IF NOT EXISTS __ef_historial_radioaficionado (
    migration_id character varying(150) NOT NULL,
    product_version character varying(32) NOT NULL,
    CONSTRAINT pk___ef_historial_radioaficionado PRIMARY KEY (migration_id)
);

-- 3. Tablas que el modelo tiene y produccion no (interoperabilidad y confirmaciones).
CREATE TABLE campos_adif_qsos (
    qso_id uuid NOT NULL,
    campos_json character varying(8192) NOT NULL,
    CONSTRAINT pk_campos_adif_qsos PRIMARY KEY (qso_id),
    CONSTRAINT fk_campos_adif_qsos_qsos_qso_id FOREIGN KEY (qso_id) REFERENCES qsos (id) ON DELETE CASCADE
);

CREATE TABLE entregas_qso (
    id uuid NOT NULL,
    qso_id uuid NOT NULL,
    destino character varying(20) NOT NULL,
    estado character varying(20) NOT NULL,
    fecha_envio text,
    motivo character varying(500),
    intentos integer NOT NULL,
    CONSTRAINT pk_entregas_qso PRIMARY KEY (id),
    CONSTRAINT "CK_EntregasQso_Destino" CHECK (Destino IN ('Wavelog','N1mm','AdifUdp')),
    CONSTRAINT "CK_EntregasQso_Estado" CHECK (Estado IN ('Pendiente','Enviado','Rechazado','Duplicado')),
    CONSTRAINT "CK_EntregasQso_Motivo" CHECK (Estado <> 'Rechazado' OR Motivo IS NOT NULL),
    CONSTRAINT fk_entregas_qso_qsos_qso_id FOREIGN KEY (qso_id) REFERENCES qsos (id) ON DELETE CASCADE
);

CREATE TABLE registros_confirmacion (
    id uuid NOT NULL,
    qso_id uuid NOT NULL,
    servicio character varying(20) NOT NULL,
    estado character varying(20) NOT NULL,
    fecha_envio text,
    fecha_confirmacion text,
    motivo character varying(500),
    CONSTRAINT pk_registros_confirmacion PRIMARY KEY (id),
    CONSTRAINT "CK_RegistrosConfirmacion_Estado" CHECK (Estado IN ('SinEnviar','Enviado','Confirmado','Rechazado')),
    CONSTRAINT "CK_RegistrosConfirmacion_Motivo" CHECK (Estado <> 'Rechazado' OR Motivo IS NOT NULL),
    CONSTRAINT "CK_RegistrosConfirmacion_Servicio" CHECK (Servicio IN ('LoTW','EQsl','ClubLog','QslPapel','Wavelog')),
    CONSTRAINT fk_registros_confirmacion_qsos_qso_id FOREIGN KEY (qso_id) REFERENCES qsos (id) ON DELETE CASCADE
);

CREATE INDEX ix_entregas_qso_destino_estado ON entregas_qso (destino, estado);
CREATE UNIQUE INDEX ix_entregas_qso_qso_id_destino ON entregas_qso (qso_id, destino);
CREATE UNIQUE INDEX ix_registros_confirmacion_qso_id_servicio ON registros_confirmacion (qso_id, servicio);
CREATE INDEX ix_registros_confirmacion_servicio_estado ON registros_confirmacion (servicio, estado);

-- 4. Registrar la linea base como aplicada (sin crear qsos ni activaciones).
INSERT INTO __ef_historial_radioaficionado (migration_id, product_version)
VALUES ('20261124195536_LineaBaseContextoRadioAficionado', '10.0.1');

-- 5. Verificacion dentro de la transaccion: deben salir las 5 tablas del modelo y 1 fila en el historial.
SELECT table_name FROM information_schema.tables
 WHERE table_schema = 'public' AND table_name IN ('qsos','activaciones','campos_adif_qsos','entregas_qso','registros_confirmacion')
 ORDER BY table_name;
SELECT migration_id FROM __ef_historial_radioaficionado;

-- Si la verificacion es la esperada: COMMIT;   si no: ROLLBACK;
COMMIT;
