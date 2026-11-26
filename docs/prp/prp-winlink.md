# PRP: Winlink (correo por radio y por Internet) con buzon propio y pasarela Pat

**Fecha:** 2026-11-23
**Autor:** Claude (con Felipe Costales)
**Estado:** Borrador (decisiones tomadas con las opciones recomendadas, Regla 1 del proyecto)
**Veredicto:** go
**Proyecto:** RadioAficionado

---

# PARTE A — QUE (sin tecnologia)

## Objetivo

Que el radioaficionado redacte, envie, reciba y archive correo de Winlink desde la app, por Internet o por radio (packet y ARDOP), con un buzon propio que funciona sin conexion, plantillas, credenciales protegidas y sin salir de su equipo, y sin tener que usar otro programa para el correo.

## Por Que

| Problema | Solucion |
|----------|----------|
| Para usar Winlink hay que instalar y aprender otro programa, aparte de la app | Buzon, redaccion y sesiones dentro de la app |
| Sin conexion no se puede preparar el correo: hay que esperar a tener enlace | Redactar y dejar en cola sin conexion; el envio ocurre cuando hay sesion |
| Las contrasenas de Winlink quedan en ficheros de configuracion legibles de otros programas | Se guardan cifradas y solo existen en claro durante la sesion, en una carpeta privada |
| Los mensajes de emergencia pueden contener datos personales y quedan sin proteccion en el disco | Cifrado opcional del buzon en reposo |
| Cada mensaje se escribe a mano, cada vez igual | Plantillas y libreta de direcciones |
| No se sabe cuanto tardara un envio por radio ni si el adjunto es demasiado grande | Estimador de tamano y tiempo por modo, con avisos |
| Si una sesion falla no se sabe por que | Bitacora de sesiones con causa y accion recomendada |
| Probar Winlink exige un enlace real | Servidor simulado para probar y para demostraciones |

## Criterios de Exito

- [ ] El 100 % de los mensajes redactados sin conexion permanece tras un cierre brusco de la aplicacion (prueba con corte forzado).
- [ ] Una sesion contra un servidor simulado entrega 20 mensajes con 0 perdidas y 0 duplicados, y recibe 20 mensajes con 0 duplicados aunque se repita la sesion.
- [ ] 0 apariciones de la contrasena de Winlink en los registros, en la linea de comandos de cualquier proceso lanzado y en ficheros fuera de la carpeta privada de la sesion.
- [ ] El fichero temporal de configuracion con credenciales desaparece en el 100 % de los casos de prueba (fin normal, error, cierre forzado seguido de reinicio).
- [ ] Con el cifrado en reposo activo, 0 cuerpos y 0 adjuntos legibles en el fichero de base de datos en la prueba de inspeccion.
- [ ] Mostrar la bandeja de entrada con 5000 mensajes tarda menos de 1 s.
- [ ] Una sesion no deja ningun proceso huerfano al cerrar la app (0 procesos tras el cierre en la prueba).
- [ ] Cada fallo de sesion (sin conexion, credenciales rechazadas, pasarela ausente, TNC sin respuesta, tiempo agotado) muestra que paso y que hacer, sin perder mensajes.

**Criterios como escenario:**

- [ ] **CUANDO** el usuario redacta un mensaje sin conexion **ENTONCES** queda guardado en la cola de salida y se enviara en la proxima sesion.
- [ ] **CUANDO** el usuario inicia una sesion **ENTONCES** se envian los mensajes en cola, se reciben los pendientes y se muestra el resultado por mensaje.
- [ ] **CUANDO** llega un mensaje que ya existe en el buzon **ENTONCES** no se duplica.
- [ ] **CUANDO** la pasarela no esta instalada **ENTONCES** el usuario puede redactar y encolar, y se explica como instalarla para enviar.
- [ ] **CUANDO** el adjunto supera el umbral de aviso **ENTONCES** se muestra el tiempo estimado por cada modo antes de enviar.

## Restricciones

- Las contrasenas de Winlink y las claves permanecen en el equipo del usuario, cifradas; no se envian a la web publica ni a ningun servidor propio. El buzon no existe en la web publica.
- El contenido de los mensajes que se transmite por radio **no se cifra** (el cifrado es solo para el almacenamiento local y las credenciales): la radioaficion no permite ocultar el sentido de los mensajes. La app lo indica en su ayuda.
- Se respetan las reglas de cada pais sobre trafico de terceros y contenido (sin trafico comercial); la app muestra un aviso, no sustituye al operador.
- El protocolo VARA queda descartado (propietario y solo para Windows). El modo PACTOR queda descartado (requiere modems propietarios).
- La pasarela es un programa externo de terceros, elegido por el usuario: la app no lo incluye en su codigo ni lo descarga por su cuenta.
- No se transmite nada por radio sin que el usuario haya iniciado la sesion y confirmado el aviso legal.
- No se elimina funcionalidad existente sin aprobacion explicita (Art. 5).
- Debe funcionar en Windows; Linux y macOS como plataformas secundarias.

## Dependencias

- Una cuenta de Winlink del usuario (y su contrasena) para cualquier sesion real.
- Un programa de pasarela compatible instalado en el equipo del usuario (se propone Pat, de codigo abierto; prueba real: manual del usuario).
- Para packet: el PRP 6 (enlace con un TNC y exclusion mutua de transmision con APRS).
- Para ARDOP: un modem de software externo, y el PRP 3 (reserva del audio y del PTT del radio compartidos).
- El almacen de credenciales cifradas del PRP 1 (`IAlmacenCredenciales`, ya existe en `Dominio/Interfaces`; se anade `Winlink` al enumerado `ServicioExterno`, hoy LoTW, EQsl, ClubLog y QslPapel).
- El sistema de temas del PRP 2 para las pantallas nuevas.

## Alcance: que entra y que pasa a PRP futuro

| Parte | Decision | Motivo |
|---|---|---|
| Buzon propio, redaccion, plantillas, libreta, cola sin conexion, cifrado en reposo | **Entra** | Es lo que da valor y no depende de nadie |
| Formato de mensaje de Winlink (lectura y escritura de mensajes y adjuntos) | **Entra** | Necesario para hablar con la pasarela |
| Sesion por Internet con la pasarela externa | **Entra** | Permite probar de punta a punta sin radio |
| Sesion por packet a traves de la pasarela y el TNC del PRP 6 | **Entra, condicionada al PRP 6** | Sin el enlace del PRP 6 queda "no disponible" con explicacion |
| Sesion por ARDOP a traves de la pasarela y un modem externo | **Entra como configuracion y gestion del proceso; condicionada al PRP 3** | Sin reserva de audio y PTT queda "no disponible" con explicacion |
| Servidor simulado, informes de diagnostico, sesiones programadas, notificaciones | **Entra** | Pruebas, soporte y comodidad |
| Cliente propio del protocolo de sesion (negociacion, compresion y acceso seguro) sin pasarela externa | **PRP futuro** (`prp-winlink-protocolo-propio`) | Es la parte mas grande y arriesgada; la pasarela externa cubre la necesidad hoy |
| Sesion directa entre dos estaciones sin pasarela de red (par a par) | **PRP futuro** | Depende del protocolo propio |
| Pasarela propia (servidor de radio para otros) | **PRP futuro** | Requiere operacion desatendida y reglas legales propias |
| Formularios de Winlink Express (importar y mostrar sus plantillas) | **PRP futuro** | Los formularios propios los cubre el PRP de emergencias |
| Lista de pasarelas cercanas con propagacion | **PRP futuro** (servicios en linea) | Depende de un servicio externo con acceso propio |
| VARA y PACTOR | **Descartados** | Propietarios |

---

## Comportamiento Esperado

### Flujo Principal

1. El usuario abre el panel de Winlink, configura su indicativo, su contrasena y el tipo de sesion (Internet, packet o ARDOP), e indica donde esta la pasarela.
2. Pulsa "Probar": la app comprueba la pasarela, las credenciales y la ruta elegida y muestra si todo esta bien o que corregir.
3. Redacta un mensaje (con plantilla o libreta), adjunta lo que haga falta y ve el tamano y el tiempo estimado; lo deja en cola.
4. Pulsa "Iniciar sesion" (o programa una): la app envia la cola, recibe lo pendiente y muestra el progreso y el resultado.
5. Lee los mensajes recibidos, responde o reenvia con cita, los archiva o los borra.
6. Consulta la bitacora de sesiones y, si algo fallo, exporta un informe de diagnostico sin contrasenas.

### Casos Limite

- Si la contrasena es incorrecta: la sesion termina con un mensaje claro y los mensajes siguen en cola.
- Si la pasarela no esta instalada o no es el ejecutable esperado: se explica como instalarla o corregir la ruta; se puede seguir redactando.
- Si el ejecutable de la pasarela cambia (nueva version) desde la ultima vez: se avisa antes de usarlo y se pide confirmacion.
- Si la sesion se corta a medias: lo ya entregado no se repite y lo pendiente sigue en cola.
- Si el mismo mensaje llega dos veces: se conserva uno.
- Si el adjunto es demasiado grande para el modo elegido: se advierte con el tiempo estimado y se permite continuar o quitarlo.
- Si el usuario cierra la app durante una sesion: la sesion termina con la app y no queda ningun proceso.
- Si se pierde la clave de cifrado del buzon: el contenido cifrado no se puede leer y se avisa; por eso se ofrece exportar una copia.

---

## Delta de Especificacion

> La spec viva `docs/specs/winlink.md` no existe todavia: todo es AÑADIDO. El unico comportamiento existente que se toca es `ServicioBackup` (fuente opcional): la Fase 0 verifica Pat y ademas caracteriza `ServicioBackup` con tests antes de cambiarlo.

**Spec viva afectada:** `docs/specs/winlink.md`

### AÑADIDO

#### Requisito: Buzon local con carpetas
El sistema DEBE mantener un buzon con las carpetas entrada, salida, enviados, borradores, archivo y papelera, y permitir mover y borrar mensajes.

- **CUANDO** llega un mensaje **ENTONCES** aparece en la entrada como no leido.
- **CUANDO** el usuario archiva un mensaje **ENTONCES** pasa a archivo y deja de verse en la entrada.
- **CUANDO** el usuario borra un mensaje **ENTONCES** pasa a la papelera y puede recuperarse hasta vaciarla.
- **CUANDO** la carpeta esta vacia **ENTONCES** se muestra un estado vacio con una explicacion.

#### Requisito: Redaccion con borradores automaticos
El sistema DEBE permitir redactar, responder y reenviar mensajes con cita, y guardar el borrador automaticamente mientras se escribe.

- **CUANDO** el usuario escribe **ENTONCES** el borrador se guarda sin accion suya.
- **CUANDO** la aplicacion se cierra de golpe **ENTONCES** al reabrir se recupera el borrador.
- **CUANDO** el usuario responde a un mensaje **ENTONCES** el asunto y los destinatarios se rellenan y el texto original se cita.

#### Requisito: Cola de salida y envio diferido
El sistema DEBE guardar los mensajes listos para enviar en una cola con estado (en cola, enviando, enviado, error) y enviarlos en la proxima sesion.

- **CUANDO** el usuario deja un mensaje en cola sin conexion **ENTONCES** queda "en cola".
- **CUANDO** una sesion entrega un mensaje **ENTONCES** pasa a "enviado" con la fecha.
- **CUANDO** una sesion falla antes de entregar un mensaje **ENTONCES** sigue "en cola" y no se pierde.

#### Requisito: Recepcion sin duplicados
El sistema DEBE identificar cada mensaje por su identificador unico y no guardarlo dos veces.

- **CUANDO** llega un mensaje con un identificador ya guardado **ENTONCES** no se duplica.
- **CUANDO** se repite una sesion interrumpida **ENTONCES** no aparecen mensajes repetidos.

#### Requisito: Adjuntos con limites y estimacion
El sistema DEBE permitir adjuntar ficheros, mostrar el tamano total y el tiempo estimado por modo, y avisar al superar un umbral configurable.

- **CUANDO** el usuario adjunta un fichero **ENTONCES** ve el tamano total y el tiempo estimado por modo.
- **CUANDO** el total supera el umbral de aviso **ENTONCES** se muestra un aviso antes de poner el mensaje en cola.
- **CUANDO** el fichero supera el tamano maximo permitido **ENTONCES** se rechaza con el motivo.

#### Requisito: Plantillas de mensaje
El sistema DEBE ofrecer plantillas de mensaje con campos rellenables, incluir algunas de fabrica y permitir crear, editar y borrar las propias.

- **CUANDO** el usuario elige una plantilla **ENTONCES** el mensaje se rellena y quedan los campos para completar.
- **CUANDO** el usuario crea una plantilla **ENTONCES** esta disponible despues de reiniciar.
- **CUANDO** el usuario intenta borrar una plantilla de fabrica **ENTONCES** se le ofrece ocultarla, no borrarla.

#### Requisito: Libreta de direcciones
El sistema DEBE guardar contactos con nombre y direccion y proponerlos al escribir destinatarios.

- **CUANDO** el usuario empieza a escribir un destinatario **ENTONCES** se proponen los contactos que coinciden.
- **CUANDO** el usuario responde a una estacion nueva **ENTONCES** puede guardarla como contacto.

#### Requisito: Busqueda en el buzon
El sistema DEBE permitir buscar por remitente, destinatario, asunto, fecha y, si el cifrado lo permite, texto del cuerpo.

- **CUANDO** el usuario busca un texto del asunto **ENTONCES** ve los mensajes que coinciden en menos de 1 s con 5000 mensajes.
- **CUANDO** el cuerpo esta cifrado (la busqueda de cuerpo solo esta habilitada con el cifrado desactivado) **ENTONCES** se indica que esa busqueda no esta disponible.

#### Requisito: Sesion de correo por Internet
El sistema DEBE enviar y recibir correo por Internet mediante la pasarela externa, mostrando el progreso y el resultado por mensaje.

- **CUANDO** el usuario inicia la sesion **ENTONCES** se envian los mensajes en cola y se reciben los pendientes.
- **CUANDO** no hay conexion a Internet **ENTONCES** la sesion no empieza y se explica la causa.
- **CUANDO** las credenciales son rechazadas **ENTONCES** la sesion termina con el motivo y los mensajes siguen en cola.

#### Requisito: Sesion de correo por packet
El sistema DEBE iniciar una sesion por packet a traves de la pasarela y el TNC configurado, pausando mientras tanto la baliza y la retransmision de APRS.

- **CUANDO** el usuario inicia una sesion por packet **ENTONCES** se pausan la baliza y el digipeater hasta que termine.
- **CUANDO** el TNC no responde **ENTONCES** la sesion termina con la causa y los mensajes siguen en cola.
- **CUANDO** el enlace de TNC del PRP 6 no esta disponible **ENTONCES** esta opcion aparece como no disponible con una explicacion.

#### Requisito: Sesion de correo por ARDOP
El sistema DEBE iniciar una sesion por ARDOP a traves de la pasarela y un modem externo, reservando el audio y el PTT del radio mientras dure.

- **CUANDO** el usuario inicia una sesion por ARDOP **ENTONCES** el audio y el PTT quedan reservados para la sesion y se liberan al terminar.
- **CUANDO** el modem externo no esta disponible **ENTONCES** la sesion no empieza y se explica como iniciarlo.
- **CUANDO** el control compartido del radio no esta disponible **ENTONCES** esta opcion aparece como no disponible con una explicacion.

#### Requisito: Gestion de la pasarela externa
El sistema DEBE lanzar y vigilar la pasarela como proceso externo con parametros fijos, limitar la duracion de la sesion, capturar su salida y terminarla al cerrar la app, sin dejar procesos huerfanos.

- **CUANDO** la sesion supera el tiempo maximo configurado **ENTONCES** se termina el proceso y se informa.
- **CUANDO** se cierra la app **ENTONCES** el proceso de la pasarela termina.
- **CUANDO** al arrancar la app quedan procesos o ficheros de una sesion anterior **ENTONCES** se limpian.
- **CUANDO** la ruta indicada no es el ejecutable esperado **ENTONCES** no se lanza y se explica.

#### Requisito: Verificacion del ejecutable de la pasarela
El sistema DEBE registrar la huella del ejecutable la primera vez que se usa y avisar antes de usarlo si cambia.

- **CUANDO** el usuario usa un ejecutable por primera vez **ENTONCES** se muestra su version y su huella y se pide confirmacion.
- **CUANDO** la huella cambia **ENTONCES** se avisa y se pide confirmacion antes de la sesion.

#### Requisito: Credenciales protegidas
El sistema DEBE guardar la contrasena de Winlink cifrada en el equipo del usuario, ofrecer no guardarla (pedirla en cada sesion) y generar el fichero de configuracion de la pasarela solo durante la sesion, en una carpeta privada, borrandolo siempre al terminar.

- **CUANDO** el usuario guarda la contrasena **ENTONCES** se almacena cifrada y no aparece en ningun fichero legible fuera de la sesion.
- **CUANDO** el usuario elige no guardarla **ENTONCES** se pide al iniciar cada sesion y no se persiste.
- **CUANDO** la sesion termina por cualquier causa **ENTONCES** el fichero con credenciales se borra.
- **CUANDO** se lanza la pasarela **ENTONCES** la contrasena no va en la linea de comandos.

#### Requisito: Cifrado del buzon en reposo
El sistema DEBE ofrecer cifrar el cuerpo y los adjuntos de los mensajes guardados, activado por defecto, y avisar del riesgo de perder la clave.

- **CUANDO** el cifrado esta activo **ENTONCES** el cuerpo y los adjuntos no son legibles en el fichero de base de datos.
- **CUANDO** el usuario desactiva el cifrado **ENTONCES** se pide confirmacion y los mensajes nuevos se guardan en claro.
- **CUANDO** el usuario pide una copia de la clave **ENTONCES** se le guia para guardarla fuera del equipo.

#### Requisito: Contenido por el aire y avisos
El sistema DEBE transmitir el contenido de los mensajes sin cifrarlo y mostrar un aviso sobre trafico de terceros y contenido permitido antes de la primera sesion de radio.

- **CUANDO** el usuario inicia una sesion de radio por primera vez **ENTONCES** debe aceptar el aviso antes de transmitir.
- **CUANDO** se envia un mensaje por radio **ENTONCES** su cuerpo no se cifra.

#### Requisito: Bitacora de sesiones e informe de diagnostico
El sistema DEBE guardar por cada sesion su transporte, destino, duracion, resultado, mensajes enviados y recibidos y bytes, y exportar un informe de diagnostico sin credenciales.

- **CUANDO** termina una sesion **ENTONCES** queda registrada con su resultado.
- **CUANDO** el usuario exporta el informe **ENTONCES** no contiene contrasenas ni cuerpos de mensajes.

#### Requisito: Sesiones programadas y notificaciones
El sistema DEBE permitir programar sesiones por Internet a intervalos elegidos, con un minimo, y avisar de los mensajes nuevos con sonido o aviso visual configurables.

- **CUANDO** hay una sesion programada y llega su hora **ENTONCES** se inicia sola con las mismas comprobaciones.
- **CUANDO** el intervalo elegido es menor que el minimo **ENTONCES** se aplica el minimo y se avisa.
- **CUANDO** llega un mensaje nuevo y los avisos estan activos **ENTONCES** se notifica.
- **CUANDO** las sesiones programadas estan desactivadas **ENTONCES** no se inicia ninguna sin accion del usuario.

#### Requisito: Modo sin pasarela
El sistema DEBE permitir redactar, encolar, leer y buscar aunque la pasarela no este instalada, y solo bloquear el envio con una explicacion.

- **CUANDO** la pasarela no esta instalada **ENTONCES** el usuario puede redactar y encolar.
- **CUANDO** el usuario intenta iniciar una sesion sin pasarela **ENTONCES** se explica como instalarla.

#### Requisito: Exportar e importar mensajes
El sistema DEBE exportar mensajes en el formato propio de Winlink y en texto, e importar mensajes en ese formato.

- **CUANDO** el usuario exporta un mensaje **ENTONCES** obtiene un fichero que otro programa de Winlink puede leer.
- **CUANDO** el usuario importa un fichero valido **ENTONCES** el mensaje aparece en la carpeta elegida sin duplicar.
- **CUANDO** el fichero es invalido **ENTONCES** se explica el motivo y no se altera el buzon.

#### Requisito: Servidor simulado
El sistema DEBE incluir un servidor de Winlink simulado, solo local, para pruebas y demostraciones sin radio ni cuenta.

- **CUANDO** el usuario activa el modo de demostracion **ENTONCES** las sesiones usan el servidor simulado y se indica claramente.
- **CUANDO** el modo de demostracion esta activo **ENTONCES** nada sale a Internet ni a la radio.

#### Requisito: Acceso solo local
El sistema NO DEBE ofrecer el buzon ni las credenciales de Winlink a traves de la web publica y DEBE limitar el acceso al buzon al equipo del usuario.

- **CUANDO** una peticion llega desde fuera del equipo local **ENTONCES** se rechaza.
- **CUANDO** la web publica recibe una peticion de correo de radio **ENTONCES** no existe esa ruta.
- **CUANDO** esta activo el acceso por PIN desde la red local del modo emergencia **ENTONCES** las rutas del buzon y de las credenciales de Winlink siguen rechazando todo lo que no venga del propio equipo.

#### Requisito: Inclusion en la copia de seguridad
El sistema DEBE permitir incluir el buzon en la copia de seguridad de la aplicacion, de forma opcional, y avisar de que la clave de cifrado se guarda aparte.

- **CUANDO** el usuario hace una copia con la opcion activa **ENTONCES** se incluyen mensajes, plantillas y libreta, nunca la contrasena de Winlink.
- **CUANDO** la copia incluye datos cifrados **ENTONCES** se avisa de que sin la clave no podran leerse.
- **CUANDO** la opcion esta desactivada (por defecto) **ENTONCES** el buzon no entra en la copia.

#### Requisito: Cola consultable por otros modulos
El sistema DEBE permitir que otro modulo de la app deje un mensaje en la cola de salida y consulte su estado.

- **CUANDO** otro modulo encola un mensaje **ENTONCES** queda en la cola de salida con su origen indicado y se enviara en la proxima sesion.
- **CUANDO** el modulo consulta el estado **ENTONCES** obtiene en cola, enviando, enviado o error con su motivo.

---

# PARTE B — COMO (tecnico)

## Contexto Tecnico

### Hallazgos de la investigacion

- **No existe codigo de Winlink** en el repositorio: `CONTEXT.md` y `DEUDA.md` no lo mencionan; es una funcion nueva completa.
- **Piezas reutilizables ya existentes:** `ServicioConfiguracionJson` (configuracion local), `ServicioBackup`, los hubs de SignalR del Servicio, el patron de contexto SQLite con migraciones en `Infraestructura.Sqlite`, la normativa por region (ADR-003).
- **Pieza del PRP 1 que ya existe:** `IAlmacenCredenciales` (`Dominio/Interfaces`, verificado); este PRP solo amplia `ServicioExterno`.
- **Piezas planificadas en otros PRP que este usa y que aun no existen:** el gestor de procesos externos con objeto de trabajo y circuit breaker (`GestorProcesoRigctld` del PRP 3, que se generaliza), el enlace con TNC y la reserva de transmision (PRP 6: `IEnlaceTnc`, `ControladorTransmision` e `IReservaTransmision`), el control compartido de radio, audio y PTT (PRP 3). Si alguna no esta al empezar la fase que la usa, la fase crea el minimo y lo anota en `PENDIENTES.md`.
- **Conocimiento previo no verificado en esta sesion** (la Fase 0 lo contrasta con Pat real y con la documentacion oficial de Winlink): Pat es un cliente de Winlink de codigo abierto (licencia MIT), con transportes telnet, packet (AX.25, incluido AGW) y ARDOP, interfaz de linea de comandos y web local, buzon por carpetas (`in`, `out`, `sent`, `archive`) con ficheros en formato B2F, y un fichero de configuracion JSON que incluye la contrasena de acceso seguro. El formato de mensaje B2F es texto con cabeceras (identificador, fecha, tipo, origen, destinos, asunto, longitud del cuerpo, adjuntos) seguido del cuerpo y los adjuntos; el identificador de mensaje tiene un maximo de 12 caracteres. La sesion de correo (negociacion de propuestas, compresion y acceso seguro por desafio) **no se implementa aqui**. Los puertos y el formato de las llamadas de Pat y de los modems ARDOP **no estan verificados**.
- **Otros PRP que tocan lo mismo:** el PRP 18 (emergencias) encola mensajes en este buzon por su canal de Winlink; el PRP 16 (plataforma) y el PRP 18 modifican `ServicioBackup` y el middleware de acceso del Servicio; el PRP 18 define un acceso por PIN desde la red local. Este PRP fija sus limites con ellos en las decisiones de abajo.
- **Cifrado por el aire:** el cifrado del buzon es local; nada cifra lo transmitido (restriccion legal de la radioaficion, no una limitacion tecnica).

### Decisiones tomadas (opciones recomendadas)

| Decision | Eleccion |
|---|---|
| Pasarela | Pat como proceso externo elegido por el usuario; no se incluye ni se descarga |
| Integracion con Pat | Carpeta de trabajo privada por sesion con el formato de buzon de Pat (cola de salida volcada antes, entrada importada despues, carpeta borrada al terminar); si la Fase 0 demuestra que la API local de Pat es estable y no usa ficheros, se prefiere y se anota en el ADR de Winlink |
| Fuente de verdad | El buzon propio (base de datos local); Pat solo ve una copia durante la sesion |
| Datos | Nuevo contexto de base de datos **solo SQLite** (`ContextoCorreoRadio`), separado del compartido: asi el buzon no puede llegar a Postgres ni a la web (ADR-007) |
| Cifrado en reposo | Cuerpo y adjuntos con Data Protection de .NET, activado por defecto; asunto y metadatos en claro para buscar (ajuste para cifrarlos tambien). Comparte con el PRP 18 un unico componente `IProtectorDatosLocales` (Dominio) con un proposito distinto por modulo y un unico anillo de claves exportable; lo crea el primero de los dos PRP que se implemente y el otro lo reutiliza |
| Busqueda en el cuerpo | Solo con el cifrado desactivado; con el cifrado activo la busqueda cubre remitente, destinatario, asunto y fecha (los metadatos en claro) |
| Copia de seguridad | El buzon entra en `ServicioBackup` como fuente opcional (desactivada por defecto, con aviso de la clave); la modificacion de `ServicioBackup` se hace por un punto de extension comun con los PRP 16 y 18 |
| Acceso | Rutas del buzon y de credenciales solo desde el propio equipo (loopback). El acceso por PIN a la red local del PRP 18 NO las incluye: usa una lista cerrada de rutas de emergencias; compartir el buzon en la red local seria una opcion expresa aparte, no incluida aqui |
| Cola desde otros modulos | Interfaz `IEncoladorCorreo` (Dominio) con un caso de uso para encolar un mensaje y consultar su estado; el canal de Winlink del PRP 18 la usa y traduce los estados (EnCola a Pendiente, Enviado a Entregado, Error a Fallido) |
| Valores por defecto | Autoguardado de borrador cada 5 s; tiempo maximo de sesion 30 min; intervalo minimo de sesiones programadas 15 min; umbral de aviso de adjuntos 10 KB y tamano maximo 120 KB por mensaje (valores iniciales **no verificados** contra los limites reales de Winlink; la Fase 0 los contrasta) |
| Credenciales | Almacen cifrado (PRP 1); fichero de configuracion de Pat generado por sesion en una carpeta privada con permisos restringidos al usuario actual (ACL en Windows; 0700 y 0600 en Linux y macOS), nunca en la linea de comandos, borrado siempre y limpieza al arrancar |
| UI | Servicio web local (Razor + vanilla JS) como principal; panel en Escritorio despues |
| Protocolo de sesion propio | PRP futuro; en este PRP solo el codec del formato de mensaje |
| Simulador | Servidor B2F minimo en proceso (solo loopback) para tests y demostracion |
| Verificacion del ejecutable | Huella SHA-256 registrada al primer uso y comparada en cada sesion |

### Arquitectura Afectada

- **Capa Dominio:** `MensajeCorreo`, `AdjuntoCorreo`, `CarpetaCorreo`, `EstadoMensajeCorreo`, `SesionCorreo`, `TransporteCorreo` (Internet, Packet, Ardop), `PlantillaCorreo`, `ContactoCorreo`; interfaces `IRepositorioCorreo`, `IPasarelaCorreo`, `ICodecMensajeB2f`, `IAlmacenCredenciales` (la del PRP 1), `IEstimadorEnvio`.
- **Capa Aplicacion:** casos de uso de redaccion, cola, sesion, importacion con deduplicacion por identificador, busqueda, `EstimadorEnvio` (tamano y tiempo por modo), `PlanificadorSesiones`.
- **Capa Infraestructura:** `CodecMensajeB2f` (lectura y escritura), `PasarelaPat` (gestor de proceso, `ProcessStartInfo.ArgumentList`, generacion de la configuracion temporal, captura y analisis de la salida, tiempo maximo, limpieza de huerfanos y de temporales), `VerificadorEjecutable`, `ServidorB2fSimulado`, `CifradorBuzon`.
- **Infraestructura.Sqlite:** `ContextoCorreoRadio` con su propia carpeta de migraciones y migracion revisada (Art. 15).
- **Servicio:** controlador API local y vistas Razor (bandeja, redaccion, plantillas, libreta, sesiones, bitacora, ajustes), hub de progreso de sesion, tarea en segundo plano para sesiones programadas.
- **Escritorio:** `PanelWinlinkViewModel` y vista Avalonia (fase posterior de la propia UI).
- **Web publica:** sin cambios. El buzon no existe alli.

### Modelo de Datos

Nuevo contexto `ContextoCorreoRadio` (solo SQLite). `SCHEMA.md` documenta hoy dos contextos (`ContextoRadioAficionado` e identidad); se anade un tercero y no hay colision de nombres con `Qsos`, `Activaciones`, `usuarios`, `hilos_foro`, `respuestas_foro` ni `claves_api`. Nombres en PascalCase, coherentes con las tablas SQLite existentes; sin `ToTable(...)` fijo salvo necesidad (ADR-008). Fechas como texto ISO "O".

| Tabla | Columna | Tipo | Descripcion |
|-------|---------|------|-------------|
| MensajesCorreo | Id | guid, PK | Identificador local |
| MensajesCorreo | Mid | texto (12), nulo, indice unico | Identificador de mensaje de Winlink (deduplicacion) |
| MensajesCorreo | Carpeta | texto, CHECK (Entrada, Salida, Enviados, Borradores, Archivo, Papelera) | Carpeta actual |
| MensajesCorreo | Estado | texto, CHECK (Borrador, EnCola, Enviando, Enviado, Recibido, Error) | Estado |
| MensajesCorreo | Origen | texto | Remitente |
| MensajesCorreo | Destinos | texto | Destinatarios (lista) |
| MensajesCorreo | Copia | texto, nulo | En copia |
| MensajesCorreo | Asunto | texto | Asunto (en claro por defecto) |
| MensajesCorreo | Cuerpo | blob | Cuerpo (cifrado por defecto) |
| MensajesCorreo | Cifrado | bool | Si cuerpo y adjuntos estan cifrados |
| MensajesCorreo | Leido | bool | Marca de leido |
| MensajesCorreo | Tamano | entero | Bytes totales |
| MensajesCorreo | Fecha | texto ISO "O" | Fecha del mensaje |
| MensajesCorreo | SesionId | guid, FK nula a SesionesCorreo | Sesion que lo entrego o recibio |
| MensajesCorreo | Motivo | texto, nulo | Motivo del error |
| AdjuntosCorreo | Id | guid, PK | Identificador |
| AdjuntosCorreo | MensajeId | guid, FK a MensajesCorreo (cascada) | Mensaje |
| AdjuntosCorreo | Nombre | texto | Nombre del fichero |
| AdjuntosCorreo | Tamano | entero | Bytes |
| AdjuntosCorreo | Contenido | blob | Contenido (cifrado por defecto) |
| AdjuntosCorreo | Huella | texto | SHA-256 del contenido en claro |
| SesionesCorreo | Id | guid, PK | Identificador |
| SesionesCorreo | Inicio, Fin | texto ISO "O" | Fechas |
| SesionesCorreo | Transporte | texto, CHECK (Internet, Packet, Ardop) | Transporte |
| SesionesCorreo | Destino | texto | Pasarela o servidor |
| SesionesCorreo | Resultado | texto, CHECK (Correcta, Parcial, Fallida) | Resultado |
| SesionesCorreo | Enviados, Recibidos | entero | Mensajes |
| SesionesCorreo | BytesEnviados, BytesRecibidos | entero | Bytes |
| SesionesCorreo | Resumen | texto, nulo | Causa y accion (sin credenciales) |
| PlantillasCorreo | Id, Nombre, Categoria, Asunto, Cuerpo, DeFabrica, Oculta | varios | Plantillas |
| ContactosCorreo | Id, Nombre, Direccion (indice unico) | varios | Libreta |

Ni la contrasena ni la huella del ejecutable van en la base de datos: la contrasena en el almacen cifrado y la huella en la configuracion JSON local.

### Integraciones

- Pat (u otra pasarela compatible) como proceso externo; llamadas, puertos y formato **no verificados** hasta la Fase 0.
- Servidores de Winlink por Internet y pasarelas de radio, siempre a traves de la pasarela externa.
- TNC por el enlace del PRP 6 para packet; modem de software externo para ARDOP, con audio y PTT por el PRP 3.
- Data Protection de .NET para el cifrado en reposo (paquete oficial; a verificar con Art. 22).
- Ningun paquete nuevo mas previsto.

### Contrato de Errores

| Escenario | Codigo HTTP | Mensaje / cuerpo |
|-----------|-------------|------------------|
| Mensaje, plantilla o contacto invalido | 400 | Campo y motivo |
| No autenticado / no autorizado | 401 / 403 | "No autorizado" |
| Mensaje o sesion no encontrado | 404 | "No encontrado" |
| Sesion ya en curso | 409 | "Sesion en curso" |
| Adjunto o mensaje demasiado grande | 413 | Tamano maximo y el recibido |
| Pasarela ausente, huella cambiada, TNC o modem sin respuesta, sin Internet | 503 | Causa y accion recomendada |
| Credenciales rechazadas por Winlink | 502 | "Winlink rechazo las credenciales" |
| Peticion desde fuera del equipo local | 403 | "Solo acceso local" |
| Error interno | 500 | Mensaje generico, detalle en log con CorrelationId, sin credenciales ni cuerpos |

### Delta de arquitectura

**Arquitectura vigente afectada:** `ARQUITECTURA.md` (no existe: se crea o amplia al archivar; secciones Modulos, Integraciones e Invariantes).

- **AÑADIDO:** `IEncoladorCorreo`, `IProtectorDatosLocales` (compartido con el PRP 18), `ContextoCorreoRadio` (solo SQLite, separado del contexto compartido), `CodecMensajeB2f`, `PasarelaPat`, `VerificadorEjecutable`, `ServidorB2fSimulado`, `CifradorBuzon`, `EstimadorEnvio`, `PlanificadorSesiones`; proceso externo Pat; ADR de Winlink (pasarela externa, buzon como fuente de verdad, contexto solo SQLite y cifrado en reposo; numero = siguiente libre de `docs/adr` al archivar, porque ADR-012 a ADR-017 estan reclamados por varios PRP).
- **MODIFICADO:** el gestor de procesos del PRP 3 se generaliza para varias herramientas externas (sin quitar metodos); `ServicioBackup` gana el buzon como fuente opcional (por el punto de extension comun con los PRP 16 y 18; tests de caracterizacion en la Fase 0); `ServicioExterno` gana el valor `Winlink`. La reserva de transmision durante las sesiones de radio la ofrece el PRP 6 (`IReservaTransmision`); este PRP solo la usa.
- **ELIMINADO:** nada.

Comprobacion de invariantes: la Web publica no recibe buzon ni credenciales (ADR-007); el contexto del buzon no se registra en la Web; Dominio sin dependencias de infraestructura; ningun cuerpo de mensaje ni contrasena en registros; ninguna transmision sin sesion iniciada y aviso aceptado. Se revisa con `/project:seguridad` al terminar las Fases 2 y 4.

---

## Blueprint (Fases)

### Fase 0: Verificacion y decision de integracion
**Objetivo:** Sustituir el conocimiento previo por hechos antes de construir.
**Entregable:** tests de caracterizacion de `ServicioBackup` (si el PRP 18 ya los creo, se reutilizan), nota de verificacion en el PRP y borrador del ADR de Winlink con: version de Pat, llamadas reales de conexion, formato del buzon, existencia y estabilidad de su API local, formato de configuracion y de su manejo de la contrasena, codigos de salida; decision final de la integracion (carpeta de trabajo o API). Si Pat no esta instalado en la maquina de trabajo, se usa su documentacion oficial y la prueba real pasa a `PENDIENTES.md`.

### Fase 1: Buzon y formato de mensaje
**Objetivo:** Tener el buzon funcionando sin pasarela.
**Entregable:** `ContextoCorreoRadio` con migracion revisada y `SCHEMA.md`, escrituras confirmadas en disco (modo de diario y sincronizacion de SQLite elegidos para que un corte brusco no pierda mensajes, con test de corte forzado), repositorio, `IEncoladorCorreo`, `CodecMensajeB2f` con fixtures, `CifradorBuzon`, deduplicacion por identificador, casos de uso de redaccion, cola y busqueda; 5000 mensajes en menos de 1 s.
**Depende de:** Fase 0

### Fase 2: Pasarela Pat por Internet
**Objetivo:** Enviar y recibir de punta a punta por Internet.
**Entregable:** `PasarelaPat` (gestor de proceso, configuracion temporal con permisos y borrado garantizado, tiempo maximo, huerfanos), `VerificadorEjecutable`, credenciales en el almacen cifrado (opcion de no guardar), `ServidorB2fSimulado`, bitacora de sesiones, informe de diagnostico; todos los tests de sesion contra el simulador. `/project:seguridad` al cierre.
**Depende de:** Fase 1

### Fase 3: Interfaces
**Objetivo:** Que el usuario lo vea y lo use.
**Entregable:** middleware y pruebas de acceso solo local del buzon (incluido con el acceso por PIN de la red local activo), inclusion opcional en `ServicioBackup`, panel Razor (bandeja, redaccion, respuesta y reenvio con cita, plantillas, libreta, sesiones, bitacora, ajustes, modo sin pasarela), notificaciones, sesiones programadas, estimador de tamano y tiempo, estados vacio, carga y error (Art. 12), i18n, temas; exportar e importar mensajes.
**Depende de:** Fase 2

### Fase 4: Transportes de radio
**Objetivo:** Correo por packet y ARDOP.
**Entregable:** configuracion y sesiones por packet (con el enlace del PRP 6 y pausa de baliza y digipeater) y por ARDOP (modem externo gestionado, audio y PTT reservados por el PRP 3); aviso legal; ambas opciones con "no disponible" y explicacion si falta su dependencia. `/project:seguridad` al cierre.
**Depende de:** Fase 3, y de los PRP 6 y 3 para cada transporte

### Fase 5: Cierre
**Objetivo:** Documentar.
**Entregable:** ADR de Winlink (siguiente numero libre), `docs/specs/winlink.md`, `ARQUITECTURA.md`, CHANGELOG.md, ESTRUCTURA.md, SCHEMA.md, `PENDIENTES.md` con las pruebas reales (cuenta de Winlink, Pat, TNC, ARDOP), mapa actualizado con el PRP futuro `prp-winlink-protocolo-propio`.
**Depende de:** Fase 4

---

## Pre-Mortem

1. **Riesgo tecnico:** Pat no se comporta como se supone (llamadas, formato del buzon, salida, codigos de salida) o cambia con una version nueva, y la integracion falla o se cuelga.
2. **Riesgo funcional:** el usuario pierde mensajes (clave de cifrado perdida, sesion cortada a medias) o cree que el cifrado local protege lo que sale por radio.
3. **Riesgo operativo:** la contrasena queda en un fichero tras un cierre brusco, o el proceso queda huerfano ocupando el TNC, el audio o el radio; o dos sesiones o una sesion y la baliza APRS transmiten a la vez.

**Mitigaciones:**
- Riesgo 1: la Fase 0 verifica antes de construir; integracion detras de `IPasarelaCorreo` (se puede sustituir por otra pasarela o por el protocolo propio futuro); verificacion de huella y de version con aviso; tiempo maximo por sesion; analisis de salida tolerante; todos los tests contra el simulador y una prueba real anotada.
- Riesgo 2: el estado de cada mensaje solo cambia al confirmar la entrega; lo no entregado sigue en cola; copia de la clave guiada y aviso al activar el cifrado; la ayuda y el aviso legal dicen que lo transmitido no se cifra.
- Riesgo 3: configuracion temporal en carpeta privada, borrada siempre y limpiada al arrancar; objeto de trabajo para que el hijo muera con el padre; una unica sesion a la vez (409); reserva de transmision que pausa la baliza y el digipeater del PRP 6; reserva de audio y PTT del PRP 3 para ARDOP.

---

## Ampliaciones propuestas (3 rondas)

### Ronda 1 — Lo que falta
- Libreta de direcciones y busqueda en el buzon (incorporado).
- Plantillas de mensaje (incorporado).
- Estimador de tamano y tiempo por modo (incorporado).
- Bitacora de sesiones con causa y accion (incorporado).
- Sesiones programadas con intervalo minimo (incorporado).
- Exportar e importar mensajes en el formato de Winlink (incorporado).
- Etiquetas y reglas de clasificacion del buzon.

### Ronda 2 — Lo que se escapa a otros
- Notificacion de mensaje nuevo con sonido o aviso visual (incorporado).
- Responder y reenviar con cita (incorporado).
- Formularios de Winlink Express (importar y mostrar sus plantillas).
- Lista de pasarelas cercanas con propagacion estimada por banda.
- Correo hacia direcciones de Internet y listas de distribucion.
- Informes de posicion hacia APRS y hacia Winlink.
- Lectura del buzon desde otro dispositivo de la red local con acceso por PIN.

### Ronda 3 — Lo que nadie ha pensado
- Modo sin pasarela: redactar y encolar siempre (incorporado).
- Verificacion de la huella del ejecutable de la pasarela y aviso de cambio (incorporado).
- Servidor de Winlink simulado para pruebas y demostraciones (incorporado; se coordina con el PRP 19).
- Informe de diagnostico exportable sin credenciales (incorporado).
- Opcion de no guardar la contrasena y pedirla en cada sesion (incorporado).
- Aviso de reloj del equipo desajustado antes de una sesion de radio.
- Sellado de integridad de los mensajes locales (huella firmada) para auditar el buzon tras una emergencia.

**Se incorporan al alcance:** libreta, busqueda, plantillas, estimador, bitacora, sesiones programadas, exportar e importar, notificaciones, responder y reenviar con cita, modo sin pasarela, verificacion de huella, servidor simulado, informe de diagnostico, no guardar la contrasena (cada uno con su escenario en el Delta y su fase). **Pasan a PRP futuro (mapa):** etiquetas y reglas (mejora de buzon, anotada en `DEUDA.md`), formularios de Winlink Express (PRP de emergencias fase 2), lista de pasarelas y propagacion (PRP 20 servicios en linea), correo a Internet y listas, y posicion hacia APRS (PRP de Winlink fase 2), lectura desde la red local con PIN (la define el PRP 18 de emergencias), aviso de reloj (PRP 16 plataforma), sellado de integridad (PRP 16).

---

## Verificacion de Implementacion

- **Calidad de codigo:** compila sin errores ni warnings nuevos; sin `var`; null safety; metodos publicos con `/// <summary>`.
- **Funcionalidad:** cumple todos los Criterios de Exito de la Parte A; flujo principal y casos limite cubiertos.
- **Testing:** tests unitarios (codec, deduplicacion, cifrado, estimador, planificador) e integracion (sesiones contra el servidor simulado y un ejecutable falso de la pasarela); `[Trait("Category", "Integration")]`; todos pasan (`dotnet test`); el test flaky conocido de IA no cuenta como regresion.
- **Convergencia:** el bucle (Paso 4.5) cerro con 0 escenarios del delta sin cubrir y 0 tests rojos.
- **Spec y arquitectura vivas:** `docs/specs/winlink.md` y `ARQUITECTURA.md` sincronizados en el Paso 5; `lint_specs.py` sin errores.
- **Integracion:** servicios registrados en DI del Servicio (y de Escritorio); `ContextoCorreoRadio` registrado solo donde corresponde (nunca en la Web); migracion aplicada; `SCHEMA.md` actualizado.
- **Seguridad:** `/project:seguridad` ejecutado tras las Fases 2 y 4; 0 contrasenas en registros, linea de comandos y ficheros fuera de la sesion; acceso solo local probado.
- **Documentacion:** CHANGELOG.md, ESTRUCTURA.md, ADR de Winlink, `PENDIENTES.md` con las pruebas reales.
- **Consistencia de nombrado** entre capas (Art. 23), i18n (Art. 1), temas (Regla 2), estados vacio, carga y error (Art. 12), degradacion elegante (Art. 19).

---

## Aprendizajes

> Se llena DURANTE la implementacion. No borrar.

### Gotchas
- **Fase 0 (2026-11-25):** Pat NO esta instalado en la maquina de trabajo; la integracion se decidio con la documentacion publica y la memoria del formato (carpeta de trabajo, no API) y la prueba real pasa a `PENDIENTES.md`. Decision registrada en ADR-022 (el 020 y el 021 estaban tomados).
- `ServicioBackup` ya tenia tests de caracterizacion (`ServicioBackupTests`); se reutilizaron y se anadieron `ServicioBackupFuentesTests` para el punto de extension `IFuenteBackup`.
- Los tests de integracion existentes del Servicio quitan TODOS los descriptores de EF Core (`FullName` con "EntityFrameworkCore"), tambien los del buzon: el modulo se arranca con `ArranqueCorreo` y resuelve la fabrica de contextos de forma perezosa para degradar sin tumbar el anfitrion (si no, rompia las pruebas de Packet, Confirmaciones, etc.).
- Anadir un valor a `ServicioExterno` rompe tres sitios que enumeran el enumerado: la restriccion CHECK de `RegistroConfirmacion` (si no se excluye cambia el modelo ya migrado), los recursos `Conf_Servicio_*` del Servicio y los de `TextosConfirmaciones` del Escritorio.
- El orden de estados de la sesion importa para no perder mensajes: marcar `Enviando` antes de llamar a la pasarela, devolver a `EnCola` en `finally` y restablecer en el arranque lo que quedo `Enviando`.

### Anti-Patrones Descubiertos
- Guardar credenciales en el fichero de configuracion de una herramienta externa de forma permanente.

### Soluciones Utiles
- Un ejecutable falso de la pasarela (`IEjecutorProceso` que imita a Pat moviendo `out` a `sent` y dejando ficheros en `in`) permite probar credenciales temporales, borrado de la carpeta, clasificacion de causas, cortes a medias y tiempo maximo sin lanzar nada real; el ejecutor real se prueba con `ping`/`sleep` (tiempo maximo, cancelar, `Dispose`, 0 huerfanos).
- Para comprobar "0 contenidos legibles en el fichero de base de datos" basta leer los bytes del `.db` y del `-wal` y buscar los textos secretos; para el corte brusco, copiar `.db`, `-wal` y `-shm` con la conexion abierta y abrir la copia.
- Los recursos propios (`RecursoCorreo`) evitan conflictos con otros constructores sobre el `.resx` compartido y se pueden validar con un test de paridad propio.

**Estado de construccion (2026-11-25):** Fases 0 a 5 construibles hechas y verificadas; la prueba real con Pat, cuenta de Winlink, TNC y modem ARDOP esta en `PENDIENTES.md`; el panel de Escritorio y las ampliaciones de fase 2 estan en `DEUDA.md` y en `ROADMAP.md` (`prp-winlink-fase-2`). El PRP no se archiva aqui (el cierre del bucle lo decide quien consolida).
