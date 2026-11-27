# Migracion Postgres: estacion compartida con roles (PRP `prp-estacion-compartida-roles`)

> **Estado actualizado 2026-11-26: APLICADO en produccion** (pg_dump previo en el servidor, `~/backups/radioaficionado_db_20261126_1841.dump`). Ver `PENDIENTES.md`, seccion 'Migraciones Postgres aplicadas'.


**Estado:** PREPARADA y **NO APLICADA** en produccion. Aplicar solo con orden expresa del usuario, tras `pg_dump` (Art. 15, ADR-012). La Web no llama a `Migrate()`.

## Que crea

Seis tablas nuevas en el contexto de identidad (nada del contexto principal compartido con SQLite):

| Tabla | Para que |
|---|---|
| `estaciones_compartidas` | Una por propietario (`ux_estaciones_compartidas_propietario_id`): habilitada, modo estricto, corte, zona horaria, tope de oyentes (CHECK 0 a 20), version del aviso legal, reglas de la casa, retencion, umbral de SWR y tiempos de turno |
| `miembros_estacion` | Personas con rol, estado, limites (jsonb), licencia declarada y aceptacion legal; una fila por persona y estacion; CHECK de rol, estado y nivel |
| `plantillas_rol` | Roles propios del propietario (permisos y limites en jsonb) |
| `invitaciones_estacion` | **Tabla UNICA de invitaciones** (tambien las de solo escucha del SDR): solo `hash_codigo`, `salt` y `prefijo`, nunca el codigo; CHECK `usos_realizados <= usos_maximos` |
| `reservas_estacion` | Franjas reservadas (CHECK `fin > inicio`) |
| `registro_actividad_estacion` | Registro de solo anadir encadenado por hash (`hash_previo`, `hash`), con `secuencia` (asignada por el servicio, unica por estacion) para el orden; `actor_huella` permite anonimizar al usuario sin romper la cadena |

Todas las FK a `usuarios("Id")` y a `estaciones_compartidas(id)` son `ON DELETE CASCADE` salvo `miembros_estacion.plantilla_id` (`SET NULL`). `registro_actividad_estacion.usuario_id` NO tiene FK a proposito: el registro se conserva segun la retencion aunque se borre la cuenta.

## Archivos

- Migracion EF: `src/RadioAficionado.Web/Migrations/20261126002958_AgregarEstacionCompartida.cs` (y su `Designer` y el snapshot).
- SQL revisado (generado con `dotnet ef migrations script 20261125112548_AgregarDispositivosMovil 20261126002958_AgregarEstacionCompartida`): `docs/migraciones/postgres-estacion-compartida.sql`.

## Antes de aplicar

1. `pg_dump` de `radioaficionado_db`.
2. Si la tabla `__EFMigrationsHistory` no existe o no contiene `20261125112548_AgregarDispositivosMovil`, **quitar del script el `INSERT INTO "__EFMigrationsHistory"`** (o aplicar antes la migracion de dispositivos moviles).
3. Comprobar que `usuarios` existe con clave `"Id"` de tipo `text` (es la FK).
4. Tablas nuevas: no hay datos que migrar.

## Aplicar

```
psql -U radioaficionado_app -d radioaficionado_db -f docs/migraciones/postgres-estacion-compartida.sql
```

El script va dentro de una transaccion: si algo falla no queda nada a medias.

## Comprobar

```
SELECT table_name FROM information_schema.tables WHERE table_name IN ('estaciones_compartidas','miembros_estacion','plantillas_rol','invitaciones_estacion','reservas_estacion','registro_actividad_estacion');
SELECT column_name, data_type FROM information_schema.columns WHERE table_name = 'invitaciones_estacion' ORDER BY ordinal_position;
```

Deben salir 6 tablas y 17 columnas en `invitaciones_estacion`.

## Revertir

```
BEGIN;
DROP TABLE invitaciones_estacion, miembros_estacion, registro_actividad_estacion, reservas_estacion, plantillas_rol, estaciones_compartidas;
DELETE FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261126002958_AgregarEstacionCompartida';
COMMIT;
```

Pierde miembros, invitaciones y el registro de actividad de las estaciones compartidas (el uso por el propietario de su propia radio no se ve afectado).

## Mientras no se aplique

Las paginas `/EstacionCompartida/*` y los metodos nuevos de los hubs fallaran con error 500 al consultar las tablas; el control remoto del propietario sobre su propia radio sigue funcionando igual (la comprobacion de membresia solo ocurre cuando una orden trae un actor distinto del propietario). La estacion de casa conserva su copia firmada de la politica y puede cortar sin la web.
