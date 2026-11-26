# Auditoria de seguridad global - 2026-11-26

Alcance: lectura de `src/`, `tests/`, `tools/` y `scripts/` (Art. 6 de `CONSTITUCION.md` y `CLAUDE.md` del proyecto). No se ejecuto `dotnet`, ni la app, ni red, ni hardware. No se modifico codigo. Solo se creo este fichero.

Leyenda de certeza:
- **CONFIRMADO**: leido en el codigo; el flujo descrito existe tal cual.
- **SOSPECHA**: depende de un comportamiento externo (Direwolf, proxy, navegador) o de una configuracion que no se pudo comprobar leyendo.

No se repiten los falsos positivos de `DEUDA.md` ("Falsos positivos descartados"). Lo que ya esta registrado en `DEUDA.md` como Baja y se vuelve a citar aparece marcado "ya registrado".

Cobertura: el volumen (25 proyectos) no permitio leer linea a linea todo. Leido a fondo: middlewares del Servicio (Proteccion local, Emergencias, Credencial local), `GestorPinDispositivos`, `PoliticaPermisosApi`, credenciales locales, sesion local, actualizador, paquetes de configuracion, webhooks, telemetria/diagnostico (parcial), Winlink (`PasarelaPat`, `EjecutorProceso`, `VerificadorEjecutable`, codec B2F), invitaciones SDR, `ServicioComparticionSdr`, hubs de la Web, mobile auth (servidor), estacion compartida (`GuardiaTerceros`, invitaciones), proxy rigctl, rutas de PTT, `.rasesion`, herramientas externas (SatDump/NEC), CLI. Revisado por muestreo (grep): XSS por `innerHTML`/`Html.Raw`, XML/XXE, zip, CSV, logs, listeners UDP. NO revisados en profundidad: Escritorio/Mobile (cliente), `Nativo.ModosDigitales`, `IA`, importador CHIRP (solo localizado), `GestorExtensiones`, `ServiciosLinea` (solo clientes QRZ/HamQTH/LoTW), Docker/CI.

---

## Resumen ejecutivo

| Severidad | Cantidad | Hallazgos |
|---|---|---|
| CRITICAL | 1 | C1 XSS DOM por texto de DX Cluster (y otras fuentes externas) en el origen privilegiado del Servicio |
| HIGH | 5 | H1 borrado/alta de QSO por cualquier usuario registrado (Web); H2 ancla de confianza del actualizador editable e importable; H3 paquete de configuracion puede fijar rutas de ejecutables y soltar ficheros; H4 proxy rigctl atacable por POST desde el navegador (cross-protocol); H5 Direwolf (KISS/AGW) expuesto y con PTT fuera del coordinador |
| MEDIUM | 14 | M1 a M14 |
| LOW | 14 | L1 a L14 |

Cadena mas grave: C1 -> H2/H3 convierte "un participante cualquiera de un DX Cluster" en control total del Servicio local (PTT, credenciales, configuracion, actualizador). C1 se corrige con 4 cambios de 1 linea cada uno.

---

## CRITICAL

### C1. XSS DOM: texto recibido de redes externas se escribe con `innerHTML` sin escapar (CONFIRMADO)

- **Archivos:linea**
  - `src/RadioAficionado.Servicio/wwwroot/js/dxcluster.js:155-161` (spot: `indicativoDx`, `indicativoSpotter`, `comentario`, `frecuencia`, `dxcc`) y `:201-208` (`mostrarAlerta`: `nombreRegla`, `mensaje`).
  - `src/RadioAficionado.Servicio/wwwroot/js/activaciones.js:98-105` (`referencia`, `nombre`, `notas`, `activador` de POTA/SOTA).
  - `src/RadioAficionado.Servicio/wwwroot/js/satelites.js:78-83` y `:113-119` (nombre de satelite de catalogos externos).
  - `src/RadioAficionado.Servicio/wwwroot/js/logbook.js:262-264` (`datos.detalles`: mensajes del importador ADIF, pueden contener texto del fichero).
- **Origen del dato**: `ClienteDxClusterTelnet.cs:25-27` parsea `DX de X: f dx (.*?) hhmmZ`; el comentario y el spotter (`\S+?`) son texto libre que escribe cualquier usuario del cluster. No hay saneado en servidor (`ParsearLineaSpot`, lineas 305-311) ni en cliente. Un payload cabe en un comentario de 30 caracteres: `<svg/onload=eval(name)>` y variantes con `<img src=x onerror=...>`.
- **Escenario**: un atacante conectado al mismo cluster publica un spot con HTML en el comentario. El navegador del operador (pagina del Servicio en `localhost:5200`, origen privilegiado) ejecuta el script. Ese script:
  1. hace `fetch` a `/api/*` en `same-origin`: el middleware de credencial deja pasar (`Sec-Fetch-Site: same-origin`, `CredencialLocalMiddleware.cs:114`) todo, incluido `PUT /api/plataforma/ajustes`, `POST /api/plataforma/credenciales` (crea una credencial con permiso `config`) y `POST /api/plataforma/exportar` (con frase propia para sacar secretos);
  2. invoca los hubs (`/hubs/rig` `CambiarPtt`, `ConectarRig`...), que no exigen credencial;
  3. lee el token de sesion local incrustado en la pagina;
  4. exfiltra a cualquier sitio: no hay CSP (ver M7).
  Resultado: PTT remoto (transmision no deseada), robo de secretos (QRZ, LoTW, claves) y, encadenado con H2/H3, ejecucion de codigo.
- **Arreglo propuesto**
  1. En las 4 funciones, construir filas con `document.createElement` + `textContent` (patron ya usado en `logbook.js:185-192` y en `Compartido/Temas/Recursos/ra-componentes.js`), o pasar cada campo por una funcion `escaparHtml` comun en `wwwroot/js/ra-comun.js`.
  2. Normalizar en servidor: en `ParsearLineaSpot` limitar `comentario` a 64 caracteres y quitar `<>&"'` y caracteres de control.
  3. Anadir CSP estricta (ver M7) como segunda barrera.
  4. Test de regresion: spot con `<img src=x onerror=window.__xss=1>` y comprobar que `tbody.innerHTML` no contiene un nodo `img`.
  5. Revisar el resto de `innerHTML` con datos de red: `seguimientoSatelites.js`, `interoperabilidad.js` (usa `IntComun.escapar`, correcto), `operacion.js` (usa `escapeHtml`, correcto), `herramientas.js` (solo texto propio).

---

## HIGH

### H1. Web publica: cualquier usuario registrado borra o inyecta QSO de la tabla global; lectura anonima de todo el log (CONFIRMADO)

- **Archivos:linea**: `src/RadioAficionado.Web/Api/QsoApiController.cs:17` (`[Authorize]` solo exige sesion), `:47` y `:80` (`[AllowAnonymous]` lista y detalle con `Notas`), `:101` (crear), `:142` (sincronizar), `:206-221` (eliminar por GUID sin comprobar propietario). `Qso` no tiene propietario (`Dominio/Entidades/Qso.cs`). El registro esta abierto (`CuentaController.Registrar`, sin confirmacion de email: `Web/Program.cs:133`).
- **Escenario**: alguien se registra con un indicativo cualquiera, lista `GET /api/qso` (anonimo, 200 por pagina, incluye `Notas`), y hace `DELETE /api/qso/{id}` sobre todos los registros, o `POST /api/qso/sincronizar` con miles de QSO falsos (sin tope de lote). Contamina o destruye el log publico (`LogbookController`) y expone notas personales.
- **Arreglo propuesto**: (a) anadir `UsuarioId`/`Propietario` a `Qso` o dejar esta API solo para el esquema `ApiKey` del propietario del sitio (`[Authorize(AuthenticationSchemes = ApiKey)]` + politica `PropietarioDelSitio`); (b) quitar `[AllowAnonymous]` de `Notas` (DTO publico sin `Notas`); (c) tope de lote (p. ej. 500) y `[RequestSizeLimit]`; (d) test: usuario B no puede borrar QSO de A. Relacionado con `DEUDA.md:235` (contrato de sincronizacion roto): al alinear el contrato hay que decidir el modelo de autorizacion.

### H2. El ancla de confianza del actualizador (`ClavePublica`) es un ajuste editable e importable (CONFIRMADO)

- **Archivos:linea**: `Infraestructura/Plataforma/ServicioActualizaciones.cs:99` (`new VerificadorFirmaActualizacion(a.ClavePublica)`; la clave sale de `_ajustes.Obtener().Actualizaciones`), `Servicio/Controllers/PlataformaApiController.cs:288-296` (`PUT /api/plataforma/ajustes` guarda `Actualizaciones.Url`, `ClavePublica`, `Modo`), `ServicioPaquetes.cs:33` (el area `plataforma` del paquete de configuracion incluye ese fichero y se importa sin validar). El comentario de `VerificadorFirmaActualizacion` dice "clave publica incrustada": no lo esta.
- **Escenario**: un paquete de configuracion compartido ("importa mi configuracion"), o el XSS de C1, o una peticion same-origin, deja `Url` apuntando a un servidor del atacante y `ClavePublica` con su propia clave. El manifiesto del atacante firma correctamente; `PrepararAsync(consentimiento: true)` descarga el zip, `AplicarAsync` mueve el puntero `actual.json` y el Lanzador (cuando lea el puntero, pendiente segun `ServicioActualizaciones.cs` remarks) arranca codigo del atacante. El consentimiento es un booleano del cuerpo de la peticion: un script lo envia solo.
- **Arreglo propuesto**: incrustar la clave publica del mantenedor como constante de compilacion (`Compartido/Plataforma/ClavesPublicasActualizacion.cs`) y usar el ajuste solo como clave ADICIONAL en una lista que requiere confirmacion presencial (dialogo del Escritorio, no API); excluir `Actualizaciones` (Url, ClavePublica, Canal, Modo) de la exportacion/importacion de paquetes (`ServicioPaquetes.QuitarSecretos` o lista de campos excluidos); `PUT /ajustes` no debe poder cambiar `ClavePublica`; el consentimiento de `preparar`/`aplicar` debe pedirse con un token de un solo uso emitido por el Escritorio (como `RequiereTokenLocal`). Test: importar un paquete con `Actualizaciones.ClavePublica` ajena no cambia la clave efectiva.

### H3. Paquete de configuracion puede fijar rutas de ejecutables y soltar ficheros; SatDump/NEC ejecutan cualquier ruta absoluta (CONFIRMADO)

- **Archivos:linea**: `ServicioPaquetes.cs:30` (area `herramientas` = `herramientas-extra.json`, que guarda `RutaSatDump`, `RutaNec` y `LicenciaSatDumpAceptada`/`LicenciaNecAceptada`), `:34` (area `extensiones`: carpeta completa, cualquier tipo de fichero), `:359` (solo se valida `EsRutaRelativaSegura` y pertenencia al area; la suma SHA-256 viene en el propio paquete, no autentica). `ServicioSatDump.cs:130-146` y `SimuladorNec.cs:242-262` aceptan cualquier ruta totalmente cualificada; `EjecutorHerramientaExterna.cs:55-60` solo exige `IsPathFullyQualified` + `File.Exists`, sin lista cerrada de nombres (a diferencia de Pat, que si exige `pat`/`pat.exe`).
- **Escenario**: un paquete trae `extensiones/x/satdump.exe` (area extensiones) y `herramientas-extra.json` con `RutaSatDump` apuntando a esa ruta y la licencia ya aceptada. La importacion la hace el usuario con la vista previa (que lista nombres de fichero, no el contenido de las rutas). Al lanzar una recepcion de satelite se ejecuta el binario. Tambien alcanzable desde C1 sin paquete.
- **Arreglo propuesto**: (a) excluir `RutaSatDump`, `RutaNec`, `Licencia*Aceptada` y toda ruta de ejecutable de las areas importables (campo secreto/local: `SaneadorDiagnostico.EsCampoSecreto` ya existe como mecanismo, ampliarlo con "ruta", "licencia"); (b) en `EjecutorHerramientaExterna` exigir nombre de fichero esperado (`satdump`, `satdump-ui`, `nec2c`, `nec2++`...) y registrar/confirmar la huella SHA-256 como hace `VerificadorEjecutable` (y de verdad, ver M2); (c) `extensiones/` importada solo como datos: rechazar `.exe`, `.dll`, `.bat`, `.cmd`, `.ps1`, `.sh`, `.so` y marcarlas sin bit de ejecucion; (d) la vista previa debe mostrar las rutas de ejecutables que cambian.

### H4. Proxy rigctl (`127.0.0.1:4533`): cualquier pagina web puede mandar ordenes `T 1` / `F` por POST (cross-protocol) (CONFIRMADO el codigo; SOSPECHA el navegador concreto)

- **Archivos:linea**: `Servicio/ControlRig/ServidorProxyRigctl.cs:323-360` (`AtenderAsync` lee lineas y ejecuta cada una), `:498` (`T` -> `FijarPttAsync` via coordinador), `:490` (`F` fija frecuencia). Solo se comprueba que el origen TCP sea loopback (`:300-310`): el navegador del propio usuario es loopback. Escucha solo si el usuario activa "radio compartido" (por defecto `false`, `ServidorProxyRigctl.cs:27`).
- **Escenario**: una pagina hostil con `<form method=POST action="http://127.0.0.1:4533" enctype="text/plain">` cuyo campo produce el cuerpo `T 1\nF 14074000\n`. Los navegadores no bloquean el puerto 4533 ni exigen CORS para enviar un formulario. El servidor responde `RPRT -1` a las lineas de cabecera HTTP (no cierra) y ejecuta las lineas del cuerpo. Efecto: cambio de frecuencia persistente y pulsos de PTT (cada conexion suelta el PTT al cerrarse, pero se puede repetir en bucle y retener hasta el limite de 180 s mientras el navegador no cierre). Transmision no autorizada = incumplimiento de licencia (Art. 6, punto 7).
- **Arreglo propuesto**: (a) cerrar la conexion si la primera linea no es una orden rigctl valida o si contiene `HTTP/` o empieza por un verbo HTTP (`GET`, `POST`, `PUT`...); (b) cerrar tras N lineas invalidas (3); (c) rechazar lineas que empiecen por `Host:`/`Origin:`; (d) opcion de token por aplicacion (ya listada como pendiente en `DEUDA.md:162`); (e) PTT por el proxy solo si el usuario activa explicitamente "permitir PTT por el radio compartido" (opt-in, hoy no existe). Test: enviar `POST / HTTP/1.1\r\nHost: x\r\n\r\nT 1\n` y comprobar que no hay llamada al coordinador.

### H5. Direwolf: puertos KISS (8001) y AGW (8000) sin restriccion de interfaz y PTT que no pasa por `ICoordinadorPtt` (CONFIRMADO la configuracion generada; SOSPECHA el enlace a todas las interfaces, hay que comprobarlo con `netstat`)

- **Archivos:linea**: `Nativo.Packet/GestorProcesoDirewolf.cs:68-69` (`KISSPORT`/`AGWPORT` sin direccion de escucha), `:73-76` (`PTT <puerto> RTS` o `PTT RIG 2 host:puerto`: Direwolf acciona el PTT por su cuenta). Contraste: para `rigctld` el codigo fuerza `-T 127.0.0.1` (`Hamlib/ConstructorArgumentosRigctld.cs`, comentario "escucha en todas las interfaces por defecto y no autentica"); aqui no hay equivalente.
- **Escenario**: Direwolf escucha por defecto en todas las interfaces (comportamiento documentado de Dire Wolf; no hay opcion de direccion). Cualquier equipo de la red local abre `tcp://IP:8001`, envia una trama KISS y Direwolf transmite: no pasa por `ControladorTransmision`, ni por el interruptor general, ni por el aviso legal, ni por el limite de 180 s, ni por `ICoordinadorPtt`.
- **Arreglo propuesto**: (a) arrancar Direwolf bajo una regla de firewall local o, mejor, interponer un proxy TCP propio en loopback (el Servicio escucha en `127.0.0.1:8001` y reenvia al Direwolf que se queda en un puerto efimero detras de `AGWPORT 0` / `KISSPORT` interno) para que toda trama TX pase por `IControladorTransmision`; (b) si no se puede, comprobar al arrancar (con `IPGlobalProperties.GetActiveTcpListeners`) que 8000/8001 solo escuchan en loopback y avisar o abortar; (c) `AGWPORT 0` si no se usa AGW; (d) PTT de Direwolf por `PTT RIG` hacia el proxy rigctl propio (con coordinador) en vez de directo a `rigctld`/RTS. Test: arrancar con configuracion generada y comprobar la lista de listeners.

---

## MEDIUM

### M1. `Mid` de un mensaje B2F importado llega a `Path.Combine` sin validar: ruta absoluta o UNC = escritura de fichero arbitraria (CONFIRMADO)
- `Infraestructura/Correo/PasarelaPat.cs:155` (`Path.Combine(buzon, "out", mensaje.Mid + ".b2f")`), `CodecMensajeB2f.cs:110,147` (solo valida longitud <= 12, no el alfabeto), `Aplicacion/Correo/ServicioBuzon.cs:327-355` (`ImportarB2fAsync` en la carpeta `Salida` deja el mensaje `EnCola` con el `Mid` del fichero).
- Escenario: un `.b2f` con `Mid: \\10.0.0.9\s\a` (11 caracteres) o `C:\Users\x` importado en Salida. En la siguiente sesion de Winlink `Path.Combine` descarta la base y escribe `<Mid>.b2f` en esa ruta: UNC fuerza una autenticacion NTLM hacia el atacante (fuga de hash) y escribe contenido controlado; ruta absoluta en Linux/Windows escribe un fichero `.b2f` en cualquier carpeta de 12 caracteres. `..\..\` sale del buzon de la sesion.
- Arreglo: `Mid` solo `^[A-Za-z0-9_-]{1,12}$` (en `Leer`, en `GuardarAsync` y en `PasarelaPat`); en `PasarelaPat` componer el nombre con `Guid`/indice y comprobar `Path.GetFullPath(destino).StartsWith(Path.GetFullPath(buzonOut))`. Test: `Mid` con `..\`, `C:\`, `\\h\s\` se rechaza.

### M2. La huella confirmada del ejecutable de Pat no se comprueba nunca al ejecutar; se ejecuta `pat version` antes de confirmar (CONFIRMADO)
- `PasarelaPat.cs:110` y `:124` pasan `huellaConfirmada: null`; `CausasCorreo.HuellaCambiada` (`:20`) no se devuelve en ningun sitio; `VerificadorEjecutable.cs:75-79` lanza el ejecutable (`version`) cuando el estado no es `Confirmado`, es decir, en el primer uso, antes de que el usuario confirme.
- Escenario: sustituir `pat.exe` (misma ruta, mismo nombre) por otro binario: se ejecuta en cada sesion con la contrasena de Winlink en `config.json` de la carpeta de sesion. La garantia documentada ("avisa antes de usarlo") no se cumple.
- Arreglo: pasar `config.HuellaConfirmada` desde el repositorio de configuracion al ejecutor de sesion y devolver `huella_cambiada` si no coincide; no ejecutar `version` hasta que haya huella confirmada (mostrar solo SHA-256 y fecha del fichero); calcular el hash sobre el mismo descriptor de fichero que se ejecuta cuando sea posible (TOCTOU). Test: huella distinta -> sesion rechazada con causa `huella_cambiada`.

### M3. `AccesoEmergenciasMiddleware`: con el acceso por red desactivado, las rutas no-emergencias de un cliente remoto pasan; la defensa real es solo la cabecera `Host` y `Sec-Fetch-Site` (CONFIRMADO el flujo; SOSPECHA el despliegue)
- `Servicio/Emergencias/AccesoEmergenciasMiddleware.cs:131-141` deja pasar (`_siguiente`) toda peticion no local y no-emergencias cuando `AccesoRedLocalActivo` es false. Los siguientes middlewares dependen de datos que un cliente no navegador controla: `Host` (`ProteccionLocalMiddleware.cs:72`) y `Sec-Fetch-Site` (`CredencialLocalMiddleware.cs:112-118`).
- Escenario A: alguien arranca con `--urls http://0.0.0.0:5200` (el codigo fuerza `UseUrls("http://localhost:5200")` en `Program.cs:212`, pero la linea de comandos o `ASPNETCORE_URLS` lo cambian; la funcion "acceso por red" solo tiene sentido asi y no esta documentado como se activa). Un equipo de la red envia `Host: localhost` y `Sec-Fetch-Site: same-origin` y obtiene hubs (PTT) y toda la API sin credencial. Escenario B: tunel o proxy local que no anade `X-Forwarded-For` (`ssh -L`, `socat`, `cloudflared`, `tailscale serve`): la conexion llega por loopback y `EsLocal` da true.
- Arreglo: con `RemoteIpAddress` no loopback y modo desactivado, responder 403 a TODO (no solo emergencias); abortar el arranque si Kestrel escucha fuera de loopback y `AccesoRedLocalActivo` es false; documentar el unico camino soportado para exponer emergencias y que enlace Kestrel solo a la interfaz necesaria; exigir `Host` coincidente tambien en el camino de emergencias. Ver tambien `DEUDA.md:181` (falla abierta con `RemoteIpAddress` null).

### M4. Limitador de peticiones de la Web: clave por IP aunque haya sesion, y sin `UseForwardedHeaders` detras de nginx: un solo cubo global (CONFIRMADO el codigo; SOSPECHA la produccion)
- `Web/Program.cs:172` (`RateLimitingMiddleware`) va ANTES de `UseAuthentication` (`:176`), por lo que `contexto.User.Identity.IsAuthenticated` (`RateLimitingMiddleware.cs:97`) es siempre false y la clave es la IP remota. No hay `UseForwardedHeaders` (`grep` sin resultados) ni `ASPNETCORE_FORWARDEDHEADERS_ENABLED` en `DESPLIEGUE.md`; la app esta tras nginx en `localhost:5700`. Si es asi, todos los usuarios comparten la IP `127.0.0.1`: 20 peticiones/s en `/api/` y `/hubs/` para todo el sitio; un atacante lo agota y deja fuera a todos. Mismo efecto en `LimitadorLoginMovil` (`ServicioDispositivosMovil.cs:112`, clave `RemoteIpAddress`): 5 intentos fallidos de cualquiera bloquean el login movil de todos. Ademas el limitador no cuenta las invocaciones de hub (solo la negociacion HTTP).
- Arreglo: `app.UseForwardedHeaders(...)` con `KnownProxies = 127.0.0.1` al principio; mover el limitador tras `UseAuthentication` o usar `AddRateLimiter` con particion por usuario/IP; limitar invocaciones de hub con un filtro (`IHubFilter`); limitar tambien `/Cuenta/IniciarSesion` y `/Cuenta/Registrar` por IP (hoy solo el bloqueo por cuenta de Identity).

### M5. Invitados SDR: `Unirse` sin limite por conexion; el tope por invitacion se compara con las sesiones globales (CONFIRMADO)
- `Web/Hubs/HubRelaySdr.cs:137-154` (sin limite de uniones por conexion; `Registrar` sustituye el propietario anterior sin enviar `SalirSdr`), `Aplicacion/Sdr/ServicioComparticionSdr.cs:150-153` (`tope = Math.Min(global, invitacion.MaximoOyentes)` frente a `_sesiones.Count` total). Un invitado con un token valido abre `tope` sesiones con la misma conexion y deja sin plaza al resto; otras invitaciones con `MaximoOyentes` menor quedan bloqueadas por sesiones ajenas.
- Arreglo: una sesion por `idConexion` (rechazar o cerrar la anterior), contador por `invitacion.Id` frente a su limite, limite de `Unirse` por conexion/minuto y `SalirSdr` al reunirse con otro propietario. Test: dos `Unirse` seguidos con la misma conexion dejan una sesion.

### M6. `PoliticaPermisosApi`: lecturas de correo y emergencias con permiso `lectura` (CONFIRMADO)
- `Compartido/Plataforma/PermisosYManifiestos.cs:46-50`: `_lecturasSensibles` no incluye `/api/correo`, `/api/emergencias`, `/api/estacion*`, `/api/servicios-linea`, `/api/confirmaciones`, `/api/demo`. Una credencial de solo lectura entregada a un programa externo lee el buzon de Winlink (`GET /api/correo/mensajes/{id}`), el contenido de emergencias y los datos de la estacion compartida. Ademas `/api/emergencias` figura en `_prefijosControl` para escrituras (`:30`) aunque la API de emergencias puede enviar por canales reales.
- Arreglo: anadir esos prefijos a `_lecturasSensibles` (permiso `config` o uno nuevo `privado`) y test de tabla "ninguna ruta sensible con lectura". Aplicar tambien la prueba "ruta nueva sin clasificar = config".

### M7. Sin CSP ni cabeceras de seguridad en Servicio y Web; clickjacking del panel local con PTT (CONFIRMADO la ausencia)
- `grep` de `Content-Security-Policy`, `X-Frame-Options`, `frame-ancestors`, `X-Content-Type-Options`, `Referrer-Policy`: solo aparecen en 3 respuestas sueltas de `CorreoApiController` y en `EstacionCompartidaController.cs:272`. `ProteccionLocalMiddleware` solo mira `Origin` (que los navegadores no envian en una navegacion a un `iframe`), por lo que una pagina externa puede enmarcar `http://localhost:5200/` y hacer clic sobre el boton de PTT/aprobar perfil con una capa transparente.
- Arreglo: middleware comun `CabecerasSeguridad` (ambas apps): `Content-Security-Policy: default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self' ws: wss:; frame-ancestors 'none'; base-uri 'none'; form-action 'self'`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, `Permissions-Policy`, `Cross-Origin-Opener-Policy: same-origin`, `Cross-Origin-Resource-Policy: same-origin` (Servicio); HSTS ya esta en la Web. Los scripts inline actuales (`_LayoutApp.cshtml`, bloques `application/json` con `Html.Raw`) requieren nonce.

### M8. Secretos en reposo con permisos por defecto (CONFIRMADO)
- `Infraestructura/Sdr/ProveedorInvitacionesSdrMinimo.cs:239` (`File.WriteAllBytes(ruta, clave)` para `invitaciones-sdr.clave`) y `PoliticaEstacionLocal` (`estacion-compartida.clave`, mismo patron `CargarOCrearClave`): sin ACL ni `UnixFileMode` (existe `CarpetaPrivada.EscribirFicheroPrivado` en Winlink y no se reutiliza). Quien lee la clave acunia invitaciones SDR validas y firma la politica local (anula la lista de bloqueo y las aprobaciones locales).
- `Servicio/Plataforma/ServiciosPlataformaEnSegundoPlano.cs:180-197` (`sesion-local.token`, credencial con permisos `control`+`config`): en Linux se escribe un temporal con `umask` por defecto, se mueve y solo despues se aplica `SetUnixFileMode` (ventana de lectura por otros usuarios); en Windows no se endurece la ACL y la carpeta de datos puede estar en una carpeta sincronizada o unidad externa (`PUT /api/plataforma/carpeta-datos`), con lo que el token sale a la nube.
- Arreglo: helper unico `ArchivoSecreto.Escribir(ruta, bytes)` con `FileStream` creado con `UnixCreateMode = UserRead|UserWrite` y, en Windows, ACL solo para el usuario actual (`FileSystemAclExtensions`); comprobar al arrancar que la carpeta de datos no esta en rutas de sincronizacion conocidas y avisar; DPAPI/`IProtectorDatosLocales` para las claves HMAC.

### M9. La CLI envia el token de sesion local (permisos totales) a cualquier `--url` / `RADIOAFICIONADO_URL` (CONFIRMADO)
- `Cli/AplicacionCli.cs:158` (`baseUrl` de `--url` o variable de entorno), `:534-552` (`ResolverCredencial` lee `sesion-local.token` siempre). Un entorno con `RADIOAFICIONADO_URL=http://servidor-ajeno` (script de CI, `.env` de un proyecto clonado) entrega la credencial con permisos `control` y `config` en una peticion HTTP en claro.
- Arreglo: adjuntar `sesion-local.token` solo si la URL es loopback (`Uri.IsLoopback`); para hosts remotos exigir `--credencial` explicita y HTTPS.

### M10. Emergencias: un dispositivo autorizado por PIN puede confirmar el envio real y lanzar la cola (CONFIRMADO)
- `Servicio/Controllers/EmergenciasApiController.cs:605` (`confirmar-envio-real`), `:622` (`cola/procesar`), `:632` (`canales/{canal}/reanudar`), `:449-467` (crear mensaje): sin `[SoloLocalEmergencias]`. La regla de negocio dice que un mensaje de ejercicio exige "confirmacion expresa para salir por un canal real" del operador; un tablet con PIN la da desde la red (APRS puede ser transmision por radio).
- Arreglo: `[SoloLocalEmergencias]` en `confirmar-envio-real` y `canales/{canal}/reanudar`; politica configurable "los dispositivos remotos pueden encolar pero no confirmar salida real"; registrar el dispositivo (`ItemDispositivo`) en el registro de auditoria de cada accion de salida.

### M11. Acceso por PIN: HTTP en claro, token sin ligar al dispositivo, y consumo de CPU sin limite global (CONFIRMADO)
- `Emergencias/CanalesManualesYAcceso.cs:205` (PBKDF2 600 000 iteraciones por cada dispositivo activo, hasta 20, bajo un unico semaforo `_validacion`, `:216,294-315`) y `:217` (bloqueo solo por IP: `_intentos` sin tope de entradas). Un atacante de la LAN con varias IPs (o IPv6) ocupa el semaforo y bloquea el acceso legitimo; el cuerpo `Entrar` no limita la longitud del PIN antes de calcular el hash (`candidato.Length >= 6` se mira despues). `EmitirTokenAsync` (`:348`) no liga el token a IP ni a User-Agent, la cookie es `Secure` solo con HTTPS (`EmergenciasApiController.cs:~880`) y `_tokens` nunca se purga de expirados. El propio PRP admite el riesgo HTTP en red local.
- Arreglo: limite global de intentos por ventana (p. ej. 20/min en total), rechazar PIN > 12 caracteres antes del hash, `_intentos` y `_tokens` con purga y tope, cabecera `Retry-After` creciente, opcion de HTTPS con certificado local y aviso en la pantalla de dispositivos cuando se sirve por HTTP; ligar el token al `RemoteIpAddress` (con opcion de desactivarlo por NAT/DHCP).

### M12. Receptores UDP: socket a todas las interfaces aunque `EscucharEnRed` sea false; IQ sin filtrar por origen (CONFIRMADO)
- `Servicio/Interoperabilidad/ReceptorUdpWsjtx.cs:144-150`: con `ReceptorMulticast` el `Bind` usa `IPAddress.Any` sin mirar `EscucharEnRed`. Cualquier host de la LAN inyecta decodificaciones y `QSOLogged` (se importan al logbook, `ProcesadorMensajesUdp.ImportarQsoLoggedAsync`). `Infraestructura/Sdr/FuentesIqRed.cs:335-350` (HPSDR): `UdpClient(IPAddress.Any, 0)` y se procesa cualquier datagrama que llegue, sin comparar `r.RemoteEndPoint` con `_radio`: un equipo de la red inyecta IQ falso (decodificaciones falsas, spots).
- Arreglo: respetar `EscucharEnRed` tambien en multicast (bind a la interfaz elegida + `JoinMulticastGroup`), validar el origen contra la lista de aplicaciones autorizadas o el radio configurado, y marcar los QSO importados por UDP de red como "pendiente de revision".

### M13. Registro de cuentas abierto sin confirmar el correo ni limitar por IP; el indicativo se usa como nombre de usuario sin verificarlo (CONFIRMADO)
- `Web/Program.cs:121-133` (`RequireConfirmedEmail = false`), `CuentaController.Registrar` (sin captcha ni limite). Suplantacion de indicativo (otra persona registra `EA1XYZ` antes que su titular) y spam de cuentas; en la estacion compartida el indicativo es la identidad que ve el propietario al aprobar miembros (`ServicioEstacionCompartida.cs` invitaciones).
- Arreglo: confirmacion de correo, limite por IP en registro/inicio de sesion (ver M4), y marcar el indicativo como "no verificado" hasta una comprobacion (codigo por correo del QRZ o validacion manual) antes de usarlo en estaciones compartidas.

### M14. Hub de la Web `HubRelayRig` sin `Origin` (ya registrado como Baja en `DEUDA.md:184`; se sube a Media por la zona DNS compartida) (CONFIRMADO)
- `Web/Hubs/HubRelayRig.cs` (`OnConnectedAsync` sin comprobar `Origin`, a diferencia de `HubRelaySdr.cs:118-130`) y cookie de Identity sin `SameSite` explicito (`Web/Program.cs:148-157`; Lax por defecto). La Lax cookie viaja desde subdominios hermanos de `felcos.es` (hay "11 apps mas" en el mismo servidor/dominio segun `DESPLIEGUE.md`): una pagina con XSS en otra app del dominio puede abrir el WebSocket y enviar ordenes de rig al servicio del usuario (necesita el `UsuarioId`, que es un GUID no secreto pero no trivial: se obtiene si el hub lo devuelve en algun evento).
- Arreglo: copiar la comprobacion de `HubRelaySdr.OnConnectedAsync` a `HubRelayRig` y a todos los hubs con cookie; `Cookie.SameSite = Strict` donde no rompa el login externo; `Cookie.Domain` sin comodin.

---

## LOW

- **L1. Actualizador: la fuente puede ser una carpeta o ruta UNC** (`ServicioActualizaciones.cs:390,413`): `Directory.Exists(url)` acepta `\\host\share` (autenticacion NTLM al comprobar). `AplicarAsync` no vuelve a verificar la suma de lo ya descargado en `versiones/<v>` (TOCTOU local). Arreglo: solo `https` o carpeta local de unidad fija; re-verificar el SHA-256 al aplicar.
- **L2. Paquetes y `.rasesion`: bombas de descompresion con cabeceras falsas.** `ServicioPaquetes.cs:322` suma `Length` declarado; `ExportadorSesion.cs:127-150` (`ContieneDatosPropios`) hace `ReadToEnd` de entradas sin tope. Arreglo: leer siempre con contador de bytes real (como `LeerEntrada`) y tope total.
- **L3. `EjecutorProcesoExterno`** (`Infraestructura/Correo/EjecutorProceso.cs:79-86`) acumula toda la salida en una lista sin tope: un binario hostil llena la memoria. Arreglo: tope de lineas/bytes (como `MaximoSalida` de `EjecutorHerramientaExterna`).
- **L4. Webhooks: validacion de destino y conexion usan resoluciones DNS distintas** (`EmisorWebhooks.cs:ValidarAsync` y luego `_http.SendAsync`): reasignacion de DNS entre ambas. El destino permitido es solo red local, asi que el dano es salida de eventos hacia una IP publica. Arreglo: `SocketsHttpHandler.ConnectCallback` que resuelve una vez y comprueba `EsLocalOPrivada` sobre la IP realmente usada.
- **L5. Exportaciones CSV sin guarda de formulas**: `Infraestructura/Sdr/AlmacenesSdr.cs:193` (memorias SDR, nombres y notas importables desde CHIRP) no escapa `= + - @`; `Aplicacion/Calidad/ExportadorInforme.cs:160` no cubre tabulador ni retorno de carro. Las de emergencias, spots y pendientes si estan cubiertas.
- **L6. Diagnostico y telemetria: datos personales.** `SaneadorDiagnostico` elimina secretos y nombres de usuario en rutas, pero no indicativo, localizador, IP ni correo; `ServicioTelemetria` guarda un `IdInstalacion` estable (dato seudonimo). Ambos tienen vista previa y consentimiento. Arreglo: marcar y ofrecer ocultar indicativo/cuadricula en el diagnostico y rotar `IdInstalacion` al desactivar la telemetria (RGPD, derecho de supresion).
- **L7. `ServicioEstadoOperacion.CambiarPttAsync(bool)`** (`:496-503`) y el camino heredado de `ClienteRelaySignalR.cs:575` llaman a `ControlRig.CambiarPttAsync` directamente si no hay coordinador (`ServicioEstadoOperacion.cs:505-509`). Hoy el control activo va envuelto por `ControlRigConCoordinadorPtt` y `ServicioComandosRemotosRig` esta siempre registrado, asi que no es alcanzable; si el decorador no se aplicara (fallo de DI) el PTT saldria sin limite. Arreglo: fallar cerrado (no transmitir) si `Coordinador` es null.
- **L8. `ProteccionLocalMiddleware` y `SoloLocal*`** dejan pasar si `RemoteIpAddress` es null (ya registrado `DEUDA.md:181`).
- **L9. `Process`/ejecutables**: `LocalizadorHamlib` busca en el PATH (ya registrado); `SoapySdrNativo.cs` carga `SoapySDR` por nombre simple (secuestro de DLL si la carpeta de la app es escribible). Arreglo: ruta absoluta junto a la app y `NativeLibrary.SetDllImportResolver`.
- **L10. `PhysicalFile` de imagenes SatDump** (`HerramientasExtraApiController.cs:535-542`): la comprobacion de prefijo no resuelve enlaces simbolicos dentro de la carpeta de salida. Arreglo: `File.ResolveLinkTarget` o rechazar `ReparsePoint`.
- **L11. Registro**: `MinimumLevel.Debug()` en produccion de la Web y del Servicio (`Web/Program.cs:27`, `Servicio/Program.cs:45`). Sube el volumen y puede incluir datos de peticion. Arreglo: `Information` por defecto, `Debug` solo por configuracion.
- **L12. Fichero de clave privada SSH y `conexion_vm.txt` en la raiz del repo**: estan en `.gitignore` y no estan rastreados (`git ls-files` limpio), pero conviene sacarlos de la carpeta de trabajo (los `publish*` y el contexto de Docker podrian copiarlos). No se leyo su contenido.
- **L13. `ServidorUdpWsjtx` (codigo muerto)** no esta registrado (`Servicio/Program.cs:132`), pero abre `new UdpClient(puerto)` en todas las interfaces y emite broadcast si alguien lo registra de nuevo. Propuesta de borrado pendiente de OK (Art. 5).
- **L14. Enumeracion de usuarios** en `ServicioDispositivosMovil.cs:135-139` (usuario desconocido responde sin calcular hash: diferencia de tiempo) y bloqueo de cuenta dirigido (5 fallos = 5 min). Arreglo: calcular un hash ficticio y acotar el bloqueo por IP+cuenta.

---

## Evaluacion pedida: hubs SignalR del Servicio sin credencial

Con Kestrel solo en `localhost:5200` (`Servicio/Program.cs:212`):
- **Navegador de otra pagina**: bloqueado por `ProteccionLocalMiddleware` (`Host` y `Origin`), primero en la tuberia. Correcto para DNS rebinding y secuestro de WebSocket.
- **No bloqueado**: (1) un XSS en el propio origen (C1); (2) clickjacking (M7); (3) cualquier proceso o usuario del mismo equipo (incluido otro usuario en un equipo multiusuario/RDP: `localhost` se comparte) que envie `Host: localhost` y omita `Origin`; (4) el proxy de red o tunel sin cabeceras de reenvio (M3); (5) el proxy rigctl y Direwolf, que no usan HTTP (H4, H5).
- **Modo emergencias/red**: con `AccesoRedLocalActivo` el middleware cierra todas las rutas que no son de emergencias y los hubs distintos de `/hubs/emergencias` quedan fuera: bien. Con el modo desactivado y Kestrel enlazado fuera de loopback no hay barrera (M3).
- **Riesgo real hoy**: bajo frente a la web, ALTO si se encadena con C1/M7 y con equipos compartidos. `HubRig.CambiarPtt` pasa por el coordinador (180 s, titular unico) pero no exige token; solo `AprobarPerfil` y `ProbarPtt` lo exigen.
- **Recomendacion**: exigir la credencial local tambien en la negociacion del hub (`access_token` validado en `OnConnectedAsync` con `IAlmacenCredencialesLocales`, permiso `control` para `CambiarPtt`, `ConectarRig` y `ActivarPerfil`; `lectura` para los hubs de solo emision), y rechazar el handshake WebSocket sin `Sec-Fetch-Site: same-origin` salvo cliente con credencial. Con eso el Escritorio ya enviaria `Bearer` (lee `sesion-local.token`) y las paginas del Servicio lo tomarian del meta que ya se les inyecta.

## Transmision y PTT (punto 7): resultado

- Rutas auditadas que acaban en PTT: hub `HubRig` -> `ServicioEstadoOperacion.CambiarPttAsync(bool, cliente)` -> `ICoordinadorPtt` (correcto); relay remoto -> `ServicioComandosRemotosRig.CambiarPttAsync` -> `ICoordinadorPtt` con latido (correcto); proxy rigctl -> `ICoordinadorPtt` (correcto, pero ver H4); operacion digital FT8 -> `ControlRig` decorado por `ControlRigConCoordinadorPtt` (correcto); estacion compartida -> `GuardiaTerceros` + `ICoordinadorPtt` (correcto, con turno, licencia, cuotas y presencia).
- Fuera del coordinador: **Direwolf** (H5). Sin opt-in propio: **proxy rigctl** (H4). Entradas UDP de WSJT-X estan sujetas a `PermitirOrdenesTransmisionLocales/DesdeRed` (`ProcesadorMensajesUdp.EsOrigenAutorizado`), correcto.
- Fallos de diseno menores: L7 (fallo abierto si no hay coordinador).

## Verificado y correcto (no son hallazgos)

- Zip-slip: `ServicioPaquetes` valida `EsRutaRelativaSegura` + pertenencia al area y no extrae al disco; `.rasesion` se lee en flujo con limites; el actualizador usa `ExtractToDirectory` (rechaza salidas) y valida nombres. Restaurar copias usa `EsCopiaPropia`.
- XXE: todos los lectores XML con DTD prohibido y sin resolvedor (`N1mm.cs`, `ClientesIndicativos.cs`); `ClienteDatosSolares.cs:581` usa `XDocument.Parse` (en .NET 10 el DTD esta prohibido por defecto; sin resolvedor externo).
- Procesos externos: todos con `ArgumentList`, sin shell, tiempo maximo y arbol terminado; Pat con lista de nombres; `rigctld` con `-T 127.0.0.1`.
- Comparaciones criptograficas en tiempo constante (credenciales locales, invitaciones SDR/estacion, claves de API, PIN, firma de webhooks); aleatoriedad con `RandomNumberGenerator`; PBKDF2 600 000 iteraciones con sal por dispositivo; invitaciones de estacion: 192 bits, solo hash con sal en BD.
- Actualizador: ECDSA P-256, version estrictamente creciente, canal coincidente, HTTPS o loopback, sin redirecciones (salvo H2).
- Credenciales de QRZ/HamQTH/LoTW en la URL pero con clientes `RemoveAllLoggers()` (`RegistroServiciosLinea.cs:118`, `ConfiguracionServicios.cs:132-134`): no llegan al registro.
- Redirecciones de login con `Url.IsLocalUrl`; CSRF con `[ValidateAntiForgeryToken]` en los POST de formulario de la Web; CORS de la Web con lista de origenes y sin credenciales.
- CSV de emergencias, spots y pendientes con guarda de formulas.

## Orden de arreglo sugerido

1. C1 (4 sinks + test) y M7 (CSP / `frame-ancestors`): una tarde.
2. H1 (autorizacion de `QsoApiController`) antes de cualquier nuevo despliegue de la Web.
3. H4 y H5 (proxy rigctl y Direwolf): afectan a la licencia del operador.
4. H2 y H3 (actualizador y paquetes).
5. M1, M2, M3, M4, M8, M9; el resto segun backlog. Anotar todo lo no cerrado en `DEUDA.md` como Alta/Media con estos identificadores.

Nota para `PENDIENTES.md`: no se ha ejecutado ninguna prueba ni se ha verificado nada en caliente; los puntos marcados SOSPECHA (H5 enlace a todas las interfaces, M3 despliegue, M4 produccion) se comprueban con `netstat -ano | findstr 8001`, un `curl -H "Host: localhost"` desde otra maquina con `--urls` ampliado y `curl -v https://ham.felcos.es/api/...` leyendo la IP vista por la app.
