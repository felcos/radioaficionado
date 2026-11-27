# Migracion Postgres: tabla `dispositivos_movil` (PRP `prp-movil-control-remoto`)

> **Estado actualizado 2026-11-26: APLICADO en produccion** (pg_dump previo en el servidor, `~/backups/radioaficionado_db_20261126_1841.dump`). Ver `PENDIENTES.md`, seccion 'Migraciones Postgres aplicadas'.


**Estado:** PREPARADA y **NO APLICADA** en produccion. Aplicar solo con orden expresa del usuario, tras `pg_dump` (Art. 15, ADR-012). La Web no llama a `Migrate()`.

## Que crea

Tabla `dispositivos_movil` (telefonos autorizados a operar la radio de un usuario) con clave primaria `id` (uuid), FK a `usuarios(Id)` con `ON DELETE CASCADE`, restricciones CHECK (`plataforma IN ('android','ios')`, nombre de 1 a 60 caracteres), indice por `usuario_id`, indice unico de `hash_renovacion` e indice unico parcial de `hash_renovacion_anterior`. Solo guarda **hashes** de credenciales (SHA-256) y el identificador push **cifrado** con Data Protection; ninguna credencial en claro. Columnas y tipos: `SCHEMA.md`.

## Archivos

- Migracion EF: `src/RadioAficionado.Web/Migrations/20261125112548_AgregarDispositivosMovil.cs` (y su `Designer` y el snapshot).
- SQL revisado (generado con `dotnet ef migrations script 20260517112250_Inicial 20261125112548_AgregarDispositivosMovil`): `docs/migraciones/postgres-dispositivos-movil.sql`.

## Antes de aplicar

1. `pg_dump` de `radioaficionado_db`.
2. Comprobar que existe la tabla de historial de Identity: `SELECT "MigrationId" FROM "__EFMigrationsHistory";`. Si NO existe (el esquema de identidad se creo a mano), **quitar del script el `INSERT INTO "__EFMigrationsHistory"`** o crear antes la tabla con la fila de `Inicial`; si existe y contiene `20260517112250_Inicial`, el script se aplica tal cual.
3. Comprobar que `usuarios` existe con clave `"Id"` de tipo `text` (es la FK).

## Aplicar

```
psql -U radioaficionado_app -d radioaficionado_db -f docs/migraciones/postgres-dispositivos-movil.sql
```

(el script va dentro de una transaccion: si algo falla no queda nada a medias).

## Comprobar

```
SELECT column_name, data_type FROM information_schema.columns WHERE table_name = 'dispositivos_movil' ORDER BY ordinal_position;
SELECT indexname FROM pg_indexes WHERE tablename = 'dispositivos_movil';
```

Deben salir 15 columnas y 4 indices (clave primaria, `ix_dispositivos_movil_usuario_id`, `ux_dispositivos_movil_hash_renovacion` y `ux_dispositivos_movil_hash_renovacion_anterior`).

## Revertir

```
BEGIN;
DROP TABLE dispositivos_movil;
DELETE FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261125112548_AgregarDispositivosMovil';
COMMIT;
```

Pierde las sesiones de los telefonos (tendran que iniciar sesion de nuevo); no toca ningun otro dato.

## Mientras no se aplique

Los endpoints `/api/movil/*` fallaran con error 500 al consultar la tabla (el resto de la web no se ve afectado). La pagina "Mis dispositivos moviles" tambien. No desplegar la app movil contra produccion antes de aplicarla.
