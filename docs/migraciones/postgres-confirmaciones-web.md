# Runbook Postgres: estado de confirmaciones en la Web (PRP `prp-confirmaciones-qso`, Fase 7)

> **Estado actualizado 2026-11-26: APLICADO en produccion** (pg_dump previo en el servidor, `~/backups/radioaficionado_db_20261126_1841.dump`). Ver `PENDIENTES.md`, seccion 'Migraciones Postgres aplicadas'.


**Estado:** PREPARADO y **NO APLICADO**. Aplicar solo con orden expresa del usuario, tras `pg_dump` (Art. 15, ADR-012). La Web no llama a `Migrate()`.

## Que cambia en la base de datos: nada nuevo

La Fase 7 **no cambia el modelo**. La tabla `registros_confirmacion` (entidad `RegistroConfirmacion`, indice unico `(qso_id, servicio)`, FK a `qsos` con `ON DELETE CASCADE`) ya esta en la linea base de migraciones EF de Postgres:

- Migracion `src/RadioAficionado.Infraestructura.Postgres/Migraciones/20261124195536_LineaBaseContextoRadioAficionado.cs`.
- SQL revisado que la registra sin tocar `qsos` ni `activaciones`: `docs/migraciones/postgres-baseline-ef-registrar.sql` (crea `registros_confirmacion`, `entregas_qso`, `campos_adif_qsos` y el historial propio).
- Runbook de esa linea base: `docs/migraciones/postgres-baseline-ef.md`. **Hay que ejecutarla antes** de que la Web pueda guardar estados.

Por eso no se ha generado ninguna migracion nueva para esta fase.

## Comprobacion de cambios de modelo pendientes (2026-11-26)

`dotnet ef migrations has-pending-model-changes --project src/RadioAficionado.Infraestructura.Postgres --context ContextoRadioAficionado` devuelve **hay cambios pendientes**, y NO son de esta fase. La comparacion del script del modelo con el de la linea base muestra que las 5 tablas son las mismas; la diferencia esta en columnas y restricciones que anadieron otros PRP. Un caso confirmado: el CHECK `CK_RegistrosConfirmacion_Servicio` del modelo actual admite `'LoTW','EQsl','ClubLog','QslPapel','Wavelog','Qrz','HamQth','Webhook'` y el de la linea base solo hasta `'Wavelog'`. Para esta fase da igual (solo se sincronizan `LoTW`, `EQsl`, `ClubLog` y `QslPapel`), pero quien genere la siguiente migracion de Postgres debe revisar el script completo y no atribuir esos cambios a las confirmaciones. No se ha generado ni modificado ninguna migracion para no mezclar cambios ajenos.

## Antes de activar la sincronizacion

1. Linea base de Postgres registrada (ver arriba) y `registros_confirmacion` creada:

```sql
SELECT to_regclass('public.registros_confirmacion');   -- no debe ser NULL
SELECT count(*) FROM registros_confirmacion;           -- 0 al empezar
```

2. La clave de API del relay existe para el usuario de la Web (pagina "Claves de API") y esta guardada en la app de casa (almacen cifrado, cuenta `relay-web`, secreto `claveapi`; la guarda el Servicio con `ResolutorClaveRelay`).
3. Los contactos ya estan en la Web con el **mismo identificador** que en la app de casa. Los que no lo esten quedan pendientes (sin error) hasta que lo esten. Ver el aviso de `docs/specs/sincronizacion.md` sobre el contrato de sincronizacion de contactos.
4. En la app de casa: guardar los ajustes (direccion HTTPS de la Web, intervalo) con `PUT /api/confirmaciones/web/ajustes` (cabecera `X-Panel-Confirmaciones: 1`) y activar. Probar con `POST /api/confirmaciones/web/sincronizar?forzar=true` y mirar `GET /api/confirmaciones/web/estado`.

## Comprobar despues

```sql
SELECT servicio, estado, count(*) FROM registros_confirmacion GROUP BY servicio, estado ORDER BY 1, 2;
SELECT r.qso_id, q.indicativo_propio FROM registros_confirmacion r JOIN qsos q ON q.id = r.qso_id LIMIT 10;
```

Todo `indicativo_propio` debe ser el del usuario cuya clave de API se uso.

## Revertir

La sincronizacion es opcional: basta desactivarla en la app de casa. Para vaciar lo sincronizado (la fuente de verdad sigue siendo la app de casa):

```sql
DELETE FROM registros_confirmacion;
```

No hay mas que revertir: esta fase no crea ni modifica tablas.

## Mientras no se aplique la linea base

- `POST /api/confirmaciones/sincronizar` responde 500 al consultar la tabla (el resto de la Web no se ve afectado) y la app de casa lo anota como fallo de red y conserva los pendientes.
- El detalle del logbook privado omite el bloque "Confirmaciones del contacto" (degradacion elegante).
