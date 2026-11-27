# PENDIENTES-RESUMEN — Lo que Felipe debe confirmar o corregir

> Resumen deduplicado de `PENDIENTES.md` (773 lineas). `Lnnn` = numero de linea en `PENDIENTES.md`. Marca `[x]` al confirmar; si algo no es cierto, escribe la correccion al lado y se reabre como tarea (Regla 4).
> Contexto leido: `DEUDA.md` (🔴/🟠), `docs/prp/ROADMAP.md`, `CLAUDE.md`. `[revisar]` = dato ambiguo o no verificado contra su fichero fuente.
> **Actualizado el 2026-11-27.** Se aplicaron en produccion las migraciones Postgres (2026-11-26) y se desplego la Web (2026-11-27, https://ham.felcos.es); lo cerrado esta marcado con `[HECHO 2026-11-2x]` y en la seccion 1.3. Sigue sin commit, push ni PR (Regla 4). Lo marcado "no verificado" no se pudo comprobar desde la sesion de documentacion.

---

## 0. Lectura rapida: que hacer el primer dia

1. **[HECHO 2026-11-26 y 2026-11-27]** Migraciones Postgres aplicadas (2026-11-26, tras `pg_dump`) y Web desplegada (2026-11-27). Falta la comprobacion posterior: CSP con nonce, mapas bajo la CSP, `X-Forwarded-For` de nginx y SMTP (seccion 1.3). El Servicio local no se despliega: lo instala el usuario (contrato remoto cambiado, L350).
2. **Copia de seguridad** de `radioaficionado.db` (Servicio y Escritorio) ANTES de arrancar cualquier build nuevo: `Database.Migrate()` aplica 3+ migraciones solas, una reconstruye `RegistrosConfirmacion` (L17, L306, L564).
3. **`pg_dump` de produccion** y comparar `pg_dump --schema-only` con la linea base EF (nunca se comparo, L83, L166). Es el paso que condiciona todo lo demas de Postgres.
4. **Tests: verificado 2026-11-26, los 11 proyectos pasan** (0 fallos; Infraestructura y Hardware corren en serie, Infraestructura tarda ~5,5 min). Los rojos citados en L602 y L742 ya estan arreglados. Antes de commitear vuelve a ejecutar `dotnet test` completo: el hook `puerta_git` lo exige.
5. **Borra a mano** `.snapshots_tmp_baseline.sql` (existe, verificado) y decide `git rm --cached logs/*.log` (los 2 logs estan versionados, verificado). Excluye `publish-*` del commit (7 carpetas existen, no estan en `.gitignore`).
6. **Hamlib para distribuir:** rellenar `empaquetado/hamlib/hamlib-manifiesto.json` y el contacto en `NOTICES.md` (placeholder verificado en linea 65). Solo si vas a distribuir binarios.
7. **Con tu radio real (carga artificial, nunca antena):** "Probar CAT" y "Probar PTT" (L23, L228-229, L750-751). Es el riesgo operativo mas alto (PTT atascado).
8. **Con tu cuenta LoTW:** 1 contacto de prueba con TQSL; los flags y la ruta de subida se escribieron de memoria (L12-13).
9. **Abre la app una vez en cada tema** (10 temas): ninguna pantalla se ha visto nunca en navegador ni Avalonia (sin capturas por regla). Saldra el recorrido inicial al primer arranque (L701).
10. **Revisa los textos legales y tablas de potencia** antes de activar transmision, digipeater, iGate o compartir la estacion (seccion 2). Lo demas se confirma a tu ritmo.

---

## 1. BLOQUEANTES antes de usar o desplegar

### 1.1 Orden recomendado (todo solo con tu orden)

| Orden | Accion | Riesgo | Refs |
|---|---|---|---|
| 1 | Copia de `radioaficionado.db` (Servicio y Escritorio; ademas existe una `radioaficionado.db` de desarrollo en la raiz tocada una vez, L607) | Bajo si hay copia; las migraciones SQLite son automaticas | L17, L306, L564, L607 |
| 2 | Ejecutar `dotnet test` completo (en 2026-11-26 estaba todo verde; repetirlo justo antes de commitear) | El hook bloquea commit/push si falla | L602, L742 |
| 3 | `git rm --cached logs/*.log` + entrada en `.gitignore`; borrar `.snapshots_tmp_baseline.sql`; excluir `publish-*` | Bajo | L107-108, L168, L310 |
| 4 | `git commit` (por PRP o uno solo [revisar: ningun commit intermedio existe]) y `git push` / PR | Medio: ~30 PRP en un arbol; commits grandes | L71, L353 y cierre de cada PRP |
| 5 | Rotar contrasena Postgres dev (`postgres/postgres` sigue en el historial de git) y activar secret scanning remoto | Medio | L86 |
| 6 | `docker build .` para validar digests de `sdk:10.0` y `aspnet:10.0` | Bajo | L87, L167 |
| 7 | **[HECHO 2026-11-26]** **Postgres produccion, paso 0:** `pg_dump` completo + recuentos + comparar `esquema_real.sql` con la linea base | **Alto**: sin comparar no se sabe si hay diferencias de tipo/nulabilidad | L83, L166 |
| 8 | **[HECHO 2026-11-26]** **Regenerar y revisar la linea base EF** (el modelo tiene cambios de otros PRP: CHECK con `Qrz`, `HamQth`, `Webhook`...) y aplicar `postgres-baseline-ef.md` + `-registrar.sql` (crea `registros_confirmacion`, `entregas_qso`, `campos_adif_qsos`) | **Alto** | L83, L685, DEUDA L49/L472 |
| 9 | **[HECHO 2026-11-26]** `usuarios.preferencias_ui` (`postgres-usuarios-preferencias-ui.md`) | Bajo (tabla con datos, columna nueva) | L74, L138, L323 |
| 10 | **[HECHO 2026-11-26]** `timestamptz` de 8 fechas (`postgres-fechas-timestamptz.md`): **Web nueva y script en la MISMA ventana**; se pierde el desfase horario original | **Alto** (irreversible en la practica) | L84, L201 |
| 11 | **[HECHO 2026-11-26]** `dispositivos_movil` (`.sql`): leer "Antes de aplicar"; si no hay `__EFMigrationsHistory`, quitar el `INSERT` | Medio | L383 |
| 12 | **[HECHO 2026-11-26]** `AgregarEstacionCompartida` (`postgres-estacion-compartida.md`) | Medio | L127, L629 |
| 13 | Accion en servidor: `DataProtection__RutaClaves=/var/lib/radioaficionado/dp-keys` (700) en `radioaficionado.service`; **invalida todas las sesiones/cookies** la primera vez | Medio | L384, L162 |
| 14 | Comprobar logs del proxy inverso (ticket `?ticket=` en `access_log`, reenvio de WebSockets) | Bajo | L385, L200 |
| 15 | **[HECHO 2026-11-27, solo la Web; el Servicio es local]** Desplegar Web + Servicio juntos a `ham.felcos.es` (publish linux-arm64 self-contained, NUNCA sobreescribir `appsettings.Production.json`) | **Alto** | L350, L484, L564 |
| 16 | Post-despliegue: probar frecuencia/modo/PTT desde `/ControlRemoto` (se corrigio un error latente de contrato, probablemente no funcionaba) | Medio | L247 |
| 17 | Vaciar `Remoto:ClaveApi` de tu `appsettings.json` tras comprobar que la app de casa conecta; si salio de tu equipo, generar otra y desactivar la vieja | Medio | L85, L169 |

`[HECHO]` Orden realmente aplicado el 2026-11-26: `dispositivos_movil`, estacion compartida, linea base EF (registrar), fechas a `timestamptz`, `usuarios.preferencias_ui` (copia previa `~/backups/radioaficionado_db_20261126_1841.dump`; tablas vacias; se corrigio `postgres-baseline-ef-registrar.sql`; se concedio `SELECT,INSERT,UPDATE,DELETE` sobre todas las tablas a `radioaficionado_app`). `[revisar]` (historico) El orden 8 -> 9 -> 10 -> 11 -> 12 lo deduzco de dependencias citadas (interop L307 "tras la baseline"; movil L383 depende de `__EFMigrationsHistory`); los `.md` de cada runbook no los he abierto. Las migraciones de confirmaciones-web (`postgres-confirmaciones-web.md`, L685) y las de interop/PTT/servicios en linea (`entregas_qso`, `campos_adif_qsos`, `dispositivos_push`, `ReferenciasPremioQso`, L127, L133, L307) pueden depender de la linea base: confirmar en cada runbook.

### 1.2 Otras acciones diferidas

| # | Accion | Cuando | Riesgo | Refs |
|---|---|---|---|---|
| [ ] 1 | Rellenar `hamlib-manifiesto.json` (version + SHA-256 de cada archivo, comparar con huellas oficiales; `dotnet run --project src/RadioAficionado.Herramientas.Hamlib -- --directorio <carpeta> --mostrar-hashes`). Sin esto el publish con `-p:HamlibDir` FALLA | Antes de empaquetar | Bajo; sin hashes no se distribuye Hamlib | L261, L24, L263 |
| [ ] 2 | Verificar que el zip oficial de Hamlib trae `rotctld.exe` (la copia de WSJT-X solo trae `rigctld-wsjtx.exe`) y declarar TODAS las DLL | Antes de empaquetar | Medio: doppler/rotor depende de ello | L262-263, L334 |
| [ ] 3 | Poner el contacto de la oferta de codigo fuente en `NOTICES.md` (linea 65) + revision legal GPL-2.0/LGPL-2.1 | Antes de distribuir | Legal | L264 |
| [ ] 4 | Generar par ECDSA del actualizador, guardar la privada fuera del repo, publicar `estable.json`. NO usar `Aplicar` en instalacion real (el Lanzador no lee `actual.json`) | Cuando quieras actualizador | Medio | L719-720, L202 |
| [ ] 5 | Cuentas Firebase (FCM) y Apple Developer (APNs) para push real; hasta entonces las alertas "Movil" no llegan a ningun telefono | Cuando las tengas | Producto | L132, L400, L647 |
| [ ] 6 | Comprobar primera ejecucion de Dependabot y de la puerta de vulnerabilidades en CI; resultado de las 4 pruebas contra PostgreSQL real (incluye 100 000 contactos < 100 ms) | Al subir el repo | Bajo | L88, L101 |
| [ ] 7 | Comprobar que `idiomaInterfaz` en tu `configuracion.json` real sigue en `es` (pruebas anteriores pudieron dejarlo en `en`) | Dia 1 | Bajo | L377 |
| [ ] 8 | Si usas el Escritorio antiguo: indicar `ControlRig:RutaConfiguracionEscritorio` ANTES del primer arranque con perfiles (si no, el perfil no migra) | Dia 1 | Medio | L221 |
| [x] 9 | **[HECHO 2026-11-27]** Actualizar estado en `docs/prp/ROADMAP.md` (varios PRP quedaron "Redactado" en la fila aunque estan construidos: i18n, PTT, satelites, estacion compartida) | Al cerrar | Bajo | L257, L309, L326, L351, L375 |
| [ ] 10 | Copias previas faltantes (`.snapshots/`): no se hicieron para herramientas-extra ni demo; i18n y PTT se tomaron a mitad (no son el estado inicial) | Si las quieres | Bajo | L327, L376, L565, L606 |

### 1.3 Pendiente nuevo tras el 2026-11-27 (lo que ha aparecido al cerrar lo anterior)

| # | Accion | Que comprobar o hacer | Si no |
|---|---|---|---|
| [ ] 1 | **Revision visual** de todas las pantallas de Web, Servicio, Escritorio y Movil (marca ETER, pulido, panadapter, pagina de invitado, paneles nuevos) en los 11 temas, en movil y a 200 % de texto | Nada se ha visto nunca en navegador ni Avalonia (sin capturas por regla); `PENDIENTES.md` ("Pulido de paginas", "Migracion visual", "SDR") | Ajustar tokens en `paginas.css`, `diseno.css`, `sdrPanadapter.css`, `sdrInvitado.css` |
| [ ] 2 | **SMTP real** en el servidor: `Email:Smtp:Host/Puerto/Usuario/Remitente`, contrasena solo por `Email__Smtp__Contrasena`, `Email:UrlBase=https://ham.felcos.es` (sin tocar `appsettings.Production.json` desde codigo) | Pedir "Olvide mi contrasena" y recibir el correo; sin SMTP el enlace queda en `journalctl -u radioaficionado` | Dejar el respaldo de registro o configurar otro proveedor |
| [ ] 3 | **Clave publica del actualizador** (`ClavesPublicasActualizacion.Incrustadas` esta VACIA): generar el par ECDSA P-256, guardar la privada fuera del repo y pegar la SPKI base64 publica | Sin ella el actualizador solo funciona con la clave adicional puesta a mano en `plataforma.json` | Dejarlo desactivado (comportamiento seguro) |
| [ ] 4 | **`Sitio:Propietarios`** en `appsettings.Production.json` del servidor (lista de indicativos o Id) | Sin ella nadie puede crear, sincronizar ni borrar QSO por la API (ADR-041); probar `POST /api/qsos` con tu cookie o clave de API. El cliente de sincronizacion del Servicio usa `Bearer`, no `X-Api-Key` (DEUDA) | Ajustar la politica o el cliente |
| [ ] 5 | **Textos legales y de privacidad**: avisos por pais (aviso generico por region ITU), novedades (`Acerca_Nov*`) y privacidad (`Pul_Privacidad_*`) de la Web, cookies, retencion | Revisar redaccion, fechas y alcance antes de publicar o activar transmision, digipeater, iGate o compartir estacion/SDR | Corregir los recursos `.resx` |
| [ ] 6 | **Comprobaciones tras el despliegue del 2026-11-27**: cabecera `Content-Security-Policy` con nonce, ningun "Refused to execute inline script", mapas de OpenStreetMap bajo la CSP y que nginx envie `X-Forwarded-For` desde 127.0.0.1 (si no, anadir su IP a `Proxy:Confiables`) | Ver la consola del navegador en cada pantalla y la IP real en el registro | `CabecerasSeguridadMiddleware.OrigenesImagen`, `Proxy:Confiables` |
| [ ] 7 | **Esquema real de produccion**: `pg_dump --schema-only` tras las migraciones y comparar con `SCHEMA.md`; comprobar que `registros_confirmacion` lleva el CHECK de servicio con `Qrz`, `HamQth` y `Webhook` (la linea base se genero antes) | No se pudo verificar desde la sesion de documentacion | Migracion nueva que amplie el CHECK |
| [ ] 8 | **Anillo de Data Protection** de la Web (`DataProtection__RutaClaves`, modo 700) y `Remoto:ClaveApi`: no consta si se hizo | Sin anillo persistente cada reinicio cierra las sesiones y los tokens del movil | Aplicar el bloqueante 13 de la tabla 1.1 |
| [ ] 9 | **Pagina 404 con marca** sin ruta (`Views/Shared/NoEncontrado.cshtml`): falta `Inicio/NoEncontrado` y `UseStatusCodePagesWithReExecute` | Pedir una URL inexistente | Anadir accion y middleware (C#, fuera de este alcance) |
| [ ] 10 | **Catalogo DXCC (ADIF 3.1.4)** contrastar una muestra con arrl.org (Suiza 287, Suecia 284, Croacia 497, Kuwait 348, Kirguistan 135, Panama 88); ingles pulido revisado por un nativo | `PENDIENTES.md` ("catalogo DXCC", "i18n") | Corregir `CatalogoDxcc.cs` o los `.resx` |
| [ ] 11 | **Servicio como servicio de Windows** con la ACL de `ArchivoSecreto` (usuario distinto de quien creo los ficheros) | Arrancar como servicio | Ejecutarlo con el mismo usuario |
| [ ] 12 | Cabeceras de `docs/migraciones/*.md` siguen diciendo "NO APLICADO" | Actualizarlas (el registro de lo aplicado esta en `SCHEMA.md`) | — |
| [ ] 13 | Incidencia ajena abierta: `CalculadorasWebTests.Scripts_DeLaWebSonIgualesALosDelServicioLocal` exige copiar `herramientasExtra.css` del Servicio a `Web/wwwroot/css/` | Ejecutar `Web.Tests` (la cifra de 865 de la ultima ejecucion no se verifico desde esta sesion) | Copiar el fichero |
| [ ] 14 | **Commit, push y PR** de `feature/plataforma-completa`; excluir `publish-*`, `.snapshots_tmp_baseline.sql` y los `logs/*.log` versionados | Orden del usuario tras revisar `PENDIENTES.md` | — |

---

## 2. SEGURIDAD y LEGAL

### 2.1 Legal, licencia de radioaficionado y transmision

| # | Supuesto / riesgo | Que hacer | Refs |
|---|---|---|---|
| [ ] 1 | **Avisos legales por pais**: el aviso es generico por region ITU (1/2/3), sin norma por pais. No conoce la normativa de Espana (Secretaria de Estado de Telecomunicaciones) | Revision humana del texto ANTES de publicar o activar digipeater, iGate o compartir SDR/estacion | L158, L190, L450, L486, L623 |
| [ ] 2 | **Tabla de potencia maxima por clase de licencia** (50/100/1000 W) y **tabla de bandas VHF/UHF/SHF** (`BandasAficionSdr`, aproximada): provisionales, sin verificar | Contrastar con tu norma y la de tus invitados | L125, L486, L622 |
| [ ] 3 | **Licencia del invitado**: la declara el invitado y la confirma el propietario; el producto NO la verifica | Decidir si basta; revision legal del flujo | L124 |
| [ ] 4 | Transmision, baliza, digipeater e iGate **desactivados por defecto**; `Probar PTT` y `Probar CAT/PTT` SI transmiten (max 2 s) | Solo con carga artificial; comprobar normativa antes de activar | L158, L251, L450 |
| [ ] 5 | Reply/FreeText con envio se atienden desde el propio equipo por defecto (`PermitirOrdenesTransmisionLocales`) | Decidir si prefieres confirmacion en pantalla | L294 |
| [ ] 6 | PTT: si falla la liberacion de seguridad al arrancar, TODO el PTT queda bloqueado (423) hasta "Confirmar y permitir transmitir"; deteccion de PTT pegado APAGADA por defecto | Confirmar que es lo que quieres | L366-367 |
| [ ] 7 | **Parpadeo de TX al abrir puerto serie** (DTR/RTS) en la comprobacion de "puerto libre"; `RtsEnable=true` por defecto heredado | Probar con carga artificial al activar un perfil | L197, L226 |
| [ ] 8 | Rotor: no se sabe si termina el ultimo movimiento si el proceso muere a la fuerza | Probar con limites estrechos y mano en el interruptor | L335 |
| [ ] 9 | Licencias de programas de terceros: WSJT-X (`jt9`, `wsprd`: GPL-3.0, solo proceso aparte, hay test que falla si se empaquetan), SatDump (GPL-3.0 supuesto), NEC (supuesto dominio publico), Hamlib (GPL-2/LGPL-2.1), formularios ICS (supuesto dominio publico) | Leer licencia de la version real que instales | L157, L178, L264, L421, L548 |
| [ ] 10 | Dependencias nuevas con licencia/CVE por verificar (Art. 22): HidSharp 2.6.4, System.Device.Gpio 4.2.0, SystemEvents, biblioteca QR propia, Opus (no evaluado) | `dotnet list package --vulnerable --include-transitive` | L15, L191, L198, L210, L374, L616 |
| [ ] 11 | Datos que viajan a la Web: estado de confirmaciones (incluye texto de rechazo de LoTW/eQSL, max 500 chars, supuesto no sensible) | Confirmar o quitar el motivo del contrato | L687 |

### 2.2 Cuentas, credenciales y claves

| # | Supuesto / riesgo | Que hacer | Refs |
|---|---|---|---|
| [ ] 1 | `Remoto:ClaveApi` sigue **en claro** en tu `appsettings.json` (ya copiada al almacen cifrado) | Vaciarla tras comprobar; rotar si salio del equipo | L85, L169 |
| [ ] 2 | Contrasena Postgres dev en el historial de git | Rotar; secret scanning | L86 |
| [ ] 3 | Certificado LoTW **sin contrasena** (si TQSL la pide, el firmador espera 120 s y no envia) | Firmar 1 contacto de prueba | L14 |
| [ ] 4 | Contrasenas LoTW/eQSL/Club Log: solo en almacen protegido; nada en claro | Comprobar con el panel de confirmaciones | L16 |
| [ ] 5 | Clave de invitaciones SDR `invitaciones-sdr.clave` (32 bytes, sin cifrar pero **desde 2026-11-27 con permisos solo del usuario**, `ArchivoSecreto`, ADR-042); borrarla invalida invitaciones | Decidir si ademas DPAPI/`IDataProtector` | L491 |
| [ ] 6 | Buzon Winlink/emergencias cifrado AES-GCM con clave local compartida; si pierdes la clave y no la exportaste, es irrecuperable. En Linux/macOS la clave queda en anillo con permisos del propietario (sin DPAPI) | Exportar la clave (frase de paso >= 8) y guardarla fuera del equipo | L521, L525, L586 |
| [ ] 7 | Credencial local **obligatoria** para clientes no-navegador (`exigir` por defecto): `curl localhost:5200/api/logbook` da 401. Navegadores sin `Sec-Fetch-Site` pasan solo con `Origin` | Comprobar navegador y WebView2 del Lanzador; si falla, `Modo=avisar` | L714-715 |
| [ ] 8 | Token de sesion local en `meta` + `ProteccionLocalMiddleware` (rechaza Host/Origin ajenos): no protege frente a un programa hostil ya en el equipo; un nombre de equipo en red local seria rechazado | Probar `localhost`, `127.0.0.1`, Lanzador y Escritorio; si falla, `Seguridad:HostsPermitidos` | L245, L267 |
| [ ] 9 | Acceso a emergencias con PIN desde red local: Kestrel debe escuchar en red; PIN >= 6 digitos, 12 h, bloqueo a 5 fallos; el menu, radio y buzon dan 403 | Simulacro con tablet | L184, L576 |
| [ ] 10 | Proxy de radio compartido (puerto 4533, desactivado por defecto); webhooks solo a IP privadas con firma HMAC | Comprobar uso real | L246, L722 |
| [ ] 11 | Anillo de Data Protection no persistente en produccion -> cada reinicio cierra la sesion de todos los telefonos; al persistirlo se cierran todas una vez | Ver bloqueante 13 | L162, L384 |
| [x] 12 | **[HECHO 2026-11-26]** Auditoria de seguridad completa ejecutada (`docs/auditoria/seguridad-2026-11-26.md`: 1 CRITICAL, 5 HIGH, 14 MEDIUM, 14 LOW); C1, H1 a H5 y los MEDIUM estan corregidos (algunos parcialmente, ver `DEUDA.md`); LOW sin tratar. Antes: `/project:seguridad` completo **NO ejecutado** (solo revision dirigida de Fase 4 y pruebas de seguridad escritas) | Ejecutarlo antes de desplegar; hallazgos en `DEUDA.md` "Revision de seguridad de la Fase 4" | L249, L269, L494 |
| [ ] 13 | Ampliar limites de alguien ya aprobado SI se aplica sin reaprobar (DEUDA 🟠): una Web comprometida podria subirlos hasta lo que permita su licencia declarada | Decidir si firmar tambien los limites | DEUDA L432 |

### 2.3 RGPD y privacidad

| # | Supuesto | Que hacer | Refs |
|---|---|---|---|
| [ ] 1 | Cookie `.AspNetCore.Culture` marcada esencial (sin aviso de consentimiento) y cookie `ra_tema` legible por JS (solo un identificador de tema) | Revisar con el aviso de cookies por pais (ROADMAP compliance) | L54, L319 |
| [ ] 2 | Telemetria: **desactivada y sin destino**; si la activas se ve el contenido exacto antes de enviar | Decidir destino propio HTTPS | L721 |
| [ ] 3 | Informes de fallo y actualizador alojados en la Web publica (diferido) | Decidir hosting y custodia de la clave de firma | L148, L202 |
| [ ] 4 | Retencion: emergencias 90 d (aviso), estacion compartida 365 d; indicativo y nombre de la demo (audio sin anonimizar por defecto, lleva el indicativo) | Confirmar plazos | L184, L211, L622 |
| [ ] 5 | Calculadoras de la Web abiertas a cualquier visitante sin sesion (con limitador de peticiones) | Confirmar o proteger con `[Authorize]` | L557 |
| [ ] 6 | `QRZ/HamQTH`: terminos de uso (cupo, cache, redistribucion) sin verificar; todo arranca desactivado | Leer terminos antes de activar | L639 |
| [ ] 7 | Emergencias retiene el estado de tareas de fondo; modo emergencia **pausa** DX Cluster, relay y automatizacion de confirmaciones | Probar activar/desactivar con relay conectado | L585 |

---

## 3. VERIFICACION CON HARDWARE O CUENTAS REALES

Leyenda: ★ = uno de los 15 supuestos mas probables de estar equivocados (escritos de memoria: formatos, protocolos, CLI). Dentro de cada grupo, ordenado de mayor a menor (riesgo x probabilidad).

### 3.1 Radio + Hamlib/rigctld (+ PTT)

| # | ★ | Que se asumio | Comprobar (<10 min) | Si no es cierto | Refs |
|---|---|---|---|---|---|
| [ ] 1 | | **Ningun PTT probado con hardware** (CAT, DTR/RTS, split, transverter, latencia). Limite 180 s, soltado < 2 s por latido | `ProbarPtt` con carga artificial; web: mantener PTT y cerrar pestana, medir | Ajustar perfil o `OpcionesCoordinadorPtt`; **prioridad maxima** si no libera | L229, L242, L251, L360, L751 |
| [ ] 2 | | Valores derivados de Hamlib (baudios = maximo del rango, 2 bits de parada, control de flujo hardware) y `Probar CAT` | Conectar la radio, `Probar CAT` | `DerivadorValoresPerfil.ExcepcionesPorModelo` | L23, L228 |
| [ ] 3 | | Verificacion al activar perfil Hamlib (4 s) tolera radios lentas (FT-891: 3 reintentos de 2 s) | Activar perfil con radio lenta | Subir `tiempoVerificacion` | L224 |
| [ ] 4 | | Equivalencias aproximadas FT-1200/3000/5000, FT-991A, Flex 6xxx; IC-7400 y TH-D75 no existen en Hamlib 4.6.1 | Con tus radios | `EquivalenciasModeloRadio` | L219 |
| [ ] 5 | | Perfil migrado conserva CAT nativo ("Modo respaldo"); orden heredada `ConectarRig` crea perfil "Conexion rapida" | Conectar desde la pantalla de operacion | Cambiar `MigradorConfiguracionRig` | L220, L223 |
| [ ] 6 | | `ClienteCatSerial` con flujo CTS/RTS (solo DTR fijado) sin radio real; split del radio usa secuencia VFO que puede molestar | Perfil CAT nativo con flujo hardware; split con tu radio | Usar split simulado | L225, L230 |
| [ ] 7 | | Control remoto desde la Web con latidos 500 ms y la clave de API del propietario | Tras desplegar: frecuencia, modo y PTT desde `/ControlRemoto` | Ajustar latido/limite | L243-244, L247 |
| [ ] 8 | | Proxy `NET rigctl` 127.0.0.1:4533 con `\dump_state` fijo funciona con WSJT-X, fldigi, JS8Call | Activar "compartir radio", elegir NET rigctl en WSJT-X, `Test CAT` | Ajustar modelo declarado (2 por 1) / `RespuestasHamlibEstaticas` | L246, L681 |
| [ ] 9 | | Hamlib 4.6.1 de WSJT-X como localizador alternativo; las 7 pruebas `Category=Hamlib` pasan "en verde" sin comprobar nada si falta Hamlib | Ver que no cuentan como verificacion | Instalar Hamlib o `RADIOAFICIONADO_HAMLIB_DIR` | L217-218 |
| [ ] 10 | | **PTT por CM108 (GPIO3 = 0x04, informe `00 00 <datos> <dir> 00`)**; clones con otro mapeo | `Actualizar dispositivos`, prueba en seco con LED, luego carga | Anotar `idVendor:idProduct` | L358 |
| [ ] 11 |  | CM108: `HidSharp` 2.6.4 escribe el informe tal cual en Windows | Idem fila 10 | Idem | L164, L358 |
| [ ] 12 | | GPIO Raspberry (libgpiod, numeracion BCM, pin flotante al cerrar -> resistencia a masa) | Prueba en seco, cerrar la app mirando el LED | Indicar distro/version libgpiod | L359 |
| [ ] 13 | | Reglas `udev`, grupo `gpio`, permiso de macOS, tabla de interfaces (DMK, SignaLink, Digirig...) escritos de memoria | Seguir `docs/guias/ptt-montaje-y-permisos.md` | Corregir textos `Rig_Ptt_Guia_*` | L361, L363 |
| [ ] 14 | | Suspension del equipo con PTT activo (Windows `PowerModeChanged`) | Transmitir con carga y suspender | Revisar `transmisiones.jsonl` | L362 |
| [ ] 15 | | Satelites: Doppler real, rotor, catalogo | Ver 3.6 filas 15-16 | | L333 |
| [ ] 16 | | Demo: entrar en demo suelta radio y audio; al salir queda desconectada | Con radio conectada, iniciar/salir de demo | Indicar que sigue activo | L591-593 |
| [ ] 17 | | Hardware de pruebas: no hay `rigctld`, `adb`, `rtl_test` ni `SoapySDRUtil` en el PATH; `ra-pruebas entorno` | Ejecutar tras instalarlos | | L165 |
| [ ] 18 | | Suite `HW-*`: **todas NO PROBADAS** (`HW-ENT-*`, `HW-RIG-01..10`, `HW-PTT-01..07`; solo con carga artificial, `RA_HW_PERMITIR_TX=SI` + `--transmitir`) | `docs/guias/radio-real.md` y `ra-pruebas anadir-pendientes` | Informe a reabrir | L750-751, L758 |

### 3.2 TNC / Direwolf / Pat / Winlink / ARDOP

| # | ★ | Que se asumio | Comprobar | Si no | Refs |
|---|---|---|---|---|---|
| [ ] 1 | ★ | **Pat**: `pat --config <json> --mbox <carpeta> connect telnet|ax25:///X|ardop:///X`, carpeta `mbox/INDICATIVO/{in,out,sent,archive}`, `mycall`, `secure_login_password`, textos de error ("authentication failed"...) — sin Pat instalado | Instalar Pat, ruta en Winlink > Ajustes, `Probar`, sesion por Internet con 1 mensaje a ti | Ajustar `PasarelaPat` | L156, L512 |
| [ ] 2 | ★ | **Formato B2F**: cabeceras `Mid`, `Date yyyy/MM/dd HH:mm`, `File: tamano nombre`, CRLF, ISO-8859-1, `Mid` de 12 chars | `Exportar (Winlink)` y abrir en Winlink Express/Pat; importar un `.b2f` real | `CodecMensajeB2f` | L513 |
| [ ] 3 | ★ | **Direwolf** gestionado: `-c <fichero> -t 0`, claves `ADEVICE`, `ACHANNELS 1`, `MODEM 1200`, `KISSPORT 8001`, `AGWPORT 8000`, `PTT COMx RTS`/`PTT RIG 2 host:puerto` | Ruta de `direwolf.exe`, "Iniciar Direwolf": debe escuchar en 8001 y 8000 | `GeneradorConfiguracionDirewolf` | L155, L441 |
| [ ] 4 | ★ | **AGW `K`**: primer byte de datos = puerto KISS (se envia 0, se ignora al recibir) | AGW a Direwolf, recibir y transmitir baliza con dummy load | `ClienteAgw.EscribirAsync/ProcesarTrama` | L440 |
| [ ] 5 | | KISS TCP/serie y AGW con TNC real (solo simulado); 144,800 / 144,390 MHz | Pantalla "Packet y APRS" > Probar: "[OK] Conectado" | Causa en pantalla | L155, L439 |
| [ ] 6 | | PTT doble (app + Direwolf) y audio exclusivo (Direwolf/WSJT-X/app no comparten tarjeta) | Baliza con carga ficticia | Dejar UN solo gobernante del PTT | L442-443 |
| [ ] 7 | | iGate APRS-IS: `user INDICATIVO-10 pass CODIGO vers RadioAficionado 1.0 filter m/50`, `qAR`, formato de terceros | Codigo APRS-IS, iGate solo RF->Internet, buscar en aprs.fi | "El servidor rechazo..." | L445 |
| [ ] 8 | | Mic-E / meteo / telemetria solo con 60 tramas redactadas a mano | Comparar 10 estaciones con aprs.fi | `InterpreteAprs` | L444 |
| [ ] 9 | | ARDOP puerto 8515; sesion de packet + reserva de TX con TNC conectado; Pat abre su propia conexion mientras la app mantiene la suya | Arrancar modem; sesion de prueba | Liberar enlace propio / otro puerto | L514-515 |
| [ ] 10 | | PTT en sesiones de radio lo gobierna Pat (no `ICoordinadorPtt`): se suelta al terminar/cancelar | Radio de prueba con carga | Anadir corte de seguridad | L516 |
| [ ] 11 | | Cerrar la app a mitad de sesion no deja procesos huerfanos | Administrador de tareas | Objeto de trabajo de Windows (DEUDA 🟠) | L517 |
| [ ] 12 | | Limites Winlink (aviso 10 KB, maximo 120 KB, sesion 30 min) | Documentacion actual de Winlink | Valores de `ConfiguracionCorreo` | L183, L518 |
| [ ] 13 | | Emergencias por Winlink real (`IEncoladorCorreo`) y por APRS real (67 chars, acuse) | Ejercicio con Pat/TNC y carga | Ver estado | L581-582 |
| [ ] 14 | | `HW-TNC-01/02` (solo conecta y escucha 2 s, nunca envia) | `RA_HW_TNC=host:puerto` | Revisar puerto KISS TCP | L757 |

### 3.3 SDR

| # | ★ | Que se asumio | Comprobar | Si no | Refs |
|---|---|---|---|---|---|
| [ ] 1 | ★ | **`rtl_tcp`**: cabecera `RTL0`, ordenes de 5 bytes big endian (0x01 frecuencia, 0x02 tasa, 0x03 modo ganancia, 0x04 ganancia, 0x05 ppm, 0x08 AGC) | `rtl_tcp -a 127.0.0.1` y fuente "rtl_tcp" | `FuenteIqRtlTcp` | L477 |
| [ ] 2 | ★ | **TCI**: `iq_samplerate`, `dds`, `iq_start`, cabecera binaria de 64 bytes little endian; IQ float32/int16/int32 (marcado "A CONFIRMAR EN FASE 5") | Con tu programa TCI en `ws://127.0.0.1:50001` | `FuenteIqTci` | L176, L478 |
| [ ] 3 | ★ | **HPSDR protocolo 1**: tramas EP6 de 1032 bytes, sync `7F 7F 7F`, arranque `EF FE 04 01`, C0 = 0x00/0x04; IP manual, 1 receptor | Hermes Lite / Red Pitaya | `FuenteIqHpsdr` | L479 |
| [ ] 4 | | SoapySDR (`FuenteIqSoapy`): no hay DLL ni modulos, nada abrio hardware | Instalar Soapy, `driver=rtlsdr`, Conectar: "[OK] Activa" | Anotar mensaje | L474 |
| [ ] 5 | | Programa externo (`rtl_sdr`, `rx_sdr`, `hackrf_transfer`...) con argumentos `-f {frecuencia} -s {tasa} -g {ganancia} -` | `rtl_sdr.exe` real | Anadir a la lista cerrada | L480 |
| [ ] 6 |  | WAV con fragmento `auxi` de 164 bytes (HDSDR/SpectraVue) y SigMF `cf32_le`, de memoria | Abrir en Inspectrum/GNU Radio y SDR#/HDSDR | Ajustar escritor | L481 |
| [ ] 7 | | Demodulaciones solo con IQ sintetico (SINAD > 50 dB); sonido real sin oir | Escuchar FM, AM, 40 m LSB, CW, repetidor | Ajustar `CanalReceptorDsp` | L475 |
| [ ] 8 | | Espectro/waterfall con FFT compleja centrado en la portadora (sin imagen espejo); defecto original "deducido del codigo" | SDR real o demo con tono conocido | Retirar Fase 1 del PRP si ya era correcto | L98, L175 |
| [ ] 9 | | Rendimiento: solo 3 s con 4 receptores a 2,4 MS/s (27-53 % tiempo real); no se midieron 10 min ni P95 150 ms | `--filter Category=Rendimiento`; 10 min con `rtl_tcp` | Anotar equipo de referencia | L476, L504 |
| [ ] 10 | | Invitados reales por `ham.felcos.es` (`/hubs/relay-sdr`), audio G.711 64 kbit/s; la pagina web de invitado (`/Sdr/Invitado`) esta construida desde 2026-11-27 pero sin probar con navegador ni invitado reales; `Origin` vs `Host` tras proxy | Tras desplegar | DEUDA 🟠 | L484-485 |
| [ ] 11 | | Decodificar FT8 desde un receptor virtual a 14,074 MHz (audio a 12 kHz) | Receptor USB, destino "decodificador" | | L487 |
| [ ] 12 | | `HW-SDR-01..06`: muestras perdidas ESTIMADAS (el receptor no las cuenta); tolerancia 2 bloques/0,5 % | `ra-pruebas sdr --referencia-mhz <emisora>` | Contador real en `IReceptorSdr` | L753 |
| [ ] 13 | | Satelites meteorologicos con SatDump | Ver 3.6 | | |

### 3.4 Telefono, emulador, tablet

| # | ★ | Que se asumio | Comprobar | Si no | Refs |
|---|---|---|---|---|---|
| [ ] 1 | | **Android**: login, Keystore AES-GCM, BiometricPrompt, reconexion, PTT y liberacion al segundo plano (probado con servidor real en memoria y cliente simulado, nunca en dispositivo) | Orden de L389 (6 pasos con carga artificial): sesion, armar PTT, soltar, apagar wifi (<2 s), bloquear pantalla, reabrir sin contrasena, revocar (<10 s) | Indicar modelo, version, paso | L389-390 |
| [ ] 2 | | PTT con el dedo: arrastre fuera, notificacion que roba foco, TalkBack | Mantener y arrastrar; con TalkBack | Indicar telefono y lector | L393 |
| [ ] 3 | | `{Binding Textos[clave.con.puntos]}` resuelve en ejecucion (si no, salen claves `radio.titulo`) | Cambiar tema e idioma sin reiniciar | | L392, L738-739 |
| [ ] 4 | | iOS: solo compila (codigo gestionado); falta `NSFaceIDUsageDescription` en `Info.plist`; Keychain/Face ID sin probar | Compilar en Mac con workload `ios` y simulador | | L391, L755 |
| [ ] 5 | | `Mobile.Android`/`Mobile.iOS` no se compilaron nunca con sus cargas de trabajo; SQLitePCLRaw 2.1.14 | Compilar en maquina con las cargas | | L58, L67, L94 |
| [ ] 6 | | Waterfall movil a 5 lineas/s y consumo 5 KB/s en bajo consumo (calculo, no medicion); zonas tactiles 44 px | 10 min en bajo consumo vs contador de Android | `LineasPorSegundo`, `MaxBinsBajoConsumo` | L66, L394-395 |
| [ ] 7 | | Modo portatil NO cambia el brillo del telefono | | Pedir en los heads | L399 |
| [ ] 8 | | Tablet de emergencias (PIN, Wake Lock por HTTP falla, impresion y lectura por voz) | Ver L576-580 | | L576-580 |
| [ ] 9 | | `HW-MOV-01..08`, `HW-E2E-01..05`: scripts `android-emulador`, `web-local`, `datos-movil` NO ejecutados; imagen `android-35;google_apis;x86_64`, paquete `com.radioaficionado.app`, puertos 5200/5700 | `docs/guias/emulador-android.md` | Ajustar script | L754, L756 |
| [ ] 10 | | CI manual `ios-simulador` sin ejecutar | `workflow_dispatch` | | L755 |
| [ ] 11 | | Limite de 10 dispositivos: el login responde 400 y la app muestra mensaje generico | | DEUDA | L401 |

### 3.5 Cuentas externas (QRZ, LoTW, eQSL, Club Log, Winlink, APRS-IS, Wavelog)

| # | ★ | Que se asumio | Comprobar | Si no | Refs |
|---|---|---|---|---|---|
| [ ] 1 | ★ | **TQSL**: flags `-d -a all -x -q -l "{ubicacion}" -o "{salida}" "{entrada}"`, salida 0 = ok y 8 = ok con omitidos, textos de error para certificado caducado — escritos de memoria, TQSL no instalado | `tqsl -d -a all -x -q -l "<ubic>" -o prueba.tq8 prueba.adi`; `echo %ERRORLEVEL%` | `PlantillaArgumentosTqsl` (sin recompilar) | L10, L12 |
| [ ] 2 | ★ | **LoTW subida**: ruta `/lotw/upload` (antes `/lotwuser/upload`), campo `upfile`, respuesta de texto parseable | Subir 1 contacto firmado | `RutaSubida` / `ParsearRespuestaSubida` | L13 |
| [ ] 3 | ★ | **ADIF de descarga**: LoTW (`QSL_RCVD=Y`, `QSLRDATE`, `APP_LoTW_MODEGROUP`, `APP_LoTW_OWNCALL`), eQSL (`STATION_CALLSIGN`); exige `TIME_ON`; grupos de modo copiados de memoria; sin descarga incremental | Descargar y revisar 10 contactos al azar | `ParserConfirmacionesAdif`, `GrupoModoExtensiones` | L11, L21-22 |
| [ ] 4 | ★ | **QRZ/HamQTH** (XML, rutas, clave de sesion, datos completos solo con suscripcion), **WA7BNM** (`contestcalendar.com/calendar.rss`, formato de fechas), **POTA** (`api.pota.app/spot/activator`) y **SOTA** (`api2.sota.org.uk/api/spots/20/all`, campos y unidades) | Activar, guardar credenciales, `Probar`, consultar un indicativo | `Interpretar` marca "formato no reconocido" y deja de insistir | L130, L638-641 |
| [ ] 5 | | Lote LoTW con aceptados y rechazados parciales: se asume todo el lote Enviado | Lote real con un contacto defectuoso | Cruzar al descargar | L19 |
| [ ] 6 | | Club Log: secreto `apikey` y campo `api` del formulario | Subida real | | L37 |
| [ ] 7 | | Automatizacion (60 min envio, 12 h descarga) nunca contra servicios reales | Periodico a 5 min con 1 contacto | Avisos del panel | L35 |
| [ ] 8 | | "Probar" no contacta con el servicio (decision para no enviar credenciales sin accion) | Decidir si quieres "Probar conexion" real | Abrir tarea | L26 |
| [ ] 9 | | Wavelog: `POST /index.php/api/qso`, 201/400/401/403, duplicado por texto "Duplicate for" (falla en otro idioma) | **Probar conexion y clave** y 1 contacto | `ClienteWavelog.Interpretar` | L277, L285 |
| [ ] 10 | | Sincronizacion de confirmaciones con la Web (clave `relay-web`, indicativo del usuario web = indicativo propio) nunca contra la Web real; desajuste de contrato de contactos (DEUDA 🟠) | Entorno de pruebas de la Web con BD creada | | L686-690 |
| [ ] 11 | | Reglas de premios (IOTA, CQ WPX, DX Marathon, POTA/SOTA hunter) todas `verificada: false`; no hay catalogo IOTA de fabrica | Leer reglas oficiales; poner `verificada: true` | Editar `premios.json` | L131, L642-643 |
| [ ] 12 | | SIPSorcery 10.0.17 mantiene el audio remoto WebRTC (salto desde 6.2.4); Opus/baja tasa sin evaluar | Sesion real de audio remoto navegador -> Servicio | Volver a 6.2.4 + excepcion | L92, L210 |

### 3.6 Programas externos (WSJT-X, GridTracker, JTAlert, N1MM+, Log4OM, CHIRP, SatDump, nec2c, rotctld, Gpredict)

| # | ★ | Que se asumio | Comprobar | Si no | Refs |
|---|---|---|---|---|---|
| [ ] 1 | ★ | **CHIRP CSV generico**: cabecera `Location,Name,Frequency,Duplex,Offset,Tone,rToneFreq,cToneFreq,DtcsCode,...`, MHz, potencia `5.0W`; escritor con `RxDtcsCode`/`CrossMode`; DTCS cruzado y D-STAR se pierden | Exportar de CHIRP e importar, y al reves | `LectorMemoriasChirp/EscritorMemoriasChirp` | L144, L545, L552 |
| [ ] 2 | ★ | **SatDump CLI**: `satdump live <pipeline> <carpeta> --source rtlsdr --samplerate --frequency --gain --timeout`; pipelines `noaa_apt`, `meteor_m2-x_lrpt`, `noaa_hrpt`; frecuencias NOAA 15/18/19 y METEOR-M2 | `satdump --help` vs "Preparar recepcion" | `ServicioSatDump.Preparar`, `CatalogoRecepcionSatelites` | L144, L546 |
| [ ] 3 | ★ | **nec2c**: `nec2c -i -o`, tarjetas `GW/GE/GN/EX/FR/RP/EN`, lectura de `ANTENNA INPUT PARAMETERS` (cols 7-8) y `RADIATION PATTERNS` (TOTAL); solo salida redactada a mano | Dipolo 7,1 MHz a 10 m (R 60-90 ohm, ~7 dBi) | `GeneradorTarjetasNec` | L144, L547 |
| [ ] 4 | ★ | **`rotctld`**: `-m MODELO -T 127.0.0.1 -t PUERTO [-r PUERTO_SERIE] [-s BAUDIOS]`, modelo 1 = Dummy, ordenes `P az el`, `p`, `S` | `rotctld --help`, `rotctl -m 1 -l`, "Probar el rotor" | `ConstructorArgumentosRotctld` | L177, L209, L334 |
| [ ] 5 |  | **Caracteres de modo del `Decode` UDP de WSJT-X** (`~` FT8, `+` FT4, `#` JT65, `@` JT9, `$` JT4, `&` MSK144, `:` Q65, `` ` `` FST4): NO los define `NetworkMessage.hpp` | Capturar un Decode real en el monitor | `MapaModosWsjtx` | L283 |
| [ ] 6 | | Protocolo UDP verificado contra `NetworkMessage.hpp` (esquemas 2/3); falta GridTracker/JTAlert reales (latido 15 s, Reply, HighlightCallsign...) | GridTracker/JTAlert escuchando 127.0.0.1:2237 + Monitor | `EmisorUdpWsjtx` | L276, L282 |
| [ ] 7 | | Receptor con WSJT-X/JTDX/MSHV (Status antes que Decode, Reply al mismo puerto); no activar a la vez con GridTracker en el mismo puerto | Settings > Reporting > UDP Server; `Responder` en el roster | `ProcesadorMensajesUdp` | L284, L293 |
| [ ] 8 | | N1MM+: `contactinfo/contactreplace/contactdelete/lookupinfo/RadioInfo` (frecuencia en 10 Hz, puerto 12060); `exchange1`, `ismultiplier1`, `app` | N1MM+ escuchando y 1 contacto | `ParserN1mmXml`, `FormateadorN1mm` | L278, L286 |
| [ ] 9 | | **Log4OM**: puertos y perfil ADIF = hipotesis sin datos; perfiles ADIF WSJT-X y N1MM+ tambien | Importar ADIF exportado | `PerfilesAdif` | L287-288 |
| [ ] 10 | | `cty.dat` (formato AD1C de memoria, exige >= 50 entidades) | Cargar tu `cty.dat` | `CargadorPrefijos` | L289 |
| [ ] 11 | | Formato exacto de `ALL.TXT` de WSJT-X al exportar la demo; audio sintetico con `ft8code` | Abrir WAV + historial en WSJT-X/JTDX | `ParserHistorialWsjtx` | L594, L599 |
| [ ] 12 | | `ft8_lib` NO esta en el repo ni en el equipo: FT8/FT4 propio no decodifica; usar el motor de WSJT-X (pantalla Calidad) | Buscar la DLL en tu publish | Decodificaciones sinteticas / motor WSJT-X | L172, L414 |
| [ ] 13 | | `jt9` como referencia: 231 de 2089 WAV de `save` estan truncados; con los completos `jt9 -8 -p 15 -d 3` recupera 92,6 % [revisar: L173 (agente) dice "0 decodificaciones", L415 lo resuelve] | Revisar por que WSJT-X guarda WAV truncados | Referencia solo `ALL.TXT` | L173, L415 |
| [ ] 14 | | Calidad medida solo contra WSJT-X 2.7.0; metas 95 %/1,5 dB son OBJETIVOS no medidos; medicion larga (100 mensajes/nivel, 4 flujos 30 min) no hecha | `Benchmark medir --sintetico --casos 100` | | L174, L418-419, L426 |
| [ ] 15 | | Satelites: ningun dato del catalogo verificado con AMSAT (`Verificado = false`: tonos 67,0 Hz, anchos RS-44/FO-29/XW-2/AO-73/CAS-4A); no comparado con Gpredict/SatPC32; sin SDP4 | Tabla de AMSAT del dia; 3 pasos reales en paralelo con Gpredict | `CatalogoSatelites.cs` | L177, L336, L338 |
| [ ] 16 | | Satelites en la practica: "solo mostrar" -> simular -> Doppler -> rotor Dummy -> rotor real (en ese orden); descarga TLE de CelesTrak activa por defecto; ubicacion desde Configuracion > Estacion (sin campo para coordenadas exactas en Escritorio) | Orden de L333 | | L333, L344-345 |
| [ ] 17 | | Tablas de cable (RG-58, RG-8X, RG-213, LMR-400, 450 ohm) y yagi (2-6 elementos) recordadas de literatura | 3 cables contra hoja de datos, 5 casos por calculadora (error < 1 %) | `cables-usuario.json`, `CalculadorAntenas.cs` | L145, L549 |
| [ ] 18 | | Aplicar memoria a la radio: conversion de modo (NFM/WFM->FM, USB/LSB->SSB, CWR->CW, DIG/PKT->PKT) | "Aplicar a la radio" con memoria FM y USB | `ConvertirModo` | L551 |
| [ ] 19 | | Teselas de mapa externas (cartocdn `light_all` supuesto existente; OSM con filtro): excepcion al Art. 4 | Abrir Mapa, DXCC y mapa Web en claro y oscuro | Decidir teselas locales | L56, L195 |

**Los 15 ★ (hazlos primero):** 3.5-1, 3.5-2, 3.5-3, 3.5-4 (LoTW/QRZ/POTA/SOTA), 3.2-1 a 3.2-4 (Pat, B2F, Direwolf, AGW), 3.3-1 a 3.3-3 (rtl_tcp, TCI, HPSDR), 3.6-1 a 3.6-4 (CHIRP, SatDump, nec2c, rotctld). Quedan como casi-★ (menos impacto si fallan): 3.6-5 (caracteres de modo WSJT-X), 3.3-6 (`auxi`), 3.1-11 (CM108/HidSharp).

---

## 4. DECISIONES DE PRODUCTO Y VISUALES

Ninguna pantalla se abrio jamas en navegador ni Avalonia (sin capturas, Art. 6): todo se verifico con tests de HTML, recursos, escaneo de colores y compilacion. **Los 10 temas:** azul claro (defecto), oscuro, suave oscuro, suave calido, contraste claro/oscuro, daltonismo claro/oscuro, sala nocturna, proyector (L694). Recorrer cada pantalla en 100 % y 200 % de texto y pantalla estrecha.

### 4.1 Pantallas a mirar por PRP

| # | PRP | Pantallas / URL | Que mirar | Refs |
|---|---|---|---|---|
| [ ] 1 | temas-ux | Apariencia > Muestrario, selector (barra lateral / pie de Web), todas las pantallas de app de casa y Web | Gusto de paletas; `color-mix()`; recolorear en caliente en Avalonia 11.2.7 y 12.0.0; recorrido inicial de 4 pasos | L41-67, L694-704 |
| [ ] 2 | confirmaciones | `/Operacion/Confirmaciones`, panel de Escritorio, columnas/filtros del logbook, bloque en detalle de la Web | Guardar usuario/clave, Probar, Vista previa, Enviar, Descargar | L25, L689 |
| [ ] 3 | control-rig | `/es/Operacion/Radio`, Web `/ControlRemoto/Radio`, bloque de radio de Escritorio | Modelo, guardar, Probar CAT, activar, eliminar, exportar/importar; `confirm()` del navegador | L240-241, L252 |
| [ ] 4 | interoperabilidad | `/es/Operacion/Roster`, `MapaVivo`, `Interoperabilidad` | Receptor, grabacion, mapa (500 estaciones < 200 ms sin medir), pitido | L301-303 |
| [ ] 5 | i18n | Selector de idioma, desbordes con `Idiomas:Pseudo=true` | +30 % de texto | L317 |
| [ ] 6 | satelites | `/es/Operacion/SeguimientoSatelites`, panel Escritorio, tarjeta Web, lista imprimible | Vista de cielo, Parada de emergencia, avisos sonoros | L339-340 |
| [ ] 7 | ptt | `/es/Operacion/Radio` (PTT y seguridad), aviso al 60 % | Selector de metodo, dispositivos, historial | L364 |
| [ ] 8 | movil | 5 pestanas + ajustes | Tema/idioma en caliente, modo una mano/portatil | L392 |
| [ ] 9 | calidad | `/es/Operacion/Calidad` | Sintetico, arrastrar WAV, importar `ALL.TXT`, motor | L420 |
| [ ] 10 | packet | `/es/Operacion/Packet` | Guardar, Probar, Conectar, ejemplo de captura (3 estaciones), mensaje con TX apagada | L446-447 |
| [ ] 11 | sdr | `/es/Operacion/Sdr`, Escritorio | Crear receptor con clic, teclado/lector, audio | L482 |
| [ ] 12 | winlink | `/es/Correo` y `/en/Correo` | Redactar con adjunto grande, aviso de tiempos, demo, buscar | L519 |
| [ ] 13 | herramientas-extra | Calculadoras, Memorias, Hoja imprimible, Herramientas externas (Servicio) y calculadoras Web | Esquemas SVG, curva ROE, Ctrl+P | L550 |
| [ ] 14 | emergencias | `/es/Emergencias` + modo emergencia (alto contraste, 56 px) | Estado nunca solo por color | L584 |
| [ ] 15 | demo | `/es/Operacion/Demo`, tutorial, biblioteca, kiosco, aviso SIMULADO | Contorno discontinuo y flecha del tutorial | L596 |
| [ ] 16 | estacion-compartida | Invitaciones, QR, `/EstacionLocal`, `/EstacionCompartida` | QR escaneable con camara (generador propio) | L616 |
| [ ] 17 | servicios-en-linea | `/Operacion/ServiciosLinea` | Calendario, spots, sintonizar desde un spot | L653-654 |
| [ ] 18 | accesibilidad | Pantalla Accesibilidad, enlace de salto, dialogos, `/Plataforma` | Lector de pantalla (NVDA/Narrador), anuncios en banda FT8 concurrida | L663, L668, L723 |

### 4.2 Ingles pendiente de revision nativa (redactado por Claude)

[ ] Web (609 claves) y Servicio (L315) · `nombres-radio-en.json` (221 DXCC historicos: Yugoslavia, URSS...), `textos-escritorio-en.json` (253), `TextosMovil` (L737) · confirmaciones (L27) · satelites `Seg_*` (L341) · ptt 99 textos `Rig_Ptt_*` (L365) · movil (L396) · Winlink 254 claves `Cor_*` (L527) · accesibilidad (L672) · temas/Apariencia/recorrido (L701, L704) · pt/ca/gl/eu: ocultos, caen al espanol (L316, L527, L558). Las traducciones de validacion usan el texto espanol como clave (L320).

### 4.3 Valores por defecto a aprobar (todos configurables)

| # | Area | Valores | Refs |
|---|---|---|---|
| [ ] 1 | Tema | Azul claro por defecto (la app de casa pasa de oscura a CLARA); acento azul; saturacion de suaves medida en HSV (tope 35 %); `borde-suave` sin 3:1; programacion manda sobre preferencia guardada; 12 temas propios y 64 KB | L43-47, L45, L698-699 |
| [ ] 2 | Confirmaciones | Lote 500, 3 intentos, disyuntor 5 fallos/15 min; envio 60 min, descarga 12 h; duplicado < 10 min; "Confirmado" = LoTW/eQSL/papel (Club Log nunca) | L20, L29, L33 |
| [ ] 3 | Rig/PTT | 180 s, latido 500 ms/2 s, 20 ordenes/s, 500 anotaciones, aviso al 60 %, prueba 0,5 s | L248, L366 |
| [ ] 4 | Interop/packet | Roster 15 min, mapa 30 min, UDP 100/s 2048 B, KISS 50/s 1024 B, baliza 30 min `WIDE1-1,WIDE2-1` destino `APZRAF`, 20 tramas/min, iGate `m/50`, PTT por coordinador por defecto | L181-182, L296, L451-452 |
| [ ] 5 | Satelites/SDR | Elev. min 5 grados, 1 s, pasos 10/100 Hz, rotor 6 grados/s, 8 receptores, 2048 puntos a 20 lineas/s, tono CW 700 Hz, FM 5/75 kHz, NLMS 64 | L337, L490 |
| [ ] 6 | Movil | Token 15 min, 30 d inactividad/90 absolutos, 10 dispositivos, 10 intentos/min, version minima 1.0.0 | L397 |
| [ ] 7 | Plataforma | Copia automatica 24 h (7/4/6), primera a los 2 min; credencial local `exigir` | L716 |
| [ ] 8 | Calidad/demo | Tolerancia 10 Hz, 300 periodos, 90 s/WAV; 7 escenarios, kiosco 300 s, PBKDF2 100000; **16 WAV sinteticos (5,6 MB) versionados** | L417, L422, L597 |
| [ ] 9 | Servicios en linea | Todo desactivado, 1 peticion/s, cache 7 d, maximo 10 alertas/h, topes QRZ/HamQTH 500/dia | L639, L651 |
| [ ] 10 | Comportamiento | `/health` solo 503 si falla la BD (sin radio = "Degraded"); logbook API usa `MI0AAA` si no hay indicativo; exportar ADIF baja TODO sin perfil ni campos conocidos conservados | L97, L99, L100 |
| [ ] 11 | UX | `confirm()` nativo; doble pulsacion en Escritorio; avisos del panel al pulsar Recargar; Escape/F1-F6 actuan dentro de campos; objetivos 24 px forzados; zoom Escritorio 100-200 % con `LayoutTransformControl`; teselas externas | L30, L36, L241, L665, L669, L702 |
| [ ] 12 | Producto abierto | Boton "Probar conexion" real; unificar DTO duplicados; panel completo de Escritorio (APRS, emergencias, memorias, demo, estacion local); logbook sin conexion movil; incluir 20 WAV de muestra; parada remota del rotor desde web | L26, L96, L207-208, L457 |

---

## 5. PROPUESTAS DE BORRADO (Art. 5) — NINGUNA ejecutada

Aprueba (`[x]`) o rechaza (`[ ] NO`) una a una. Ninguna se ejecuta sin tu OK.

| # | Archivo / elemento | Motivo | Riesgo | Refs |
|---|---|---|---|---|
| [ ] 1 | `.snapshots_tmp_baseline.sql` (raiz; existe) | Temporal creado por error; la herramienta bloqueo el borrado | Nulo | L107 |
| [ ] 2 | `logs/radioaficionado-20260323.log` y `-20260411.log` (versionados) | `git rm --cached` + `.gitignore` | Nulo (historial queda) | L108 |
| [ ] 3 | `Web/Views/Shared/_Layout.cshtml.css` | CSS aislado que ninguna vista enlaza | Bajo | L75 |
| [ ] 4 | Alias `--color-*` y `--ra-*` de `sitio.css` | Tras limpieza aprobada de la migracion a tokens | Medio (colores de pantallas) | L75 |
| [ ] 5 | `Escritorio/ConfiguracionConexionRig.cs` (trasladar antes los ajustes de audio) y `Servicio/Dtos/ConfiguracionConexionDto.cs` | Sustituidos por `PerfilRadio` | Medio | L236, L256 |
| [ ] 6 | `PanelRigViewModel`: constructor antiguo, `ConectarCatSerialAsync`, `ConectarRigctldAsync`, `CrearConfiguracionSerial`, `TestConexionAsync`, `RefrescarPuertosDisponibles` y propiedades de hardware (`UsarCatSerial`, `PuertoSerieSeleccionado`, `VelocidadBaudios`, ... `PuertoRigctld`); bloque `IsVisible="{Binding !PanelRig.ModoServicio}"` de `VentanaPrincipal.axaml`; referencia a `Nativo.Rig` en `Escritorio.csproj` (solo cuando se borre todo lo anterior) | Escritorio ya no abre el hardware | Medio-alto (cadena de dependencias) | L256 |
| [ ] 7 | Rama heredada `ServicioEstadoOperacion.ConectarCatSerialAsync/ConectarRigctldAsync` y `ClienteCatSerial.AutoDetectarProtocoloAsync` | Delega ya en `DetectorProtocoloCat` | Medio | L236, L256 |
| [ ] 8 | `ConfiguracionConexionRig.MetodoPtt` (texto libre) y `ConfiguracionPuertoSerie.RtsEnable = true` por defecto | Codigo heredado sin camino de entrada | Medio (cambia comportamiento) | L371 |
| [ ] 9 | `ClienteRigctld.CambiarPttDtrAsync/Rts`: lanzar `NotSupportedException` y actualizar la prueba de caracterizacion | Hoy siguen enviando `T` | Bajo | L372 |
| [ ] 10 | `Servicio/Dtos/EstadoRigDto.cs`, `LineaEspectroDto.cs`, `MensajeDecodificadoDto.cs` | Solo al unificar contratos (siguen siendo el contrato local activo; no se marcaron obsoletos) | Alto si se borran antes | L109 |
| [ ] 11 | `Servicio/Servicios/ServidorUdpWsjtx.cs` y la lectura sin validar de `Protocolo/LectorMensajeWsjtx.cs` | Solo los usan sus tests | Bajo | L308 |
| [ ] 12 | Bloque `window.i18n` (32 lineas, comentado con `@* *@`) en `Servicio/Views/Shared/_LayoutApp.cshtml` | Sustituido por el sistema nuevo | Bajo | L324 |
| [ ] 13 | `EstadisticasController.NombresContinentes` (Web) | Ya no se usa | Bajo | L741 |
| [ ] 14 | `SatelitesApiController.GenerarPasesEjemplo` | Datos de ejemplo sin uso | Bajo | L348 |
| [ ] 15 | `CalculadorOrbital.CalcularPosicionSimplificada` | Se conserva como respaldo de espacio profundo hasta SDP4 | Nulo (conservar) | L349 |
| [ ] 16 | `Nativo.Sdr/ConvertidorIqAAudio.cs`, `IConvertidorIqAAudio` y `ServicioWaterfallSdr` | El motor nuevo no los usa; solo el panel antiguo | Medio | L501 |
| [ ] 17 | `docs/calidad/corpus-sintetico/*.wav` (16 WAV, 5,6 MB) + `CorpusSinteticoTests` | Decision de no versionar WAV (regenerables con `Benchmark corpus`) | Bajo | L417 |
| [ ] 18 | Sin propuesta (se conserva): `Nativo.ModosDigitales.AgregarModosDigitales` (en uso por Servicio, Escritorio y Mobile); `Infraestructura.Postgres` sin codigo muerto | — | — | L110-111 |

---

## 6. LO QUE NO SE CONSTRUYO, por PRP (huecos conocidos)

Fuente: `ROADMAP.md` (estado), `DEUDA.md` (🟠) y `PENDIENTES.md`. Los PRP futuros listados en `ROADMAP.md` (`prp-extensiones-codigo`, `prp-winlink-fase-2`, `prp-ptt-*`...) cubren buena parte; confirmar que no falta ninguno de abajo.

| # | PRP | No construido / hueco | Refs |
|---|---|---|---|
| [ ] 1 | confirmaciones | Pruebas E2E con certificado real; "Probar conexion" real; refresco automatico de avisos de Escritorio; evento de dominio "contacto guardado" (hoy sondeo cada 30 s); sincronizacion Web depende de linea base y de arreglo del contrato de contactos | L26, L32, L36, L685, DEUDA L471-472 |
| [ ] 2 | sistema-temas-ux | Aplicar los estados a todas las pantallas; Apariencia en Web/Movil; `data-densidad` sin estilos; herramienta para firmar temas editados a mano; revision de teclado con personas | L53, L699, L703, ROADMAP fila 2 |
| [ ] 3 | control-rig-hamlib | Fase 7 extraida a `prp-movil-control-remoto`; falta binario oficial real de Hamlib (hashes); `NOTICES.md` no se muestra en "Acerca de" (no existe esa pantalla); cliente `NET rigctl` de Hamlib necesita `\dump_state` completo; Escritorio sin potencia/split/VFO B; mensajes de validacion solo en espanol | L234, L246, L254, L261, L265 |
| [ ] 4 | interoperabilidad | Pruebas con GridTracker, JTAlert, Wavelog, N1MM+, Log4OM; contactos de una grabacion no se importan al logbook; N1MM+ borrado/reemplazo no aplica cambios; `DetectorDuplicados` vs `CruzadorConfirmaciones` sin comparar; Fase 2 por abrir | L186, L281-288, L297-298 |
| [ ] 5 | satelites-doppler-rotor | Sin SDP4 (espacio profundo); sin rotor ni radio reales; sin campo de coordenadas exactas en Escritorio; futuro: dos radios y SDR, campos de satelite en el log, grabacion del paso, avisos por pais, telemetria | L333, L344, L351 |
| [ ] 6 | packet-kiss-direwolf | Sin terminal, BBS ni nodos (llegan con Winlink o packet fase 2); panel de APRS de Escritorio minimo; sin modem AFSK propio | L456-457 |
| [ ] 7 | calidad-decodificadores | 95 % FT8/FT4 propio no alcanzado (falta `ft8_lib`); JT65/JT9/Q65/WSPR/FT2 solo detectan simbolos; medicion larga no hecha | ROADMAP fila 7, L426 |
| [ ] 8 | sdr-avanzado | ~~Pagina web de invitado~~ y ~~panadapter interactivo~~ (construidos 2026-11-27, sin probar en navegador); WebRTC/Opus por oyente (hoy G.711 64 kbit/s); pellizco tactil, clic para sintonizar el radio fisico, estereo FM ancha; HPSDR protocolo 2 y descubrimiento; bloqueo de dispositivo entre aplicaciones; mensajes de decodificadores no entran al logbook | L484-485, L494 |
| [ ] 9 | movil-control-remoto | Push real (FCM/APNs); logbook offline; limite de 10 dispositivos con mensaje generico; aviso de dispositivo nuevo solo visual; sin brillo en modo portatil | L398-401, ROADMAP futuros |
| [ ] 10 | ptt-gpio-cm108 | Web y movil no ven bloqueo ni historial ni avisos; futuros `prp-ptt-heredado/-por-red/-hombre-muerto`; Escritorio heredado sin camino de entrada | L368, L373, L375 |
| [ ] 11 | i18n-web | pt/ca/gl/eu vacios; mensajes de ViewModels y bandas en Escritorio/filtros; estructura de paginas Web solo en espanol | L316, ROADMAP fila 11 |
| [ ] 12 | pruebas-hardware-real | Todo `HW-*` contra hardware real; sin Mac/simulador iOS; inicio de sesion no automatizado en E2E; pruebas con reloj virtual pueden ser intermitentes en CI | L750-767 |
| [ ] 13 | saneamiento-tecnico | DTO duplicados sin unificar; specs 76 % con test (requisitos sin test en `DEUDA.md`); Postgres preparado NO aplicado; estadisticas de la Web cargan todos los contactos en memoria | L96, L103, L115 |
| [ ] 14 | winlink | Panel de Escritorio; Pat/cuenta/TNC/modem reales; objeto de trabajo de Windows; sesion B2F propia; VARA descartado (propietario) | ROADMAP fila 14 y futuros |
| [ ] 15 | herramientas-extra | Panel de Escritorio (memorias y calculadoras); boton "Preparar recepcion" en la lista de pasos; calculos de conversor de potencia y distancia siguen duplicados en `herramientas.js`; memorias no sincronizan con la Web; EchoLink descartado | L556, DEUDA L387-390 |
| [ ] 16 | plataforma-accesibilidad | Lanzador y confirmacion de arranque (actualizador no usable en real); `ResolutorCarpetaDatos` sin enchufar en cada servicio; asistente de equipo nuevo; endpoint de telemetria en la Web no construido; extensiones solo reciben credencial (no se lanzan) | L720-721, L725, DEUDA L492-493 |
| [ ] 17 | estacion-compartida-roles | Panel de Escritorio de aprobacion; audio de invitados sin fuente (`DifundirAudio` nadie lo llama); sincronizacion tras corte sin internet probada solo con dobles; `usuarios.nivel_licencia` no existe | L619, L624, DEUDA L431-433 |
| [ ] 18 | emergencias | Panel de Escritorio; plantillas y atajos de rellenado; fase 2; criterios de tiempo ICS-213 sin medir | L578, DEUDA L402 |
| [ ] 19 | modo-demo-grabacion | Panel de Escritorio y movil; adopcion de `TimeProvider` en servicios existentes; audio sintetico con `ft8code`; revision de salidas pendientes (emergencias, sincronizacion, SDR compartido); rendimiento sin medir | L595, L598 |
| [ ] 20 | servicios-en-linea | Proveedor push real; paneles de Escritorio/Mobile; migracion EF de cache y referencias (hoy JSON); columna de corresponsal al anotar contacto sin cablear; catalogo IOTA | L643, L647, DEUDA L446 |
| [ ] 21 | Roadmap futuro (sin abrir) | `prp-despliegue-reproducible`, `prp-otros-proveedores-bd`, `prp-resiliencia-web`, `prp-estadisticas-en-bd`, rotacion/caducidad de claves, analizadores como errores, pantalla de clave de la Web en el Servicio | L115, ROADMAP |

---

## Pendiente de la herramienta de revision

`ra-pruebas supuestos` imprime la matriz de supuestos de hardware y `ra-pruebas anadir-pendientes` agrega tus resultados reales al final de `PENDIENTES.md` (solo secciones nuevas). Los tests intermitentes conocidos (`IA.Tests.AnalizadorPropagacionMlNetTests.SfiAlto_BandaAlta_ProbabilidadAlta`, `ApoyoRedTests.PuertoLibre_EnLlamadasConcurrentes...`, pruebas con reloj virtual) estan descritos en L407, L467, L767: no los trates como regresion.
