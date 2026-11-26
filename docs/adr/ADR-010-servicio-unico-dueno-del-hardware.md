# ADR-010: El Servicio es el unico dueno del hardware del radio

**Fecha:** 2026-11-24
**Estado:** ACEPTADO Y APLICADO (Fases 2, 4 y 6 del PRP `control-rig-hamlib`)
**Relacionado:** ADR-005 (control remoto), ADR-006 (proyectos nativos aislados), ADR-007 (Web publica y Servicio local), ADR-009 (Hamlib)

## Contexto

La configuracion del radio existia en dos sitios (`ConfiguracionConexionRig` en Escritorio y `ConfiguracionConexionDto` en el Servicio) y **las dos aplicaciones abrian el hardware por su cuenta**, de modo que podian pelear por el mismo puerto serie sin aviso. Ademas:

- Un `ControlRigActivo` no estaba registrado para el relay del Servicio (el host habria fallado al resolver `IControlRig`).
- El limite de PTT de 180 s vivia en la Web (`ControladorTimeoutPtt`), nunca se activaba y, aunque lo hiciera, la Web no puede soltar el PTT si el tunel cae.
- El PTT podia llegar al hardware por varios caminos sin arbitraje.

## Decision

1. **`RadioAficionado.Servicio` es el unico dueno del hardware** del radio: perfiles, catalogo, motor `rigctld`, conexion, pruebas de CAT y PTT, deteccion de puerto ocupado y respaldo nativo.
2. **Escritorio, Web y movil son clientes.** Escritorio habla con el Servicio por SignalR (`ClienteRigServicio : IControlRig` contra `/hubs/rig`; inicia o localiza el Servicio sin bloquear) y el audio y la decodificacion siguen locales. Web y movil usan el relay existente (ADR-005) hacia el Servicio.
3. **Un unico arbitro de PTT en el Servicio** (`ICoordinadorPtt`, interfaz en Dominio e implementacion en Servicio): un titular, limite de 180 s que no se amplia repitiendo la orden, liberacion al perder al titular (latido de 500 ms con corte a 2 s para clientes remotos). **Todo PTT** (pantalla local, relay, servicios internos, prueba de PTT y proxy del radio compartido) entra por el. La Web conserva `ControladorTimeoutPtt` como segunda barrera, ya conectada al relay y al estado real.
4. **Los perfiles viven en el Servicio** (`perfiles-radio.json` en `%APPDATA%\RadioAficionado`), sin cambios de base de datos. El aislamiento por usuario lo da la instalacion de casa (un Servicio por usuario) y el relay rechaza comandos de un usuario distinto al propietario.
5. **Seguridad de la configuracion remota:** todo lo que llega por el relay se valida con listas blancas, se limita a 20 comandos por segundo y usuario y se audita (sin claves ni IP); un perfil de fuera queda siempre **pendiente** y **solo se aprueba en el PC de casa**, por una ruta que el relay no puede invocar (`HubRig.AprobarPerfil` y `POST /api/control-rig/perfiles/{id}/aprobar`, con loopback y token de sesion local con permiso `control`).
6. **Servicio local protegido frente a otras paginas del mismo navegador** (revision de seguridad de la Fase 4): `ProteccionLocalMiddleware` rechaza cualquier `Host` que no sea localhost, 127.0.0.1 o [::1] (reasignacion de DNS) y cualquier `Origin` que no sea el propio Servicio (secuestro de WebSocket entre sitios, a los que CORS no afecta).
7. **Radio compartido con otras aplicaciones locales:** proxy rigctl propio del Servicio, solo loopback, conjunto cerrado de ordenes y PTT por el arbitro; las aplicaciones locales nunca se conectan al `rigctld` real.

## Alternativas descartadas

| Alternativa | Por que no |
|---|---|
| Dejar el hardware en Escritorio y el Servicio como cliente | El Servicio es el que mantiene el relay con la web y debe poder operar sin Escritorio abierto |
| Un dueno por aplicacion con "bloqueo" del puerto | Sigue habiendo dos configuraciones y dos caminos de PTT sin arbitro |
| Mantener el limite de 180 s en la Web | No puede soltar el PTT si el tunel o la Web caen |
| Perfiles en la base de datos | Obliga a tocar la configuracion EF compartida entre SQLite y Postgres (ADR-008) sin beneficio: es configuracion de un equipo |

## Consecuencias

- (+) Cero usos simultaneos del puerto por dos aplicaciones de RadioAficionado; una sola configuracion; un unico punto donde se impone el limite de PTT.
- (+) El Escritorio se simplifica (ya no abre hardware) y se refuerza la separacion de ADR-006/007.
- (-) El Escritorio depende de que el Servicio este en marcha (lo inicia o explica como hacerlo).
- (-) Quedan sin borrar (Art. 5) el codigo antiguo de CAT directo del Escritorio y `ConfiguracionConexionDto`/`ConfiguracionConexionRig`: propuesta de borrado en `PENDIENTES.md`. El Escritorio sigue referenciando `Nativo.Rig` (el codigo antiguo conservado de `PanelRigViewModel`, `ConfiguracionConexionRig` y `ClienteRigServicio` usan sus tipos), aunque ningun camino de DI crea `ClienteCatSerial` ni `ClienteRigctld`.
- (-) Un programa hostil que ya corra en el equipo del usuario puede leer el token de sesion local: la proteccion es frente a paginas y a la web, no frente a malware local (ver `DEUDA.md`).
