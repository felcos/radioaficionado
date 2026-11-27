# Runbook: linea base de migraciones EF de PostgreSQL

> **Estado actualizado 2026-11-26: APLICADO en produccion** (pg_dump previo en el servidor, `~/backups/radioaficionado_db_20261126_1841.dump`). Ver `PENDIENTES.md`, seccion 'Migraciones Postgres aplicadas'.


> **Estado:** NO EJECUTADO. Preparado el 2026-11-24 (PRP `saneamiento-tecnico`, Fases 2 y 3). Nada de esto se ha aplicado a produccion ni se aplica al arrancar la Web (la Web NO llama a `Migrate()`).
> **Alcance:** solo PostgreSQL de produccion (`ham.felcos.es`). SQLite del escritorio no cambia.
> **Quien lo ejecuta:** el usuario, a mano, en ventana de mantenimiento corta y con copia previa (Art. 15). El servidor es compartido con otras 11 aplicaciones.

## Que se ha preparado

| Pieza | Donde |
|---|---|
| Migracion de linea base `LineaBaseContextoRadioAficionado` (esquema real: `qsos`, `activaciones` + las tablas que el modelo tiene y produccion aun no) | `src/RadioAficionado.Infraestructura.Postgres/Migraciones/20261124195536_*` |
| Migracion `FechasATimestamptz` (8 columnas a `timestamptz`, con `USING`) | `.../Migraciones/20261124195815_*` |
| Historial propio `__ef_historial_radioaficionado` (no se mezcla con el de Identity) | `ConfiguracionPostgres.ConfigurarOpciones` |
| Fabrica de contexto en diseno (sin conexion) | `FabricaContextoPostgresEnDiseño` |
| Script que registra la linea base **sin** crear `qsos`/`activaciones` | `docs/migraciones/postgres-baseline-ef-registrar.sql` |
| Script de conversion de fechas con comprobaciones y vuelta atras | `docs/migraciones/postgres-fechas-timestamptz.sql` |

La linea base se genero **antes** de convertir las fechas (por eso en ella siguen siendo `text`, igual que en produccion) y `FechasATimestamptz` es la migracion siguiente.

## Paso 0: estado y copia (OBLIGATORIO)

```bash
# En el servidor (ver DESPLIEGUE.md para el acceso). La copia va ANTES de cualquier cambio.
pg_dump -h localhost -U radioaficionado_app -d radioaficionado_db -Fc -f /var/backups/radioaficionado_db_$(date +%Y%m%d_%H%M).dump
pg_dump -h localhost -U radioaficionado_app -d radioaficionado_db --schema-only -f /tmp/esquema_real.sql
```

```sql
SELECT count(*) FROM qsos;            -- anotar
SELECT count(*) FROM activaciones;    -- anotar
\dt                                   -- deben existir qsos y activaciones
```

**Comparacion de esquema (criterio de exito "0 diferencias"):** comparar `/tmp/esquema_real.sql` con el esquema generado por la linea base (`dotnet ef migrations script --idempotent`, copiado arriba en `postgres-baseline-ef-registrar.sql` para las tablas nuevas y en `.../Migraciones/*LineaBase*.cs` para `qsos` y `activaciones`). Diferencias esperables que se deben **revisar una a una** (no forzar):

- Nombres de restricciones (`pk_qsos`, `fk_qsos_activaciones_activacion_id`): el rename de ADR-008 pudo dejar los nombres antiguos en PascalCase. No afecta al funcionamiento; se puede dejar o renombrar.
- Orden de las columnas.
- `varchar(n)` frente a `text` si el esquema se creo a mano.

Si hay una diferencia de **tipo o nulabilidad**: parar y decidir caso a caso si se corrige el modelo o el esquema (PRP, casos limite). No se verifico contra la base real: no se tuvo acceso.

## Paso 1: registrar la linea base

1. Ventana de mantenimiento. Parar `radioaficionado.service` solo si se va a aplicar tambien el Paso 2.
2. Ejecutar `postgres-baseline-ef-registrar.sql` (una transaccion; aborta sola si faltan `qsos`/`activaciones`).
3. Verificar: la ultima consulta del script debe listar 5 tablas y 1 fila de historial. Hacer `COMMIT` solo si es lo esperado.
4. Reversion: `ROLLBACK` antes del `COMMIT`; despues, restaurar la copia o `DROP TABLE campos_adif_qsos, entregas_qso, registros_confirmacion, __ef_historial_radioaficionado;` (las tres tablas nuevas estan vacias).

## Paso 2: fechas a `timestamptz` (opcional, ventana mas larga)

Ver `docs/migraciones/postgres-fechas-timestamptz.md`. Es independiente del Paso 1 en lo tecnico, pero **debe desplegarse junto con la version de la Web que escribe `timestamptz`**.

## Que NO hacer

- No llamar a `Database.Migrate()` desde la Web ni al arrancar (decision de ADR-012).
- No ejecutar `dotnet ef database update` contra produccion.
- No sobrescribir `appsettings.Production.json`.

## Recuperacion ante desastre (guia, R3.6)

1. Crear una base vacia. 2. `dotnet ef migrations script --idempotent` y ejecutarlo: se reconstruye el esquema completo (con `text` y luego `timestamptz`). 3. `pg_restore --data-only` de la copia. 4. Arrancar la Web con la cadena de conexion nueva. La automatizacion de esta prueba pasa al PRP `despliegue-reproducible`.
