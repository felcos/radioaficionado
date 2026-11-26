# PRP: App movil de control remoto (login por dispositivo, panel de radio, waterfall y decodificaciones)

**Fecha:** 2026-11-23
**Autor:** Claude (con Felipe Costales)
**Estado:** Borrador (decisiones tomadas con las opciones recomendadas, Regla 1)
**Veredicto:** go
**Proyecto:** RadioAficionado

---

# PARTE A — QUE (sin tecnologia)

## Objetivo

Que el radioaficionado opere desde su telefono (Android e iOS) la radio que tiene en casa: iniciar sesion una sola vez, ver el estado de la radio, cambiar frecuencia, modo y perfil, transmitir con seguridad, ver el waterfall y las decodificaciones en vivo, recibir alertas y hacerlo con una mano y gastando pocos datos. Extrae la Fase 7 del PRP de control de radio (`prp-control-rig-hamlib`) y la amplia.

## Por Que

| Problema | Solucion |
|----------|----------|
| La app movil solo tiene logbook, mapa y propagacion: no puede operar la radio | Panel de radio remoto con estado, frecuencia, modo, perfiles y transmision |
| El acceso remoto actual solo admite la sesion de navegador (cookie): una app nativa no puede usarlo | Inicio de sesion propio para cada telefono, con credencial de dispositivo que se puede revocar |
| Si roban o pierden el telefono, no hay forma de cortar su acceso a la radio | Lista de dispositivos autorizados en la web y en la app; revocar uno corta su acceso en segundos |
| Una red movil inestable puede dejar la radio transmitiendo | Transmision solo mientras se mantiene el boton y con latido; si el telefono calla, la radio deja de transmitir en menos de 2 s |
| El waterfall consume mucho trafico y bateria en datos moviles | Modo de bajo consumo con tasa limitada, pausa en segundo plano y contador de datos |
| Operar en exteriores (portatil, POTA, coche) exige botones pequenos y dos manos | Interfaz tactil con objetivos grandes y todo lo frecuente al alcance del pulgar |
| El operador no se entera de un DX raro o de un aviso de su estacion si no mira la app | Alertas dentro de la app y, cuando haya cuenta del proveedor, notificaciones push |
| No se puede probar la app sin una radio ni un servidor de casa | Modo demostracion con una radio simulada dentro de la propia app |

## Criterios de Exito

- [ ] Iniciar sesion desde cero (servidor, usuario y contrasena) lleva menos de 3 s (percentil 95) con conexion estable.
- [ ] Tras cerrar y volver a abrir la app dentro de los 30 dias siguientes al ultimo uso, el usuario entra sin teclear credenciales; el 100 % de las veces que el dispositivo esta revocado, la app pide iniciar sesion de nuevo.
- [ ] Un cambio de frecuencia o de modo se refleja en la radio en menos de 500 ms (percentil 95) y el PTT en menos de 200 ms (percentil 95), con conexion estable (mismas metricas que el PRP de control de radio).
- [ ] Si el telefono pierde la conexion, pasa a segundo plano o se bloquea mientras se transmite, la radio deja de transmitir en menos de 2 s (100 % de los casos probados).
- [ ] La transmision nunca supera 180 s continuos, haya o no telefono conectado.
- [ ] Un dispositivo revocado desde la web pierde el acceso (comandos rechazados y conexion cerrada) en menos de 10 s.
- [ ] En modo de bajo consumo el trafico del waterfall no supera 5 KB/s, y una sesion de una hora sin audio no supera 20 MB.
- [ ] Las acciones de uso frecuente (frecuencia, modo, PTT, cambio de perfil) estan en la mitad inferior de la pantalla y tienen un area tactil minima de 48 dp en Android y 44 pt en iOS.
- [ ] 0 apariciones de contrasenas, credenciales de dispositivo o claves en los registros de la app, del servidor y en las direcciones registradas.
- [ ] El panel muestra estado vacio, de carga y de error con texto de ayuda en todas sus pantallas (Art. 12), en espanol e ingles (Art. 1) y en todos los temas definidos en la Regla 2 del proyecto.

**Criterios como escenario:**

- [ ] **CUANDO** el usuario inicia sesion con credenciales validas **ENTONCES** la app guarda una credencial de dispositivo en el almacen seguro del telefono y nunca guarda la contrasena.
- [ ] **CUANDO** el usuario mantiene pulsado el boton de transmitir **ENTONCES** la radio transmite, y **CUANDO** lo suelta **ENTONCES** deja de transmitir en menos de 200 ms (percentil 95).
- [ ] **CUANDO** la radio de casa no esta conectada a la web **ENTONCES** la app muestra "radio no disponible" y no ofrece controles de transmision.
- [ ] **CUANDO** el usuario revoca un dispositivo **ENTONCES** ese telefono no puede ejecutar mas comandos ni renovar su sesion.
- [ ] **CUANDO** el servidor exige una version mas reciente de la app **ENTONCES** la app lo explica y no intenta operar la radio.
- [ ] **CUANDO** el usuario activa el modo de bajo consumo **ENTONCES** el waterfall baja su tasa y el contador de datos muestra el consumo de la sesion.

## Restricciones

- El movil solo opera de forma remota la radio de casa; no controla una radio conectada a si mismo (decision del PRP de control de radio).
- Cada usuario solo ve y opera su propia radio; un telefono solo actua con los permisos de su cuenta.
- El movil NO puede aprobar perfiles de radio nuevos o editados: la aprobacion solo se da en el PC de casa.
- El limite de 180 s de transmision continua lo hace cumplir la app de casa; el servidor web conserva el suyo como segunda barrera.
- Las contrasenas nunca se guardan en el telefono.
- Sin fondos de pantalla, mapas ni recursos de internet en tiempo de ejecucion que no sean los servidores propios del proyecto (Art. 4).
- No se elimina funcionalidad existente (logbook, mapa y propagacion siguen igual) sin aprobacion explicita (Art. 5).
- Las notificaciones push y la prueba en equipos reales requieren cuentas y equipos del usuario: se preparan y se anotan como pendientes de comprobar (Regla 4).

## Dependencias

- `prp-control-rig-hamlib` Fase 4 (comandos del relay, perfiles, arbitro y vigilante de PTT en la app de casa, entregados como `ICoordinadorPtt`) y su Fase 2 (perfiles). La Fase 7 de ese PRP ("Movil") queda **extraida a este PRP**: este es el unico dueno del esquema de autenticacion por token de la Web, del cliente SignalR de Mobile y del panel remoto; el PRP de control de radio no debe implementarlos.
- `prp-ptt-gpio-cm108` amplia el mismo `ICoordinadorPtt` (limite configurable, aviso a los 60 %, modo bloqueo, registro); este PRP solo alimenta al coordinador con el latido del telefono y no crea limites ni registros de transmision propios en el Servicio.
- La web publica en produccion y la app de casa conectada a ella (control remoto actual, ADR-005).
- `prp-sistema-temas-ux` para los temas del movil (si aun no existe, se usan los tokens minimos de este PRP y se migran despues).
- `prp-servicios-en-linea` para el origen de las alertas (spots, avisos); este PRP solo recibe y muestra. **Reparto de push:** este PRP es dueno del registro de dispositivos moviles (tabla `dispositivos_movil`, incluido el identificador de push cifrado) y del contrato `IProveedorPush`; `prp-servicios-en-linea` entrega las alertas a traves de ese contrato y de ese registro y limita su tabla `dispositivos_push` al canal de webhook (no duplica telefonos).
- `prp-pruebas-hardware-real` para las pruebas en emuladores y telefonos reales.

---

## Comportamiento Esperado

### Flujo Principal

1. El usuario instala la app e introduce la direccion del servidor (por defecto la web publica del proyecto), su usuario y su contrasena, y un nombre para el telefono ("Movil de Felipe").
2. La app inicia sesion, guarda la credencial del dispositivo en el almacen seguro y muestra el panel de radio.
3. El panel muestra el estado de la radio de casa (conectada o no, frecuencia, modo, banda, potencia, S-meter, SWR y ALC) y el perfil activo.
4. El usuario cambia frecuencia (teclado numerico, pasos o toque en el waterfall), modo o perfil activo.
5. Para transmitir, "arma" el PTT (deslizar) y mantiene pulsado el boton; al soltarlo, la radio deja de transmitir. Un contador muestra el tiempo transmitido y el limite.
6. En otras pestanas ve el waterfall y las decodificaciones en vivo, y puede activar el modo de bajo consumo.
7. Recibe alertas dentro de la app (y push si esta configurado) y puede ver y revocar sus dispositivos desde Ajustes.

### Casos Limite

- Si la radio de casa no esta conectada: "radio no disponible", sin controles de transmision; la app reintenta y avisa al volver.
- Si la credencial de dispositivo caduca, se revoca o se cambia la contrasena de la cuenta: la app pide iniciar sesion y explica el motivo.
- Si hay dos telefonos (o un telefono y el navegador) del mismo usuario: todos ven el mismo estado; solo uno mantiene el PTT y el otro recibe un rechazo explicado.
- Si cambia la red (wifi a datos): la app reconecta sola; si se estaba transmitiendo, el PTT queda liberado y no se reanuda solo.
- Si la app pasa a segundo plano o se bloquea la pantalla transmitiendo: se libera el PTT antes de suspender.
- Si el certificado del servidor no es valido: la app rechaza la conexion y no ofrece "continuar de todas formas".
- Si el servidor exige una version mas nueva de la app: aviso con enlace a la tienda o a la descarga, sin operar.
- Si el telefono se queda sin datos con el modo de bajo consumo activo: el waterfall se pausa y el panel de radio sigue funcionando (consume muy poco).
- Si se intenta crear o editar un perfil desde el movil: queda pendiente hasta aprobarlo en el PC de casa; la app lo indica.
- Si se abre la app sin servidor configurado: se ofrece el modo demostracion.

---

## Delta de Especificacion

> Spec viva `docs/specs/movil-control-remoto.md` no existe todavia: todo es AÑADIDO. La Fase 0 documenta antes el comportamiento actual del control remoto web y de la app movil.

**Spec viva afectada:** `docs/specs/movil-control-remoto.md`

### AÑADIDO

#### Requisito: Inicio de sesion por dispositivo
El sistema DEBE permitir iniciar sesion desde la app movil con las credenciales de la cuenta y emitir una credencial propia del dispositivo, sin guardar nunca la contrasena en el telefono.

- **CUANDO** el usuario inicia sesion con credenciales validas **ENTONCES** el telefono recibe una credencial de dispositivo con nombre y la contrasena no se guarda.
- **CUANDO** las credenciales son incorrectas **ENTONCES** se muestra "usuario o contrasena incorrectos" sin revelar cual fallo y no se crea ninguna credencial.
- **CUANDO** hay 5 intentos fallidos seguidos para una cuenta **ENTONCES** el inicio de sesion se bloquea temporalmente y se informa del tiempo de espera.

#### Requisito: Sesion persistente y renovada
El sistema DEBE mantener la sesion del telefono hasta 30 dias de inactividad y renovar la credencial de forma transparente, invalidando credenciales robadas o reutilizadas.

- **CUANDO** la app se abre dentro de los 30 dias del ultimo uso **ENTONCES** entra sin pedir credenciales.
- **CUANDO** se usa una credencial de renovacion ya consumida (fuera de una ventana de gracia de 60 s) **ENTONCES** se revoca ese dispositivo y se pide iniciar sesion de nuevo.
- **CUANDO** el usuario cambia su contrasena en la web **ENTONCES** todos sus dispositivos moviles quedan invalidados y sus conexiones abiertas se cierran en menos de 10 s.

#### Requisito: Gestion y revocacion de dispositivos
El sistema DEBE permitir ver los dispositivos moviles autorizados (nombre, plataforma, ultimo uso) y revocar cualquiera, desde la web y desde la app.

- **CUANDO** el usuario revoca un dispositivo **ENTONCES** sus comandos se rechazan y su conexion se cierra en menos de 10 s.
- **CUANDO** el usuario revoca el dispositivo que esta usando **ENTONCES** la app vuelve a la pantalla de inicio de sesion.
- **CUANDO** un usuario intenta revocar un dispositivo de otro usuario **ENTONCES** se rechaza y se registra.
- **CUANDO** el usuario pulsa "cerrar sesion en todos los dispositivos" **ENTONCES** todos quedan revocados y ninguno puede ejecutar comandos ni renovar su sesion.
- **CUANDO** un dispositivo nuevo se usa por primera vez **ENTONCES** el propietario ve un aviso en la web y una marca "nuevo" en la lista hasta que lo confirma.

#### Requisito: Almacen seguro de la credencial
El sistema DEBE guardar la credencial del dispositivo unicamente en el almacen seguro del sistema operativo del telefono.

- **CUANDO** la app guarda la credencial **ENTONCES** se almacena cifrada en el almacen seguro y no aparece en ningun archivo de preferencias legible.
- **CUANDO** el almacen seguro no esta disponible **ENTONCES** la app no guarda la credencial, informa y pide iniciar sesion cada vez.
- **CUANDO** el usuario cierra sesion **ENTONCES** la credencial se borra del telefono y se revoca en el servidor.

#### Requisito: Panel de radio remoto
El sistema DEBE ofrecer en el movil un panel con el estado de la radio de casa y controles de frecuencia, modo, banda, VFO, potencia y split.

- **CUANDO** el usuario abre el panel con la radio conectada **ENTONCES** ve frecuencia, modo, banda, potencia, S-meter, SWR y ALC actualizados.
- **CUANDO** el usuario cambia la frecuencia **ENTONCES** la radio cambia en menos de 500 ms (percentil 95) y el panel confirma el valor real devuelto por la radio.
- **CUANDO** un comando es rechazado (valor invalido o limite de comandos) **ENTONCES** el panel muestra el motivo y vuelve al valor real.
- **CUANDO** el usuario teclea una frecuencia o elige un paso entre 10 Hz y 100 kHz **ENTONCES** la radio sintoniza el valor tecleado o se mueve por el paso elegido.
- **CUANDO** el SWR supera el umbral configurado (3.0 por defecto) **ENTONCES** el panel avisa con texto, icono y vibracion opcional.
- **CUANDO** el usuario guarda una frecuencia favorita **ENTONCES** queda en su lista local con modo y nombre y se puede sintonizar con un toque.

#### Requisito: PTT remoto seguro desde el movil
El sistema DEBE permitir transmitir solo mientras se mantiene pulsado el boton, con armado previo, latido de conexion y liberacion garantizada.

- **CUANDO** el usuario suelta el boton **ENTONCES** la radio deja de transmitir en menos de 200 ms (percentil 95).
- **CUANDO** el telefono deja de enviar el latido durante 2 s mientras se transmite **ENTONCES** la app de casa libera el PTT.
- **CUANDO** la app pasa a segundo plano o la pantalla se bloquea transmitiendo **ENTONCES** la app libera el PTT antes de suspenderse.
- **CUANDO** el PTT no esta armado **ENTONCES** pulsar el boton de transmitir no transmite y se indica como armarlo.
- **CUANDO** el usuario ha activado la biometria para armar **ENTONCES** el armado exige la confirmacion biometrica del sistema y, si falla, el PTT sigue sin armar.
- **CUANDO** otro cliente del mismo usuario mantiene el PTT **ENTONCES** el boton se deshabilita y se explica quien lo tiene.
- **CUANDO** la transmision alcanza 180 s continuos **ENTONCES** se libera y la app avisa de la causa.

#### Requisito: Perfiles de radio desde el movil
El sistema DEBE permitir listar los perfiles, activar uno aprobado y proponer perfiles nuevos o ediciones, que quedan pendientes de aprobacion en el PC de casa.

- **CUANDO** el usuario activa un perfil aprobado **ENTONCES** la radio cambia de perfil y el panel muestra el nuevo estado.
- **CUANDO** el usuario crea o edita un perfil **ENTONCES** queda pendiente y no se puede activar hasta aprobarlo en el PC de casa.
- **CUANDO** el usuario intenta aprobar un perfil desde el movil **ENTONCES** la app no ofrece la accion y, si se fuerza, el servidor la rechaza y la registra.
- **CUANDO** el usuario activa un perfil con la radio transmitiendo **ENTONCES** la app pide confirmacion.

#### Requisito: Waterfall remoto en el movil
El sistema DEBE mostrar el waterfall de la radio de casa en el movil con toque para sintonizar y con tasa de refresco configurable.

- **CUANDO** el usuario abre la pestana del waterfall **ENTONCES** ve el espectro en vivo con la escala de frecuencias y los colores del tema activo.
- **CUANDO** el usuario toca una frecuencia del waterfall **ENTONCES** la radio sintoniza esa frecuencia redondeada al paso elegido.
- **CUANDO** el usuario sale de la pestana del waterfall **ENTONCES** la app deja de pedir espectro al servidor.

#### Requisito: Decodificaciones remotas en el movil
El sistema DEBE mostrar en el movil las decodificaciones recibidas por la radio de casa, con filtro por modo e indicativo.

- **CUANDO** llega una decodificacion nueva **ENTONCES** aparece en la lista con hora, modo, frecuencia y texto.
- **CUANDO** el usuario filtra por un indicativo **ENTONCES** solo ve las decodificaciones que lo contienen.
- **CUANDO** el usuario filtra por banda, por modo o por "solo CQ" **ENTONCES** la lista muestra solo las que cumplen todos los filtros activos.
- **CUANDO** el usuario exporta la lista **ENTONCES** obtiene un archivo de texto con las decodificaciones visibles.
- **CUANDO** el usuario toca una decodificacion con indicativo **ENTONCES** puede sintonizar su frecuencia o abrir su ficha.

#### Requisito: Modo de bajo consumo de datos
El sistema DEBE ofrecer un modo que limite el trafico y la bateria, con contador de datos de la sesion.

- **CUANDO** el modo de bajo consumo esta activo **ENTONCES** el trafico del waterfall no supera 5 KB/s.
- **CUANDO** la app esta en segundo plano **ENTONCES** no recibe espectro ni decodificaciones y solo mantiene el aviso de estado.
- **CUANDO** el usuario consulta el contador **ENTONCES** ve los bytes recibidos y enviados de la sesion y del dia.

#### Requisito: Operacion tactil y a una mano
El sistema DEBE ofrecer una interfaz con objetivos tactiles grandes y las acciones frecuentes al alcance del pulgar.

- **CUANDO** el usuario abre el panel de radio **ENTONCES** frecuencia, modo, PTT y cambio de perfil estan en la mitad inferior y miden al menos 48 dp (Android) o 44 pt (iOS).
- **CUANDO** el usuario activa el modo de una mano **ENTONCES** los controles se agrupan en el lado elegido (izquierdo o derecho).
- **CUANDO** el usuario gira el telefono **ENTONCES** el panel mantiene todos los controles accesibles en horizontal.
- **CUANDO** el usuario activa el modo portatil **ENTONCES** se aplica el tema de alto contraste con brillo bajo, botones de tamano ampliado y pantalla encendida opcional.

#### Requisito: Alertas en la app y notificaciones push
El sistema DEBE avisar al usuario de eventos relevantes (radio desconectada, PTT liberado por limite, spots de su interes) dentro de la app y, cuando este configurado, mediante notificaciones push.

- **CUANDO** la radio de casa se desconecta con la app abierta **ENTONCES** la app muestra un aviso visible con la hora.
- **CUANDO** el usuario activa las notificaciones push y concede el permiso **ENTONCES** el telefono se registra para recibirlas.
- **CUANDO** el usuario desactiva las notificaciones **ENTONCES** el telefono se da de baja y no recibe ninguna mas.
- **CUANDO** una notificacion se envia **ENTONCES** su contenido no incluye credenciales ni datos de la estacion mas alla de indicativo y frecuencia.

#### Requisito: Reconexion y estados degradados
El sistema DEBE reconectar solo ante cortes de red, con espera creciente y con tope, y mostrar siempre el estado de la conexion.

- **CUANDO** se corta la conexion **ENTONCES** la app muestra "reconectando" y reintenta con espera creciente hasta un tope de 30 s.
- **CUANDO** la conexion se recupera **ENTONCES** la app pide el estado actual y no reanuda ninguna transmision.
- **CUANDO** hay mas de 10 reintentos fallidos **ENTONCES** la app pausa los reintentos automaticos y ofrece "reintentar".
- **CUANDO** no hay conexion con el servidor **ENTONCES** el panel de radio muestra el ultimo estado conocido marcado como "sin conexion" con la hora de la ultima actualizacion y sin controles de transmision.

#### Requisito: Compatibilidad de version entre app y servidor
El sistema DEBE comprobar al conectar que la app y el servidor hablan una version compatible.

- **CUANDO** la version de la app es inferior a la minima del servidor **ENTONCES** la app muestra "actualiza la app" y no ejecuta comandos.
- **CUANDO** el servidor es mas antiguo que la app pero compatible **ENTONCES** la app oculta las funciones que no existen en ese servidor.

#### Requisito: Temas, idioma y accesibilidad
El sistema DEBE ofrecer los temas del proyecto, espanol e ingles, y ser utilizable con lectores de pantalla.

- **CUANDO** el usuario cambia de tema **ENTONCES** todas las pantallas, el waterfall y los graficos lo aplican sin reiniciar.
- **CUANDO** el lector de pantalla esta activo **ENTONCES** cada control tiene nombre y estado anunciables, incluido el estado del PTT.
- **CUANDO** el estado de transmision cambia **ENTONCES** se indica con texto e icono y con vibracion opcional, no solo con color.

#### Requisito: Aviso de operacion remota y registro local de transmisiones
El sistema DEBE avisar la primera vez de la responsabilidad de operar remotamente y llevar un registro local de las transmisiones hechas desde el telefono.

- **CUANDO** el usuario transmite por primera vez desde el movil **ENTONCES** ve un aviso de operacion remota que debe aceptar una vez.
- **CUANDO** termina una transmision **ENTONCES** se anota en el registro local la hora, la duracion y la causa de liberacion.
- **CUANDO** el usuario exporta el registro **ENTONCES** obtiene un archivo con esas transmisiones sin datos de acceso.

#### Requisito: Modo demostracion sin servidor
El sistema DEBE ofrecer un modo de demostracion con una radio simulada local que permita probar toda la interfaz sin servidor ni radio.

- **CUANDO** el usuario elige el modo demostracion **ENTONCES** el panel, el waterfall y las decodificaciones funcionan con datos simulados y se marca claramente "DEMO".
- **CUANDO** el modo demostracion esta activo **ENTONCES** la app no contacta con ningun servidor ni transmite nada real.

---

# PARTE B — COMO (tecnico)

## Contexto Tecnico

### Hallazgos de la investigacion

- `src/RadioAficionado.Mobile` (net10.0, Avalonia 12.0.0) tiene 5 ViewModels (`PanelLogbookMobile`, `PanelMapaMobile`, `PanelPropagacionMobile`, `VentanaPrincipalMobile`, base) y 4 vistas; la cabecera de `VentanaPrincipalMobileViewModel` dice "no incluye waterfall, control de rig ni DX Cluster". Los heads `Mobile.Android` (net10.0-android, `com.radioaficionado.app`) y `Mobile.iOS` (net10.0-ios) existen. Hay 3 ficheros de tests de Mobile en `tests/RadioAficionado.Infraestructura.Tests/Mobile`. No hay paquete SignalR cliente en Mobile.
- `HubRelayRig` (`/hubs/relay-rig`) esta marcado `[Authorize]` sin esquema explicito y su documentacion dice "autenticado con cookie de Identity". `Web/Program.cs` registra Identity con cookie y un solo esquema adicional, `ApiKey` (`ApiKeyAuthenticationHandler`, cabecera `X-Api-Key`), pensado para el Servicio de casa. No existe esquema de token para usuarios finales.
- El hub ofrece `EnviarComando(ComandoRemotoRig)` (comprueba que `comando.UsuarioId` coincide con el usuario autenticado) y `EnviarSenalizacion`; el cliente recibe `RecibirEstadoRig`, `RecibirRespuestaComando`, `RecibirConexionServicio`, `RecibirLineaEspectro`, `RecibirMensajeDecodificado` y `RecibirSenalizacion`. `HubTunelServicio` reenvia espectro con `Clients.User(usuarioId)` (siempre a todos los clientes del usuario, sin suscripcion) con throttle por usuario.
- `TipoComandoRig` hoy: CambiarFrecuencia, CambiarModo, CambiarBanda, CambiarPtt, CambiarVfo, Conectar, Desconectar, ObtenerEstado, CambiarPotencia, CambiarSplit. No hay latido de PTT ni suscripciones.
- Identity ya bloquea la cuenta tras 5 intentos fallidos durante 5 minutos (`Web/Program.cs`, `Lockout.MaxFailedAccessAttempts = 5`, `DefaultLockoutTimeSpan = 5 min`, verificado): el inicio de sesion del movil reutiliza esa politica en lugar de crear otra.
- `AddSignalR()` se llama sin opciones: se aplican los valores por defecto de SignalR (no verificado en la version instalada: 15 s de keep-alive y 30 s de tiempo de espera del cliente). Con eso, detectar un telefono muerto tarda hasta 30 s, incompatible con el criterio de 2 s: hace falta un latido propio de PTT.
- `ControladorTimeoutPtt` (Web) vigila 180 s por usuario; el PRP de control de radio mueve el vigilante principal al Servicio.
- `AdaptadorWebRtcAudio` (Servicio, SIPSorcery) y `SenalizacionWebRtc` ya existen para el audio del navegador. Viabilidad de recibir ese audio en un cliente .NET movil: **no verificado**.
- El Servicio local ya publica los Hubs `/hubs/waterfall` y `/hubs/decodificaciones` en red local; el movil remoto NO los usa (pasa siempre por la web).
- `Web/appsettings.json` y las migraciones de `ContextoIdentidadRadioAficionado` existen; `Web/Program.cs` no llama `Migrate()`: toda tabla nueva es una migracion preparada y aplicada a mano (diferida).
- En este equipo estan instalados los workloads `android` e `ios` de .NET; `adb` no esta en el PATH (no verificado que haya emulador creado).

### Decisiones tomadas (opciones recomendadas)

| Decision | Eleccion |
|---|---|
| Autenticacion del movil | Credencial por dispositivo: token de acceso corto (15 min, esquema Bearer de ASP.NET Core Identity) que lleva el identificador del dispositivo, y credencial de renovacion opaca con rotacion y deteccion de reutilizacion; revocable por dispositivo |
| Revocacion inmediata | El token vive 15 min, asi que la revocacion no espera a su caducidad: cada peticion HTTP y cada comando del hub consulta `RegistroDispositivosRevocados` (cache en memoria) con el identificador del dispositivo del token, y la revocacion cierra las conexiones abiertas de ese dispositivo (criterio de 10 s) |
| Bloqueo por intentos | Politica de Identity ya vigente (5 intentos, 5 min) mas limitacion de peticiones por direccion en el inicio de sesion del movil, para que un tercero no pueda bloquear a un usuario legitimo desde una sola direccion sin ser frenado antes |
| Conexion al hub | Cada conexion usa un ticket de un solo uso (30 s) pedido por HTTPS con el token en la cabecera; asi el token no viaja en la URL del hub. El ticket si viaja en la URL, pero es de un solo uso y caduca a los 30 s; se enmascara en los registros de la aplicacion (Serilog) y se anota en `PENDIENTES.md` revisar los registros del proxy inverso del servidor. Un esquema de autenticacion propio (`TicketHubAuthenticationHandler`) lee el ticket solo en la ruta del hub, lo consume y emite la identidad con el dispositivo |
| Almacen seguro | Interfaz propia con implementacion Android (Keystore, AES-GCM, clave no exportable) e iOS (Keychain, solo con dispositivo desbloqueado y sin copia a otros equipos) |
| PTT | Mantener pulsado + armado previo + latido de 500 ms; el coordinador de PTT del Servicio libera tras 2 s sin latido; no hay modo "bloqueado" por defecto (opcional con cuenta atras visible); biometria opcional del sistema para armar |
| Sin vigilante en el Servicio | No hay camino provisorio por la Web: el boton de PTT permanece oculto tras una bandera hasta que el coordinador de PTT del Servicio (`prp-control-rig-hamlib` Fase 4) acepte el latido; la Web no puede liberar si el tunel cae, asi que no cumpliria el criterio de 2 s |
| Suscripcion de espectro | Nuevo: el movil elige tasa; los navegadores quedan suscritos por defecto para no cambiar su comportamiento |
| Audio | Fase experimental con interruptor, solo recepcion; la transmision de voz desde el movil pasa a PRP futuro |
| Push | Se prepara el registro de dispositivo (con el identificador de push cifrado con Data Protection), el contrato `IProveedorPush` y las alertas locales; el envio real (FCM y APNs) queda diferido por requerir cuentas del usuario |
| Claves de Data Protection de la Web | Este PRP es dueno de comprobar y, si hace falta, persistir el anillo de claves de la Web (ruta configurable por variable de entorno, fuera del repositorio, permisos restringidos), porque los tokens Bearer y el identificador de push dependen de ellas; `prp-servicios-en-linea` lo reutiliza. No se toca `appsettings.Production.json`: el cambio en el servidor se anota como accion diferida |
| Dibujo del waterfall | Mapa de bits escribible de Avalonia (sin dependencias nuevas), no `SkiaSharp` directo |
| Donde vive el codigo | Cliente y ViewModels en `RadioAficionado.Mobile` (net10.0, testeable); solo el almacen seguro y las notificaciones en los heads Android e iOS |

### Arquitectura Afectada

- **Capa Compartido:** nuevos contratos `SuscripcionEspectro`, `LatidoPtt`, `VersionProtocoloRelay`, `DispositivoMovilDto`, `RespuestaSesionMovil`; nuevo valor en el contrato de respuesta con el motivo "PTT liberado por falta de latido". Sin dependencias nuevas.
- **Capa Dominio:** entidad `DispositivoMovil` (en `Dominio/Entidades` y mapeada en el contexto de identidad, igual que `ClaveApi`, ADR-004), la interfaz `IServicioDispositivosMovil` y el contrato `IProveedorPush`.
- **Web:** `MovilAutenticacionController` (login, renovar, cerrar sesion, ticket de hub, listar y revocar dispositivos, registrar y baja de push), `ServicioDispositivosMovil`, esquema Bearer junto a cookie y ApiKey, `HubRelayRig` acepta cookie o Bearer, `RegistroDispositivosRevocados` (cache en memoria), `Hubs`: suscripciones de espectro y decodificaciones, latido de PTT y comprobacion de version; vista Razor "Mis dispositivos moviles" con vanilla JS e i18n; `HubTunelServicio` envia espectro por grupo en lugar de por usuario.
- **Servicio:** el coordinador de PTT (`ICoordinadorPtt`, PRP de control de radio) acepta el latido del titular del PTT y libera a los 2 s sin latido; este PRP no anade logica de PTT al Servicio mas alla de enrutar el latido. Si el coordinador aun no existe al llegar a la Fase 4, el PTT del movil queda oculto (ver Decisiones).
- **Mobile:** `ServicioSesionMovil`, `ClienteRelayMovil` (SignalR, reconexion con espera creciente), `IAlmacenSeguroCredencial`, `IConfirmacionBiometrica`, `ServicioAlertasMovil`, `ServicioConsumoDatos`, `RegistroTransmisionesLocal`, `RadioSimulada` (demo), ViewModels `PantallaConexionMobile`, `PanelRadioMobile`, `PanelWaterfallMobile`, `PanelDecodificacionesMobile`, `AjustesMobile` y sus vistas (pestanas Radio, Espectro, Decodificaciones, Logbook, Mapa, Propagacion, Ajustes); control `WaterfallMobileControl`. Paquete nuevo: `Microsoft.AspNetCore.SignalR.Client` (Art. 22: version, mantenimiento y CVE a verificar). La biometria usa las API del sistema desde los heads (si se necesita un paquete de enlace, tambien pasa por Art. 22).
- **Mobile.Android / Mobile.iOS:** `AlmacenSeguroAndroid` y `AlmacenSeguroIos`, confirmacion biometrica, permisos de notificaciones, canal de notificaciones, registro del proveedor push (diferido).
- **Infraestructura.Postgres / Web.Migrations:** migracion de identidad para `dispositivos_movil` (preparada, no aplicada).
- **Escritorio / Servicio local:** sin cambios.

### Modelo de Datos

Contexto de identidad (`ContextoIdentidadRadioAficionado`, PostgreSQL, snake_case; verificado contra `SCHEMA.md`: coexiste con `claves_api`, `usuarios`, `hilos_foro`). La Web no ejecuta `Migrate()`: la migracion se prepara y se aplica a mano (Art. 15), anotada como diferida.

| Tabla | Columna | Tipo | Descripcion |
|-------|---------|------|-------------|
| dispositivos_movil | id | uuid, PK, DEFAULT gen_random_uuid() | Identificador del dispositivo |
| dispositivos_movil | usuario_id | text, FK a usuarios (Identity usa clave de texto), ON DELETE CASCADE | Propietario |
| dispositivos_movil | nombre | text, NOT NULL | Nombre dado por el usuario |
| dispositivos_movil | plataforma | text, CHECK (android, ios) | Sistema del telefono |
| dispositivos_movil | hash_renovacion | text, UNIQUE | SHA-256 de la credencial de renovacion actual (256 bits aleatorios, sin sal) |
| dispositivos_movil | hash_renovacion_anterior | text, nulo | Para la ventana de gracia de 60 s (indice unico parcial, no nulo) |
| dispositivos_movil | rotado_en | timestamptz, nulo | Cuando se roto la credencial |
| dispositivos_movil | creado_en | timestamptz, NOT NULL, DEFAULT NOW() | Alta |
| dispositivos_movil | ultimo_uso | timestamptz, nulo | Ultima renovacion o conexion |
| dispositivos_movil | caduca_en | timestamptz, NOT NULL | Ultimo uso mas 30 dias (tope absoluto de 90 dias) |
| dispositivos_movil | revocado_en | timestamptz, nulo | Si no es nulo, el dispositivo no puede operar |
| dispositivos_movil | version_app | text, nulo | Para el control de compatibilidad |
| dispositivos_movil | token_push_cifrado | text, nulo | Identificador del proveedor push cifrado con Data Protection; nunca en registros ni en claro |
| dispositivos_movil | primer_uso_avisado | boolean, NOT NULL, DEFAULT false | Si ya se aviso al propietario de que se estreno este dispositivo |
| dispositivos_movil | (usuario_id) | indice | Listado por usuario |
| dispositivos_movil | plataforma, nombre | CHECK nombre no vacio y de 1 a 60 caracteres | Validacion en la base de datos, no solo en codigo (nombrado en minusculas con guiones bajos, ADR-008) |

Los tickets de hub (30 s, un solo uso) viven solo en memoria. `SCHEMA.md` se actualiza en la Fase 1.

### Integraciones

- `Microsoft.AspNetCore.SignalR.Client` (movil). Reconexion con espera creciente propia (no el reintento por defecto).
- Android Keystore y iOS Keychain (APIs del sistema).
- FCM y APNs (diferido: requieren proyecto de Firebase y cuenta de Apple Developer del usuario; se abstraen tras `IProveedorPush`).
- SIPSorcery como receptor de audio (experimental, a verificar en la Fase 6).
- Contratos de `prp-control-rig-hamlib` (`PerfilRadio`, comandos de perfiles y su respuesta).

### Contrato de Errores

| Escenario | Codigo HTTP | Mensaje / cuerpo |
|-----------|-------------|------------------|
| Parametros invalidos (nombre vacio, plataforma desconocida) | 400 | Campo y motivo |
| Credenciales incorrectas, credencial de dispositivo invalida o revocada | 401 | "No autorizado" (sin distinguir causa) |
| Revocar o gestionar un dispositivo ajeno | 403 | "No autorizado"; se registra |
| Dispositivo no encontrado | 404 | "Dispositivo no encontrado" |
| App demasiado antigua | 426 | Version minima requerida y enlace de actualizacion |
| Cuenta bloqueada temporalmente o limite de peticiones | 429 | "Demasiados intentos" con tiempo de espera |
| Radio no disponible (app de casa desconectada) | 503 | "Radio no disponible" |
| Error interno | 500 | Mensaje generico, detalle en log con CorrelationId, sin credenciales |

Los comandos por el hub devuelven `RespuestaRemotoRig` con el mismo contenido de error.

### Delta de arquitectura

**Arquitectura vigente afectada:** `ARQUITECTURA.md` (se crea en `prp-saneamiento-tecnico` o al archivar el primer PRP que llegue; este delta se suma).

- **AÑADIDO:** esquema Bearer y `MovilAutenticacionController` en Web; entidad y tabla `dispositivos_movil`; ticket de hub; `RegistroDispositivosRevocados`; suscripciones de espectro y decodificaciones, latido de PTT y comprobacion de version en el hub del relay; cliente SignalR, almacen seguro y ViewModels en Mobile; ADR nuevo "Autenticacion de la app movil por credencial de dispositivo" (numero siguiente libre al archivar).
- **MODIFICADO:** `HubRelayRig` (de solo cookie a cookie o Bearer), `HubTunelServicio` (espectro por grupo con navegadores suscritos por defecto), cabecera y alcance de `VentanaPrincipalMobileViewModel` (ya incluye control de radio remoto; sigue sin control de hardware local).
- **ELIMINADO:** nada.

Invariantes: la Web sigue sin acceder a hardware (ADR-007) y no puede aprobar perfiles; Mobile no referencia `Nativo.Rig`, `Nativo.Audio` ni `Escritorio`; la contrasena no sale de la peticion de login; ninguna credencial llega al Servicio de casa. El cambio de autenticacion es un cambio de seguridad: se revisa con `/project:seguridad` al terminar la Fase 2 y la Fase 4.

---

## Blueprint (Fases)

### Fase 0: Linea base
**Objetivo:** Proteger lo que ya funciona (Art. 5 y 7).
**Entregable:** `docs/specs/movil-control-remoto.md` con el comportamiento vigente del relay web (hub, comandos, aislamiento por usuario) y de la app movil (3 paneles); tests de caracterizacion de `HubRelayRig`, `HubTunelServicio` y `VentanaPrincipalMobileViewModel` que pasan antes de cambiar nada. Verificar Art. 22 del paquete SignalR cliente.

### Fase 1: Autenticacion de dispositivos en el servidor
**Objetivo:** Que un telefono pueda iniciar sesion y renovarla de forma segura.
**Entregable:** `DispositivoMovil`, `ServicioDispositivosMovil`, `MovilAutenticacionController`, rotacion con ventana de gracia, bloqueo por intentos (politica de Identity) y limites de peticiones por direccion, invalidacion de todos los dispositivos al cambiar la contrasena (marca de seguridad de Identity), cierre de sesion en todos los dispositivos, aviso de dispositivo nuevo, cifrado del identificador de push, comprobacion y persistencia de las claves de Data Protection, migracion preparada y diferida, `SCHEMA.md`, vista "Mis dispositivos moviles" con la ayuda del Art. 12, tests de seguridad (reutilizacion, revocacion, aislamiento entre usuarios, sin credenciales en logs, concurrencia en la renovacion).
**Depende de:** Fase 0

### Fase 2: Hub del relay para el movil
**Objetivo:** Conectar con Bearer y ticket, con suscripciones, latido y version.
**Entregable:** `HubRelayRig` con cookie o Bearer, ticket de un solo uso con su esquema de autenticacion y enmascarado en registros, comprobacion del registro de revocados en cada comando, revocacion inmediata (cierre de conexion), suscripcion de espectro y decodificaciones, enrutado del latido de PTT hacia el coordinador del Servicio, comprobacion de version (version del protocolo, version minima de app y lista de funciones del servidor), grupos de espectro en `HubTunelServicio` con navegadores suscritos por defecto (prueba de que el navegador actual sigue recibiendo espectro sin cambios); `/project:seguridad`.
**Depende de:** Fase 1 y `prp-control-rig-hamlib` Fase 4 para el latido (las demas piezas de la fase no dependen de el)

### Fase 3: Cliente base en la app movil
**Objetivo:** Sesion, almacen seguro, navegacion y conexion.
**Entregable:** `ServicioSesionMovil`, `IAlmacenSeguroCredencial` con implementacion en memoria para tests y las de Android e iOS, `ClienteRelayMovil` con reconexion, pantalla de conexion, pestanas nuevas, ajustes (servidor, dispositivos, consumo, temas, idioma), aviso de operacion remota.
**Depende de:** Fase 2

### Fase 4: Panel de radio y PTT
**Objetivo:** Operar la radio.
**Entregable:** `PanelRadioMobileViewModel` y vista con frecuencia (teclado, pasos y favoritas locales), modo, perfiles, medidores con aviso de SWR, PTT armado con biometria opcional, latido y liberacion en segundo plano (visible solo si el coordinador de PTT del Servicio existe), aviso de operacion remota, registro local de transmisiones exportable, modo una mano y modo portatil, accesibilidad; `/project:seguridad`.
**Depende de:** Fase 3 y `prp-control-rig-hamlib` Fase 4 (coordinador de PTT)

### Fase 5: Waterfall, decodificaciones y bajo consumo
**Objetivo:** Ver la actividad en vivo gastando poco.
**Entregable:** `WaterfallMobileControl`, toque para sintonizar, lista de decodificaciones con filtros (indicativo, banda, modo y solo CQ) y exportacion a texto, modo de bajo consumo, contador de datos por sesion y por dia, pausa en segundo plano.
**Depende de:** Fase 4

### Fase 6: Alertas, push y audio
**Objetivo:** Avisos y audio de recepcion.
**Entregable:** alertas dentro de la app, `IProveedorPush` y registro en el servidor (envio real diferido; `prp-servicios-en-linea` se engancha a este contrato), audio de recepcion por WebRTC como funcion experimental con interruptor (si resulta inviable, se documenta y pasa a PRP futuro; si exige un paquete nuevo en Mobile, por ejemplo SIPSorcery que ya usa el Servicio, pasa por Art. 22).
**Depende de:** Fase 5

### Fase 7: Demostracion, calidad y pruebas
**Objetivo:** Poder probarlo todo sin hardware y dejar guias para el usuario.
**Entregable:** `RadioSimulada` y modo demostracion, guia de prueba en emulador Android y en iOS (via `prp-pruebas-hardware-real`), entradas en `PENDIENTES.md`.
**Depende de:** Fase 5

### Fase 8: Cierre
**Objetivo:** Documentar y archivar.
**Entregable:** ADR, `docs/specs/movil-control-remoto.md`, `ARQUITECTURA.md`, CHANGELOG.md, ESTRUCTURA.md, SCHEMA.md, DEUDA.md.
**Depende de:** Fases 6 y 7

---

## Pre-Mortem

1. **Riesgo de seguridad:** un telefono perdido o una credencial robada permite a un tercero transmitir con la radio del usuario (con su indicativo).
2. **Riesgo funcional:** la radio queda transmitiendo porque la red movil se cae sin que el servidor lo note (la conexion parece viva), o el movil duerme la app con el PTT pulsado.
3. **Riesgo operativo:** la rotacion de la credencial de renovacion expulsa al usuario legitimo (dos peticiones simultaneas o reintentos por mala red), o las claves de firma de los tokens se pierden al reiniciar el servidor y todos los telefonos quedan sin sesion.

**Mitigaciones:**
- Riesgo 1: almacen seguro del sistema, credencial revocable por dispositivo y desde la web, caducidad a 30 dias de inactividad y 90 absolutos, PTT armado y mantener pulsado, biometria opcional para armar, aprobacion local de perfiles (el atacante no puede reconfigurar la radio), limite de 180 s, registro de transmisiones y aviso al propietario de transmisiones desde un dispositivo nuevo.
- Riesgo 2: latido de 500 ms con liberacion a los 2 s en el Servicio (no depende del tiempo de espera de SignalR), liberacion en segundo plano y al bloquear, vigilante de 180 s en el Servicio y copia en la Web, pruebas con corte de red simulado.
- Riesgo 3: ventana de gracia de 60 s que devuelve el mismo resultado ante la credencial anterior, sin revocar; las claves de proteccion de datos del servidor deben persistir (a verificar en produccion y anotar en `PENDIENTES.md`; si no persisten, se persisten en la Fase 1); prueba de concurrencia en la renovacion.

---

## Ampliaciones propuestas (3 rondas)

### Ronda 1 — Lo que falta

- **R1.1 Teclado de frecuencia y pasos configurables:** entrada numerica directa, pasos de 10 Hz a 100 kHz y gesto de arrastre sobre la frecuencia. *Incorporada* (Panel de radio remoto, Fase 4).
- **R1.2 Frecuencias favoritas y memorias:** lista editable de frecuencias y modos, sincronizada entre dispositivos del usuario. *Incorporada como lista local* (Fase 4); la sincronizacion entre dispositivos pasa a PRP futuro.
- **R1.3 Medidores S, SWR y ALC con avisos:** aviso visual y vibracion si el SWR supera un umbral configurable (por defecto 3.0). *Incorporada* (Panel de radio remoto, Fase 4).
- **R1.4 Cierre de sesion en todos los dispositivos:** un boton para revocar todos a la vez. *Incorporada* (Gestion y revocacion de dispositivos, Fase 1).
- **R1.5 Filtros de decodificaciones por banda, modo y "solo CQ" y exportacion a texto.** *Incorporada* (Decodificaciones remotas, Fase 5).
- **R1.6 Contador de datos por sesion y por dia.** *Incorporada* (Modo de bajo consumo, Fase 5).

### Ronda 2 — Lo que se escapa a otros programas y usuarios

- **R2.1 Accesibilidad completa:** lector de pantalla, texto grande, vibracion distinta para transmitir y para soltar, indicadores no solo de color. *Incorporada* (Temas, idioma y accesibilidad, Fase 4).
- **R2.2 Modo portatil (POTA/SOTA/coche):** tema de alto contraste y brillo bajo, botones extra grandes, pantalla siempre encendida opcional. *Incorporada* como variante de una mano y alto contraste (Fase 4).
- **R2.3 Tableta y horizontal:** disposicion en dos columnas (panel y waterfall). *Incorporada* como horizontal usable (Fase 4); la disposicion especifica de tableta pasa a PRP futuro.
- **R2.4 Toque en un spot o decodificacion para sintonizar y abrir la ficha del indicativo.** *Incorporada* (Decodificaciones remotas, Fase 5).
- **R2.5 Registro rapido de QSO desde el movil tras una decodificacion**, con envio al logbook. *PRP futuro* (`prp-movil-logbook-offline`): requiere resolver conflictos de sincronizacion.
- **R2.6 Relojes de Wear OS y Apple Watch** como mando de PTT. *PRP futuro*, por seguridad y por requerir otras plataformas.

### Ronda 3 — Lo que nadie ha pensado

- **R3.1 Modo demostracion sin servidor:** radio simulada local para probar la app y para el emulador. *Incorporada* (Fase 7).
- **R3.2 Aviso legal de operacion remota y registro local de transmisiones exportable**, util ante una consulta de la autoridad. *Incorporada* (Fase 4).
- **R3.3 Biometria opcional para armar el PTT** (huella o rostro del sistema). *Incorporada* (PTT remoto seguro, Fase 4).
- **R3.4 Aviso al propietario cuando se estrena un dispositivo nuevo** (mensaje en la web y marca en la lista). *Incorporada* (Fase 1).
- **R3.5 Actualizacion segura:** comprobacion de version y enlace de descarga firmados por el servidor, sin descargar ejecutables desde la app. *Incorporada* como comprobacion de version (Fase 2).
- **R3.6 Fijado de la clave publica del servidor (certificate pinning) con respaldo:** reduce el riesgo de interceptacion, pero los certificados de Let's Encrypt rotan y un error bloquea a todos los telefonos. *PRP futuro* (`prp-seguridad-avanzada`).
- **R3.7 Audio de transmision (voz) desde el movil:** microfono del telefono hacia la radio. *PRP futuro* (`prp-movil-voz-remota`): exige latencia, cancelacion de eco y un modelo de seguridad propio.
- **R3.8 Uso sin conexion:** el logbook, el mapa y la propagacion ya funcionan sin red; el panel de radio muestra el ultimo estado conocido marcado como "sin conexion". *Incorporada* (Reconexion y estados degradados, Fase 3).

**Para ROADMAP (PRP futuros a anotar):** `prp-movil-logbook-offline`, `prp-movil-voz-remota`, `prp-seguridad-avanzada`, sincronizacion de memorias y favoritas entre dispositivos, disposicion de tableta y relojes.

---

## Verificacion de Implementacion

- **Calidad de codigo:** compila sin errores ni warnings nuevos; sin `var`; null safety; metodos publicos con `/// <summary>`.
- **Funcionalidad:** cumple todos los Criterios de Exito de la Parte A; flujo principal y casos limite cubiertos con el servidor de pruebas y la radio simulada.
- **Testing:** tests unitarios (servicios, ViewModels, conversores) e integracion (hub con Bearer, revocacion, rotacion con concurrencia, latido de PTT) con `[Trait("Category", "Integration")]`; todos pasan. El test flaky conocido de IA no cuenta como regresion.
- **Convergencia:** el bucle (Paso 4.5) cerro con 0 escenarios del delta sin cubrir y 0 tests rojos.
- **Spec y arquitectura vivas:** `docs/specs/movil-control-remoto.md` y `ARQUITECTURA.md` sincronizados; `lint_specs.py` sin errores.
- **Integracion:** servicios registrados en DI de Web y Mobile; migracion preparada (no aplicada en produccion); `SCHEMA.md` actualizado.
- **Seguridad:** `/project:seguridad` tras las Fases 2 y 4; 0 credenciales en logs; sin contrasena persistida en el telefono.
- **Documentacion:** CHANGELOG.md, ESTRUCTURA.md, ADR, guias de prueba, entradas en `PENDIENTES.md` (prueba en telefono real y emulador, cuentas de FCM y APNs, aplicar la migracion, persistencia de claves de Data Protection en produccion, revisar si el proxy inverso registra la URL del hub con el ticket, esconder el boton de PTT hasta que exista el coordinador del Servicio).
- **Consistencia de nombrado** entre capas (Art. 23) e i18n aplicado (Art. 1).

---

## Aprendizajes

> Se llena DURANTE la implementacion. No borrar.

### Gotchas
- `HubRelayRig` solo acepta hoy sesion de navegador; la app nativa necesita su propio esquema.
- Los tiempos por defecto de SignalR no sirven para liberar el PTT en 2 s.
- `HubTunelServicio` envia espectro a todos los clientes del usuario sin suscripcion.

### Anti-Patrones Descubiertos
- El movil solo era un lector de logbook: ningun proyecto Mobile habla con la web en tiempo real.

### Soluciones Utiles
- (pendiente)
