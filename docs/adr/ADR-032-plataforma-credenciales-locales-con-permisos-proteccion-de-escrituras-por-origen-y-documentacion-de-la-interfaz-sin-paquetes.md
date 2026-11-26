# ADR-032 — Plataforma: credenciales locales con permisos, proteccion de escrituras por origen y documentacion de la interfaz sin paquetes

**Fecha:** 2026-11-26
**Estado:** Aceptada (lo que exige comprobar un humano o hardware real esta en `PENDIENTES.md`)
**PRP:** `prp-plataforma-accesibilidad` (Fases 1 a 4 y webhooks)
**Relacionadas:** ADR-007 (el Servicio local sigue sin cuenta de usuario: esta decision **actualiza su fila de autenticacion** de la interfaz local), ADR-016 (credencial de dispositivo del movil: otro mecanismo, para la Web), ADR-029 (accesibilidad)

> Numero: el siguiente libre de `docs/adr` justo antes de crear el fichero (el 031 era el ultimo). El PRP preveia el provisional ADR-015 para este tema.

## Contexto

La interfaz local del Servicio (`http://localhost:5200/api/*`) no exigia ninguna credencial. `ProteccionLocalMiddleware` ya rechaza `Host` y `Origin` ajenos (reasignacion de DNS y secuestro de WebSocket), pero un programa externo legitimo (un script, la CLI, una extension) no tenia forma de identificarse ni de limitarse, y una pagina web ajena podia intentar peticiones "simples" de escritura o lecturas por `<img>`. El PRP pide: credenciales con permisos acotados y revocables, proteccion de escrituras frente a paginas ajenas, interfaz documentada con visor local y paquete de configuracion y copias verificables.

## Decision

1. **Credenciales locales** (`AlmacenCredencialesLocales`, `credenciales-locales.json`): valor `ra_<prefijo>_<secreto de 256 bits>`; se guarda solo la suma SHA-256 con sal y el prefijo (mismo patron que `ClaveApi` de la Web), el valor se muestra una sola vez; comparacion en tiempo constante. Permisos fijos: `lectura`, `escritura-log`, `control` y `config`. **Revocacion** inmediata en el proceso y en menos de 2 s entre procesos (se vigila la fecha del fichero; el PRP pedia 5 s).
2. **`PoliticaPermisosApi`: una sola tabla, probada,** que decide el permiso de cada ruta y metodo. Lo no clasificado exige `config` (cerrado por defecto): una ruta nueva nunca queda abierta por olvido. Las lecturas sensibles (credenciales, exportar, diagnostico, copias, ajustes, extensiones, telemetria, webhooks) tambien exigen `config`.
3. **`CredencialLocalMiddleware`** (solo `/api/*`): credencial valida con permiso pasa; invalida 401; sin permiso 403; sin credencial pasa la propia interfaz del navegador (`Sec-Fetch-Site: same-origin`, cabecera que las paginas no pueden falsificar) y las **escrituras exigen exactamente ese valor**; `same-site` o `cross-site` es 403; un programa sin credencial es 401. El cuerpo no distingue "ausente", "caducada" o "revocada". Modos `exigir` (por defecto), `avisar` y `apagado` (ajuste del usuario o `Seguridad:CredencialLocal:Modo`; en el entorno `Testing` sin modo forzado se apaga para no depender de la carpeta de datos real). El acceso a emergencias con PIN (`AccesoEmergenciasMiddleware`) conserva su camino propio.
4. **Sin antiforgery por formulario.** El PRP citaba antiforgery para las escrituras del navegador propio; se sustituye por `Sec-Fetch-Site` mas la validacion de `Origin` que ya existe: cubre el mismo ataque (escritura entre sitios) sin tokens en cada vista ni cambios en el JS de todas las pantallas. Los navegadores antiguos sin `Sec-Fetch-Site` pasan solo si envian `Origin` (ya validado).
5. **Credencial de sesion local automatica** (`ServicioSesionLocal`): al arrancar crea una credencial con todos los permisos (propietario `sesion-local`), revoca la anterior y la deja en `sesion-local.token`; el Escritorio (`SesionLocal.CrearCliente`) y la CLI la leen. Es el mismo mecanismo que el "token de sesion local" del control de radio en lo que respecta a la interfaz `/api/*` (el `ServicioTokenSesionLocal` en memoria sigue protegiendo la aprobacion de perfiles).
6. **Limite honesto:** un programa hostil ya instalado en el mismo equipo puede imitar las cabeceras de un navegador o leer `sesion-local.token`; para eso se confia en el sistema operativo (permisos del fichero en Linux y macOS, perfil del usuario en Windows). Lo que si cubre: el navegador del usuario con paginas de terceros y los programas legitimos, que deben identificarse y quedan limitados.
7. **Documentacion sin paquetes:** `GeneradorOpenApi` produce OpenAPI 3.0.3 desde el explorador de API de MVC y los comentarios XML del propio ensamblado (`GenerateDocumentationFile` en el Servicio); visor estatico propio (`/documentacion-api/`), sin recursos externos. No se adopta `Microsoft.AspNetCore.OpenApi` (Art. 22: una dependencia menos que auditar; el documento necesario es pequeno). Un test falla si un punto de acceso nuevo queda sin `<summary>` (la linea base `docs/api/sin-documentar-baseline.txt` solo puede bajar; hoy esta vacia).
8. **Ajustes de plataforma en `plataforma.json`** (copias, actualizador, seguridad), no en `configuracion.json`: ese fichero lo comparten otros modulos y el PRP de saneamiento fija su esquema. Sin migraciones EF ni tablas nuevas.

## Consecuencias

- Todo cliente que no sea un navegador necesita credencial: el Escritorio la toma de la sesion local (cambio de una linea en `ClienteSeguimientoServicio`); cualquier otro cliente local nuevo debe usar `SesionLocal.CrearCliente`.
- El modo `apagado` existe para depurar y para clientes antiguos; la pantalla Plataforma avisa de que no se recomienda.
- Cada punto de acceso `/api/*` nuevo exige `<summary>` y, si no es de solo lectura, que `PoliticaPermisosApi` lo clasifique bien (hoy cae en `config` por defecto, que es seguro).
- Riesgo asumido: clientes locales de terceros que ya usaran la API sin credencial dejan de funcionar hasta crear una (es el objetivo).
