# Especificacion: App movil de control remoto (sesion por dispositivo, panel de radio, PTT, espectro y decodificaciones)

> **Spec viva del PRP `prp-movil-control-remoto`.** Describe el comportamiento ACTUAL de la autenticacion del movil en la Web y de la app movil (Avalonia, `RadioAficionado.Mobile`). Lo que exige un telefono o una cuenta externa esta marcado como NO verificado y figura en `PENDIENTES.md`.

**Area:** Movil y relay remoto
**Ultima actualizacion:** 2026-11-27 (puesta al dia: migracion `dispositivos_movil` aplicada en produccion el 2026-11-26, API movil de estacion, emergencias e indicativos; antes 2026-11-25, PRP: prp-movil-control-remoto)

---

# PARTE 1 — SERVIDOR (Web)

## Requisito: Inicio de sesion por dispositivo

El sistema DEBE permitir iniciar sesion desde la app movil con las credenciales de la cuenta y emitir una credencial propia del dispositivo, sin guardar nunca la contrasena en el telefono ni en la base de datos.

### Escenario: Credenciales validas
- **CUANDO** el usuario inicia sesion con credenciales validas
- **ENTONCES** el telefono recibe un token de acceso de 15 minutos y una credencial de renovacion, y en la base de datos solo queda el hash SHA-256 de esta

### Escenario: Credenciales incorrectas
- **CUANDO** el usuario o la contrasena son incorrectos
- **ENTONCES** la respuesta es 401 identica para usuario desconocido y contrasena mala y no se crea ningun dispositivo

### Escenario: Bloqueo por intentos
- **CUANDO** hay 5 intentos fallidos seguidos para una cuenta
- **ENTONCES** el inicio de sesion se bloquea (429 con tiempo de espera) incluso con la contrasena correcta

### Escenario: Limite por direccion
- **CUANDO** una misma direccion supera los intentos de inicio de sesion por minuto configurados
- **ENTONCES** se responde 429 sin tocar la cuenta

### Escenario: App antigua
- **CUANDO** la version de la app es inferior a la minima del servidor
- **ENTONCES** se responde 426 y no se emite ninguna credencial

## Requisito: Sesion persistente y renovada

El sistema DEBE mantener la sesion del telefono hasta 30 dias de inactividad (90 absolutos) y renovar la credencial rotandola, invalidando credenciales robadas o reutilizadas.

### Escenario: Rotacion y ventana de gracia
- **CUANDO** se renueva con la credencial vigente
- **ENTONCES** se emite una credencial nueva y la anterior devuelve la misma respuesta durante 60 s (reintentos por mala red)

### Escenario: Reutilizacion
- **CUANDO** se usa una credencial ya consumida fuera de la ventana de gracia
- **ENTONCES** el dispositivo se revoca (tambien la credencial nueva) y se pide iniciar sesion de nuevo

### Escenario: Renovaciones simultaneas
- **CUANDO** llegan dos renovaciones a la vez con la misma credencial
- **ENTONCES** ambas devuelven la misma respuesta y el dispositivo no se revoca

### Escenario: Caducidad
- **CUANDO** pasan 30 dias sin usar el dispositivo
- **ENTONCES** la renovacion se rechaza con 401

### Escenario: Cambio de contrasena
- **CUANDO** el usuario cambia su contrasena
- **ENTONCES** todos sus dispositivos quedan invalidados y sus conexiones abiertas se cierran en menos de 10 s

## Requisito: Gestion y revocacion de dispositivos

El sistema DEBE permitir ver los dispositivos autorizados (nombre, sistema, alta, ultimo uso) y revocar cualquiera, desde la web (con cookie y antifalsificacion) y desde la app (con Bearer).

### Escenario: Revocar uno
- **CUANDO** el propietario revoca un dispositivo
- **ENTONCES** sus peticiones y su ticket se rechazan con 401, no puede renovar y su conexion abierta se cierra

### Escenario: Dispositivo de otro usuario
- **CUANDO** un usuario intenta revocar un dispositivo ajeno
- **ENTONCES** se responde 403, el dispositivo no se toca y se registra el intento

### Escenario: Cerrar sesion en todos
- **CUANDO** el usuario pide cerrar sesion en todos los dispositivos
- **ENTONCES** todos quedan revocados y ninguno puede operar ni renovar

### Escenario: Dispositivo nuevo
- **CUANDO** un dispositivo se da de alta
- **ENTONCES** aparece marcado como "nuevo" en la web hasta que el propietario lo confirma

### Escenario: Aislamiento
- **CUANDO** un usuario lista sus dispositivos
- **ENTONCES** solo ve los suyos

## Requisito: Conexion al hub con ticket

El sistema DEBE conectar la app al hub del relay con un ticket de un solo uso y 30 s, sin poner el token en la direccion.

### Escenario: Ticket valido
- **CUANDO** el telefono pide un ticket con un token vigente y conecta con el
- **ENTONCES** la conexion se establece y el ticket queda consumido

### Escenario: Ticket reutilizado o inventado
- **CUANDO** se usa un ticket ya consumido, caducado o inventado
- **ENTONCES** la conexion se rechaza

### Escenario: Comando de otro usuario
- **CUANDO** un movil envia un comando con el identificador de otro usuario
- **ENTONCES** el hub lo rechaza y la radio del otro usuario no recibe nada

### Escenario: Sin credenciales en los registros
- **CUANDO** se inicia sesion, se renueva y se pide un ticket
- **ENTONCES** ni la contrasena, ni el token, ni la credencial de renovacion, ni el ticket aparecen en los registros

## Requisito: Suscripciones, version y latido por el relay

El sistema DEBE repartir el espectro y las decodificaciones solo a las conexiones suscritas, permitir un nivel de bajo consumo y encaminar el latido del PTT del movil al coordinador de la app de casa.

### Escenario: Navegadores por defecto
- **CUANDO** un navegador se conecta al hub
- **ENTONCES** queda suscrito al espectro (10 lineas por segundo) y a las decodificaciones sin cambiar su comportamiento anterior

### Escenario: Movil sin suscripcion
- **CUANDO** un movil se conecta
- **ENTONCES** no recibe espectro ni decodificaciones hasta que los pide

### Escenario: Bajo consumo
- **CUANDO** el movil pide 2 lineas por segundo o menos
- **ENTONCES** recibe 2 lineas por segundo con la resolucion reducida a 512 bins como maximo (menos de 5 KB por segundo)

### Escenario: Identidad del cliente de PTT
- **CUANDO** un comando llega del movil
- **ENTONCES** el servidor sustituye cualquier `clienteId` por `movil:<dispositivo>` y descarta `forzar`

---

# PARTE 2 — APP MOVIL

## Requisito: Almacen seguro de la credencial

La app DEBE guardar la credencial del dispositivo unicamente en el almacen seguro del sistema y nunca la contrasena.

### Escenario: Inicio de sesion correcto
- **CUANDO** el login tiene exito
- **ENTONCES** se guarda solo la credencial del dispositivo en el almacen seguro y la contrasena solo viaja en la peticion de login

### Escenario: Sin almacen seguro
- **CUANDO** el almacen seguro no esta disponible
- **ENTONCES** la app no guarda nada, informa y pide iniciar sesion cada vez

### Escenario: Cerrar sesion
- **CUANDO** el usuario cierra sesion
- **ENTONCES** la credencial se borra del telefono y se revoca en el servidor

### Escenario: Servidor no seguro
- **CUANDO** la direccion del servidor no es https (salvo el propio telefono o el alias del emulador)
- **ENTONCES** la app la rechaza y nunca ofrece continuar con un certificado no valido

## Requisito: Panel de radio remoto

La app DEBE mostrar el estado de la radio de casa y permitir cambiar frecuencia, modo, banda, VFO, split y potencia.

### Escenario: Estado en vivo
- **CUANDO** el usuario abre el panel con la radio conectada
- **ENTONCES** ve frecuencia, modo, banda, potencia, S-meter, SWR y ALC actualizados

### Escenario: Orden rechazada
- **CUANDO** una orden es rechazada
- **ENTONCES** el panel muestra el motivo y pide el estado real de la radio

### Escenario: Frecuencia tecleada o por pasos
- **CUANDO** el usuario teclea una frecuencia (MHz, kHz o Hz) o elige un paso de 10 Hz a 100 kHz
- **ENTONCES** la radio sintoniza el valor tecleado o se mueve por el paso elegido

### Escenario: Radio no disponible
- **CUANDO** la app de casa no esta conectada
- **ENTONCES** se muestra "radio no disponible" y no se ofrecen los controles de transmision

### Escenario: SWR alto
- **CUANDO** el SWR supera el umbral configurado (3.0 por defecto)
- **ENTONCES** el panel avisa con texto, icono, alerta dentro de la app y vibracion opcional

### Escenario: Favoritas
- **CUANDO** el usuario guarda una frecuencia favorita
- **ENTONCES** queda en su lista local con modo y nombre y se sintoniza con un toque

### Escenario: Satelites
- **CUANDO** hay un seguimiento de satelite activo en la radio de casa
- **ENTONCES** el panel muestra satelite, azimut y elevacion en solo lectura

## Requisito: PTT remoto seguro desde el movil

La app DEBE permitir transmitir solo mientras se mantiene pulsado el boton, con armado previo, latido de 500 ms y liberacion garantizada.

### Escenario: Sin armar
- **CUANDO** el PTT no esta armado
- **ENTONCES** pulsar el boton no transmite y se indica como armarlo

### Escenario: Mantener pulsado
- **CUANDO** el usuario mantiene pulsado el boton con el PTT armado
- **ENTONCES** la radio transmite, el telefono envia un latido cada 500 ms y al soltar se envia la orden de liberar

### Escenario: Telefono mudo
- **CUANDO** el telefono deja de enviar el latido durante 2 s mientras se transmite
- **ENTONCES** la app de casa libera el PTT

### Escenario: Segundo plano
- **CUANDO** la app pasa a segundo plano o se bloquea la pantalla transmitiendo
- **ENTONCES** se libera el PTT antes de suspenderse y el PTT queda desarmado

### Escenario: Corte de conexion
- **CUANDO** se corta la conexion transmitiendo
- **ENTONCES** el PTT se da por liberado, queda desarmado y no se reanuda al reconectar

### Escenario: Biometria
- **CUANDO** el usuario ha activado la biometria para armar y la confirmacion falla o no esta disponible
- **ENTONCES** el PTT sigue sin armar

### Escenario: Otro cliente transmite
- **CUANDO** otro cliente del mismo usuario mantiene el PTT
- **ENTONCES** el boton se deshabilita y se explica

### Escenario: Limite de transmision
- **CUANDO** la app de casa libera el PTT por el limite de 180 s o por falta de latido
- **ENTONCES** el panel lo refleja y avisa de la causa

### Escenario: Aviso de operacion remota y registro
- **CUANDO** el usuario arma el PTT por primera vez
- **ENTONCES** debe aceptar una vez el aviso de operacion remota y cada transmision se anota en el registro local con hora, duracion y causa, exportable sin datos de acceso

## Requisito: Perfiles de radio desde el movil

La app DEBE listar los perfiles y activar uno aprobado, sin poder aprobar nunca perfiles.

### Escenario: Activar un perfil aprobado
- **CUANDO** el usuario activa un perfil aprobado
- **ENTONCES** la radio cambia de perfil y el panel recarga la lista

### Escenario: Perfil pendiente
- **CUANDO** el perfil esta pendiente de aprobacion en el PC de casa
- **ENTONCES** la app no lo activa y lo explica

### Escenario: Radio transmitiendo
- **CUANDO** el usuario activa un perfil con la radio transmitiendo
- **ENTONCES** la app pide confirmacion antes de enviar la orden

### Escenario: Sin aprobacion desde el movil
- **CUANDO** se busca una orden para aprobar perfiles en el contrato remoto
- **ENTONCES** no existe

## Requisito: Espectro y decodificaciones remotos

La app DEBE mostrar el espectro y las decodificaciones de la radio de casa con toque para sintonizar, filtros y bajo consumo.

### Escenario: Pestana abierta
- **CUANDO** el usuario abre la pestana del espectro
- **ENTONCES** la app pide el espectro al servidor y al salir de la pestana lo deja de pedir

### Escenario: Toque para sintonizar
- **CUANDO** el usuario toca el espectro
- **ENTONCES** la radio sintoniza la frecuencia tocada redondeada al paso elegido

### Escenario: Bajo consumo
- **CUANDO** el modo de bajo consumo esta activo
- **ENTONCES** se pide el nivel de resolucion reducida y el contador de datos muestra el consumo de la sesion y del dia

### Escenario: Segundo plano sin datos
- **CUANDO** la app esta en segundo plano
- **ENTONCES** no recibe espectro ni decodificaciones

### Escenario: Filtros de decodificaciones
- **CUANDO** el usuario filtra por indicativo, banda, modo o solo CQ
- **ENTONCES** la lista muestra solo las que cumplen todos los filtros activos

### Escenario: Exportar y sintonizar
- **CUANDO** el usuario exporta la lista o toca una decodificacion
- **ENTONCES** obtiene un archivo de texto con las visibles o la radio sintoniza la frecuencia de esa decodificacion

## Requisito: Reconexion y estados degradados

La app DEBE reconectar sola ante cortes de red con espera creciente y mostrar siempre el estado de la conexion.

### Escenario: Espera creciente
- **CUANDO** se corta la conexion
- **ENTONCES** la app reintenta con esperas de 1, 2, 4, 8, 16 y 30 s (tope) y pide un ticket nuevo en cada intento

### Escenario: Pausa de reintentos
- **CUANDO** hay mas de 10 reintentos fallidos seguidos
- **ENTONCES** la app pausa los reintentos automaticos y ofrece reintentar

### Escenario: Recuperacion
- **CUANDO** la conexion se recupera
- **ENTONCES** la app vuelve a pedir las suscripciones y el estado actual y no reanuda ninguna transmision

### Escenario: Sin conexion
- **CUANDO** no hay conexion con el servidor
- **ENTONCES** el panel muestra el ultimo estado conocido con la hora de la ultima actualizacion y sin controles de transmision

### Escenario: Sesion terminada
- **CUANDO** el servidor revoca la sesion o expira la credencial
- **ENTONCES** la app vuelve a la pantalla de inicio de sesion y explica el motivo

### Escenario: Version incompatible
- **CUANDO** el servidor exige una version mas reciente de la app
- **ENTONCES** la app lo explica y no ejecuta comandos

## Requisito: Temas, idioma y accesibilidad

La app DEBE ofrecer los temas del proyecto sin colores fijos, espanol e ingles, objetivos tactiles de al menos 44 y ser utilizable con lector de pantalla.

### Escenario: Cambio de tema
- **CUANDO** el usuario cambia de tema
- **ENTONCES** todas las pantallas y el waterfall lo aplican en caliente, porque solo usan tokens de tema

### Escenario: Cambio de idioma
- **CUANDO** el usuario cambia entre espanol e ingles
- **ENTONCES** todos los textos de las pestanas nuevas cambian sin reiniciar

### Escenario: Lector de pantalla
- **CUANDO** el lector de pantalla esta activo
- **ENTONCES** cada boton tiene nombre y el estado del PTT se anuncia como texto

### Escenario: Modos de operacion
- **CUANDO** el usuario activa el modo de una mano o el modo portatil
- **ENTONCES** los controles se agrupan en el lado elegido, o se aplica el alto contraste con botones ampliados y pantalla encendida opcional

## Requisito: Modo demostracion sin servidor

La app DEBE ofrecer una radio simulada local para probar toda la interfaz sin servidor ni radio.

### Escenario: Demostracion
- **CUANDO** el usuario elige el modo demostracion
- **ENTONCES** el panel, el espectro y las decodificaciones funcionan con datos simulados marcados como DEMO y no se contacta con ningun servidor

### Escenario: PTT simulado
- **CUANDO** se transmite en la demostracion
- **ENTONCES** la radio simulada suelta el PTT a los 2 s sin latido y a los 180 s, como la real

## Requisito: Alertas y push

La app DEBE avisar dentro de la app de los eventos relevantes y dejar preparado el registro push.

### Escenario: Alertas dentro de la app
- **CUANDO** la app de casa se desconecta, el PTT se libera por una causa ajena al usuario, el SWR sube o la conexion se recupera
- **ENTONCES** aparece una alerta con hora, texto e icono

### Escenario: Push no disponible
- **CUANDO** no hay proveedor push configurado
- **ENTONCES** los ajustes lo explican y no se registra ningun identificador

---

# PARTE 3 — CARENCIAS CONOCIDAS (sin requisito aun)

- El envio real de notificaciones push (FCM, APNs), el audio de recepcion por WebRTC y el fijado de certificado no estan construidos (ver `DEUDA.md` y `PENDIENTES.md`).
- Proponer perfiles nuevos o editados desde el movil no esta construido (el panel solo activa perfiles aprobados).
- La tasa de lineas por segundo del modo normal se aplica en el telefono (descarta lineas); el servidor envia 10 por segundo a todos los clientes de ese nivel.
- El estado de tickets, revocados y limitador vive en memoria: vale para una sola instancia de la Web.
- Las pestanas anteriores (Logbook, Mapa, Propagacion) siguen con textos solo en espanol.

## Requisito: API movil de estacion, emergencias e indicativos

El sistema DEBE ofrecer al movil los puntos `api/movil/estacion/*`, `api/movil/emergencias/mensajes` y `api/movil/servicios/indicativo/{x}` con el token Bearer del dispositivo, y NO DEBE devolver datos que la Web no tiene (el buzon de emergencias es solo transito: ADR-043).

### Escenario: Estacion compartida
- **CUANDO** el movil usa `mis`, `unirse`, `{propietario}/estado`, `{propietario}/turno/pedir`, `{propietario}/turno/liberar` o `{propietario}/aviso-legal`
- **ENTONCES** se aplican las reglas de `docs/specs/estacion-compartida.md` (aviso legal obligatorio, 404 uniforme, permisos por rol)
- **Test:** tests/RadioAficionado.Web.Tests/Movil/ApiMovilEstacionIntegracionTests.cs

### Escenario: Emergencias
- **CUANDO** el movil envia un mensaje de emergencia a la Web
- **ENTONCES** la Web lo deja en su buzon de transito (200, ADR-043) y lo entrega a la estacion de casa del propietario; si la tabla del buzon no existe contesta 503 `emergencias_no_disponibles` y la app lo conserva en su cola como pendiente (tambien trata 501 igual). Detalle en `docs/specs/emergencias.md`
- **Test:** tests/RadioAficionado.Web.Tests/Movil/BuzonEmergenciasMovilIntegracionTests.cs

### Escenario: Indicativo
- **CUANDO** el movil consulta un indicativo
- **ENTONCES** recibe datos deducidos del prefijo marcados `aproximado`, sin direccion ni correo, con un limite de 120 consultas por minuto y persona
- **Test:** tests/RadioAficionado.Web.Tests/Movil/ApiMovilEstacionIntegracionTests.cs
