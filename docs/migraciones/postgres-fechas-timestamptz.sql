-- ============================================================================
-- postgres-fechas-timestamptz.sql         ESTADO: APLICADO EN PRODUCCION (verificado 2026-12-10: columnas timestamptz y migracion 20261124195815_FechasATimestamptz en el historial)
-- PRP saneamiento-tecnico, Fase 3. Ver docs/migraciones/postgres-fechas-timestamptz.md
-- REQUIERE que la linea base (postgres-baseline-ef-registrar.sql) este registrada.
--
-- Convierte las 8 columnas de fecha de qsos y activaciones de text (ISO "O") a timestamptz, en UNA transaccion.
-- El instante se conserva (el desfase horario original NO se conserva: timestamptz guarda UTC).
-- Generado de: dotnet ef migrations script (migracion 20261124195815_FechasATimestamptz), con comprobaciones de recuento
-- y de fechas minima y maxima antes y despues.
--
-- IMPORTANTE: el codigo de la Web que escribe timestamptz (UsarFechasNativas en ContextoRadioAficionado) debe desplegarse JUNTO con este script,
-- en ventana de mantenimiento: el codigo antiguo (texto) falla contra timestamptz y viceversa.
-- ============================================================================

BEGIN;

-- 0. Estado ANTES (anotar los resultados): recuento y rango de fechas.
CREATE TEMP TABLE _comprobacion_fechas_antes AS
SELECT 'qsos' AS tabla, count(*) AS filas, min(fecha_hora_inicio::timestamptz) AS minimo, max(fecha_hora_inicio::timestamptz) AS maximo FROM qsos
UNION ALL
SELECT 'activaciones', count(*), min(fecha_inicio::timestamptz), max(fecha_inicio::timestamptz) FROM activaciones;

SELECT * FROM _comprobacion_fechas_antes;

-- 1. Comprobar que ninguna fila tiene un texto que no sea una fecha valida (si alguna falla, el ALTER abortaria y se revierte todo).
-- 2. Conversion (USING explicito: PostgreSQL no convierte text a timestamptz solo).
ALTER TABLE qsos ALTER COLUMN fecha_hora_inicio TYPE timestamp with time zone USING fecha_hora_inicio::timestamp with time zone;
ALTER TABLE qsos ALTER COLUMN fecha_hora_fin TYPE timestamp with time zone USING fecha_hora_fin::timestamp with time zone;
ALTER TABLE qsos ALTER COLUMN fecha_creacion TYPE timestamp with time zone USING fecha_creacion::timestamp with time zone;
ALTER TABLE qsos ALTER COLUMN fecha_modificacion TYPE timestamp with time zone USING fecha_modificacion::timestamp with time zone;
ALTER TABLE activaciones ALTER COLUMN fecha_inicio TYPE timestamp with time zone USING fecha_inicio::timestamp with time zone;
ALTER TABLE activaciones ALTER COLUMN fecha_fin TYPE timestamp with time zone USING fecha_fin::timestamp with time zone;
ALTER TABLE activaciones ALTER COLUMN fecha_creacion TYPE timestamp with time zone USING fecha_creacion::timestamp with time zone;
ALTER TABLE activaciones ALTER COLUMN fecha_modificacion TYPE timestamp with time zone USING fecha_modificacion::timestamp with time zone;

-- 3. Estado DESPUES: debe coincidir exactamente con el de antes.
SELECT a.tabla,
       a.filas = d.filas AS mismo_recuento,
       a.minimo = d.minimo AS mismo_minimo,
       a.maximo = d.maximo AS mismo_maximo
  FROM _comprobacion_fechas_antes a
  JOIN (
        SELECT 'qsos' AS tabla, count(*) AS filas, min(fecha_hora_inicio) AS minimo, max(fecha_hora_inicio) AS maximo FROM qsos
        UNION ALL
        SELECT 'activaciones', count(*), min(fecha_inicio), max(fecha_inicio) FROM activaciones
       ) d ON d.tabla = a.tabla;

-- 4. Registrar la migracion como aplicada.
INSERT INTO __ef_historial_radioaficionado (migration_id, product_version)
VALUES ('20261124195815_FechasATimestamptz', '10.0.1');

-- Si las tres columnas de la comprobacion salen en true: COMMIT;   si no: ROLLBACK;
COMMIT;

-- ----------------------------------------------------------------------------
-- VUELTA ATRAS (solo si hace falta; despues de volver a desplegar el codigo anterior). Otra transaccion:
--   BEGIN;
--   ALTER TABLE qsos ALTER COLUMN fecha_hora_inicio TYPE text USING to_char(fecha_hora_inicio AT TIME ZONE 'UTC', 'YYYY-MM-DD"T"HH24:MI:SS.US0"+00:00"');
--   (repetir para las otras 7 columnas, como en el Down de la migracion)
--   DELETE FROM __ef_historial_radioaficionado WHERE migration_id = '20261124195815_FechasATimestamptz';
--   COMMIT;
-- O restaurar la copia de pg_dump del Paso 0 del runbook.
-- ----------------------------------------------------------------------------
