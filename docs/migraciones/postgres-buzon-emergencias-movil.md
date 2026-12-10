# Migracion Postgres: buzon de emergencias del movil `mensajes_emergencia_movil` (ADR-043)

**Estado:** APLICADA en produccion (verificado 2026-12-10 en `radioaficionado_db`: tabla con 11 columnas, 5 restricciones con el CHECK de 32768 bytes, `20261127154005_AgregarBuzonEmergenciasMovil` en `__EFMigrationsHistory`, permisos de `radioaficionado_app`, 0 filas). La Web desplegada el 2026-12-01 ya incluye `RepositorioBuzonEmergenciasMovilCifrado` (prefijo `enc1:`).

## Que crea

Una tabla nueva en el contexto de identidad (nada del contexto principal compartido con SQLite):

| Tabla | Para que |
|---|---|
| `mensajes_emergencia_movil` | Buzon en TRANSITO de los mensajes de emergencia que el movil deja en la Web hasta que la estacion de casa del propietario los confirma. Clave primaria compuesta `(usuario_id, id)` (el `id` lo genera el telefono: la clave compuesta da idempotencia por persona y evita colisiones entre personas). Columnas: `formulario` (1 a 32 caracteres), `campos_json` (JSON saneado, CHECK `octet_length <= 32768`, el contenido se guarda CIFRADO con Data Protection (prefijo `enc1:`)), `estado` (0 recibido, 1 entregado, 2 descartado; CHECK), `creado_en_cliente`, `recibido_en`, `actualizado_en`, `entregado_en`, `motivo_descarte` (codigo estable, sin contenido), `intentos`. Todas las fechas son `timestamptz` |

FK `usuario_id` a `usuarios("Id")` con `ON DELETE CASCADE` (al borrar la cuenta se borra su buzon). Indice `ix_mensajes_emergencia_movil_usuario_estado (usuario_id, estado, recibido_en)` para la cuota de pendientes y el reenvio al conectarse la estacion.

La Web aplica retencion por si misma al recibir un mensaje: los pendientes de mas de 14 dias pasan a `descartado` (motivo `caducado`) y los entregados o descartados de mas de 30 dias se eliminan. Datos personales posibles (salud, ubicacion de personas): la tabla NO esta cifrada en reposo; ver ADR-043 (consecuencias) y `DEUDA.md`.

## Archivos

- Migracion EF: `src/RadioAficionado.Web/Migrations/20261127154005_AgregarBuzonEmergenciasMovil.cs` (y su `Designer` y el snapshot).
- SQL revisado (generado con `dotnet ef migrations script 20261126002958_AgregarEstacionCompartida 20261127154005_AgregarBuzonEmergenciasMovil`, sin conectar a ninguna base de datos): `docs/migraciones/postgres-buzon-emergencias-movil.sql`.

## Antes de aplicar

1. `pg_dump` de `radioaficionado_db`.
2. Si la tabla `__EFMigrationsHistory` no existe o no contiene `20261126002958_AgregarEstacionCompartida`, **quitar del script el `INSERT INTO "__EFMigrationsHistory"`** (o aplicar antes la migracion de la estacion compartida).
3. Comprobar que `usuarios` existe con clave `"Id"` de tipo `text` (es la FK).
4. Tabla nueva: no hay datos que migrar.

## Aplicar

```
psql -U radioaficionado_app -d radioaficionado_db -f docs/migraciones/postgres-buzon-emergencias-movil.sql
```

El script va dentro de una transaccion: si algo falla no queda nada a medias. El orden con el despliegue de la Web da igual: sin la tabla, `api/movil/emergencias/mensajes` contesta un 503 uniforme (SQLSTATE 42P01 capturado), nunca un 500, y el movil conserva el mensaje en su cola; con la tabla empieza a guardar y a entregar sin reiniciar nada.

## Comprobar

```
SELECT column_name, data_type FROM information_schema.columns WHERE table_name = 'mensajes_emergencia_movil' ORDER BY ordinal_position;
SELECT indexname FROM pg_indexes WHERE tablename = 'mensajes_emergencia_movil';
SELECT conname FROM pg_constraint WHERE conrelid = 'mensajes_emergencia_movil'::regclass ORDER BY conname;
```

Deben salir 11 columnas, 2 indices (clave primaria e `ix_mensajes_emergencia_movil_usuario_estado`) y 5 restricciones (3 CHECK, la clave primaria y la FK). Prueba funcional con un telefono real: ver `PENDIENTES.md`.

## Revertir

```
BEGIN;
DROP TABLE mensajes_emergencia_movil;
DELETE FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261127154005_AgregarBuzonEmergenciasMovil';
COMMIT;
```

Pierde los mensajes que aun no se hubieran entregado a la estacion de casa (los telefonos los siguen teniendo en su cola local como enviados solo si recibieron un 200; los entregados ya estan en la cola de la estacion). Tras revertir, la API vuelve a contestar 503 sin tocar nada mas.
