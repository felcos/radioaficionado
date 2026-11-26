# Especificacion: Correo de radio (Winlink) con buzon propio y pasarela Pat

> **Spec viva del PRP `prp-winlink`.** Describe el comportamiento ACTUAL del correo de radio: buzon local, redaccion, cola, sesiones con una pasarela externa (Pat) y un servidor simulado, credenciales protegidas, cifrado en reposo y acceso solo local. Se actualiza al archivar un PRP con delta de Winlink.

**Area:** Correo de radio (Winlink): buzon, formato de mensaje B2F, sesiones por Internet, packet y ARDOP, plantillas, libreta, bitacora y ajustes
**Ultima actualizacion:** 2026-11-25 (PRP: prp-winlink, Fases 0 a 5 construibles; lo que exige Pat, una cuenta de Winlink, un TNC o un modem ARDOP reales queda en `PENDIENTES.md`)

---

## Requisito: Buzon local con carpetas

El sistema DEBE mantener un buzon con las carpetas entrada, salida, enviados, borradores, archivo y papelera, y permitir mover y borrar mensajes.

### Escenario: Mensaje recibido
- **CUANDO** llega un mensaje **ENTONCES** aparece en la entrada como no leido

### Escenario: Archivar
- **CUANDO** el usuario archiva un mensaje **ENTONCES** pasa a archivo y deja de verse en la entrada

### Escenario: Borrar y recuperar
- **CUANDO** el usuario borra un mensaje **ENTONCES** pasa a la papelera y puede recuperarse hasta vaciarla; al vaciarla se elimina de verdad

### Escenario: Carpeta vacia
- **CUANDO** la carpeta esta vacia **ENTONCES** se muestra un estado vacio con una explicacion (una distinta por carpeta)

## Requisito: Redaccion con borradores automaticos

El sistema DEBE permitir redactar, responder y reenviar mensajes con cita, y guardar el borrador automaticamente mientras se escribe.

### Escenario: Autoguardado
- **CUANDO** el usuario escribe **ENTONCES** el borrador se guarda solo cada 5 segundos (configurable) sin accion suya

### Escenario: Cierre brusco
- **CUANDO** la aplicacion se cierra de golpe **ENTONCES** al reabrir se recupera el ultimo borrador (los borradores estan en el buzon confirmados en disco)

### Escenario: Responder y reenviar
- **CUANDO** el usuario responde a un mensaje **ENTONCES** el asunto lleva `Re: `, el destinatario es el remitente (o todos si responde a todos) y el texto original se cita con `> `; al reenviar el asunto lleva `Fwd: ` y se conservan los adjuntos

## Requisito: Cola de salida y envio diferido

El sistema DEBE guardar los mensajes listos para enviar en una cola con estado (en cola, enviando, enviado, error) y enviarlos en la proxima sesion.

### Escenario: Encolar sin conexion
- **CUANDO** el usuario deja un mensaje en cola sin conexion **ENTONCES** queda "en cola" con un identificador de Winlink de 12 caracteres

### Escenario: Entrega confirmada
- **CUANDO** una sesion entrega un mensaje **ENTONCES** pasa a "enviado" (carpeta enviados) con la sesion que lo entrego

### Escenario: Sesion fallida
- **CUANDO** una sesion falla antes de entregar un mensaje, o termina cortada, **ENTONCES** sigue "en cola" y no se pierde; lo ya entregado no se repite; lo que quedo "enviando" por un cierre brusco vuelve a la cola al arrancar

## Requisito: Recepcion sin duplicados

El sistema DEBE identificar cada mensaje por su identificador unico y no guardarlo dos veces.

### Escenario: Identificador repetido
- **CUANDO** llega un mensaje con un identificador ya guardado **ENTONCES** no se duplica (indice unico en la base de datos)

### Escenario: Sesion repetida
- **CUANDO** se repite una sesion, aunque el servidor vuelva a ofrecer lo ya descargado, **ENTONCES** no aparecen mensajes repetidos

## Requisito: Adjuntos con limites y estimacion

El sistema DEBE permitir adjuntar ficheros, mostrar el tamano total y el tiempo estimado por modo (Internet, packet 9600 y 1200, ARDOP 2000 y 500), y avisar al superar un umbral configurable (10 KB por defecto).

### Escenario: Estimacion
- **CUANDO** el usuario adjunta un fichero **ENTONCES** ve el tamano total y el tiempo estimado por modo (velocidades efectivas supuestas, orientativas)

### Escenario: Aviso
- **CUANDO** el total supera el umbral de aviso **ENTONCES** se muestra un aviso con los tiempos antes de poner el mensaje en cola y hay que confirmar

### Escenario: Maximo
- **CUANDO** el mensaje o un fichero supera el tamano maximo (120 KB por defecto) **ENTONCES** se rechaza con el motivo, el maximo y el recibido (413)

## Requisito: Plantillas de mensaje

El sistema DEBE ofrecer plantillas de mensaje con campos `{{campo}}` rellenables, incluir algunas de fabrica (en espanol y en ingles) y permitir crear, editar y borrar las propias.

### Escenario: Usar una plantilla
- **CUANDO** el usuario elige una plantilla **ENTONCES** el mensaje se rellena y quedan los campos sin valor para completar

### Escenario: Plantilla propia
- **CUANDO** el usuario crea una plantilla **ENTONCES** esta disponible despues de reiniciar

### Escenario: Plantilla de fabrica
- **CUANDO** el usuario intenta borrar una plantilla de fabrica **ENTONCES** se le ofrece ocultarla, no borrarla, y no se vuelve a crear al reiniciar

## Requisito: Libreta de direcciones

El sistema DEBE guardar contactos con nombre y direccion (indicativo o correo de Internet; la direccion es unica) y proponerlos al escribir destinatarios.

### Escenario: Propuesta
- **CUANDO** el usuario empieza a escribir un destinatario **ENTONCES** se proponen los contactos cuyo nombre o direccion coinciden

### Escenario: Guardar remitente
- **CUANDO** el usuario lee un mensaje de una estacion nueva **ENTONCES** puede guardarla como contacto

## Requisito: Busqueda en el buzon

El sistema DEBE permitir buscar por remitente, destinatario, asunto, fecha y, solo con el cifrado desactivado, texto del cuerpo.

### Escenario: Busqueda por asunto
- **CUANDO** el usuario busca un texto del asunto **ENTONCES** ve los mensajes que coinciden en menos de 1 s con 5000 mensajes (los comodines de LIKE se tratan como texto)

### Escenario: Cuerpo cifrado
- **CUANDO** el cuerpo esta cifrado **ENTONCES** la busqueda en el cuerpo no esta disponible y se indica

## Requisito: Sesion de correo por Internet

El sistema DEBE enviar y recibir correo por Internet mediante la pasarela externa, mostrando el progreso y el resultado por mensaje, con una unica sesion a la vez.

### Escenario: Sesion normal
- **CUANDO** el usuario inicia la sesion **ENTONCES** se envian los mensajes en cola, se reciben los pendientes y queda registrada con su resultado

### Escenario: Sin Internet
- **CUANDO** no hay conexion a Internet **ENTONCES** la sesion no empieza y se explica la causa (503)

### Escenario: Credenciales rechazadas
- **CUANDO** Winlink rechaza las credenciales **ENTONCES** la sesion termina con el motivo (502) y los mensajes siguen en cola

### Escenario: Sesion en curso
- **CUANDO** hay una sesion en curso y se pide otra **ENTONCES** se rechaza con 409

## Requisito: Sesion de correo por packet

El sistema DEBE iniciar una sesion por packet a traves de la pasarela y el TNC configurado, reservando la transmision (que pausa baliza y digipeater) mientras dura.

### Escenario: Reserva
- **CUANDO** el usuario inicia una sesion por packet **ENTONCES** se reserva la transmision (`IReservaTransmision`, propietario `winlink`) hasta que termine, aunque falle

### Escenario: TNC sin respuesta
- **CUANDO** el TNC no responde **ENTONCES** la sesion termina con la causa `tnc_sin_respuesta` y los mensajes siguen en cola

### Escenario: Enlace no disponible
- **CUANDO** el enlace con el TNC no esta conectado, o la transmision esta desactivada **ENTONCES** la opcion aparece como no disponible con una explicacion

## Requisito: Sesion de correo por ARDOP

El sistema DEBE iniciar una sesion por ARDOP a traves de la pasarela y un modem externo en este equipo, reservando la transmision mientras dure.

### Escenario: Modem no disponible
- **CUANDO** el modem externo no responde en el puerto indicado (8515 por defecto) **ENTONCES** la sesion no empieza y se explica como iniciarlo

### Escenario: Reserva compartida
- **CUANDO** otra funcion tiene reservada la transmision **ENTONCES** la sesion no empieza (409, `radio_ocupada`)

## Requisito: Gestion de la pasarela externa

El sistema DEBE lanzar y vigilar la pasarela como proceso externo con parametros fijos (lista de argumentos, sin shell), limitar la duracion de la sesion, capturar su salida y terminarla al cerrar la app, sin dejar procesos huerfanos.

### Escenario: Tiempo maximo
- **CUANDO** la sesion supera el tiempo maximo configurado (30 minutos por defecto) **ENTONCES** se termina el proceso y su arbol y se informa

### Escenario: Cierre de la app
- **CUANDO** se cierra la app **ENTONCES** el proceso de la pasarela termina y la sesion queda cancelada con sus mensajes en cola

### Escenario: Restos de una ejecucion anterior
- **CUANDO** al arrancar la app quedan carpetas de sesion de una ejecucion anterior **ENTONCES** se borran y se termina el proceso de la pasarela cuyo PID registraron

### Escenario: Ejecutable inesperado
- **CUANDO** la ruta indicada no es `pat` o `pat.exe`, o no existe, **ENTONCES** no se lanza y se explica

## Requisito: Verificacion del ejecutable de la pasarela

El sistema DEBE registrar la huella SHA-256 del ejecutable la primera vez que se usa y avisar antes de usarlo si cambia.

### Escenario: Primer uso
- **CUANDO** el usuario usa un ejecutable por primera vez **ENTONCES** se muestra su version y su huella y se pide confirmacion expresa; sin ella la sesion no empieza

### Escenario: Cambio
- **CUANDO** la huella cambia **ENTONCES** se avisa y se pide confirmacion antes de la sesion; cambiar la ruta borra la huella confirmada

## Requisito: Credenciales protegidas

El sistema DEBE guardar la contrasena de Winlink cifrada en el equipo del usuario, ofrecer no guardarla (pedirla en cada sesion) y generar el fichero de configuracion de la pasarela solo durante la sesion, en una carpeta privada, borrandolo siempre al terminar.

### Escenario: Guardada
- **CUANDO** el usuario guarda la contrasena **ENTONCES** se almacena cifrada (almacen de credenciales) y no aparece en ningun fichero legible fuera de la sesion ni en ninguna respuesta de la API

### Escenario: No guardada
- **CUANDO** el usuario elige no guardarla **ENTONCES** se pide al iniciar cada sesion y no se persiste

### Escenario: Borrado garantizado
- **CUANDO** la sesion termina por cualquier causa **ENTONCES** el fichero con credenciales se borra (sobrescrito) junto con la carpeta de sesion

### Escenario: Linea de comandos y registros
- **CUANDO** se lanza la pasarela **ENTONCES** la contrasena no va en la linea de comandos y se oculta en la salida que se muestra o registra

## Requisito: Cifrado del buzon en reposo

El sistema DEBE ofrecer cifrar el cuerpo y los adjuntos de los mensajes guardados (AES-GCM con una clave local protegida), activado por defecto, y avisar del riesgo de perder la clave.

### Escenario: Cifrado activo
- **CUANDO** el cifrado esta activo **ENTONCES** el cuerpo y los adjuntos no son legibles en el fichero de base de datos

### Escenario: Desactivar
- **CUANDO** el usuario desactiva el cifrado **ENTONCES** se pide confirmacion y los mensajes nuevos se guardan en claro; los anteriores siguen cifrados

### Escenario: Copia de la clave
- **CUANDO** el usuario pide una copia de la clave **ENTONCES** se exporta protegida con una frase de paso de al menos 8 caracteres y se le indica que la guarde fuera del equipo

### Escenario: Clave perdida
- **CUANDO** la clave local no esta disponible **ENTONCES** el mensaje se muestra como ilegible con la accion de importar la copia, y no se crea una clave nueva que dejaria ilegible lo guardado

## Requisito: Contenido por el aire y avisos

El sistema DEBE transmitir el contenido de los mensajes sin cifrarlo y mostrar un aviso sobre trafico de terceros y contenido permitido antes de la primera sesion de radio.

### Escenario: Primer uso de la radio
- **CUANDO** el usuario inicia una sesion de radio por primera vez **ENTONCES** debe haber aceptado el aviso antes de transmitir (403 `aviso_legal_pendiente`)

### Escenario: Sin cifrar
- **CUANDO** se envia un mensaje por radio **ENTONCES** su cuerpo no se cifra y la ayuda lo dice

## Requisito: Bitacora de sesiones e informe de diagnostico

El sistema DEBE guardar por cada sesion su transporte, destino, duracion, resultado, causa, mensajes enviados y recibidos y bytes, y exportar un informe de diagnostico sin credenciales.

### Escenario: Registro
- **CUANDO** termina una sesion **ENTONCES** queda registrada con su resultado (correcta, parcial o fallida) y su causa traducida con la accion recomendada

### Escenario: Informe
- **CUANDO** el usuario exporta el informe **ENTONCES** no contiene contrasenas, huellas, rutas completas ni cuerpos de mensajes

## Requisito: Sesiones programadas y notificaciones

El sistema DEBE permitir programar sesiones por Internet a intervalos elegidos, con un minimo de 15 minutos, y avisar de los mensajes nuevos con sonido o aviso visual configurables.

### Escenario: Hora de una sesion programada
- **CUANDO** hay una sesion programada y llega su hora **ENTONCES** se inicia sola con las mismas comprobaciones que una manual

### Escenario: Intervalo bajo
- **CUANDO** el intervalo elegido es menor que el minimo **ENTONCES** se aplica el minimo y se avisa

### Escenario: Mensaje nuevo
- **CUANDO** llega un mensaje nuevo y los avisos estan activos **ENTONCES** se notifica con un aviso visual y, si se configuro, un pitido

### Escenario: Desactivadas o por radio
- **CUANDO** las sesiones programadas estan desactivadas, o el transporte es de radio, **ENTONCES** no se inicia ninguna sin accion del usuario

## Requisito: Modo sin pasarela

El sistema DEBE permitir redactar, encolar, leer y buscar aunque la pasarela no este instalada, y solo bloquear el envio con una explicacion.

### Escenario: Redactar sin pasarela
- **CUANDO** la pasarela no esta instalada **ENTONCES** el usuario puede redactar y encolar

### Escenario: Iniciar sin pasarela
- **CUANDO** el usuario intenta iniciar una sesion sin pasarela **ENTONCES** se explica como instalarla (503 `pasarela_ausente`)

## Requisito: Exportar e importar mensajes

El sistema DEBE exportar mensajes en el formato propio de Winlink (B2F) y en texto, e importar mensajes en ese formato.

### Escenario: Exportar
- **CUANDO** el usuario exporta un mensaje **ENTONCES** obtiene un fichero B2F (cabeceras `Mid`, `Body`, `Date`, `From`, `To`, `Subject`, `File`; cuerpo y adjuntos con su longitud) que el codec lee de nuevo

### Escenario: Importar
- **CUANDO** el usuario importa un fichero valido **ENTONCES** el mensaje aparece en la carpeta elegida sin duplicar

### Escenario: Fichero invalido
- **CUANDO** el fichero es invalido **ENTONCES** se explica el motivo y no se altera el buzon

## Requisito: Servidor simulado

El sistema DEBE incluir un servidor de Winlink simulado, en proceso y solo local, para pruebas y demostraciones sin radio ni cuenta.

### Escenario: Demostracion
- **CUANDO** el usuario activa el modo de demostracion **ENTONCES** las sesiones usan el servidor simulado y se indica claramente con un aviso permanente

### Escenario: Aislamiento
- **CUANDO** el modo de demostracion esta activo **ENTONCES** nada sale a Internet ni a la radio: no se piden credenciales, ni pasarela, ni reserva de radio

## Requisito: Acceso solo local

El sistema NO DEBE ofrecer el buzon ni las credenciales de Winlink a traves de la web publica y DEBE limitar el acceso al buzon al equipo del usuario.

### Escenario: Peticion de fuera
- **CUANDO** una peticion llega desde fuera del equipo local, o con cabeceras de reenvio, **ENTONCES** se rechaza con 403 "Solo acceso local"

### Escenario: Web publica
- **CUANDO** la web publica recibe una peticion de correo de radio **ENTONCES** no existe esa ruta, ni el hub, ni los servicios, ni el contexto de datos

### Escenario: Acceso por PIN de la red local
- **CUANDO** esta activo el acceso por PIN desde la red local del modo emergencia **ENTONCES** las rutas del buzon y de las credenciales de Winlink siguen rechazando todo lo que no venga del propio equipo

## Requisito: Inclusion en la copia de seguridad

El sistema DEBE permitir incluir el buzon en la copia de seguridad de la aplicacion, de forma opcional, y avisar de que la clave de cifrado se guarda aparte.

### Escenario: Opcion activa
- **CUANDO** el usuario hace una copia con la opcion activa **ENTONCES** se incluyen mensajes, plantillas y libreta (una copia consistente de `correo.db`), nunca la contrasena de Winlink ni la clave

### Escenario: Datos cifrados
- **CUANDO** la copia incluye datos cifrados **ENTONCES** se avisa de que sin la clave no podran leerse

### Escenario: Por defecto
- **CUANDO** la opcion esta desactivada (por defecto) **ENTONCES** el buzon no entra en la copia

## Requisito: Cola consultable por otros modulos

El sistema DEBE permitir que otro modulo de la app deje un mensaje en la cola de salida (`IEncoladorCorreo`) y consulte su estado.

### Escenario: Encolar
- **CUANDO** otro modulo encola un mensaje **ENTONCES** queda en la cola de salida con su origen indicado y se enviara en la proxima sesion

### Escenario: Consultar
- **CUANDO** el modulo consulta el estado **ENTONCES** obtiene en cola, enviando, enviado o error con su motivo

## Requisito: Degradacion elegante del modulo

El sistema DEBE seguir funcionando aunque el buzon no se pueda iniciar.

### Escenario: Fallo al iniciar
- **CUANDO** el buzon no se puede migrar o abrir **ENTONCES** el modulo queda no disponible (503 `modulo_no_disponible`, aviso en pantalla) y el resto de la aplicacion y la copia de seguridad siguen funcionando
