# Especificacion: Control de radio (rig)

> **Linea base (Fase 0 del PRP `prp-control-rig-hamlib`).** La primera parte describe el comportamiento ACTUAL, incluidas sus carencias, ANTES de cualquier cambio, y esta protegida por pruebas de caracterizacion (categoria `Caracterizacion`). Las demas partes recogen lo construido despues (Fases 1 a 3, 4 a 6, revision de seguridad y empaquetado). La spec definitiva se completa al archivar el PRP (bucle Paso 5).

**Area:** Control de radio (CAT por puerto serie y rigctld)
**Ultima actualizacion:** 2026-11-25 (PRP: prp-ptt-gpio-cm108, metodos de PTT, coordinador ampliado y token en la prueba; antes prp-satelites-doppler-rotor, convivencia con el seguimiento; antes prp-control-rig-hamlib, Fases 0 a 6, revision de seguridad de la Fase 4 y Fase 8 construible sin red)

---

# PARTE 1 — LINEA BASE (antes de la Fase 1)

## Requisito: Control por rigctld (TCP)

El sistema DEBE poder controlar un radio hablando el protocolo de texto de `rigctld` (Hamlib) por TCP con `ClienteRigctld`. El usuario lanza `rigctld` a mano.

### Escenario: Lectura de estado
- **CUANDO** se pide el estado con `rigctld` conectado
- **ENTONCES** se leen frecuencia (`f`), modo y ancho (`m`), PTT (`t`), VFO (`v`), S-meter (`l STRENGTH`), potencia (`l RFPOWER` por la potencia maxima configurada) y split (`s`); SWR y ALC solo si se transmite

### Escenario: Ordenes de cambio
- **CUANDO** se cambia frecuencia, modo, potencia, PTT, VFO o split
- **ENTONCES** se envian `F`, `M`, `L RFPOWER`, `T 1|0`, `V` y `S` y se exige la respuesta `RPRT 0`; otra respuesta lanza `InvalidOperationException`

### Escenario: PTT por DTR o RTS (carencia conocida)
- **CUANDO** se pide PTT por DTR o por RTS a `ClienteRigctld`
- **ENTONCES** solo se envia la orden `T` de CAT: las lineas del puerto no se manejan desde la aplicacion

### Escenario: Modelo del radio (carencia conocida)
- **CUANDO** se conecta con `ClienteRigctld`
- **ENTONCES** `ModeloRadio` queda en null

### Escenario: Caida del motor durante el polling (carencia conocida)
- **CUANDO** `rigctld` cierra la conexion mientras corre el polling
- **ENTONCES** el bucle de polling termina sin evento ni reintento; una orden posterior lanza `IOException`

## Requisito: Control directo por puerto serie (CAT nativo)

El sistema DEBE poder controlar 41 modelos (Yaesu, Icom CI-V, Kenwood y Elecraft) abriendo el puerto serie con `ClienteCatSerial` y el protocolo del modelo (`FabricaProtocoloCat`). FlexRadio (3 valores del enumerado) y `Automatico` no tienen protocolo propio.

### Escenario: Modelo conocido
- **CUANDO** se conecta con un modelo con protocolo
- **ENTONCES** se usa ese protocolo (Icom con su direccion CI-V)

### Escenario: Deteccion automatica
- **CUANDO** el modelo es `Automatico`
- **ENTONCES** se prueban Yaesu, Kenwood e Icom (solo la direccion 0x94 del IC-7300) por ese orden y se usa el primero que responde a la lectura de frecuencia
- **Limitacion:** Yaesu y Kenwood responden igual a `FA;` y Yaesu se prueba primero, asi que un Kenwood o Elecraft se detecta como Yaesu

### Escenario: Fallo de la deteccion (hallazgo del log del 2026-04-11, corregido en la Fase 0)
- **CUANDO** ningun protocolo responde durante la autodeteccion
- **ENTONCES** `ConectarAsync` cierra el puerto y lanza `InvalidOperationException("No se detecto ningun radio CAT en ...")`
- **ANTES de la correccion:** la conexion terminaba "bien" con el puerto abierto y sin protocolo: `EstaConectado` era true, `ObtenerEstadoAsync` fallaba con "No hay conexion activa con el radio" y el polling se cerraba en silencio
- **Nota:** la logica de deteccion vive en `DetectorProtocoloCat` y se prueba con respuestas simuladas; el cierre del puerto en `ConectarAsync` no tiene prueba automatica porque exige un puerto serie real

---

## Requisito: Estado de operacion del Servicio

El sistema DEBE mantener en el Servicio local (`ServicioEstadoOperacion`) la conexion al radio, el polling y la captura de audio, y exponerlos por SignalR (`HubRig`, `/hubs/rig`).

### Escenario: Conectar
- **CUANDO** se llama a `ConectarAsync` con la configuracion (`ConfiguracionConexionDto`)
- **ENTONCES** se guarda en `configuracion-rig.json` junto al ejecutable, se conecta por CAT serie o por rigctld, se inicia el polling y, si hay dispositivo, el audio; un error se devuelve como estado `Error: ...` sin lanzar

### Escenario: Sin puerto
- **CUANDO** se pide CAT serie sin puerto
- **ENTONCES** no se conecta y el detalle queda en "No se pudo conectar"

### Escenario: Cambios sin conexion
- **CUANDO** se cambia la frecuencia sin radio conectado
- **ENTONCES** solo se actualiza el estado local (frecuencia y banda); el PTT sin conexion no hace nada

## Requisito: Escritorio y Servicio duplicados (carencia conocida)

El sistema DEBERIA tener una unica configuracion de radio (la corrigen las Fases 2 y 6). Hasta entonces la configuracion del radio existe en dos sitios: `ConfiguracionConexionRig` (Escritorio, `configuracion-rig.json` junto al ejecutable del Escritorio) y `ConfiguracionConexionDto` (Servicio). Escritorio (`PanelRigViewModel`) abre el hardware por su cuenta, igual que el Servicio, y pueden pelear por el mismo puerto.

### Escenario: Dos aplicaciones, un puerto (carencia conocida)
- **CUANDO** Escritorio y Servicio abren el mismo puerto serie
- **ENTONCES** la segunda apertura falla o bloquea la primera, sin aviso previo (el Servicio, desde la Fase 2, lo detecta antes de abrir)

## Requisito: Registro de `IControlRig` en el Servicio (carencia conocida)

El Servicio DEBERIA registrar un `IControlRig` para `ClienteRelaySignalR` (servicio hospedado); antes no lo hacia.

### Escenario: Relay sin control de radio registrado (corregido en la Fase 2)
- **CUANDO** se arrancaba el host con el relay
- **ENTONCES** habria fallado al resolver `IControlRig`; las pruebas anteriores quitaban todos los servicios hospedados y no lo detectaban
- **AHORA:** `ControlRigActivo` esta registrado y el relay se construye (prueba `ControlRigRegistroCaracterizacionTests`)

## Requisito: Limite de PTT (carencia conocida, la corrige la Fase 4)

El sistema DEBERIA limitar la transmision continua a 180 s (lo implanta la Fase 4).

### Escenario: Limite que nunca se activa (carencia conocida)
- **CUANDO** se transmite mas de 180 s
- **ENTONCES** no se libera el PTT: el limite vive en `Web/Servicios/ControladorTimeoutPtt`, esta en DI pero nadie llama a `RegistrarPttActivo`

---

# PARTE 2 — CAMBIOS DE LAS FASES 1 A 3 (construidos el 2026-11-24)

## Requisito: Catalogo de radios

El sistema DEBE ofrecer un catalogo de al menos 300 modelos agrupados por fabricante obtenido del motor (`rigctl -l`), con aviso de estabilidad.

### Escenario: Catalogo del motor
- **CUANDO** hay Hamlib instalado
- **ENTONCES** el catalogo trae todos sus modelos (304 con Hamlib 4.6.1: 251 estables, 49 beta, 4 alfa) con su estabilidad, y se guarda una copia con la version del motor

### Escenario: Modelos nuevos
- **CUANDO** se actualiza Hamlib a una version con modelos nuevos
- **ENTONCES** aparecen sin cambiar el programa

### Escenario: Sin catalogo
- **CUANDO** el motor falla o cambia el formato de `rigctl -l`
- **ENTONCES** se usa la ultima copia valida y, si no hay, los 41 modelos del respaldo nativo

### Escenario: Equivalencias
- **CUANDO** se consulta uno de los 41 modelos nativos
- **ENTONCES** tiene su equivalente en Hamlib 4.6.1 (validado contra la captura) salvo IC-7400 y TH-D75, que siguen disponibles por el respaldo

## Requisito: Conexion gestionada del motor

El sistema DEBE arrancar, vigilar y detener `rigctld` por si mismo y solo en loopback.

### Escenario: Arranque
- **CUANDO** se activa un perfil con modelo de Hamlib
- **ENTONCES** se lanza `rigctld` con `-T 127.0.0.1` en un puerto libre, sin shell, y se verifica con una lectura real que el radio contesta (4 s); si no, se muestra el motivo y se para el motor

### Escenario: Caida
- **CUANDO** el motor termina inesperadamente
- **ENTONCES** se reinicia con espera creciente (1, 2, 4, 8 s) y el cliente reconecta al nuevo puerto; con 5 fallos en 60 s se deja de reiniciar, se muestra "motor no disponible" y se ofrece el respaldo

### Escenario: Parada
- **CUANDO** se desconecta o se cierra la aplicacion
- **ENTONCES** no queda proceso ni puerto ocupado (objeto de trabajo de Windows y archivo de PID para huerfanos)

### Escenario: Acceso solo local
- **CUANDO** otro equipo intenta conectar con el motor
- **ENTONCES** se rechaza (probado con el motor real desde todas las direcciones del equipo)

## Requisito: Perfiles de radio

El sistema DEBE guardar varios perfiles de radio con un unico perfil activo, validados con listas blancas.

### Escenario: Guardar
- **CUANDO** se guarda un perfil con nombre repetido
- **ENTONCES** se rechaza indicando el conflicto

### Escenario: Activar
- **CUANDO** se activa otro perfil
- **ENTONCES** la conexion anterior se cierra por completo (cliente, motor y puerto) antes de abrir la nueva; si se transmite, pide confirmacion y libera el PTT

### Escenario: Eliminar
- **CUANDO** se elimina un perfil
- **ENTONCES** siempre pide confirmacion y, si es el activo, se desconecta antes

### Escenario: Perfil de fuera
- **CUANDO** un perfil llega de la web, el movil o un archivo
- **ENTONCES** queda pendiente de aprobacion, no se puede activar y solo se aprueba en el PC de casa con el perfil completo; los perfiles de fuera solo admiten puertos enumerados en el equipo (sin radios de red ni rigctld externo)

## Requisito: Migracion de la configuracion previa

El sistema DEBE convertir la configuracion de radio anterior en perfiles sin que el usuario pierda su ajuste.

### Escenario: Una configuracion
- **CUANDO** existe `configuracion-rig.json` y no hay perfiles
- **ENTONCES** se crea un perfil con esos valores (conserva CAT nativo o rigctld externo) y ninguno se activa solo

### Escenario: Dos configuraciones distintas
- **CUANDO** Escritorio y Servicio tienen valores distintos
- **ENTONCES** se crean dos perfiles con nombres distintos; si son iguales, uno

## Requisito: Servicio dueno unico del hardware

El sistema DEBE tener un unico dueno del hardware del radio (el Servicio) que impide abrir dos veces el mismo puerto.

### Escenario: Doble apertura
- **CUANDO** otra aplicacion tiene el puerto
- **ENTONCES** se detecta antes de abrirlo, se informa y no se reintenta en bucle
- **Limitacion:** hasta la Fase 6 el Escritorio todavia abre el hardware por su cuenta

### Escenario: Respaldo
- **CUANDO** el motor no esta disponible y el perfil tiene modelo nativo
- **ENTONCES** se usa el CAT directo (41 modelos) y la pantalla indica "Modo respaldo"

### Escenario: IControlRig
- **CUANDO** el relay u otro servicio pide el control del radio
- **ENTONCES** `ControlRigActivo` delega en la conexion del perfil activo; sin radio, las ordenes fallan con un mensaje claro

## Requisito: Ajustes de comunicacion y PTT

El sistema DEBE permitir configurar la comunicacion serie completa y el metodo de PTT por perfil.

### Escenario: Valores derivados
- **CUANDO** se elige un modelo
- **ENTONCES** se proponen baudios (el mayor de la lista blanca dentro del rango anunciado), bits, paridad, parada y control de flujo del modelo, y el metodo de PTT (CAT si el modelo lo sabe, si no RTS)

### Escenario: Lineas y PTT
- **CUANDO** se configuran DTR y RTS y el metodo de PTT (CAT, DTR, RTS, VOX, **tarjeta CM108 o pin de la placa**) con puerto propio opcional
- **ENTONCES** el motor recibe `-C dtr_state/rts_state`, `-P` y `-p`; con el CAT nativo se manejan las lineas directamente; el respaldo no admite puerto de PTT propio
- **Tarjeta y pin (PRP ptt-gpio-cm108):** el motor se lanza con `-P None` y el PTT lo activa la aplicacion con su propio controlador; el bloque `Ptt` del perfil (dispositivo, salida, chip, linea, polaridad, retardo, cola, limite, deteccion de pegado) esta descrito en `docs/specs/ptt.md`

## Requisito: Split y transverter

El sistema DEBE ofrecer tres modos de split (ninguno, del radio y simulado) y un desplazamiento de transverter por perfil.

### Escenario: Split simulado
- **CUANDO** el perfil usa split simulado
- **ENTONCES** antes del PTT se desplaza la frecuencia y despues se restaura siempre, aunque falle el PTT, sin usar el split del radio

### Escenario: Transverter
- **CUANDO** un perfil tiene desplazamiento
- **ENTONCES** el usuario ve la frecuencia de banda y el radio recibe la de FI

## Requisito: Pruebas, puertos, exportacion y diagnostico

El sistema DEBE ofrecer pruebas de CAT y PTT, puertos con nombre de dispositivo, exportar e importar perfiles y un diagnostico de CAT en vivo.

### Escenario: Probar CAT
- **CUANDO** se pulsa "Probar CAT"
- **ENTONCES** se lee la frecuencia y se muestra exito o el motivo en menos de 5 s

### Escenario: Probar PTT
- **CUANDO** se pulsa "Probar PTT"
- **ENTONCES** el radio transmite como maximo 2 s y el PTT se libera siempre; si no se confirma la liberacion se desconecta el radio por seguridad; con VOX no hay nada que probar
- **PRP ptt-gpio-cm108:** la prueba pasa por el coordinador de PTT (limite, bloqueo y registro; se vincula mientras dura si no hay radio activo), existe tambien la "prueba en seco" y la prueba local exige el token de sesion local (`POST /api/control-rig/ptt/probar`; el antiguo `/probar-ptt` tambien)

### Escenario: Puertos con nombre
- **CUANDO** se lista un puerto
- **ENTONCES** se muestra el dispositivo cuando el sistema lo conoce (registro de Windows, sysfs)

### Escenario: Exportar e importar
- **CUANDO** se exportan perfiles
- **ENTONCES** el archivo no lleva puertos, host ni credenciales; al importarlos quedan pendientes y sin puerto

### Escenario: Diagnostico de CAT
- **CUANDO** se abre el diagnostico con el radio conectado
- **ENTONCES** se ven los ultimos 500 intercambios con hora, copiables, sin datos sensibles

# PARTE 3 — CAMBIOS DE LAS FASES 4 A 6 (construidos el 2026-11-24)

## Requisito: Un solo cliente mantiene el PTT, con limite de 180 s

El sistema DEBE arbitrar el PTT en el Servicio (`ICoordinadorPtt`): un unico titular, limite de transmision continua de 180 s y liberacion automatica, venga el PTT de donde venga.

### Escenario: Segundo cliente
- **CUANDO** dos clientes del mismo usuario piden PTT a la vez
- **ENTONCES** solo el primero lo obtiene y el segundo recibe un rechazo explicado (409); si el titular se desconecta, el PTT se libera y el otro puede pedirlo

### Escenario: Limite de 180 s
- **CUANDO** se transmite mas de 180 s (desde la web, el movil, una pantalla local, un servicio interno o el radio compartido)
- **ENTONCES** el vigilante del Servicio libera el PTT aunque el cliente o el tunel hayan caido; repetir la orden no amplia el limite; la Web conserva el suyo como segunda barrera (conectado al relay y al estado real que informa el Servicio)

### Escenario: Conexion perdida
- **CUANDO** un cliente remoto deja de enviar latidos (500 ms) durante 2 s, se desconecta su navegador o se cae el tunel con la web
- **ENTONCES** el PTT se libera en menos de 2 s; los clientes locales no necesitan latido

### Escenario: Ampliacion del coordinador (PRP ptt-gpio-cm108)
- **CUANDO** se usa cualquier metodo de PTT
- **ENTONCES** el coordinador aplica ademas el limite del perfil (10 a 180 s), el retardo y la cola, el modo bloqueo (423), la comprobacion de arranque, el aviso al 60 %, la deteccion opcional de PTT pegado y el registro de cada transmision; todo ello esta especificado en `docs/specs/ptt.md`

## Requisito: Seguridad de la configuracion remota

El sistema DEBE validar, limitar, aislar por usuario y auditar todo comando que llegue por la web o el movil.

### Escenario: Propietario
- **CUANDO** llega un comando de un usuario distinto al propietario de la estacion
- **ENTONCES** se rechaza (403) y se audita

### Escenario: Limite de ritmo
- **CUANDO** un usuario envia mas de 20 comandos por segundo
- **ENTONCES** el excedente se rechaza (429) y se audita

### Escenario: Perfil de fuera
- **CUANDO** llega un perfil por el relay
- **ENTONCES** se valida con listas blancas (modelo del catalogo, puerto enumerado, baudios permitidos, sin rigctld externo ni rutas) y, si es valido, queda SIEMPRE pendiente; si no, se rechaza (400) sin llegar al hardware

### Escenario: Pruebas remotas
- **CUANDO** se pide probar CAT o PTT de un perfil pendiente
- **ENTONCES** se rechaza (409) sin tocar el hardware; las pruebas solo valen para perfiles aprobados y el PTT de la prueba pasa por el arbitro

### Escenario: Aprobar desde fuera
- **CUANDO** un cliente remoto intenta aprobar un perfil (no existe comando para ello; un tipo desconocido se rechaza)
- **ENTONCES** se rechaza y el perfil sigue pendiente

### Escenario: Identidad del cliente
- **CUANDO** un navegador envia `clienteId` o `forzar` en el payload
- **ENTONCES** el servidor web los descarta y pone `web:{conexion}`; el servicio solo acepta identidades `web:` o `movil:` de los remotos

### Escenario: Auditoria
- **CUANDO** se audita un comando
- **ENTONCES** se anotan usuario, hora, accion, resultado y un detalle corto (nombre o identificador de perfil, campo rechazado), sin claves, credenciales ni IP y sin saltos de linea

## Requisito: Aprobacion local de perfiles remotos

El sistema DEBE exigir aprobacion en el PC de casa, con token de sesion local, y NO permitirla desde la web ni el movil.

### Escenario: Ruta local
- **CUANDO** se aprueba un perfil (`HubRig.AprobarPerfil` o `POST /api/control-rig/perfiles/{id}/aprobar`)
- **ENTONCES** se exige conexion de loopback, token de sesion local con permiso `control` (comparacion de tiempo constante) y, en la API, la cabecera del panel; sin ellos, 403

### Escenario: Token
- **CUANDO** arranca el Servicio
- **ENTONCES** genera un token de 256 bits en memoria que solo se entrega en la pagina servida a este equipo

## Requisito: Compartir el radio con otras aplicaciones locales

El sistema DEBE ofrecer un proxy local del protocolo rigctl, desactivado por defecto.

### Escenario: Solo loopback y ordenes permitidas
- **CUANDO** una aplicacion local se conecta (127.0.0.1, puerto 4533 por defecto)
- **ENTONCES** puede leer y fijar frecuencia, modo y PTT y leer el VFO; cualquier orden que cambie la configuracion se rechaza (`RPRT -9`) y las conexiones de otros equipos no se aceptan

### Escenario: PTT por el arbitro
- **CUANDO** una aplicacion local pide PTT
- **ENTONCES** pasa por el mismo arbitro y limite de 180 s que el resto, y se libera al cerrarse su conexion
- **Compatibilidad NET rigctl (2026-11-26):** responde a `\chk_vfo` (0), `\dump_state` (protocolo 1, tabla fija sin funciones ni niveles, tomada de `rigctld -m 1` de Hamlib 4.6.1), `\dump_caps` (resumen fijo), `\get_powerstat`, `\get_split_vfo`, `\get_rit` y `\get_xit`; sin protocolo extendido (`+`, `;`). No comprobado con WSJT-X real (ver `PENDIENTES.md`). Antes: sin `\dump_state` (el cliente `NET rigctl` de Hamlib no podia abrirlo)

## Requisito: Pantalla de configuracion de radio

El sistema DEBE ofrecer una pantalla de configuracion de radio estilo WSJT-X en la app de casa y en la Web.

### Escenario: Configurar
- **CUANDO** el usuario elige fabricante y modelo
- **ENTONCES** ve el aviso de estabilidad, se rellenan los valores recomendados, elige puerto (con nombre de dispositivo), ajusta comunicacion, PTT, split y transverter, valida campo a campo al momento y puede probar CAT y PTT (con confirmacion) y guardar

### Escenario: Acciones destructivas
- **CUANDO** el usuario elimina un perfil, activa otro con el radio transmitiendo, aprueba un perfil, prueba el PTT, activa "compartir radio" o edita desde la web un perfil aprobado
- **ENTONCES** la pantalla pide confirmacion antes de actuar

### Escenario: Solo en la app de casa
- **CUANDO** se abre la pantalla en la app de casa
- **ENTONCES** ofrece ademas aprobar perfiles pendientes (con el detalle completo), compartir el radio, el diagnostico de CAT copiable, la auditoria de ordenes remotas y exportar e importar perfiles

### Escenario: Web sin el PC de casa
- **CUANDO** la app de casa no esta conectada
- **ENTONCES** la Web muestra "radio no disponible" y no acepta comandos

### Escenario: Idioma y tema
- **CUANDO** el idioma es espanol o ingles
- **ENTONCES** todos los textos salen de los recursos (Servicio) o de `radioTextos.js` (Web, generado de la misma fuente); los colores salen de `--tema-*`, el estado lleva icono y texto y hay estados vacio, cargando y error

## Requisito: Escritorio como cliente del Servicio

El sistema DEBE hacer que el Escritorio no controle el hardware y use el Servicio por SignalR.

### Escenario: Control por el Servicio
- **CUANDO** el Escritorio conecta, cambia frecuencia, modo o PTT
- **ENTONCES** lo hace por `ClienteRigServicio : IControlRig` contra `/hubs/rig`; el PTT pasa por el arbitro y, si otro cliente lo mantiene, recibe el motivo; ningun camino de DI crea `ClienteCatSerial` ni `ClienteRigctld`

### Escenario: Servicio no iniciado
- **CUANDO** el Servicio no esta en marcha
- **ENTONCES** el Escritorio lo inicia o explica como hacerlo (nunca bloquea)

### Escenario: Audio local
- **CUANDO** se usa el audio y el waterfall
- **ENTONCES** siguen locales al Escritorio

# PARTE 4 — REVISION DE SEGURIDAD DE LA FASE 4 Y EMPAQUETADO (Fase 8 construible sin red, 2026-11-24)

## Requisito: Servicio local protegido frente a otras paginas del navegador

El sistema DEBE rechazar las peticiones al Servicio local (hubs y API) que no vengan de una pagina del propio Servicio ni de un cliente que no sea navegador.

### Escenario: Reasignacion de DNS
- **CUANDO** llega una peticion cuyo `Host` no es `localhost`, `127.0.0.1` o `[::1]` (ni uno de `Seguridad:HostsPermitidos`)
- **ENTONCES** se rechaza con 403 antes de llegar a ningun hub, API ni pagina (y por tanto no se entrega el token de sesion local)

### Escenario: Secuestro de WebSocket entre sitios
- **CUANDO** una peticion lleva `Origin` y su host y puerto no son los del propio Servicio (o el origen es `null` o no es http/https)
- **ENTONCES** se rechaza con 403 (CORS no protege a los WebSocket, de modo que el hub de radio lo exige aqui)

### Escenario: Clientes que no son navegador
- **CUANDO** la peticion no lleva `Origin` (Escritorio, pruebas, herramientas)
- **ENTONCES** pasa si el `Host` es local

## Requisito: Ordenes numericas y mensajes de los comandos remotos

El sistema DEBE rechazar los valores numericos no validos antes de tocar el radio y NO DEBE reflejar en la respuesta ni en la auditoria el texto recibido del cliente.

### Escenario: Potencia no valida
- **CUANDO** llega una orden de potencia con `NaN`, infinito, un valor negativo o mayor de 5000 W
- **ENTONCES** se rechaza con 400 sin llegar al radio

### Escenario: Valor mal formado
- **CUANDO** un valor no se puede interpretar (por ejemplo, texto en lugar de un numero)
- **ENTONCES** la respuesta es "Valor no valido." sin repetir lo recibido, y lo mismo se anota en la auditoria

## Requisito: Interfaz web sin HTML dinamico

El sistema DEBE mostrar los textos que vienen del equipo de casa o del usuario (errores, nombres de perfil, respuestas) como texto, nunca como HTML.

### Escenario: Registro de ordenes de la web
- **CUANDO** el registro de ordenes de `controlRemoto.js` muestra un mensaje de error del equipo de casa
- **ENTONCES** se inserta como nodo de texto; una prueba falla si los scripts de radio asignan HTML con contenido dinamico

## Requisito: Logs sin texto inyectado por el cliente

El sistema DEBE limpiar de saltos de linea y acortar los datos que vienen del navegador antes de escribirlos en el log.

### Escenario: Usuario suplantado en un comando
- **CUANDO** un navegador envia un comando con un `UsuarioId` distinto del suyo que contiene saltos de linea
- **ENTONCES** se rechaza y el log lo anota en una sola linea y con un maximo de 64 caracteres

## Requisito: Estado de transmision fiel al arbitro

El sistema DEBE reflejar en el estado de operacion lo que el arbitro de PTT dice, no lo que hizo la ultima pantalla local que se cerro.

### Escenario: Se cierra una pantalla local mientras transmite otro cliente
- **CUANDO** se desconecta una pagina local que no mantenia el PTT y un cliente remoto transmite
- **ENTONCES** el estado sigue en "transmitiendo" (no se reinicia la segunda barrera de 180 s de la web)

## Requisito: Empaquetado verificado de Hamlib (Windows)

El sistema DEBE incluir en el publish de Windows solo binarios oficiales de Hamlib cuya version y huella SHA-256 coincidan con el manifiesto, sin guardarlos en el repositorio.

### Escenario: Publish con Hamlib
- **CUANDO** se publica con `-p:HamlibDir=<carpeta>` y todos los archivos coinciden con `empaquetado/hamlib/hamlib-manifiesto.json`
- **ENTONCES** los binarios se copian a `hamlib\bin`, los textos de licencia a `hamlib\licencias` y la copia se vuelve a comprobar

### Escenario: Algo no coincide
- **CUANDO** falta un archivo, una huella o la version no coinciden, hay un binario sin declarar, un nombre con carpetas, un enlace simbolico o el manifiesto tiene valores sin rellenar
- **ENTONCES** el publish falla y no se copia nada (codigos de salida: 1 contenido, 2 manifiesto, 3 faltan archivos)

### Escenario: Binario no verificado
- **CUANDO** la huella de `rigctld` no coincide
- **ENTONCES** no se ejecuta para leer su version

### Escenario: rotctld
- **CUANDO** el paquete verificado no incluye `rotctld`
- **ENTONCES** se avisa (o se falla con `HamlibExigirRotctld=true`); hay que comprobar con la distribucion oficial si lo trae (lo usa el PRP de satelites y rotor)

### Escenario: Sin Hamlib en el publish
- **CUANDO** no se indica `HamlibDir` (y `HamlibObligatorio` no es true)
- **ENTONCES** el publish no incluye Hamlib y la aplicacion lo busca en `RADIOAFICIONADO_HAMLIB_DIR`, el PATH o instalaciones habituales (en Linux y macOS siempre es el del sistema)

## Requisito: Aviso de licencias de Hamlib

El sistema DEBE llevar los avisos de licencia de Hamlib (LGPL-2.1 la biblioteca, GPL-2.0 las utilidades como proceso aparte) y la oferta de codigo fuente.

### Escenario: Distribucion
- **CUANDO** se distribuye el publish con Hamlib
- **ENTONCES** incluye los textos de licencia, `NOTICES.md` explica el uso como proceso separado y la oferta de codigo fuente (con el contacto del distribuidor por rellenar antes de distribuir)

## Requisito: Convivencia con el seguimiento de satelites

El sistema DEBE impedir que las ordenes remotas pisen el Doppler automatico del seguimiento de satelites y DEBE admitir como unica orden remota del seguimiento la parada del propietario (PRP satelites-doppler-rotor, ADR-014).

### Escenario: Ordenes de frecuencia durante el seguimiento
- **CUANDO** el seguimiento controla el radio (preparando o siguiendo, sin modo solo mostrar) y el cliente remoto ordena frecuencia, banda, modo, VFO o split
- **ENTONCES** se rechaza con 409 y el codigo `seguimiento_activo`, queda en la auditoria y el usuario local puede seguir girando el mando

### Escenario: Parada remota
- **CUANDO** el propietario autenticado envia `DetenerSeguimiento` por el relay
- **ENTONCES** se ejecuta la parada de emergencia del seguimiento (rotor detenido, transmision liberada por el arbitro de PTT y seguimiento en pausa) y cualquier otro usuario recibe 403

### Escenario: Sin ordenes de movimiento remotas
- **CUANDO** se revisa el contrato remoto
- **ENTONCES** no existe ninguna orden para iniciar, pausar o reanudar un seguimiento ni para mover el rotor

## No construido todavia

- **Fase 7 (movil):** extraida al PRP `prp-movil-control-remoto`; el relay, el arbitro y el latido ya estan listos para ese cliente.
- **Fase 8, parte que exige una persona o la red:** version definitiva y huellas SHA-256 del manifiesto desde la release oficial, contenido real del zip oficial (DLL y `rotctld.exe`), contacto de la oferta de codigo fuente, revision legal, y mostrar `NOTICES.md` en "Acerca de". Ver `PENDIENTES.md`.
