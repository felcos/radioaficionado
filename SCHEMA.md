# SCHEMA.md — Estado de la base de datos (Art. 21)

> **Actualizado el 2026-11-27** a partir de las migraciones, las configuraciones Fluent API y el registro de lo aplicado en producción el 2026-11-26 (`PENDIENTES.md`, sección "Migraciones Postgres aplicadas en producción"). Base inicial generada por inspección el 2026-06-12.
> **No se ha podido verificar** contra un `pg_dump --schema-only` real posterior a la aplicación (sin acceso desde esta sesión): debe verificarse contra la BD real antes de escribir SQL. No es output de `dotnet ef dbcontext info`.

## Estado de producción (PostgreSQL, `radioaficionado_db`) — aplicado el 2026-11-26

| Orden | Cambio | Contexto | Estado |
|---|---|---|---|
| 1 | `dispositivos_movil` (`20261125112548_AgregarDispositivosMovil`) | Identidad | **APLICADO** 2026-11-26 |
| 2 | Estación compartida: 6 tablas (`20261126002958_AgregarEstacionCompartida`) | Identidad | **APLICADO** 2026-11-26 |
| 3 | Línea base EF del contexto principal (`20261124195536_LineaBaseContextoRadioAficionado`, por `postgres-baseline-ef-registrar.sql`): crea `campos_adif_qsos`, `entregas_qso` y `registros_confirmacion` (vacías) y anota la migración sin recrear `qsos` ni `activaciones` | Principal | **APLICADO** 2026-11-26 |
| 4 | Fechas a `timestamptz` (`20261124195815_FechasATimestamptz`, 8 columnas de `qsos` y `activaciones`) | Principal | **APLICADO** 2026-11-26 |
| 5 | Columna `usuarios.preferencias_ui` (`jsonb`, CHECK de 4 KB) | Identidad | **APLICADO** 2026-11-26 |
| 6 | Buzon de emergencias del movil: `mensajes_emergencia_movil` (`20261127154005_AgregarBuzonEmergenciasMovil`, ADR-043) | Identidad | **PREPARADO, NO APLICADO** (runbook `docs/migraciones/postgres-buzon-emergencias-movil.md`) |

- Copia previa: `~/backups/radioaficionado_db_20261126_1841.dump` (servidor `rivendel`, usuario `ubuntu`). Estado de los datos al aplicar: 0 QSO, 0 activaciones, 1 usuario (las conversiones no tuvieron datos que preservar).
- Se corrigió `docs/migraciones/postgres-baseline-ef-registrar.sql` (un `IF` anidado fallaba al consultar el historial inexistente).
- **Historial propio del contexto principal: `__ef_historial_radioaficionado`** (el contexto de identidad conserva `__EFMigrationsHistory`).
- **Permisos:** se concedió `SELECT, INSERT, UPDATE, DELETE` sobre todas las tablas al usuario de la aplicación `radioaficionado_app` (las tablas creadas a mano por otro rol no los heredaban).
- Consecuencia: `/api/movil/*`, la página "Mis dispositivos móviles", `/EstacionCompartida/*` y la sincronización de confirmaciones con la Web ya tienen sus tablas. Pendiente de comprobar en producción: que `registros_confirmacion` lleve el CHECK de servicio con `Qrz`, `HamQth` y `Webhook` (la línea base se generó antes de añadirlos; ver "Línea base" más abajo).
- Las cabeceras de `docs/migraciones/*.md` pueden seguir diciendo "NO APLICADO": el registro de lo aplicado es esta sección.

## Arquitectura de persistencia

Dos `DbContext` separados (decisión ADR-004):

| Contexto | Proyecto | BD producción | BD local/escritorio | Contenido |
|---|---|---|---|---|
| `ContextoRadioAficionado` | `Infraestructura` (+ `.Postgres` / `.Sqlite`) | PostgreSQL 17 | SQLite | QSOs, Activaciones |
| `ContextoIdentidadRadioAficionado` | `Web/Data` | PostgreSQL 17 | — | Identity (usuarios), Foro, Claves API, dispositivos móviles, estación compartida |

> ✅ **Resuelto (2026-06-13, ADR-008 Opción A aplicada):** en **Postgres** las tablas son `qsos`/`activaciones` con columnas/índices/constraints snake_case (`UseSnakeCaseNamingConvention()` solo en `AgregarPostgres()` + eliminado `ToTable` explícito). En **SQLite** (escritorio) siguen como `Qsos`/`Activaciones` porque no aplica la convención y el nombre deriva del `DbSet` — config Fluent compartida, intacta.
> ✅ **Resuelto (2026-11-26):** ya existe la línea base de migraciones Postgres del `ContextoRadioAficionado` (historial `__ef_historial_radioaficionado`, ADR-012), aplicada en producción por script revisado (la Web sigue SIN llamar a `Migrate()`). Las tablas Identity base (`AspNet*`) permanecen en PascalCase (default de Identity, fuera del alcance de ADR-008).


## Diagrama entidad-relacion (Postgres de producción, 2026-11-27)

Dos contextos sin claves foráneas entre sí: `qsos.indicativo_propio` se compara por valor con `usuarios.indicativo` (no hay FK). Solo se dibujan las columnas relevantes para las relaciones. SQLite añade tablas que NO existen en Postgres (`MemoriasRadio` y los contextos de correo y emergencias): ver sus secciones.

```mermaid
erDiagram
    activaciones ||--o{ qsos : "activacion_id (SET NULL)"
    qsos ||--o{ registros_confirmacion : "qso_id (CASCADE)"
    qsos ||--o{ entregas_qso : "qso_id (CASCADE)"
    qsos ||--o| campos_adif_qsos : "qso_id (CASCADE)"

    usuarios ||--o{ hilos_foro : "autor_id (RESTRICT)"
    hilos_foro ||--o{ respuestas_foro : "hilo_id"
    usuarios ||--o{ respuestas_foro : "autor_id"
    usuarios ||--o{ claves_api : "usuario_id"
    usuarios ||--o{ dispositivos_movil : "usuario_id (CASCADE)"
    usuarios ||--o| estaciones_compartidas : "propietario_id (UNICO)"
    estaciones_compartidas ||--o{ miembros_estacion : "estacion_id"
    usuarios ||--o{ miembros_estacion : "usuario_id"
    estaciones_compartidas ||--o{ plantillas_rol : "estacion_id"
    plantillas_rol ||--o{ miembros_estacion : "plantilla_id (SET NULL)"
    estaciones_compartidas ||--o{ invitaciones_estacion : "estacion_id"
    estaciones_compartidas ||--o{ reservas_estacion : "estacion_id"
    usuarios ||--o{ reservas_estacion : "usuario_id"
    estaciones_compartidas ||--o{ registro_actividad_estacion : "estacion_id"

    qsos {
        uuid id PK
        text indicativo_propio
        text indicativo_contacto
        timestamptz fecha_hora_inicio
        uuid activacion_id FK
    }
    activaciones {
        uuid id PK
        text referencia
        timestamptz fecha_inicio
    }
    registros_confirmacion {
        uuid id PK
        uuid qso_id FK
        text servicio
        text estado
    }
    entregas_qso {
        uuid id PK
        uuid qso_id FK
        text destino
        text estado
    }
    campos_adif_qsos {
        uuid qso_id PK
        text campos_json
    }
    usuarios {
        text Id PK
        text indicativo UK
        jsonb preferencias_ui
    }
    dispositivos_movil {
        uuid id PK
        text usuario_id FK
        text hash_renovacion UK
    }
    estaciones_compartidas {
        uuid id PK
        text propietario_id FK
    }
    miembros_estacion {
        uuid id PK
        uuid estacion_id FK
        text usuario_id FK
        text rol
    }
    invitaciones_estacion {
        uuid id PK
        uuid estacion_id FK
        text hash_codigo
    }
    registro_actividad_estacion {
        uuid id PK
        bigint secuencia
        text hash
    }
```

---

## Contexto principal — `ContextoRadioAficionado`

### qsos (Postgres) / `Qsos` (SQLite escritorio)
PK + indicativo, frecuencia, modo, fecha/hora inicio (DateTimeOffset: texto ISO "O" en SQLite; **`timestamptz` en Postgres desde el 2026-11-26**), `activacion_id` (FK nullable → activaciones, `ON DELETE SET NULL`).
- Columnas en snake_case en PG: `indicativo_propio`, `indicativo_contacto`, `fecha_hora_inicio`, `senal_enviada`, etc.
- Índices PG: `ix_qsos_indicativo_propio`, `ix_qsos_indicativo_contacto`, `ix_qsos_fecha_hora_inicio`, `ix_qsos_frecuencia`, `ix_qsos_sincronizado`, `ix_qsos_activacion_id`.

### activaciones (Postgres) / `Activaciones` (SQLite escritorio)
PK + referencia (SOTA/POTA), relación 1:N con qsos (`HasMany(a => a.Qsos)`, `Include` usado para evitar N+1). Columnas snake_case en PG.

### Fases 5 y 6 de `prp-confirmaciones-qso` (2026-11-24): SIN cambios de esquema de base de datos
- No hay migración nueva: el panel, los filtros del logbook y la automatización leen y escriben `RegistrosConfirmacion` tal como la dejó la Fase 2.
- Los ajustes de confirmaciones (usuario, ubicaciones de TQSL, automatización) NO van a la base de datos: viven en `configuracion.json` (`ConfiguracionCompleta.Confirmaciones`, sin secretos). Las credenciales viven cifradas en el almacén de Data Protection (carpeta de datos del usuario), no en ninguna base de datos.
- El filtro por servicio, estado y último envío se calcula en memoria sobre `RegistrosConfirmacion` (consulta `ObtenerTodosAsync`); el índice único `(QsoId, Servicio)` y el de `(Servicio, Estado)` ya cubren las consultas por servicio.

### RegistrosConfirmacion (SQLite) / `registros_confirmacion` (Postgres) — NUEVA (2026-11-23, PRP `prp-confirmaciones-qso`, Fase 2)
Estado de confirmación por contacto y servicio. Entidad `RegistroConfirmacion`; **DbSet `RegistrosConfirmacion`** (el nombre de la tabla deriva del DbSet, sin `ToTable`, ADR-008). El PRP la llamaba `ConfirmacionesQso`; se usa `RegistrosConfirmacion` para no chocar con los records `ConfirmacionQso` existentes.

| Columna (SQLite) | Tipo | Notas |
|---|---|---|
| `Id` | TEXT (guid), PK | Generado en dominio |
| `QsoId` | TEXT (guid), NOT NULL | FK → `Qsos(Id)` **ON DELETE CASCADE** |
| `Servicio` | TEXT(20), NOT NULL | Enum `ServicioExterno` como texto: `LoTW`, `EQsl`, `ClubLog`, `QslPapel` |
| `Estado` | TEXT(20), NOT NULL | `SinEnviar`, `Enviado`, `Confirmado`, `Rechazado` |
| `FechaEnvio` | TEXT nulo | ISO "O" (igual que el resto del modelo; ver deuda de fechas) |
| `FechaConfirmacion` | TEXT nulo | ISO "O" |
| `Motivo` | TEXT(500) nulo | Obligatorio si `Estado = 'Rechazado'` |

- Índice **único** `IX_RegistrosConfirmacion_QsoId_Servicio` (idempotencia: un registro por contacto y servicio) e índice `IX_RegistrosConfirmacion_Servicio_Estado`.
- CHECK: `CK_RegistrosConfirmacion_Servicio`, `CK_RegistrosConfirmacion_Estado`, `CK_RegistrosConfirmacion_Motivo` (`Estado <> 'Rechazado' OR Motivo IS NOT NULL`). Escritos con identificadores sin comillas de una sola palabra para que valgan igual con PascalCase (SQLite) y snake_case (Postgres). Las invariantes de fechas (Enviado => FechaEnvio, Confirmado => FechaConfirmacion) las impone la entidad, no un CHECK, porque `FechaEnvio` no es una sola palabra en snake_case.
- Postgres (verificado construyendo el modelo con `UseSnakeCaseNamingConvention()`, sin conexión): tabla `registros_confirmacion`, columnas `id, qso_id, servicio, estado, fecha_envio, fecha_confirmacion, motivo`. **Existe en el Postgres de producción desde el 2026-11-26** (creada por la línea base; la Web no ejecuta `Migrate()`).
- **Fase 7 (2026-11-26), sin cambio de esquema:** la Web escribe en esta misma tabla los estados que le envía la app de casa (`POST /api/confirmaciones/sincronizar`), solo para contactos cuyo `indicativo_propio` es el del dueño de la clave de API; la tabla ya estaba en la línea base de EF de Postgres (`20261124195536_LineaBaseContextoRadioAficionado`, aplicada en producción el 2026-11-26: `registros_confirmacion` existe, vacía, y la sincronización puede activarse). Runbook: `docs/migraciones/postgres-confirmaciones-web.md`. Aviso: el CHECK de servicio del modelo actual ya admite `Qrz`, `HamQth` y `Webhook` (otros PRP) y la línea base no; la próxima migración de Postgres debe incluirlo.
- Migración: `Infraestructura.Sqlite/Migraciones/20261123222810_AgregarRegistrosConfirmacion.cs` (SQL revisado: solo `CREATE TABLE` + 2 `CREATE INDEX`; `Down` = `DROP TABLE`). Se aplica sola en el próximo arranque de Escritorio, Servicio y Móvil (`Database.Migrate()`); es aditiva, no toca datos existentes. El snapshot también corrigió tipos de columnas de fecha de `Activaciones` que estaban desactualizados (`DateTimeOffset` → `string`; ambos son `TEXT`, sin efecto en la BD).

---

## Contexto de identidad — `ContextoIdentidadRadioAficionado` (snake_case, PostgreSQL)

### usuarios (ASP.NET Identity extendido)
- `indicativo` — **UNIQUE** (`ix_usuarios_indicativo`)
- `region_itu` — con **CHECK constraint**
- `nivel_licencia`, `nombre`, campos estándar de Identity.

### hilos_foro
- `autor_id` FK → usuarios (`ON DELETE RESTRICT`).
- Índice en `autor_id`: **existe** (creado por convención EF Core; confirmado en el snapshot `HasIndex("AutorId")`). Índices adicionales: `categoria`, `(fijado, fecha_ultima_respuesta)`.

### respuestas_foro
- FK → hilos_foro, `autor_id` FK → usuarios.

### claves_api
- PK UUID, `usuario_id` FK → usuarios (índice `ix_claves_api_usuario_id`).
- `hash_clave` (SHA-256), `salt` (32 bytes), `prefijo` (8 chars para búsqueda), `nombre`, fechas, `activa` (**CHECK**).

---

## Cambios del contexto de identidad APLICADOS en producción (2026-11-26)

### usuarios.preferencias_ui (PRP `prp-sistema-temas-ux`, Fase 2) — APLICADA en producción el 2026-11-26
- `preferencias_ui` — `jsonb` NULL, con `CHECK (octet_length(preferencias_ui::text) <= 4096)` (`ck_usuarios_preferencias_ui_tamano`). Claves: `tema`, `tamanoTexto`, `densidad`, `movimiento` (este PRP) e `idioma` (`prp-i18n-web`).
- **No está mapeada en la entidad `UsuarioRadio` a propósito** y NO hay migración EF ni cambio en el snapshot: se lee y escribe con SQL parametrizado (`RepositorioPreferenciasUi`), que tolera que la columna no exista (error `42703`; los entornos sin la columna no rompen el inicio de sesión). En producción la columna se creó por el SQL del runbook el 2026-11-26.
- SQL revisado, comprobación y reversión: `docs/migraciones/postgres-usuarios-preferencias-ui.md`. Aplicada tras `pg_dump`. Sigue fuera de la migración EF de identidad: un entorno nuevo debe aplicar el SQL aparte.

### dispositivos_movil (PRP `prp-movil-control-remoto`, Fase 1) — APLICADA en producción el 2026-11-26
Contexto de Identidad (`ContextoIdentidadRadioAficionado`, PostgreSQL, snake_case). Telefonos autorizados a operar la radio de un usuario.

| Columna | Tipo | Notas |
|---------|------|-------|
| `id` | uuid PK, `DEFAULT gen_random_uuid()` | Identificador del dispositivo |
| `usuario_id` | text NOT NULL, FK a `usuarios("Id")` `ON DELETE CASCADE` | Propietario (indice `ix_dispositivos_movil_usuario_id`) |
| `nombre` | text NOT NULL | 1 a 60 caracteres (**CHECK** `ck_dispositivos_movil_nombre`) |
| `plataforma` | text NOT NULL | `android` o `ios` (**CHECK** `ck_dispositivos_movil_plataforma`) |
| `hash_renovacion` | text NOT NULL, **UNIQUE** (`ux_dispositivos_movil_hash_renovacion`) | SHA-256 (base64) de la credencial de renovacion vigente |
| `hash_renovacion_anterior` | text NULL, indice unico parcial no nulo (`ux_dispositivos_movil_hash_renovacion_anterior`) | Ventana de gracia de 60 s |
| `rotado_en`, `ultimo_uso`, `revocado_en` | timestamptz NULL | Rotacion, ultimo uso y revocacion |
| `creado_en` | timestamptz NOT NULL `DEFAULT NOW()` | Alta |
| `caduca_en` | timestamptz NOT NULL | Ultimo uso + 30 dias, con tope absoluto de 90 desde el alta |
| `version_app` | text NULL | Control de compatibilidad |
| `token_push_cifrado` | text NULL | Identificador push cifrado con Data Protection; nunca en claro ni en registros |
| `primer_uso_avisado` | boolean NOT NULL `DEFAULT false` | Marca "nuevo" en la web hasta que el propietario lo confirma |
| `sello_seguridad` | text NULL | Sello de seguridad de la cuenta al iniciar sesion: si cambia (cambio de contrasena) el dispositivo queda invalidado |

- Migracion EF: `Web/Migrations/20261125112548_AgregarDispositivosMovil.cs` (snapshot actualizado). SQL revisado, comprobacion y reversion: `docs/migraciones/postgres-dispositivos-movil.md` y `.sql`. Aplicada el 2026-11-26 tras `pg_dump` (ADR-012); `/api/movil/*` y la pagina "Mis dispositivos moviles" ya tienen su tabla. Un entorno nuevo debe aplicar el script antes de usar el movil.
- Los tickets de hub (30 s, un solo uso), el registro de revocados y la cache de la ventana de gracia viven solo en memoria.

---

## Migraciones existentes
- `Infraestructura.Sqlite/Migraciones/20260323100132_Inicial.cs` — tablas `Qsos`, `Activaciones` (PascalCase).
- `Infraestructura.Sqlite/Migraciones/20261123222810_AgregarRegistrosConfirmacion.cs` — tabla `RegistrosConfirmacion` (confirmaciones por contacto y servicio).
- `Infraestructura.Sqlite/Migraciones/20261124103436_AgregarInteroperabilidad.cs` — tablas `EntregasQso` y `CamposAdifQsos`; reconstruye `RegistrosConfirmacion` (SQLite no puede cambiar un CHECK) para admitir el servicio `Wavelog` (INSERT desde la tabla vieja, con datos).
- `Infraestructura.Sqlite/Migraciones/20261124103436_AgregarInteroperabilidad.cs` — tablas `EntregasQso` y `CamposAdifQsos`; reconstruye `RegistrosConfirmacion` (SQLite no puede cambiar un CHECK) para admitir el servicio `Wavelog` (INSERT desde la tabla vieja, con datos).
- `Infraestructura.Sqlite/Migraciones/20261125212250_AgregarMemoriasRadio.cs` — tabla `MemoriasRadio` (libreta de memorias de radio; solo SQLite, no entra en Postgres).
- `Web/Migrations/20260517112250_Inicial.cs` — `usuarios`, `hilos_foro`, `respuestas_foro`, `claves_api` (snake_case).
- `Web/Migrations/20261125112548_AgregarDispositivosMovil.cs` — `dispositivos_movil` (APLICADA en produccion el 2026-11-26).
- `Web/Migrations/20261126002958_AgregarEstacionCompartida.cs` — las 6 tablas de la estacion compartida (APLICADA en produccion el 2026-11-26).
- `Infraestructura.Postgres/Migraciones/20261124195536_LineaBaseContextoRadioAficionado.cs` y `20261124195815_FechasATimestamptz.cs` — contexto principal, historial `__ef_historial_radioaficionado` (APLICADAS en produccion el 2026-11-26).
- `usuarios.preferencias_ui` — SQL manual (sin migracion EF), APLICADA el 2026-11-26.

## Pendiente (ver ADR-008 y DEUDA.md)
1. ~~Decidir naming por proveedor (ADR-008)~~ — hecho (Opción A, aplicada 2026-06-13).
2. ~~Migración Postgres del `ContextoRadioAficionado`~~ — línea base y fechas `timestamptz` aplicadas el 2026-11-26.
3. Verificar con un `pg_dump --schema-only` real el esquema resultante (no se pudo desde esta sesión) y regenerar la línea base si el modelo ya cambió (CHECK de `registros_confirmacion.servicio` con `Qrz`, `HamQth`, `Webhook`).
4. Considerar transacciones cruzadas entre los dos contextos para operaciones atómicas.
5. Unificar en una sola migración EF la columna `usuarios.preferencias_ui` (hoy SQL manual).

> Nota: el índice en `hilos_foro.autor_id` **ya existe** (no era deuda — falso positivo de la auditoría).


## Control de radio (PRP `prp-control-rig-hamlib`, Fases 0 a 3): sin cambios de base de datos

Los perfiles de radio se guardan en `perfiles-radio.json` (archivo local del Servicio, `%APPDATA%\RadioAficionado`), igual que otras configuraciones locales: no hay tablas nuevas, ni migraciones de EF, ni cambios en la configuracion Fluent compartida entre SQLite y Postgres (ADR-008). `ContextoRadioAficionado` y `Web/Migrations` no se tocan. Postgres no se toca.

---

## Control de radio (PRP `prp-control-rig-hamlib`, Fases 4 a 6, 2026-11-24)

Sin cambios de base de datos. Los perfiles, el catalogo y los ajustes del radio compartido viven en ficheros JSON locales del Servicio (`perfiles-radio.json`, `catalogo-radios.json`, `ajustes-control-rig.json`), no en `ContextoRadioAficionado` ni en Postgres.


---

## Interoperabilidad del log (PRP `prp-interoperabilidad-log`, 2026-11-24)

Verificado contra `20261124103436_AgregarInteroperabilidad.cs` y el SQL generado (`dotnet ef migrations script`), Art. 15. SQLite escritorio/Servicio: **aplicada por `Database.Migrate()` al arrancar**. Postgres (Web): el modelo compartido incluye las tablas; la Web no ejecuta `Migrate()`; **`entregas_qso` y `campos_adif_qsos` se crearon en produccion el 2026-11-26** con la linea base de `prp-saneamiento-tecnico`. Sin `ToTable(nombre)` (ADR-008): en SQLite el nombre sale del `DbSet`; en Postgres seria `entregas_qso` y `campos_adif_qsos`.

### EntregasQso (DbSet `EntregasQso`)
| Columna | Tipo | Notas |
|---|---|---|
| `Id` | guid, PK | |
| `QsoId` | guid, FK a `Qsos` (ON DELETE CASCADE) | |
| `Destino` | texto(20), **CHECK** `IN ('Wavelog','N1mm','AdifUdp')` | |
| `Estado` | texto(20), **CHECK** `IN ('Pendiente','Enviado','Rechazado','Duplicado')` | |
| `FechaEnvio` | texto ISO "O", nulo | fecha del envio correcto o del rechazo (deuda de fechas, ADR-008) |
| `Motivo` | texto(500), nulo | **CHECK** `Estado <> 'Rechazado' OR Motivo IS NOT NULL` |
| `Intentos` | entero | |
- Indice **unico** `IX_EntregasQso_QsoId_Destino` (idempotencia: un registro por contacto y destino) e indice `IX_EntregasQso_Destino_Estado`.

### CamposAdifQsos (DbSet `CamposAdifQsos`)
| Columna | Tipo | Notas |
|---|---|---|
| `QsoId` | guid, PK y FK a `Qsos` (ON DELETE CASCADE) | |
| `CamposJson` | texto(8192) | objeto JSON con los campos ADIF que la aplicacion no interpreta (SUBMODE, STATE, APP_xxx...) para reexportarlos sin cambios |

### RegistrosConfirmacion (cambio de restriccion)
- `CK_RegistrosConfirmacion_Servicio` pasa a `Servicio IN ('LoTW','EQsl','ClubLog','QslPapel','Wavelog')` porque `ServicioExterno.Wavelog` se anade al final del enum (se usa para `IAlmacenCredenciales`). No se guardan registros de confirmacion de Wavelog: el valor existe solo para esa interfaz. SQLite reconstruye la tabla con `INSERT ... SELECT` dentro de una transaccion (datos conservados; probado con SQLite real en memoria). Reversion: la migracion `Down` deja el CHECK anterior.
- Antes de aplicar en un equipo con datos: copia de seguridad de `radioaficionado.db` (ver `PENDIENTES.md`).

### Configuracion JSON (sin base de datos, Art. 20)
Seccion `Interoperabilidad` de `configuracion.json` (UDP, roster, alertas, presets, mapa, N1MM+, ADIF, carpeta vigilada, ruta del fichero de prefijos). La direccion y la clave de Wavelog van al almacen cifrado, nunca a este fichero. Registro local `adif-importados.json` (huellas SHA-256 de los ficheros ya importados) y carpeta `grabaciones-udp` en `%APPDATA%\RadioAficionado`.


---

## Linea base de migraciones de PostgreSQL y fechas nativas (PRP `prp-saneamiento-tecnico`, Fases 2 y 3, 2026-11-24) — APLICADO EN PRODUCCION el 2026-11-26

Verificado contra el SQL generado por `dotnet ef migrations script --idempotent`; aplicado en produccion el 2026-11-26 (tablas vacias, copia previa en `~/backups`). **No consta una comparacion con una exportacion `--schema-only` previa ni posterior** (Paso 0 de `docs/migraciones/postgres-baseline-ef.md`). ADR-012.

| Migracion (`Infraestructura.Postgres/Migraciones`) | Que hace | Estado |
|---|---|---|
| `20261124195536_LineaBaseContextoRadioAficionado` | Esquema del modelo con las fechas como `text` (igual que produccion): `activaciones`, `qsos` (+ `fk_qsos_activaciones_activacion_id` `ON DELETE SET NULL`), `campos_adif_qsos`, `entregas_qso`, `registros_confirmacion` y sus indices (`ix_*`). **Produccion solo tiene `qsos` y `activaciones`**: el script de registro crea las otras tres (vacias) y anota la migracion como aplicada sin recrear `qsos` ni `activaciones` | **Aplicada** 2026-11-26 |
| `20261124195815_FechasATimestamptz` | `ALTER COLUMN ... TYPE timestamp with time zone USING col::timestamp with time zone` en 8 columnas: `qsos.fecha_hora_inicio`, `fecha_hora_fin`, `fecha_creacion`, `fecha_modificacion` y `activaciones.fecha_inicio`, `fecha_fin`, `fecha_creacion`, `fecha_modificacion`. `Down`: `to_char(col AT TIME ZONE 'UTC', ...)` a texto ISO | **Aplicada** 2026-11-26 |

- Historial de migraciones propio: `__ef_historial_radioaficionado` (el contexto de identidad conserva el suyo).
- La conversion de fechas se aplica en el modelo **solo si el proveedor es Npgsql** (`UsarFechasNativas`); se escribe en UTC (se conserva el instante, no el desfase). SQLite no cambia (`Sqlite_ConservaLasFechasComoTexto`; `has-pending-model-changes` limpio).
- `RegistrosConfirmacion`: la restriccion CHECK de `servicio` NO incluye `RelayWeb` (valor que existe solo para `IAlmacenCredenciales`).
- Scripts: `docs/migraciones/postgres-baseline-ef-registrar.sql` y `postgres-fechas-timestamptz.sql` (con comprobacion de recuento y de fechas minima y maxima antes y despues). La Web sigue SIN llamar a `Migrate()`.
- `usuarios.preferencias_ui` (PRP temas) NO esta en la linea base: es de otro contexto (Identity); se aplico aparte por SQL el 2026-11-26.
- Tras la aplicacion, los tipos de `fecha_*` en produccion son `timestamptz` (antes `text` ISO "O"); la Web nueva y el script se desplegaron en la misma ventana (el desfase horario original no se conserva: se guarda el instante en UTC).

## Seguimiento de satelites (prp-satelites-doppler-rotor, 2026-11-25)

**Sin cambios en la base de datos.** Los ajustes (`seguimiento-satelites.json`), los resumenes de pasos (`pasos-seguidos.json`) y la copia de elementos orbitales (`tle-cache.txt`) son archivos de la carpeta de datos del Servicio, no tablas. Los campos de satelite en el contacto (`SAT_NAME`, `PROP_MODE`) quedan para un PRP futuro porque cambian la configuracion compartida entre SQLite y Postgres (ADR-008).

## PRP ptt-gpio-cm108 (2026-11-25): sin cambios de base de datos

Sin tablas nuevas, sin migraciones y sin tocar `ContextoRadioAficionado`, `Web/Migrations` ni Postgres. El PTT guarda sus datos en archivos JSON locales del Servicio (`%APPDATA%\RadioAficionado` o `ControlRig:CarpetaDatos`): el bloque `Ptt` dentro de cada perfil de `perfiles-radio.json`, el historial `transmisiones.jsonl` (JSON Lines, ultimas 500 visibles, maximo 10 MB) y `bloqueo-ptt.json` (estado del modo bloqueo). Ningun archivo contiene credenciales.

## PRP calidad-decodificadores (2026-11-25): sin cambios de base de datos

Sin tablas nuevas, sin migraciones y sin tocar `ContextoRadioAficionado`, `Web/Migrations` ni Postgres. Todo son ficheros en la carpeta de datos del Servicio (`%APPDATA%\RadioAficionado\calidad` o `ControlRig:CarpetaDatos`): `informes/informe-calidad-*.json` (informes), `historial/AAAA-MM.jsonl.gz` (historial importado de WSJT-X, una linea JSON por mensaje, idempotente), `ajustes.json` (motor por modo, perfil, umbral de sugerencia y carpetas), `casos-dorados.json` y `version-motor-vista.txt`. En el repositorio: `docs/calidad/umbrales-calidad.json` y `docs/calidad/corpus-sintetico/`. Si el historial llega a millones de lineas, pasaria a una tabla con migracion revisada (ADR-008).

## PRP packet-kiss-direwolf (2026-11-25): sin cambios de base de datos

Sin tablas nuevas, sin migraciones y sin tocar `ContextoRadioAficionado`, `Web/Migrations` ni Postgres. La configuracion (`packet.json`), la bandeja de mensajes (`mensajes-aprs.json`, escritura atomica) y el registro de tramas (`packet/tramas.log`, rotativo) son ficheros de la carpeta de datos del Servicio (Art. 20). Se anade `AprsIs` al final de `ServicioExterno` y se EXCLUYE de la restriccion de `RegistrosConfirmacion` (como `RelayWeb`): la restriccion migrada y el snapshot no cambian (prueba `Migraciones_ElSnapshotCoincideConElModeloActual`). Si el volumen de mensajes creciera, se valoraria una tabla en SQLite en otro PRP.


> **SDR avanzado (2026-11-25):** sin cambios de esquema. Memorias, perfiles e invitaciones del SDR viven en JSON locales del Servicio (`memorias-sdr.json`, `sdr-perfiles.json`, `invitaciones-sdr.json` con solo identificadores y caducidad); ver ADR-019.

## Correo de radio (Winlink) — tercer contexto `ContextoCorreoRadio` (prp-winlink, 2026-11-25) — SOLO SQLite, APLICADO por `Database.Migrate()` al arrancar el Servicio

**No es el contexto compartido ni el de identidad:** vive en su propio fichero `%APPDATA%/RadioAficionado/correo/correo.db`, con historial de migraciones propio (`__historial_correo`) y carpeta de migraciones `Infraestructura.Sqlite/MigracionesCorreo/` (`20261125210848_InicialCorreo`, revisada: tablas, indice unico filtrado de `Mid`, tres CHECK y cascada de adjuntos). **No se registra en la Web ni existe en PostgreSQL** (ADR-007, ADR-022). Nombres en PascalCase como en SQLite; sin `ToTable` fijo salvo para declarar los CHECK; fechas como texto ISO "O"; WAL y `synchronous=FULL` por conexion (cortes bruscos sin perdida de lo confirmado). Sin colision con `Qsos`, `Activaciones`, `usuarios`, `hilos_foro`, `respuestas_foro`, `claves_api`.

| Tabla | Columna | Tipo | Notas |
|-------|---------|------|-------|
| MensajesCorreo | Id | guid, PK | Identificador local |
| MensajesCorreo | Mid | texto(12), nulo | Identificador de Winlink; indice unico filtrado `WHERE Mid IS NOT NULL` (deduplicacion) |
| MensajesCorreo | Carpeta | texto(20) | CHECK `Entrada, Salida, Enviados, Borradores, Archivo, Papelera` |
| MensajesCorreo | Estado | texto(20) | CHECK `Borrador, EnCola, Enviando, Enviado, Recibido, Error` |
| MensajesCorreo | Origen, Destinos, Copia, Asunto | texto | En claro (permiten buscar); destinos separados por `;` |
| MensajesCorreo | Cuerpo | blob | AES-GCM por defecto (`Cifrado`), si no UTF-8 en claro |
| MensajesCorreo | Cifrado, Leido | bool | |
| MensajesCorreo | Tamano, NumAdjuntos | entero | Bytes en claro y recuento (para listar sin tocar la otra tabla; **columna anadida respecto al PRP**) |
| MensajesCorreo | Fecha | texto ISO "O" | Indice compuesto `(Carpeta, Fecha)`; indice en `Estado` |
| MensajesCorreo | SesionId | guid, nulo | Sesion que lo entrego o recibio (sin FK: la bitacora se puede purgar) |
| MensajesCorreo | Motivo, OrigenModulo | texto, nulo | Motivo del error; modulo que lo encolo (por ejemplo `emergencias`) (**OrigenModulo anadida respecto al PRP**) |
| AdjuntosCorreo | Id, MensajeId (FK cascada), Nombre, Tamano, Contenido (blob, cifrado igual que el cuerpo), Huella (SHA-256 del claro) | | |
| SesionesCorreo | Id, Inicio, Fin, Transporte (CHECK `Internet, Packet, Ardop`), Destino, Resultado (CHECK `Correcta, Parcial, Fallida`), Enviados, Recibidos, BytesEnviados, BytesRecibidos, Resumen, Causa | | Causa = codigo estable (`credenciales_rechazadas`...), **columna anadida**; indice en `Inicio` |
| PlantillasCorreo | Id, Nombre, Categoria, Asunto, Cuerpo, DeFabrica, Oculta | | Las de fabrica llevan identificadores fijos (se siembran una sola vez) |
| ContactosCorreo | Id, Nombre, Direccion | | Direccion en mayusculas, indice unico |

Ni la contrasena de Winlink ni la huella del ejecutable van en esta base de datos: la contrasena va al almacen cifrado (`credenciales.dat`, `ServicioExterno.Winlink`) y la huella a `correo.json`. La clave maestra del cifrado (`clave-local.bin`) vive junto al buzon, protegida con Data Protection. `ServicioExterno.Winlink` se excluye de la restriccion CHECK de `RegistroConfirmacion` para no cambiar el modelo ya migrado del contexto compartido.

## Herramientas extra (PRP `prp-herramientas-extra`, ADR-021, 2026-11-25)

### MemoriasRadio (SQLite: Servicio, Escritorio y Movil) — NUEVA; NO existe en Postgres
Migracion `Infraestructura.Sqlite/Migraciones/20261125212250_AgregarMemoriasRadio`. El nombre de la tabla deriva del `DbSet MemoriasRadio` (ADR-008: sin `ToTable`). En Postgres la entidad se ignora (`modelBuilder.Ignore<MemoriaRadio>()` cuando el proveedor es Npgsql): la linea base de Postgres NO la incluye y la Web no la usa (hay un test). Un caso a verificar si algun dia se crea en Postgres: mapearia a `memorias_radio` por la convencion snake_case.

| Tabla | Columna | Tipo | Descripcion |
|-------|---------|------|-------------|
| MemoriasRadio | Id | guid (TEXT), PK | Identificador (sin autogeneracion de BD) |
| MemoriasRadio | Grupo | texto max 64, no nulo | Nombre del grupo (por defecto `General`) |
| MemoriasRadio | Nombre | texto max 32, no nulo | Etiqueta (puede ser vacia) |
| MemoriasRadio | FrecuenciaHz | entero largo, `CHECK (FrecuenciaHz > 0)` | Frecuencia de recepcion |
| MemoriasRadio | Duplex | texto max 10, `CHECK (Duplex IN ('Ninguno','Mas','Menos','Split'))` | Tipo de separacion |
| MemoriasRadio | SeparacionHz | entero largo, nulo | Separacion o, en Split, frecuencia de transmision |
| MemoriasRadio | Modo | texto max 12, no nulo | FM, NFM, AM, USB, LSB, CW... en mayusculas |
| MemoriasRadio | TipoTono | texto max 10, `CHECK (TipoTono IN ('Ninguno','Tono','TSQL','DTCS','Cruzado'))` | Tipo de tono |
| MemoriasRadio | TonoRxHz10, TonoTxHz10 | entero, nulos | Tonos en decimas de hercio (885 = 88,5 Hz) |
| MemoriasRadio | CodigoDtcs | entero, nulo | Codigo DTCS (octal) |
| MemoriasRadio | PotenciaVatios | real, nulo | Potencia |
| MemoriasRadio | Orden | entero | Posicion dentro del grupo |
| MemoriasRadio | Notas | texto max 500, nulo | Comentario |
| MemoriasRadio | FechaCreacion | texto ISO "O" (DateTimeOffset con conversion), no nulo | Coherente con el resto del modelo (DEUDA de fechas) |
| MemoriasRadio | (Grupo, Nombre, FrecuenciaHz, Modo) | indice `IX_MemoriasRadio_Grupo_Nombre_FrecuenciaHz_Modo` | Busqueda y deteccion de duplicados (no unico: el usuario puede forzar duplicados) |

Los calculos guardados, las rutas y licencias de SatDump y del simulador NEC y el catalogo de cables del usuario NO estan en la base de datos: son ficheros JSON de la carpeta de datos (`calculos-guardados.json`, `herramientas-extra.json`, `cables-usuario.json`).

## Emergencias (EmComm) — cuarto contexto `ContextoEmergencias` (prp-emergencias, 2026-11-26) — SOLO SQLite, APLICADO por `Database.Migrate()` al arrancar el Servicio

**No es el contexto compartido, el de identidad ni el del buzon de Winlink:** vive en `%APPDATA%/RadioAficionado/emergencias/emergencias.db`, con historial propio (`__historial_emergencias`) y carpeta `Infraestructura.Sqlite/MigracionesEmergencias/` (`20261125224359_InicialEmergencias`). **No se registra en la Web ni existe en PostgreSQL** (ADR-007, ADR-023). PascalCase, fechas como texto ISO "O", WAL y `synchronous=FULL` por conexion. Sin colision de nombres con los demas contextos. El contenido personal va cifrado por defecto con `IProtectorDatosLocales` (proposito `emergencias.contenido`, la misma clave que Winlink).

| Tabla | Columna | Tipo | Notas |
|-------|---------|------|-------|
| FormulariosEmergencia | Id (guid, PK), Codigo (texto 32, indice unico), Definicion (texto JSON validado), DeFabrica (bool), Fuente (texto) | | Los de fabrica se siembran al arrancar (idempotente) |
| SesionesRed | Id (PK), Nombre, Canal, Modo, EstacionControl, Incidente, Inicio, Fin (nulo), Ejercicio | | Indices en `Inicio` e `Incidente`; metadatos en claro |
| CheckInsRed | Id (PK), SesionId (FK cascada), Indicativo (texto 20), Datos (blob), Cifrado, Estado (CHECK `Ok, EnEspera, Prioridad, Otro`), TraeTrafico, Hora, HistorialHoras | | Indice unico `(SesionId, Indicativo)`. **Desviacion del PRP:** nombre, lugar y notas (datos personales) van JSON en `Datos`, cifrado, no como columnas sueltas; `Notas` y `HistorialHoras` anadidas |
| EntradasTrafico | Id (PK), SesionId (FK cascada), Hora, Descripcion (blob cifrado), Cifrado, MensajeId (nulo) | | Indice `(SesionId, Hora)` |
| MensajesEmergencia | Id (PK, deduplicacion), Incidente, Numero, SesionId (FK nula, `SET NULL`), FormularioCodigo, Contenido (blob), Cifrado, Estado, Direccion, Ejercicio, Creado, Actualizado | | CHECK `Estado IN (Borrador, Pendiente, Enviando, Entregado, Fallido, Cancelado, Recibido)` y `Direccion IN (Saliente, Entrante)`; indice unico `(Incidente, Direccion, Numero)`; indices en `Estado` y `Actualizado`. **Anadidas respecto al PRP:** `ConfirmadoPorOperador`, `Canal`, `Leido` |
| EntregasMensaje | Id (PK), MensajeId (FK cascada), Canal, Estado (texto 30), Intentos, FechaIntento, Motivo, Referencia, Orden | | `Orden` creciente reconstruye la historia aunque haya fechas iguales; `Referencia` = identificador del canal (por ejemplo la cola de Winlink); `Motivo` nunca lleva contenido |
| DispositivosAutorizados | Id (PK), Nombre, HuellaPin (blob 32), Sal (blob 16), Iteraciones, Caduca, Revocado, Creado | | Solo la huella PBKDF2-SHA256 con sal por dispositivo, **nunca el PIN** |

Los ajustes (`emergencias.json`: canales activos, retencion, modos, PIN y bloqueo, tema del modo) son un fichero JSON de la carpeta de datos sin PIN ni claves; la clave de cifrado esta en `correo/seguridad/` (compartida con Winlink) y se exporta con frase de paso.

## Estacion compartida (PRP `prp-estacion-compartida-roles`, 2026-11-26) — contexto de identidad (Postgres) — APLICADO EN PRODUCCION el 2026-11-26

Migracion `20261126002958_AgregarEstacionCompartida` (aplicada el 2026-11-26 antes que la linea base del contexto principal); runbook `docs/migraciones/postgres-estacion-compartida.md`. Nombres en snake_case explicitos. `nivel_licencia` NO existe en `usuarios` (ni en la entidad ni en el contexto): el nivel declarado vive en `miembros_estacion.nivel_licencia_declarado` (correccion de la mencion antigua).

| Tabla | Columnas principales | Restricciones |
|---|---|---|
| estaciones_compartidas | id uuid PK, propietario_id text FK `usuarios` (UNICO), habilitada, modo_estricto (true), corte_activo, zona_horaria, max_oyentes_audio, texto_legal_version/aceptado_en, reglas_de_la_casa, retencion_dias, umbral_swr, turno_maximo_segundos, inactividad_maxima_segundos, permite_sin_licencia_comprobada, creada_en | CHECK max_oyentes_audio 0..20 |
| miembros_estacion | id, estacion_id FK, usuario_id FK, indicativo, rol, plantilla_id FK (SET NULL), invitacion_id, estado, limites jsonb, nivel_licencia_declarado, pais_declarado, licencia_caduca_en date, licencia_comprobada_en, texto_legal_version, reglas_aceptadas_en, alta_en, caduca_en, revocado_en | UNICO (estacion_id, usuario_id); CHECK rol, estado y nivel |
| plantillas_rol | id, estacion_id FK, nombre, permisos jsonb, limites jsonb | |
| invitaciones_estacion | id, estacion_id FK, hash_codigo, salt, prefijo(8), rol, plantilla_id, limites jsonb, limites_sdr jsonb, mensaje_bienvenida, usos_maximos, usos_realizados, caduca_en, revocada, creada_en, emergencia, etiqueta | CHECK usos_realizados <= usos_maximos; **nunca el codigo en claro** |
| reservas_estacion | id, estacion_id FK, usuario_id FK, inicio, fin | CHECK fin > inicio |
| registro_actividad_estacion | id, secuencia (UNICA por estacion), estacion_id FK, usuario_id (sin FK: se anonimiza), actor_huella, tipo, fecha, banda, modo, frecuencia_hz, potencia_w, duracion_s, detalle jsonb, hash_previo, hash | CHECK tipo; indices (estacion, fecha) y (usuario, fecha) |

Local en la estacion (JSON, sin base de datos): `estacion-compartida.json` firmado (politica, bloqueos, aprobaciones, corte local), `contadores-estacion.json`, `eventos-estacion-pendientes.jsonl` e `invitaciones-estacion-local.json`. `Qso` no cambia.

## Servicios en linea (prp-servicios-en-linea, 2026-11-26): SIN cambios de base de datos

El PRP preveia la tabla `ReferenciasPremioQso` (sin `ToTable`, ADR-008) y un contexto SQLite de cache; se difirio y hoy todo va en ficheros JSON de la estacion (`%LOCALAPPDATA%/RadioAficionado/servicios-linea/`), sin migracion y sin tocar `Qso` (la entidad solo gana el metodo `CompletarLocalizadorSiVacio`). Contrato que mantendra la futura tabla:

| Dato (hoy JSON) | Campos | Notas |
|-----------------|--------|-------|
| `referencias-premio.json` (futura `ReferenciasPremioQso`) | id, qso_id (FK a qsos, ON DELETE CASCADE), tipo (Iota, ZonaCq, Pota, Sota), valor, origen (Adif, Manual, Consulta) | Una por tipo y contacto (indice unico); formato validado; lo manual no se sobrescribe |
| `cache-indicativos.json` (futura `CacheIndicativos`) | indicativo, fuente (Qrz, HamQth), datos, es_negativo, obtenido_en, caduca_en | Desechable; sin direccion ni correo salvo activacion expresa; nunca viaja a la Web |
| `servicios-en-linea.json` | ajustes por fuente, cadena, caducidades, topes, silencio, limite por hora | Sin secretos (las credenciales van al almacen cifrado: `ServicioExterno.Qrz`, `HamQth`, `Webhook`) |

`dispositivos_movil` (token push) pertenece al PRP movil y no se modifica. Fechas de la cache en ISO "O" (coherente con el resto).

### mensajes_emergencia_movil (ADR-043) — PREPARADA, NO APLICADA en producción

Buzón en tránsito de los mensajes de emergencia que el móvil deja en la Web hasta que la estación de casa del propietario los confirma por el túnel. No es almacén: retención de 14 días (pendientes, pasan a `Descartado`/`caducado`) y 30 (finales, se eliminan). Contenido sin cifrar en reposo (deuda). Hasta aplicar la migración los endpoints dan 503. Solo Postgres, contexto de identidad.

| Columna | Tipo | Notas |
|---|---|---|
| `usuario_id` | text NOT NULL, FK a `usuarios("Id")` `ON DELETE CASCADE` | Parte 1 de la clave primaria `pk_mensajes_emergencia_movil` |
| `id` | uuid NOT NULL | Parte 2 de la clave; lo genera el teléfono (idempotencia por persona) |
| `formulario` | text NOT NULL | 1 a 32 caracteres (**CHECK** `ck_mensajes_emergencia_movil_formulario`) |
| `campos_json` | text NOT NULL | JSON saneado, **CHECK** `octet_length <= 32768` (el contenido va cifrado, ocupa mas que el JSON) |
| `estado` | integer NOT NULL | 0 Recibido, 1 Entregado, 2 Descartado (**CHECK** `estado IN (0, 1, 2)`) |
| `creado_en_cliente` | timestamptz NOT NULL | Fecha declarada por el teléfono, acotada a -30 días/+5 min |
| `recibido_en` | timestamptz NOT NULL DEFAULT NOW() | |
| `actualizado_en` | timestamptz NOT NULL DEFAULT NOW() | |
| `entregado_en` | timestamptz | Acuse de la estación |
| `motivo_descarte` | text | Código estable (sin contenido) |
| `intentos` | integer NOT NULL DEFAULT 0 | Envíos por el túnel |

Índice `ix_mensajes_emergencia_movil_usuario_estado (usuario_id, estado, recibido_en)`.
