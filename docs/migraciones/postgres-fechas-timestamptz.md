# Runbook: fechas de `qsos` y `activaciones` a `timestamptz` (PostgreSQL)

> **Estado actualizado 2026-11-26: APLICADO en produccion** (pg_dump previo en el servidor, `~/backups/radioaficionado_db_20261126_1841.dump`). Ver `PENDIENTES.md`, seccion 'Migraciones Postgres aplicadas'.


> **Estado:** NO EJECUTADO. Preparado el 2026-11-24 (PRP `saneamiento-tecnico`, Fase 3). Actualiza la decision de ADR-008 para las fechas solo en PostgreSQL.
> **Alcance:** las 8 columnas `fecha_hora_inicio`, `fecha_hora_fin`, `fecha_creacion`, `fecha_modificacion` de `qsos` y `fecha_inicio`, `fecha_fin`, `fecha_creacion`, `fecha_modificacion` de `activaciones`. SQLite no cambia.

## Por que

Las fechas se guardan hoy como texto ISO (`text`) para que `ORDER BY` funcione en SQLite. En PostgreSQL eso degrada las busquedas por rango con el volumen. Criterio del PRP: consulta de un mes sobre 100 000 contactos en menos de 100 ms (percentil 95). La prueba de rendimiento esta en `Infraestructura.Tests/Postgres` y se salta sin base de datos (variable `RADIOAFICIONADO_PG_PRUEBAS`).

## Como funciona en el codigo

- `ContextoRadioAficionado.OnModelCreating` aplica la conversion **solo si el proveedor es Npgsql**; SQLite conserva el texto (test `Sqlite_ConservaLasFechasComoTexto`).
- Al escribir se normaliza a UTC (`v.ToUniversalTime()`): Npgsql solo acepta `DateTimeOffset` con desfase cero. **Se conserva el instante, no el desfase original**; ADIF no usa el desfase.
- La migracion usa `USING col::timestamp with time zone` escrito a mano, porque EF genera el `ALTER COLUMN` sin `USING` y PostgreSQL no convierte `text` a `timestamptz` por si solo.

## Pasos (en ventana de mantenimiento, despues de la linea base)

1. **Paso 0** de `postgres-baseline-ef.md` (copia con `pg_dump` y recuento de filas).
2. Parar `radioaficionado.service`.
3. Ejecutar `docs/migraciones/postgres-fechas-timestamptz.sql`. Anotar la comprobacion de antes y comparar con la de despues: **las tres columnas (`mismo_recuento`, `mismo_minimo`, `mismo_maximo`) deben ser `true`** antes del `COMMIT`.
4. Publicar y arrancar la version de la Web que escribe `timestamptz` (la que contiene `UsarFechasNativas`).
5. Probar: ver el logbook publico, el mapa y las estadisticas.

## Casos limite (documentados en el PRP)

- Una fecha con desfase distinto de cero (`+02:00`) se convierte a su instante en UTC; el desfase se pierde.
- Un texto que no sea una fecha valida hace fallar el `ALTER` y la transaccion se revierte entera.
- Con tablas muy grandes el `ALTER COLUMN TYPE` reescribe la tabla y la bloquea mientras dura: por eso va en ventana de mantenimiento.
- **No verificado:** que PostgreSQL acepte las 7 cifras decimales de `DateTimeOffset.ToString("O")` en el `::timestamptz` (la documentacion dice que redondea a microsegundos). Sin PostgreSQL local no se pudo probar; la prueba `Postgres` de la Fase 7 lo comprueba en integracion continua.

## Vuelta atras

Al final del `.sql` esta el bloque `Down` (timestamptz a texto ISO en UTC) y, mas seguro, restaurar la copia del Paso 0.
