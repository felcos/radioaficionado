# Runbook — Columna `usuarios.preferencias_ui` (PRP `prp-sistema-temas-ux`, Fase 2)

> **Estado actualizado 2026-11-26: APLICADO en produccion** (pg_dump previo en el servidor, `~/backups/radioaficionado_db_20261126_1841.dump`). Ver `PENDIENTES.md`, seccion 'Migraciones Postgres aplicadas'.


> **Estado:** PREPARADO, **NO APLICADO** en produccion (`ham.felcos.es`). Se aplica solo con orden expresa del usuario, tras `pg_dump` y fuera de la ventana de uso.
> **Fecha:** 2026-11-24 · **Origen:** persistencia por usuario del tema y de los ajustes de apariencia de la Web publica.
> **Alcance:** SOLO PostgreSQL (Web publica, contexto `ContextoIdentidadRadioAficionado`). No toca `qsos`, `activaciones` ni SQLite.

## Por que SQL manual y no una migracion EF

- La Web **no ejecuta `Migrate()`** (ver ADR-008): las migraciones se aplican a mano, como se hizo con el rename a snake_case.
- La columna **no esta mapeada en la entidad `UsuarioRadio`** a proposito. Si lo estuviera, toda consulta de EF sobre `usuarios` incluiria `preferencias_ui` y, mientras la columna no exista en produccion, el **inicio de sesion se romperia** (Riesgo 3 del PRP).
- En su lugar, `RepositorioPreferenciasUi` lee y escribe la columna con SQL parametrizado y **tolera que no exista** (error de Postgres `42703`): el inicio de sesion funciona igual y el tema viaja solo por cookie hasta que la columna se cree.
- Consecuencia: no hay entrada de snapshot ni fichero de migracion EF. Cuando exista la baseline de Postgres (`prp-saneamiento-tecnico`) hay que incluir esta columna en ella.

## Orden de despliegue (seguro en cualquier orden)

Como la lectura tolera la columna ausente, se puede desplegar primero el codigo o primero el SQL. Recomendado: SQL primero (sin efecto visible) y despues el codigo.

## Paso 0 — Comprobar el estado

```sql
-- ¿Existe ya la columna?
SELECT column_name, data_type
FROM information_schema.columns
WHERE table_name = 'usuarios' AND column_name = 'preferencias_ui';
```

## Paso 1 — Copia de seguridad

```bash
pg_dump -U radioaficionado_app -d radioaficionado_db -t usuarios -F c -f usuarios-antes-preferencias-ui.dump
```

## Paso 2 — Aplicar (idempotente, en transaccion)

```sql
BEGIN;

ALTER TABLE usuarios
    ADD COLUMN IF NOT EXISTS preferencias_ui jsonb NULL;

-- Limite de 4 KB (mismo limite que valida el endpoint). Se anade solo si no existe.
DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conname = 'ck_usuarios_preferencias_ui_tamano'
    ) THEN
        ALTER TABLE usuarios
            ADD CONSTRAINT ck_usuarios_preferencias_ui_tamano
            CHECK (preferencias_ui IS NULL OR octet_length(preferencias_ui::text) <= 4096);
    END IF;
END $$;

COMMIT;
```

`ADD COLUMN ... NULL` sin valor por defecto no reescribe la tabla (instantaneo en Postgres 17).

## Paso 3 — Verificar

```sql
SELECT column_name, data_type, is_nullable
FROM information_schema.columns
WHERE table_name = 'usuarios' AND column_name = 'preferencias_ui';
-- Esperado: preferencias_ui | jsonb | YES

SELECT conname FROM pg_constraint WHERE conname = 'ck_usuarios_preferencias_ui_tamano';
```

Prueba funcional: iniciar sesion, elegir un tema en el pie de pagina y comprobar

```sql
SELECT "Id", preferencias_ui FROM usuarios WHERE preferencias_ui IS NOT NULL;
-- Esperado: {"tema":"oscuro"} (y las claves de otros modulos, como "idioma", intactas)
```

## Reversion

```sql
BEGIN;
ALTER TABLE usuarios DROP CONSTRAINT IF EXISTS ck_usuarios_preferencias_ui_tamano;
ALTER TABLE usuarios DROP COLUMN IF EXISTS preferencias_ui;
COMMIT;
-- o restaurar el dump: pg_restore -U radioaficionado_app -d radioaficionado_db --clean -t usuarios usuarios-antes-preferencias-ui.dump
```

Revertir la columna solo pierde las preferencias guardadas en la cuenta; el tema sigue funcionando por cookie.

## Notas

- El objeto `preferencias_ui` lo comparten este PRP (claves `tema`, `tamanoTexto`, `densidad`, `movimiento`) y `prp-i18n-web` (clave `idioma`). El endpoint `PUT /api/preferencias-ui` **fusiona**: nunca borra claves que no gestiona.
- Nombres de columna e indice siguen ADR-008 (snake_case en Postgres).
