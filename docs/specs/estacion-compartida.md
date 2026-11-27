# Especificacion: Estacion compartida con roles, cuotas y turnos de transmision

> **Spec viva del PRP `prp-estacion-compartida-roles`.** Describe el comportamiento ACTUAL: la parte 1 es la linea base anterior al PRP (el unico que opera la radio es su propietario) y la parte 2 lo construido. Se actualiza al archivar un PRP con delta de esta area. Todo lo que exige radio, red, telefono o revision legal reales queda en `PENDIENTES.md`.

**Area:** Estacion compartida (invitaciones, roles y permisos, limites por licencia, turnos y cola, cuotas, reservas, corte, modo estricto, registro encadenado, audio de invitados)
**Ultima actualizacion:** 2026-11-27 (puesta al dia: API movil de la estacion, cuota desde la concesion del PTT, migracion aplicada en produccion el 2026-11-26)

---

# PARTE 1 — LINEA BASE (antes de este PRP)

## Requisito: Solo el propietario opera su radio

El sistema DEBE permitir que solo el propietario de una estacion envie ordenes a su radio por el relay, y NO DEBE entregar estado ni respuestas a nadie mas.

### Escenario: Aislamiento por usuario
- **CUANDO** un usuario autenticado envia un comando con un `UsuarioId` distinto del suyo **ENTONCES** el relay lo rechaza; el Servicio rechaza ademas a cualquier usuario distinto del propietario de la estacion (403) y lo audita

### Escenario: Limite de ordenes
- **CUANDO** un usuario envia mas de 20 ordenes por segundo **ENTONCES** el exceso se rechaza con 429 y se audita

### Escenario: Limite de PTT
- **CUANDO** el PTT lleva 180 s de transmision continua **ENTONCES** `ICoordinadorPtt` lo libera en la estacion de casa (y `ControladorTimeoutPtt` de la web actua como segunda barrera, alimentado por el estado real de transmision que informa la estacion)

---

# PARTE 2 — LO CONSTRUIDO

## Requisito: Activacion del uso compartido

El sistema DEBE permitir al propietario activar o desactivar el uso compartido de su estacion, y NO DEBE permitir acceso de terceros mientras este desactivado.

### Escenario: Primera activacion
- **CUANDO** el propietario activa el uso compartido por primera vez **ENTONCES** debe leer y aceptar el aviso legal y quedan registradas la version aceptada y la fecha

### Escenario: Desactivado
- **CUANDO** el uso compartido esta desactivado **ENTONCES** toda orden de un tercero se rechaza (503 `estacion_no_compartida`) y los terceros ven "estacion no disponible"

## Requisito: Roles de miembro

El sistema DEBE ofrecer cuatro roles base (propietario, operador, invitado con limites y solo escucha) y plantillas de rol propias editables por el propietario.

### Escenario: Solo escucha
- **CUANDO** un miembro tiene el rol solo escucha **ENTONCES** ve estado, espectro y decodificaciones y escucha audio, y no puede enviar ninguna orden a la radio (se comprueba cada valor de `TipoComandoRig`: todo lo que no es consultar el estado se rechaza con 403)

### Escenario: Invitado y operador
- **CUANDO** un miembro tiene el rol invitado u operador **ENTONCES** puede pedir turno, cambiar frecuencia y modo y transmitir dentro de los limites de su invitacion y de su licencia; solo el operador puede ademas enviar audio

### Escenario: Plantilla editada
- **CUANDO** el propietario edita una plantilla de rol **ENTONCES** el cambio se aplica a las siguientes ordenes de los miembros que la usan

### Escenario: Lo que un tercero nunca puede hacer
- **CUANDO** un tercero envia VFO, split, conexion, perfiles, politica, corte, expulsion, presencia o un comando desconocido **ENTONCES** se rechaza siempre con `solo_propietario`

## Requisito: Invitaciones con caducidad

El sistema DEBE permitir crear invitaciones con rol, limites, caducidad (por defecto 48 horas) y numero maximo de usos, entregadas como enlace y codigo QR, y NO DEBE guardar el codigo en claro.

### Escenario: Uso vigente
- **CUANDO** una persona usa una invitacion vigente **ENTONCES** pasa a ser miembro con el rol y los limites de la invitacion y se incrementa el contador de usos (una invitacion de un solo uso gestionada por 50 intentos concurrentes la gana exactamente uno)

### Escenario: Caducada, agotada o revocada
- **CUANDO** una invitacion esta caducada, agotada o revocada **ENTONCES** se rechaza con 410 y el motivo concreto y queda registrado el intento; un codigo inexistente o incorrecto da un 404 generico

### Escenario: Revocacion
- **CUANDO** el propietario revoca una invitacion **ENTONCES** deja de funcionar al instante sin afectar a los miembros que ya entraron; una persona revocada no puede volver con la misma invitacion

### Escenario: Emergencia
- **CUANDO** el propietario crea una invitacion de emergencia **ENTONCES** se genera con rol operador, 4 horas de caducidad y un solo uso

### Escenario: Sin codigo en claro
- **CUANDO** se guarda una invitacion **ENTONCES** solo se persisten hash HMAC-SHA256 con sal, sal y prefijo de 8 caracteres; el codigo no aparece en la base de datos, ni en la politica que recibe la estacion, ni en el registro

## Requisito: Aprobacion local de miembros que transmiten

El sistema DEBE exigir, en modo estricto, que el alta de un miembro con permiso de operar la radio y toda ampliacion de sus privilegios se aprueben en el PC de casa, y NO DEBE permitir esa aprobacion desde la web ni desde el movil.

### Escenario: Pendiente
- **CUANDO** una persona acepta una invitacion con permiso de operar en modo estricto **ENTONCES** queda "pendiente" y solo puede escuchar hasta que el propietario la apruebe en el PC de casa

### Escenario: Aprobacion remota rechazada
- **CUANDO** un cliente remoto intenta aprobar un miembro en modo estricto **ENTONCES** se rechaza (403 `aprobacion_local_requerida`) y se registra; el relay no tiene ningun comando para aprobar

### Escenario: Ampliacion de privilegios
- **CUANDO** la web (o quien la controle) amplia el rol, los permisos o el nivel de licencia de un miembro ya aprobado **ENTONCES** los permisos efectivos en la estacion son los aprobados en local hasta que se reapruebe; una reduccion se aplica al instante

### Escenario: Sin modo estricto
- **CUANDO** el modo estricto esta desactivado **ENTONCES** el propietario puede aprobar tambien desde la web

## Requisito: Limites regulatorios por licencia

El sistema DEBE calcular los limites efectivos de cada operador como la interseccion de los privilegios de su licencia declarada, los de la estacion y los fijados por el propietario, y aplicarlos a cada orden en la estacion de casa.

### Escenario: Frecuencia, modo o potencia fuera de los limites
- **CUANDO** un invitado ordena una frecuencia, modo o potencia que su licencia, el plan de banda o el propietario no permiten **ENTONCES** la orden se rechaza con el motivo (`fuera_de_banda`, `modo_no_permitido`, `potencia_excedida`, `licencia_insuficiente`, `fuera_de_franja`) y queda registrada; si el propietario eligio recortar, la potencia se ejecuta con el maximo

### Escenario: Licencia caducada o sin comprobar
- **CUANDO** la licencia declarada de un miembro caduca **ENTONCES** pasa a "suspendido"; **CUANDO** el propietario no ha confirmado haberla comprobado **ENTONCES** el miembro solo transmite si el propietario lo ha permitido de forma expresa

### Escenario: Estado de la radio desconocido
- **CUANDO** no se conoce la frecuencia o el modo actuales de la radio **ENTONCES** el PTT de un tercero se rechaza (nunca se abre por defecto)

## Requisito: Turnos de transmision y cola

El sistema DEBE permitir que solo un usuario a la vez tenga el turno de transmision, con cola de espera, tiempo maximo por turno, liberacion por inactividad y prioridad absoluta del propietario.

### Escenario: Exclusion mutua
- **CUANDO** 1000 personas piden el turno a la vez **ENTONCES** solo una lo obtiene y 999 entran en la cola con su posicion; la misma persona pidiendolo 1000 veces recibe una concesion y 999 "ya eres titular"

### Escenario: Tiempo e inactividad
- **CUANDO** el titular supera el tiempo maximo (600 s por defecto) o la inactividad (60 s sin orden) **ENTONCES** el turno termina, se suelta el PTT y pasa al siguiente

### Escenario: Propietario
- **CUANDO** el propietario pide el turno, opera la radio desde la web o toma el PTT en local **ENTONCES** el titular pierde el turno y el PTT al instante, recibe "el propietario ha tomado la radio" y queda el primero de la cola; el turno pasa al siguiente cuando el propietario lo libera

### Escenario: Relevo y liberacion
- **CUANDO** el titular cede el turno a una persona elegible **ENTONCES** pasa sin cola y queda registrado; **CUANDO** lo libera **ENTONCES** pasa al siguiente

### Escenario: Perdida del enlace
- **CUANDO** el tunel con la web se cae mientras un invitado transmite **ENTONCES** la estacion libera el PTT, vacia el turno y la cola y cierra el audio de los invitados en menos de 2 s sin depender de la web

## Requisito: Cuotas de tiempo y de transmision

El sistema DEBE permitir fijar por miembro cuotas diarias, semanales y mensuales de tiempo de transmision y de conexion, sesiones por dia y franjas horarias en la zona horaria de la estacion.

### Escenario: Avisos y agotamiento
- **CUANDO** un miembro llega al 80 % de una cuota **ENTONCES** recibe un aviso (una sola vez por periodo); **CUANDO** la agota **ENTONCES** recibe el aviso del 100 %, pierde el turno y solo puede escuchar hasta el reinicio (429)

### Escenario: Reinicio
- **CUANDO** empieza un nuevo dia, semana (lunes) o mes en la zona horaria de la estacion **ENTONCES** los contadores se reinician

### Escenario: Franja
- **CUANDO** un miembro pide el turno fuera de su franja **ENTONCES** se rechaza con la franja permitida

## Requisito: Reserva de franjas

El sistema DEBE permitir reservar franjas por miembro, con aviso de solapes y prioridad en la cola al titular de la reserva, nunca sobre el propietario.

### Escenario: Reserva y solape
- **CUANDO** un miembro reserva una franja libre **ENTONCES** queda confirmada; **CUANDO** se solapa con otra **ENTONCES** se rechaza con 409 (100 intentos concurrentes de la misma franja: gana uno)

### Escenario: Prioridad
- **CUANDO** llega la franja reservada **ENTONCES** su titular pasa por delante de la cola; los demas esperan hasta 120 s a que aparezca

## Requisito: Revocacion y corte inmediatos

El sistema DEBE permitir al propietario revocar a un miembro, suspenderlo o cortar el acceso de todos los terceros con efecto inmediato, desde la estacion de casa sin internet y desde la web y el movil.

### Escenario: Revocar o suspender
- **CUANDO** el propietario revoca o suspende a un miembro **ENTONCES** se libera su PTT, pierde turno y cola, se cierra su audio y se le saca de los grupos de difusion de la web

### Escenario: Corte general
- **CUANDO** el propietario activa el corte (web, movil o PC de casa) **ENTONCES** se libera el PTT, se expulsa a todos los terceros y se bloquean las entradas hasta levantarlo; el corte local se aplica sin la web, no lo levanta la web y se sincroniza al reconectar

### Escenario: Lista local de bloqueo
- **CUANDO** el propietario bloquea a alguien en el PC de casa **ENTONCES** la web no puede volver a admitirlo

## Requisito: Modo estricto

El sistema DEBE ofrecer un modo estricto activado por defecto que exige presencia del propietario, aprobacion local, recordatorio de identificacion y limites duros.

### Escenario: Presencia
- **CUANDO** el propietario deja de estar presente mas de 60 s **ENTONCES** las transmisiones de terceros se suspenden y no se conceden turnos nuevos hasta que vuelva (la estacion sigue mostrando el estado)

### Escenario: Identificacion y desactivacion
- **CUANDO** un tercero lleva 10 minutos operando **ENTONCES** se le recuerda que debe identificarse con el indicativo de la estacion; **CUANDO** el propietario desactiva el modo estricto **ENTONCES** debe confirmar sus responsabilidades y queda registrado

## Requisito: Registro de actividad a prueba de manipulaciones

El sistema DEBE registrar de forma encadenada cada accion relevante por usuario y estacion, mostrar a cada persona su propia actividad y al propietario la de todos, y permitir exportarla.

### Escenario: Cadena
- **CUANDO** se anota una accion **ENTONCES** se anade con usuario, hora, tipo y datos de la radio (banda, modo, frecuencia, potencia); 200 anotaciones concurrentes forman una cadena integra

### Escenario: Alteracion
- **CUANDO** se modifica, borra (en el medio o al final con el ultimo hash anotado aparte) o reordena una entrada **ENTONCES** la verificacion de integridad lo detecta en el 100 % de los casos de prueba

### Escenario: Visibilidad, retencion y anonimizacion
- **CUANDO** un miembro consulta su actividad **ENTONCES** solo ve la suya; la retencion (365 dias por defecto) borra un prefijo antiguo y nunca la ultima entrada; la anonimizacion quita el usuario de las entradas con mas de 30 dias sin romper la cadena

### Escenario: Exportacion
- **CUANDO** el propietario exporta el libro **ENTONCES** obtiene CSV de turnos (operador, duracion, transmision, bandas, modos y contactos) o ADIF con `OPERATOR` y `STATION_CALLSIGN` en cada contacto, atribuidos por la ventana de turno; los campos de texto se protegen contra la inyeccion de formulas

## Requisito: Aviso legal y reglas de la casa

El sistema DEBE mostrar un aviso legal por pais y las reglas de la casa antes de unirse y registrar la version aceptada y la fecha.

### Escenario: Union
- **CUANDO** una persona se une **ENTONCES** ve la vista previa (propietario, rol, mensaje, reglas y aviso) sin gastar la invitacion, y debe aceptar aviso y reglas; **CUANDO** cambia la version del aviso **ENTONCES** debe aceptarlo de nuevo antes de volver a transmitir (`aviso_legal_pendiente`)

### Escenario: Sin texto por pais
- **CUANDO** no existe texto legal especifico para el pais **ENTONCES** se muestra el aviso general que remite a la normativa local (hoy es el unico: sin revisar por una persona)

## Requisito: Proteccion del equipo durante la operacion de terceros

El sistema DEBE vigilar la relacion de onda estacionaria mientras transmite un tercero y cortar el PTT si supera el umbral.

### Escenario: SWR alto
- **CUANDO** el SWR supera el umbral (3,0 por defecto, valor de partida) durante la transmision de un tercero **ENTONCES** se libera el PTT, se registra y se avisa a ambos

### Escenario: Radio sin SWR
- **CUANDO** la radio no informa de SWR **ENTONCES** la proteccion no bloquea la operacion

## Requisito: Notificaciones al propietario y presencia

El sistema DEBE avisar al propietario de entradas, solicitudes de aprobacion, cuotas agotadas, protecciones y caducidades, y exigir presencia en modo estricto.

### Escenario: Avisos
- **CUANDO** alguien se une, queda pendiente de aprobacion, agota una cuota, activa la proteccion o cuando una licencia o invitacion caduca en menos de 24 h **ENTONCES** el propietario recibe un aviso en sus clientes conectados (navegador y movil por el relay; el envio push al movil queda para el PRP de servicios en linea)

## Requisito: Limite de oyentes y capacidad

El sistema DEBE limitar los oyentes de audio simultaneos por estacion segun un maximo configurable (3 por defecto, de 0 a 20).

### Escenario: Tope
- **CUANDO** el numero de oyentes alcanza el maximo **ENTONCES** el siguiente recibe un 429 explicado (`oyentes_maximos`) y sigue viendo estado y decodificaciones; el propietario no cuenta; 100 intentos concurrentes nunca superan el tope

## Requisito: Estadisticas por miembro

El sistema DEBE mostrar al propietario, por miembro, horas conectado, horas transmitidas, bandas y modos usados y contactos atribuidos.

### Escenario: Consulta
- **CUANDO** el propietario abre las estadisticas de un miembro **ENTONCES** ve el consumo del periodo y el historial de sesiones; no puede ver las de miembros de otra estacion

## Requisito: Integracion con el SDR compartido

El sistema DEBE ser el dueno de la tabla unica de invitaciones y del gestor unico de pares WebRTC, y del permiso `EscucharSdr`.

### Escenario: Invitaciones del SDR
- **CUANDO** el SDR crea o valida una invitacion de escucha **ENTONCES** usa `invitaciones_estacion` (por defecto) mediante `ProveedorInvitacionesSdrEstacion`; solo valen las invitaciones cuyo rol incluye `EscucharSdr`; cada union consume un uso (100 por defecto en las creadas desde el SDR); la revocacion expulsa al invitado

### Escenario: Pares WebRTC
- **CUANDO** una persona autorizada a escuchar audio abre un par **ENTONCES** `GestorParesWebRtc` crea uno por oyente respetando el tope; al revocar, suspender, cortar o caerse el tunel se cierran los pares afectados; el audio entrante hacia la radio solo se acepta del titular del turno con permiso de enviar audio

## Requisito: API movil de la estacion compartida

El sistema DEBE ofrecer al movil, con su token Bearer, la lista de estaciones, unirse con invitacion, el estado, pedir y liberar turno y el aviso legal, y NO DEBE decidir el turno en la Web.

### Escenario: Unirse
- **CUANDO** el movil se une con una invitacion
- **ENTONCES** debe aceptar el aviso legal y las reglas de la casa (`aceptaAvisoLegal`), con un limite de 10 intentos por 10 minutos; un no miembro y el propietario reciben el mismo 404
- **Test:** tests/RadioAficionado.Web.Tests/Movil/ApiMovilEstacionIntegracionTests.cs

### Escenario: Turno y estado
- **CUANDO** el movil pide o libera turno o consulta el estado
- **ENTONCES** la Web comprueba la membresia y el permiso de la matriz de permisos, envia la orden a la estacion de casa y responde con el ultimo estado que esta comunico (`CacheEstadoEstacion`, espera de hasta 2,5 s) o vacio; el resultado real llega por el hub
- **Test:** tests/RadioAficionado.Web.Tests/Movil/ApiMovilEstacionIntegracionTests.cs

## Requisito: La cuota de un tercero cuenta desde la concesion del PTT

El sistema DEBE empezar a contar la cuota de transmision de un tercero cuando el coordinador concede el PTT, y NO DEBE contarla al aceptar la orden.

### Escenario: Concesion
- **CUANDO** `ICoordinadorPtt` dispara `PttConcedido` para un cliente tercero (prefijo `web:`)
- **ENTONCES** `GuardiaTerceros` inicia el contador de cuota y anota `TransmisionInicio`; el segundo cliente que recibe `OcupadoPorOtro` no consume cuota
- **Test:** tests/RadioAficionado.Servicio.Tests/EstacionCompartida/RegresionesAuditoriaCodigoTests.cs

### Escenario: Transmision que nadie cierra
- **CUANDO** una transmision en vivo anotada no se cierra en 210 s
- **ENTONCES** se considera huerfana y se descarta (red de seguridad, mayor que el limite de 180 s del coordinador)
- **Test:** tests/RadioAficionado.Servicio.Tests/EstacionCompartida/RegresionesAuditoriaCodigoTests.cs

### Escenario: Miembro sin indicativo
- **CUANDO** un miembro no tiene indicativo
- **ENTONCES** se rechaza con `licencia_no_comprobada` (antes se validaba con un indicativo de reserva)
- **Test:** tests/RadioAficionado.Servicio.Tests/EstacionCompartida/RegresionesAuditoriaCodigoTests.cs

## Contrato de errores

| Escenario | Codigo | Cuerpo |
|---|---|---|
| Parametros invalidos | 400 | codigo estable del campo |
| No autenticado, no miembro activo, aprobar desde remoto, orden fuera del rol | 401 / 403 | "No autorizado" con motivo generico; detalle en el registro |
| Estacion, miembro o invitacion inexistente | 404 | "No encontrado" (sin revelar si la estacion existe) |
| Turno ocupado, reserva solapada, miembro ya existente | 409 | motivo y posicion en cola |
| Invitacion caducada, agotada o revocada | 410 | motivo concreto |
| Cuota agotada, tope de oyentes, ordenes por segundo | 429 | cuota o limite |
| Estacion no disponible, corte activo, propietario ausente | 503 | causa |

## Piezas

- Dominio: `Dominio/EstacionCompartida/` (roles y permisos, limites, entidades, `CalculadorLimitesEfectivos`, registro encadenado, contratos de turnos).
- Aplicacion: `Aplicacion/EstacionCompartida/` (servicio de estacion, de reservas y de registro; repositorio en memoria).
- Infraestructura: `Infraestructura/EstacionCompartida/` (`GeneradorQr`, `LibroEstacion`, `ProveedorInvitacionesSdrEstacion` y almacenes).
- Servicio: `Servicio/EstacionCompartida/` (politica firmada, arbitro de turnos, contadores, guardia de terceros, vigilante, enlace con el relay y API local), `Remoto/GestorParesWebRtc.cs`.
- Web: contexto de identidad (6 tablas), `RepositorioEstacionCompartidaEf`, `NotificadorEstacionHub`, grupos por estacion en `HubRelayRig` y `HubTunelServicio`, `EstacionCompartidaController` y vistas.

## Lo que NO esta cubierto aqui

- Escritorio (Avalonia): la aprobacion y el corte locales estan en la API del Servicio (`/api/estacion-compartida/*`); la vista de Escritorio no se ha construido (`DEUDA.md`).
- Chat entre miembros, estacion de club, varios radios, escucha anonima por enlace publico, modo demo para invitados y textos legales traducidos por pais: pasan a futuros PRP (`ROADMAP.md`).
- Opus y la medicion de subida real; el aviso push al movil; el escaneo real del QR y la prueba con invitados reales por `ham.felcos.es` (`PENDIENTES.md`). La migracion de las 6 tablas se aplico en produccion el 2026-11-26 (`SCHEMA.md`).
