# PRP: Estacion remota compartida con roles, cuotas y turnos de transmision

**Fecha:** 2026-11-23
**Autor:** Claude (con Felipe Costales)
**Estado:** Borrador (decisiones tomadas con las opciones recomendadas, Regla 1)
**Veredicto:** go
**Proyecto:** RadioAficionado

---

# PARTE A — QUE (sin tecnologia)

## Objetivo

Que un radioaficionado con la radio en casa (el propietario) pueda invitar a otras personas a escuchar y operar su estacion a distancia, con roles, limites de tiempo y de transmision, un unico transmisor a la vez, registro de quien hizo que y cuando, y la capacidad de cortar el acceso de todos al instante, respetando los limites de licencia de cada operador y avisando de que la normativa depende de cada pais.

## Por Que

| Problema | Solucion |
|----------|----------|
| Hoy solo el dueno de la cuenta puede usar su estacion remota: no se puede prestar la radio a un amigo, a un club o a un alumno | Invitaciones con rol (solo escucha, invitado con limites, operador) y caducidad |
| Compartir la cuenta o la clave de acceso es la unica forma actual de dar acceso, y no se puede quitar a una sola persona | Cada persona entra con su propia cuenta y el propietario revoca a una sola sin afectar al resto |
| Si dos personas pulsan transmitir a la vez, se pisan o se estropea el equipo | Un unico titular de turno de transmision, cola de espera y liberacion automatica |
| Un invitado podria transmitir en una banda, modo o potencia que su licencia no permite | Los limites se calculan por licencia del operador y de la estacion, y se aplican en la propia estacion, no solo en la web |
| El propietario no sabe quien uso su radio, cuando ni durante cuanto tiempo | Registro de actividad por usuario, a prueba de manipulaciones y exportable |
| Un invitado puede acaparar la radio o transmitir de madrugada molestando a los vecinos | Cuotas de tiempo y de transmision, y franjas horarias permitidas |
| Operar a distancia por terceros es legal o no segun el pais y la clase de licencia | Avisos legales por pais con aceptacion registrada y un modo estricto activado por defecto; el propietario siempre puede cortar |
| El limite de 180 s de transmision continua en la web nunca se activa (nadie lo alimenta) y no puede liberar el PTT si el enlace cae | Los temporizadores de seguridad viven en la estacion de casa y cubren a todos los operadores |

## Criterios de Exito

- [ ] La revocacion de un miembro o el corte general libera el PTT y expulsa a la persona (o a todas) en menos de 2 s (percentil 95) cuando se ordena desde la web o el movil con conexion estable, y tambien en menos de 2 s cuando se ordena desde el PC de casa aunque la web este caida (corte local).
- [ ] 0 transmisiones simultaneas de dos usuarios distintos en 1000 intentos concurrentes de pedir turno en pruebas automaticas.
- [ ] 100 % de las ordenes que violan los limites del rol o de la licencia (banda, modo, potencia, franja, cuota) se rechazan antes de llegar a la radio y quedan registradas; 0 pasan.
- [ ] 0 usos de una invitacion caducada, agotada o revocada en las pruebas de seguridad; el codigo de invitacion no se almacena en claro.
- [ ] El 100 % de las acciones relevantes (entrada, salida, turno, transmision, cambio de frecuencia o modo, denegacion, expulsion, corte, cambios de miembros e invitaciones) aparece en el registro con usuario y hora; una alteracion del registro se detecta en el 100 % de los casos de prueba.
- [ ] Un invitado de solo escucha recibe 0 mensajes de control de la radio y 0 capacidad de enviar ordenes (verificado por pruebas por cada orden posible).
- [ ] El numero de oyentes simultaneos de audio respeta el maximo configurado; el intento n+1 recibe un rechazo explicado.
- [ ] Todo texto, estado vacio, error y confirmacion nuevo existe en espanol e ingles y respeta los temas del producto.

**Criterios como escenario:**

- [ ] **CUANDO** el propietario revoca a un miembro que tiene el turno de transmision **ENTONCES** el PTT se libera, el miembro es expulsado y el turno pasa al siguiente en cola, todo en menos de 2 s.
- [ ] **CUANDO** un invitado pide el turno y otro lo tiene **ENTONCES** entra en la cola, ve su posicion y no puede transmitir hasta recibirlo.
- [ ] **CUANDO** un invitado ordena una frecuencia o modo fuera de lo que su licencia o su rol permiten **ENTONCES** la orden se rechaza con el motivo y queda registrada.
- [ ] **CUANDO** se acaba la cuota diaria de transmision de un invitado **ENTONCES** se le avisa al 80 % y al 100 %, y a partir de ahi solo puede escuchar.
- [ ] **CUANDO** una invitacion caduca o se agota **ENTONCES** no puede usarse y el propietario ve su estado.
- [ ] **CUANDO** el propietario toma el control local de la radio **ENTONCES** el turno del invitado se suspende al instante y el invitado recibe el aviso "el propietario ha tomado la radio".
- [ ] **CUANDO** el modo estricto esta activo y el propietario deja de estar conectado mas de 60 s **ENTONCES** las transmisiones de terceros se suspenden hasta que vuelva.
- [ ] **CUANDO** el enlace de la estacion con la web se cae mientras un invitado transmite **ENTONCES** la estacion libera el PTT en menos de 2 s sin depender de la web.

## Restricciones

- El propietario es siempre la autoridad final: puede cortar, expulsar o suspender en cualquier momento, desde la estacion de casa sin necesitar internet y desde la web o el movil.
- Ninguna persona controla una estacion que no es suya sin una invitacion aceptada por el propietario. Cada persona entra con su propia cuenta; no se comparten claves.
- Los limites de seguridad (180 s de PTT continuo, limites de licencia, corte) los hace cumplir la estacion de casa, no la web publica. La web solo identifica y reenvia.
- El producto no verifica licencias ni da asesoramiento legal: muestra avisos, registra lo declarado y deja la responsabilidad al propietario y al operador.
- Una persona solo ve su propia actividad; el propietario ve la de todos los miembros de su estacion; nadie ve datos de estaciones ajenas.
- Una estacion tiene un unico propietario; una persona puede ser propietaria de una estacion y miembro de otras.
- No se elimina funcionalidad existente sin aprobacion explicita (Art. 5): el control remoto del propietario sobre su propia radio sigue funcionando igual.
- Las migraciones de base de datos de produccion no se ejecutan en la construccion: se preparan y se anotan como diferidas.

## Dependencias

- Control remoto actual (ADR-005): conexion de la estacion con la web, claves de API, aislamiento por usuario, limite de ordenes por segundo.
- PRP de control de radio (`prp-control-rig-hamlib`, Fases 3 y 4): `ICoordinadorPtt` (arbitro y vigilante de PTT en la estacion de casa, un titular, 180 s), aprobacion local de cambios y excepcion explicita a su regla de que cada usuario solo controla su propio radio. Esta pieza amplia ese arbitraje a varios usuarios; el turno de la estacion decide quien es el titular y solo ese titular puede pedir PTT a `ICoordinadorPtt`.
- PRP de movil (`prp-movil-control-remoto`): acceso del invitado desde el telefono con el mismo esquema de sesion.
- PRP de servicios en linea (`prp-servicios-en-linea`, Fase 6): canal de avisos push al movil para notificar al propietario. Si ese canal aun no existe cuando se construye la Fase 7, los avisos se entregan solo dentro de la web y del PC de casa, y el envio al movil se anota como pendiente en `PENDIENTES.md`.
- Reglas de cumplimiento por licencia y plan de banda ya existentes en el producto.

---

## Comportamiento Esperado

### Flujo Principal

1. El propietario abre "Estacion compartida", lee y acepta el aviso legal de su pais, y activa el uso compartido. El modo estricto viene activado.
2. Crea una invitacion eligiendo rol (o una plantilla propia), limites (bandas, modos, potencia maxima, franjas horarias, cuotas), caducidad (por defecto 48 h) y numero de usos, y escribe un mensaje de bienvenida con las reglas de la casa. Recibe un enlace y un codigo QR para entregarlos.
3. La persona invitada abre el enlace, inicia sesion con su cuenta (o la crea), lee el aviso legal y las reglas de la casa, declara su pais, su clase de licencia y su caducidad, y acepta.
4. En modo estricto, el propietario aprueba la entrada en el PC de casa; la persona queda como miembro con el rol asignado.
5. El miembro abre la estacion: ve el estado de la radio, y segun su rol escucha el audio, ve el espectro y las decodificaciones.
6. Para transmitir pide el turno. Si esta libre y cumple los limites, lo recibe con un tiempo maximo; si no, entra en la cola y ve su posicion. En modo estricto, ademas, necesita que el propietario este conectado y haya aprobado la sesion.
7. Mientras opera, cada orden se valida contra el rol, la licencia y las cuotas; el sistema registra cada accion; la persona ve su consumo (tiempo, transmision, cuota restante) y avisos al 80 % y 100 %.
8. El turno termina por fin del tiempo, por inactividad, por liberacion voluntaria, por cuota agotada o porque el propietario lo retira; pasa al siguiente en cola.
9. El propietario consulta el registro por persona, exporta el libro de estacion, y puede suspender, cambiar de rol, revocar o cortar todo en cualquier momento.

### Casos Limite

- Si el propietario no tiene la estacion de casa conectada: los miembros ven "estacion no disponible", no hay cola ni turnos y no se aceptan ordenes.
- Si el propietario usa la radio localmente mientras un invitado tiene el turno: el propietario tiene prioridad; el turno se suspende y el invitado recibe el aviso. Se reanuda solo si el propietario lo permite.
- Si el miembro pierde la conexion con el turno: el PTT se libera en menos de 2 s y el turno se pierde.
- Si dos ordenes llegan a la vez de dos usuarios: solo la del titular del turno se ejecuta; la otra se rechaza.
- Si caduca la licencia declarada de un miembro: pasa a "suspendido" automaticamente y no puede transmitir; puede seguir escuchando si su rol lo permite.
- Si un invitado supera el tope de oyentes de audio: recibe un rechazo explicado y puede escuchar solo el estado y las decodificaciones.
- Si el propietario cambia los limites con un miembro conectado: se aplican a su siguiente orden; si el nuevo limite ya esta infringido (por ejemplo, banda ya no permitida), se libera el PTT y se le avisa.
- Si el SWR o la senal de salida de la radio superan los umbrales de proteccion durante la transmision de un invitado: se libera el PTT, se registra y se avisa a ambos.
- Si el invitado intenta un cambio de configuracion de la radio, conexion o aprobaciones: se rechaza siempre (solo el propietario).
- Si la estacion cambia de propietario o se elimina la cuenta del propietario: todas las membresias e invitaciones se revocan y el registro se conserva segun la retencion configurada.
- Si el usuario pide el borrado de su cuenta: se anonimiza su actividad pasada una vez cumplida la retencion minima, sin romper la cadena de integridad del registro.

---

## Delta de Especificacion

> Spec viva `docs/specs/estacion-compartida.md` no existe todavia: todo es AÑADIDO. La Fase 0 del Blueprint documenta el comportamiento actual (solo el propietario opera su radio) antes de cambiar nada.

**Spec viva afectada:** `docs/specs/estacion-compartida.md`

### AÑADIDO

#### Requisito: Activacion del uso compartido
El sistema DEBE permitir al propietario activar o desactivar el uso compartido de su estacion, y NO DEBE permitir acceso de terceros mientras este desactivado.

- **CUANDO** el propietario activa el uso compartido por primera vez **ENTONCES** debe leer y aceptar el aviso legal de su pais y queda registrada la version aceptada y la fecha.
- **CUANDO** el uso compartido esta desactivado **ENTONCES** toda orden de un tercero se rechaza y los terceros ven "estacion no compartida".

#### Requisito: Roles de miembro
El sistema DEBE ofrecer cuatro roles base (propietario, operador, invitado con limites y solo escucha) y plantillas de rol propias editables por el propietario.

- **CUANDO** un miembro tiene el rol solo escucha **ENTONCES** ve estado, espectro y decodificaciones y escucha audio si se le concede, y no puede enviar ninguna orden a la radio.
- **CUANDO** un miembro tiene el rol invitado **ENTONCES** puede operar solo dentro de los limites fijados en su invitacion.
- **CUANDO** un miembro tiene el rol operador **ENTONCES** puede cambiar frecuencia, modo y transmitir dentro de su licencia, sin gestionar miembros, perfiles ni configuracion.
- **CUANDO** el propietario edita una plantilla de rol **ENTONCES** el cambio se aplica a las siguientes ordenes de los miembros que la usan.

#### Requisito: Invitaciones con caducidad
El sistema DEBE permitir crear invitaciones con rol, limites, caducidad (por defecto 48 horas) y numero maximo de usos, entregadas como enlace y codigo QR, y NO DEBE guardar el codigo de invitacion en claro.

- **CUANDO** una persona usa una invitacion vigente **ENTONCES** pasa a ser miembro con el rol y los limites de la invitacion y se incrementa el contador de usos.
- **CUANDO** una invitacion esta caducada, agotada o revocada **ENTONCES** se rechaza con el motivo y queda registrado el intento.
- **CUANDO** el propietario revoca una invitacion **ENTONCES** deja de funcionar de inmediato, sin afectar a los miembros que ya entraron con ella.
- **CUANDO** el propietario crea una invitacion de emergencia con plantilla rapida **ENTONCES** se genera en un paso con rol operador y caducidad de 4 horas.

#### Requisito: Aprobacion local de miembros que transmiten
El sistema DEBE exigir, en modo estricto, que el alta de un miembro con permiso de transmitir y toda ampliacion de sus privilegios se apruebe en el PC de casa, y NO DEBE permitir esa aprobacion desde la web ni desde el movil.

- **CUANDO** una persona acepta una invitacion con permiso de transmitir en modo estricto **ENTONCES** queda "pendiente" y no puede transmitir hasta que el propietario la apruebe en el PC de casa.
- **CUANDO** un cliente remoto intenta aprobar un miembro en modo estricto **ENTONCES** se rechaza y se registra.
- **CUANDO** el modo estricto esta desactivado **ENTONCES** el propietario puede aprobar tambien desde la web o el movil.

#### Requisito: Limites regulatorios por licencia
El sistema DEBE calcular los limites efectivos de cada operador como la interseccion de los privilegios de su licencia declarada, los de la estacion y los fijados por el propietario (banda, modo, potencia), y aplicarlos a cada orden.

- **CUANDO** un invitado ordena una frecuencia o modo fuera de los privilegios de su clase de licencia **ENTONCES** la orden se rechaza con el motivo.
- **CUANDO** un invitado intenta una potencia superior al maximo permitido **ENTONCES** se rechaza o se limita al maximo, segun el ajuste del propietario.
- **CUANDO** la licencia declarada de un miembro caduca **ENTONCES** pasa a "suspendido" y no puede transmitir.
- **CUANDO** el propietario no ha confirmado haber comprobado la licencia de un miembro **ENTONCES** ese miembro solo puede transmitir si el propietario lo ha permitido de forma expresa en su ajuste.

#### Requisito: Turnos de transmision y cola
El sistema DEBE permitir que solo un usuario a la vez tenga el turno de transmision, con cola de espera, tiempo maximo por turno, liberacion por inactividad y prioridad absoluta del propietario.

- **CUANDO** dos usuarios piden el turno a la vez **ENTONCES** solo uno lo obtiene y el otro entra en la cola con su posicion.
- **CUANDO** el titular supera el tiempo maximo del turno (por defecto 10 minutos) o la inactividad permitida (por defecto 60 s sin orden ni audio) **ENTONCES** el turno termina, el PTT se libera y pasa al siguiente; ambos valores son configurables y son valores de partida de diseno, no verificados con usuarios.
- **CUANDO** el propietario pide el turno o toma el control local de la radio **ENTONCES** lo obtiene de inmediato, el turno del titular anterior se suspende al instante y este recibe el aviso "el propietario ha tomado la radio".
- **CUANDO** el titular cede el turno a un miembro concreto (relevo de operadores) **ENTONCES** el turno pasa a esa persona sin pasar por la cola, siempre que cumpla sus limites, y queda registrado.
- **CUANDO** el titular libera el turno de forma voluntaria **ENTONCES** pasa al siguiente en cola en menos de 1 s.
- **CUANDO** el titular supera 180 s de transmision continua **ENTONCES** el PTT se libera aunque la web este caida.

#### Requisito: Cuotas de tiempo y de transmision
El sistema DEBE permitir fijar por miembro cuotas diarias, semanales o mensuales de tiempo conectado, de tiempo de transmision y de sesiones, y franjas horarias permitidas en la zona horaria de la estacion.

- **CUANDO** un miembro alcanza el 80 % de una cuota **ENTONCES** recibe un aviso.
- **CUANDO** un miembro agota una cuota **ENTONCES** pierde el derecho a pedir turno hasta que se reinicie el periodo.
- **CUANDO** un miembro pide el turno fuera de su franja horaria **ENTONCES** se rechaza con la franja permitida.
- **CUANDO** empieza un nuevo periodo **ENTONCES** los contadores se reinician segun la zona horaria de la estacion.

#### Requisito: Reserva de franjas
El sistema DEBE permitir reservar franjas de operacion por miembro, con aviso de solapes, y dar prioridad en la cola al titular de la reserva durante su franja.

- **CUANDO** un miembro reserva una franja libre **ENTONCES** queda confirmada y se le recuerda antes de empezar.
- **CUANDO** dos reservas se solapan **ENTONCES** la segunda se rechaza indicando el conflicto.
- **CUANDO** llega la franja reservada **ENTONCES** el titular de la reserva tiene prioridad sobre la cola y no sobre el propietario.

#### Requisito: Revocacion y corte inmediatos
El sistema DEBE permitir al propietario revocar a un miembro, suspenderlo o cortar el acceso de todos los terceros, con efecto en menos de 2 s, desde la estacion de casa sin internet y desde la web y el movil.

- **CUANDO** el propietario revoca a un miembro **ENTONCES** se libera su PTT, se cierra su sesion y no puede volver a entrar con esa invitacion.
- **CUANDO** el propietario activa el corte general **ENTONCES** se libera el PTT, se expulsa a todos los terceros y se bloquean entradas hasta que lo levante.
- **CUANDO** el propietario corta desde el PC de casa con la web inaccesible **ENTONCES** el corte se aplica igualmente y se sincroniza al recuperar la conexion.

#### Requisito: Modo estricto
El sistema DEBE ofrecer un modo estricto activado por defecto que exige presencia del propietario, aprobacion de sesiones, recordatorio de identificacion y limites duros.

- **CUANDO** el modo estricto esta activo y el propietario deja de estar conectado mas de 60 s **ENTONCES** las transmisiones de terceros se suspenden hasta que vuelva y no se conceden turnos nuevos.
- **CUANDO** el modo estricto esta activo **ENTONCES** cada sesion de un invitado necesita aprobacion del propietario antes de poder transmitir.
- **CUANDO** el modo estricto esta activo y un tercero lleva 10 minutos operando **ENTONCES** se le recuerda que debe identificarse con el indicativo de la estacion.
- **CUANDO** el propietario desactiva el modo estricto **ENTONCES** se le muestra una confirmacion que recuerda sus responsabilidades y queda registrado.

#### Requisito: Registro de actividad a prueba de manipulaciones
El sistema DEBE registrar de forma encadenada cada accion relevante por usuario y estacion, mostrar a cada persona su propia actividad y al propietario la de todos, y permitir exportarla.

- **CUANDO** un miembro realiza una accion relevante **ENTONCES** se anade al registro con usuario, hora, tipo y datos de la radio (banda, modo, frecuencia y potencia si aplica).
- **CUANDO** se modifica o borra una entrada del registro fuera de la politica de retencion **ENTONCES** la verificacion de integridad lo detecta y lo senala.
- **CUANDO** el propietario exporta el libro de estacion **ENTONCES** obtiene un fichero con las sesiones, transmisiones y operador de cada una.
- **CUANDO** un miembro consulta su actividad **ENTONCES** solo ve la suya.

#### Requisito: Aviso legal y reglas de la casa
El sistema DEBE mostrar un aviso legal por pais y las reglas de la casa del propietario antes de unirse, y registrar la version aceptada y la fecha.

- **CUANDO** una persona se une a una estacion **ENTONCES** debe aceptar el aviso legal y las reglas de la casa y queda registrada la version y la fecha.
- **CUANDO** el texto legal cambia de version **ENTONCES** los miembros deben aceptarlo de nuevo antes de volver a transmitir.
- **CUANDO** no existe texto legal especifico para el pais declarado **ENTONCES** se muestra el aviso general que indica que debe consultarse la normativa local.

#### Requisito: Proteccion del equipo durante la operacion de terceros
El sistema DEBE vigilar la relacion de onda estacionaria y el nivel de salida mientras transmite un tercero y cortar el PTT si superan los umbrales.

- **CUANDO** el SWR supera el umbral configurado (por defecto 3:1, valor de partida no verificado para cada radio) durante la transmision de un tercero **ENTONCES** se libera el PTT, se registra el evento y se avisa al propietario y al operador.
- **CUANDO** la radio no informa de SWR **ENTONCES** la proteccion se indica como "no disponible" y no bloquea la operacion.

#### Requisito: Notificaciones al propietario y presencia
El sistema DEBE avisar al propietario de entradas, solicitudes de aprobacion, cuotas agotadas, protecciones activadas y caducidades, y exigir una senal de presencia en modo estricto.

- **CUANDO** un invitado pide aprobacion de sesion **ENTONCES** el propietario recibe un aviso en sus clientes conectados.
- **CUANDO** una invitacion o licencia esta a menos de 24 h de caducar **ENTONCES** el propietario recibe un aviso.

#### Requisito: Limite de oyentes y capacidad
El sistema DEBE limitar el numero de oyentes simultaneos de audio por estacion segun un maximo configurable por el propietario.

- **CUANDO** el numero de oyentes de audio alcanza el maximo **ENTONCES** el siguiente recibe un rechazo explicado y puede seguir viendo estado y decodificaciones.

#### Requisito: Estadisticas por miembro
El sistema DEBE mostrar al propietario, por miembro, las horas conectado, las horas transmitidas, las bandas y modos usados y los contactos atribuidos.

- **CUANDO** el propietario abre las estadisticas de un miembro **ENTONCES** ve el consumo del periodo y el historial de sesiones.

---

# PARTE B — COMO (tecnico)

## Contexto Tecnico

### Hallazgos de la investigacion (verificados por lectura del codigo)

- `HubRelayRig.EnviarComando` exige que `comando.UsuarioId` sea el usuario autenticado y reenvia al servicio local del **mismo usuario** (`RegistroServiciosConectados`: un `UsuarioId`, un `ConnectionId`). Hoy no existe el concepto de "operar la estacion de otro". `HubTunelServicio` y `HubRelayRig` entregan estado y respuestas con `Clients.User(usuarioId)`, es decir, solo al propietario.
- `ComandoRemotoRig(Id, Tipo, UsuarioId, Payload, FechaCreacion)` no distingue entre quien ordena y de quien es la estacion. Habra que anadir campos de forma compatible.
- `ControladorTimeoutPtt` (Web) tiene los metodos `RegistrarPttActivo` y `RegistrarPttInactivo`, pero **una busqueda por Grep no encuentra ninguna llamada**: el limite de 180 s de la web no se alimenta nunca. El PRP de control de radio ya traslada el vigilante al Servicio; este PRP lo da por base y lo extiende a varios usuarios.
- `RateLimitingMiddleware` limita a 20 peticiones por segundo por usuario en `/hubs/` y `/api/`, pero cuenta peticiones HTTP, no cada mensaje de un hub ya conectado. Para operadores invitados hace falta un limite por orden dentro de la estacion.
- `ServicioApiKeys` y `ClaveApi` (SHA-256 + sal + prefijo de 8 caracteres) son el patron a reutilizar para los codigos de invitacion.
- `UsuarioRadio` tiene `Indicativo`, `Localizador`, `RegionItu` pero **no tiene clase de licencia**, y `ContextoIdentidadRadioAficionado` no contiene ninguna referencia a `nivel_licencia`, aunque `SCHEMA.md` la menciona para la tabla `usuarios` (discrepancia verificada contra el codigo; contra la base real: no verificado). El dominio ya tiene `NivelLicencia` (Basico, Intermedio, Avanzado), `LicenciaOperador` y `IServicioCompliance.Verificar(frecuencia, modo, licencia, potenciaVatios)` con `PlanDeBandaItu` por region ITU. Se reutiliza.
- `RegistroAdif` tiene la propiedad `Operador` (campo `OPERATOR`) y `GeneradorAdif` la escribe; `ConvertidorAdifQso` solo usa `OPERATOR` como respaldo del indicativo propio y no lo emite por contacto. El libro de estacion construye por tanto los `RegistroAdif` con `Operador` directamente, sin cambiar la entidad `Qso`.
- La tabla de potencia maxima por pais y clase de licencia no existe en el codigo: los valores por defecto son un dato configurable y **no verificado**.
- No se ha verificado el comportamiento real de varios oyentes de audio simultaneos por WebRTC sobre la conexion de subida de una vivienda.

### Decisiones tomadas (opciones recomendadas)

| Decision | Eleccion |
|---|---|
| Quien decide y aplica | La estacion de casa (Servicio) aplica limites, turnos, cuotas y corte; la web identifica, reenvia y es la fuente de verdad de miembros e invitaciones |
| Donde viven los datos de miembros | Base de datos de la web (contexto de identidad), con copia firmada y persistida en la estacion para operar y cortar sin web |
| Indicativo de transmision | Por defecto el de la estacion (propietario como operador de control); el ADIF exportado lleva el operador en `OPERATOR`. Operar con indicativo propio del invitado queda como opcion por invitacion, desactivada |
| Modo estricto | Activado por defecto; desactivable con confirmacion y registro |
| Licencia del invitado | Declarada por el invitado y confirmada por el propietario; el producto no la verifica (la consulta en servicios en linea es solo orientativa) |
| Cuotas | Contadores en la estacion (fuente para aplicar), eventos duraderos en el registro de la web |
| Registro de actividad | Solo anadir, con encadenado de hashes por estacion; retencion configurable (365 dias por defecto) |
| Audio de invitados | Maximo de oyentes por defecto 3; solo el titular del turno puede enviar audio a la radio |
| Acceso anonimo de solo escucha | Fuera de alcance (pasa al PRP de SDR avanzado y compartido) |
| Aprobacion de privilegios | Local en estricto, igual que en el PRP de control de radio |
| Envio de la invitacion | Enlace y QR generados localmente; no se envia correo desde el producto |
| QSO del invitado | Se atribuyen por el registro de turnos (ventana de tiempo) y se exportan con `OPERATOR`; no se anade campo a `Qso` |

### Arquitectura Afectada

- **Capa Dominio:** `EstacionCompartida`, `MiembroEstacion`, `RolEstacion` (Propietario, Operador, Invitado, SoloEscucha, Personalizado), `PermisoEstacion` (VerEstado, EscucharAudio, VerEspectro, VerDecodificaciones, CambiarFrecuencia, CambiarModo, Transmitir, EnviarAudio), `LimitesOperador` (bandas, modos, potencia, franjas, cuotas), `InvitacionEstacion`, `TurnoTransmision`, `EntradaRegistroEstacion` (con hash previo y hash propio), `CalculadorLimitesEfectivos` (interseccion de licencia, estacion y propietario, usando `IServicioCompliance`), interfaces `IRepositorioEstacionCompartida`, `IArbitroTurnos`, `IRegistroActividadEstacion`. `IArbitroTurnos` decide el turno; la ejecucion y vigilancia del PTT sigue siendo de `ICoordinadorPtt` (PRP de control de radio). `RolEstacion.Propietario` no es fila de miembros: se deriva de `estaciones_compartidas.propietario_id`. Sin dependencias nuevas en Dominio.
- **Capa Aplicacion:** casos de uso para crear invitacion, aceptarla, aprobar miembro, revocar, cortar, pedir y liberar turno, validar orden contra limites, consumir cuota, reservar franja, exportar libro de estacion y verificar integridad del registro.
- **Capa Infraestructura / Web:** `ServicioEstacionCompartida`, `ServicioInvitaciones` (patron de `ServicioApiKeys`; el codigo QR se genera en local: si se usa una biblioteca NuGet para el QR, se verifica con el Art. 22 por mantenimiento y CVE, y si no se encuentra una adecuada se escribe un generador propio), repositorios EF en el contexto de identidad, `VerificadorCadenaRegistro`, tarea de retencion y anonimizacion.
- **Compartido:** `ComandoRemotoRig` ampliado de forma compatible (campos `ActorId` y `EstacionId`, con valor por defecto igual a `UsuarioId`); nuevos tipos de comando para turnos (`PedirTurno`, `LiberarTurno`) y eventos de estacion; consolidacion de DTO como pide ADR-007.
- **Servicio (casa):** `ArbitroTurnosEstacion` (turno unico, cola, tiempo maximo, inactividad, prioridad del propietario), `PoliticaEstacionLocal` (copia firmada de miembros y limites, lista local de bloqueo que siempre gana), `ContadoresCuotaEstacion`, ampliacion de `ICoordinadorPtt` (PRP de control de radio) para que el titular del turno sea el unico cliente de PTT admitido, ruta local de aprobacion y de corte (con token de sesion local, igual que la aprobacion de perfiles), proteccion de SWR, atribucion de contactos por turnos. Cualquier orden de un tercero pasa por `PoliticaEstacionLocal`; un actor desconocido se rechaza.
- **Web:** `HubRelayRig` pasa a grupos por estacion con comprobacion de membresia activa; `HubTunelServicio` reparte estado, respuestas, espectro y decodificaciones por grupo y permiso (no `Clients.User`); `RegistroServiciosConectados` no cambia de forma (clave = propietario); controlador y vistas Razor de gestion (miembros, invitaciones, cuotas, registro, reservas, estadisticas) y vista del invitado; vanilla JS con `fetch` y SignalR local, sin CDN; i18n espanol e ingles; antiforgery en todos los POST; `[Authorize]` en todo.
- **Escritorio y Movil:** vista local de aprobaciones y corte (Escritorio como cliente del Servicio); panel de invitado en Movil segun el PRP de movil.

### Modelo de Datos

Verificado contra `SCHEMA.md` y `ContextoIdentidadRadioAficionado`: el contexto de identidad usa `ToTable` explicito en snake_case (por ejemplo `claves_api`), por lo que las tablas nuevas lo siguen. No se toca `ContextoRadioAficionado` (compartido con SQLite). Nota: `SCHEMA.md` y el contexto no coinciden en `nivel_licencia`; se confirmara en la Fase 0 contra la base real y se corregira `SCHEMA.md`. La migracion EF se **prepara y revisa, pero no se aplica en la construccion**: la Web no llama a `Migrate()`, el despliegue a produccion queda diferido y anotado en `PENDIENTES.md`, con runbook en `docs/migraciones/`.

| Tabla | Columna | Tipo | Descripcion |
|-------|---------|------|-------------|
| estaciones_compartidas | id | uuid, PK, `gen_random_uuid()` | Identificador |
| estaciones_compartidas | propietario_id | text, FK a usuarios, UNIQUE | Un propietario, una estacion |
| estaciones_compartidas | habilitada | boolean | Uso compartido activo |
| estaciones_compartidas | modo_estricto | boolean, por defecto true | Modo estricto |
| estaciones_compartidas | corte_activo | boolean | Corte general vigente |
| estaciones_compartidas | zona_horaria | text | Zona para cuotas y franjas |
| estaciones_compartidas | max_oyentes_audio | integer, CHECK entre 0 y 20 | Tope de oyentes |
| estaciones_compartidas | texto_legal_version | text, nulo | Version aceptada por el propietario |
| estaciones_compartidas | texto_legal_aceptado_en | timestamptz, nulo | Fecha de aceptacion |
| miembros_estacion | id | uuid, PK | Identificador |
| miembros_estacion | estacion_id | uuid, FK | Estacion |
| miembros_estacion | usuario_id | text, FK a usuarios | Persona |
| miembros_estacion | rol | text, CHECK (Operador, Invitado, SoloEscucha, Personalizado) | Rol (el propietario no es miembro: ver estaciones_compartidas) |
| miembros_estacion | plantilla_id | uuid, nulo, FK | Plantilla propia |
| miembros_estacion | estado | text, CHECK (Pendiente, Activo, Suspendido, Revocado, Caducado) | Estado |
| miembros_estacion | limites | jsonb | Limites y cuotas |
| miembros_estacion | nivel_licencia_declarado | text, nulo, CHECK (Basico, Intermedio, Avanzado) | Licencia declarada |
| miembros_estacion | licencia_caduca_en | date, nulo | Caducidad de la licencia declarada |
| miembros_estacion | licencia_comprobada_en | timestamptz, nulo | El propietario confirmo haberla comprobado |
| miembros_estacion | texto_legal_version | text, nulo | Version aceptada por el miembro |
| miembros_estacion | alta_en / caduca_en / revocado_en | timestamptz, nulos salvo alta | Fechas |
| miembros_estacion | (estacion_id, usuario_id) | indice unico | Un registro por persona y estacion |
| plantillas_rol | id, estacion_id, nombre, permisos (jsonb), limites (jsonb) | uuid, uuid FK, text, jsonb, jsonb | Roles propios |
| invitaciones_estacion | id | uuid, PK | Identificador |
| invitaciones_estacion | estacion_id | uuid, FK | Estacion |
| invitaciones_estacion | hash_codigo, salt, prefijo | text, text, text(8) | Como `claves_api`: nunca en claro |
| invitaciones_estacion | rol, limites, mensaje_bienvenida | text, jsonb, text | Contenido |
| invitaciones_estacion | usos_maximos / usos_realizados | integer, CHECK (usos_realizados <= usos_maximos) | Control de usos |
| invitaciones_estacion | caduca_en | timestamptz | Caducidad (48 h por defecto) |
| invitaciones_estacion | revocada | boolean | Revocada |
| reservas_estacion | id, estacion_id, usuario_id, inicio, fin | uuid, uuid, text, timestamptz, timestamptz, CHECK (fin > inicio) | Franjas reservadas |
| registro_actividad_estacion | id | uuid, PK | Identificador |
| registro_actividad_estacion | estacion_id, usuario_id | uuid, text nulo | Estacion y actor |
| registro_actividad_estacion | tipo | text, CHECK con la lista de tipos | Tipo de evento |
| registro_actividad_estacion | fecha | timestamptz | Momento |
| registro_actividad_estacion | banda, modo, frecuencia_hz, potencia_w, duracion_s | text, text, bigint, numeric, integer (nulos) | Datos de la radio |
| registro_actividad_estacion | detalle | jsonb | Sin claves, codigos ni direcciones IP |
| registro_actividad_estacion | hash_previo, hash | text, text | Cadena de integridad por estacion |
| registro_actividad_estacion | (estacion_id, fecha) y (usuario_id, fecha) | indices | Consultas |

Local en la estacion (JSON, como `perfiles-radio.json`): `estacion-compartida.json` (copia firmada de miembros, limites y lista local de bloqueo) y `contadores-estacion.json` (consumo de cuotas). La entidad `Qso` no cambia.

### Integraciones

- ADIF: exportacion del libro de estacion con `OPERATOR` y `STATION_CALLSIGN` por contacto (formato ya soportado).
- WebRTC existente (SIPSorcery, ADR-005) para audio: una conexion por oyente, topada por `max_oyentes_audio`.
- Canal de notificaciones al movil del PRP de servicios en linea para avisar al propietario.
- Ninguna API externa nueva. Los avisos legales por pais son un recurso local versionado (texto revisado por una persona; sin contenido legal verificado: no verificado).

### Contrato de Errores

| Escenario | Codigo HTTP | Mensaje / cuerpo |
|-----------|-------------|------------------|
| Parametros invalidos (rol, limites, caducidad fuera de rango) | 400 | Campo y motivo |
| No autenticado / no es miembro activo / intento de aprobar desde remoto / orden fuera del rol | 401 / 403 | "No autorizado" con motivo generico; detalle en el registro |
| Estacion, miembro o invitacion no encontrada | 404 | "No encontrado" (sin revelar si la estacion existe a no miembros) |
| Turno ocupado / reserva solapada / miembro ya existente | 409 | Motivo y, si aplica, posicion en cola |
| Invitacion caducada, agotada o revocada | 410 | Motivo concreto |
| Cuota agotada, tope de oyentes o limite de ordenes por segundo | 429 | Cuota o limite y cuando se reinicia |
| Estacion no disponible, corte activo o propietario ausente en modo estricto | 503 | Causa y que hacer |
| Error interno | 500 | Mensaje generico, detalle en log con CorrelationId, sin codigos ni claves |

Los comandos de hub devuelven `RespuestaRemotoRig` con el mismo contenido.

### Delta de arquitectura

**Arquitectura vigente afectada:** `ARQUITECTURA.md` (no existe: se crea al archivar con la arquitectura vigente mas este delta; hoy la arquitectura esta en ADR-001 a ADR-008 y en los deltas de los PRP anteriores) — secciones Modulos, Integraciones e Invariantes.

- **AÑADIDO:** modulo de estacion compartida en Dominio, Aplicacion, Servicio (arbitro de turnos, politica local, contadores) y Web (servicios, vistas, grupos de hub por estacion); tablas del contexto de identidad; `ComandoRemotoRig` con actor y estacion; registro encadenado; un ADR (la estacion de casa es la autoridad de seguridad; la web identifica y reenvia) y otro ADR (modelo de roles, limites efectivos y modo estricto); sus numeros son los siguientes libres de `docs/adr` en el momento de crearlos, porque varios PRP piden los mismos numeros.
- **MODIFICADO:** `HubRelayRig` y `HubTunelServicio` (de `Clients.User` a grupos por estacion con permisos); `ComandoRemotoRig` (campos nuevos compatibles); `ControladorTimeoutPtt` de la web queda como segunda barrera y se alimenta de verdad (hoy no se llama); el arbitraje de PTT del PRP de control de radio pasa de "un cliente por usuario" a "un titular por estacion".
- **ELIMINADO:** nada.

Invariantes comprobadas: la web no accede a hardware (ADR-007) y no aprueba privilegios; credenciales y claves no salen de su sitio; Dominio sin dependencias de infraestructura; cualquier orden de tercero pasa por la politica local. Riesgo a revisar con `/project:seguridad`: la copia de la politica en la estacion debe estar firmada y un actor desconocido debe rechazarse aunque la web lo envie.

---

## Blueprint (Fases)

### Fase 0: Linea base
**Objetivo:** Proteger lo que ya funciona y confirmar hechos (Art. 5 y 7).
**Entregable:** `docs/specs/estacion-compartida.md` con el comportamiento actual (solo el propietario opera; aislamiento por usuario; limite de ordenes; PTT de 180 s) y tests de caracterizacion de `HubRelayRig`, `HubTunelServicio`, `RegistroServiciosConectados` y `RateLimitingMiddleware`; test que documenta que `ControladorTimeoutPtt` no recibe llamadas; comprobacion de `nivel_licencia` contra la base real y correccion de `SCHEMA.md`.

### Fase 1: Modelo, roles y limites efectivos
**Objetivo:** Dominio y calculo de limites sin interfaz.
**Entregable:** entidades, `CalculadorLimitesEfectivos` con la interseccion licencia/estacion/propietario sobre `IServicioCompliance`, plantillas de rol, tests de la matriz rol x permiso x orden.
**Depende de:** Fase 0

### Fase 2: Datos y registro encadenado
**Objetivo:** Persistencia y registro de actividad.
**Entregable:** contexto de identidad ampliado, migracion EF **preparada y revisada, no aplicada**, runbook en `docs/migraciones/`, `registro_actividad_estacion` con encadenado de hashes y verificador, retencion y anonimizacion, `SCHEMA.md`.
**Depende de:** Fase 1

### Fase 3: Invitaciones y miembros
**Objetivo:** Alta, aprobacion, suspension y revocacion.
**Entregable:** `ServicioInvitaciones` (codigo con sal y prefijo, caducidad, usos, QR local), aceptacion con aviso legal y reglas de la casa, aprobacion local en estricto, caducidad de licencia declarada, tests de caducidad, agotamiento y reutilizacion.
**Depende de:** Fase 2

### Fase 4: Contratos y relay por estacion
**Objetivo:** Que un tercero pueda enviar ordenes y recibir estado con aislamiento.
**Entregable:** `ComandoRemotoRig` ampliado y compatible, grupos por estacion en los hubs con filtrado por permiso, limite de ordenes por miembro (por defecto 20 por segundo, como el limite actual por usuario, configurable), tests de aislamiento entre estaciones y de que solo escucha no envia nada.
**Depende de:** Fase 3

### Fase 5: Turnos, cuotas y corte en la estacion
**Objetivo:** Hacer cumplir todo en casa, sin depender de la web.
**Entregable:** `ArbitroTurnosEstacion`, vigilante de PTT multiusuario con 180 s y liberacion al perder el enlace, `PoliticaEstacionLocal` firmada con lista local de bloqueo, `ContadoresCuotaEstacion`, prioridad del propietario, modo estricto con presencia, corte local, proteccion de SWR, pruebas de concurrencia de 1000 intentos.
**Depende de:** Fase 4 y de las Fases 3 y 4 del PRP de control de radio

### Fase 6: Interfaces
**Objetivo:** Que propietario e invitado lo vean y lo usen.
**Entregable:** gestion en la web (miembros, invitaciones, cuotas, reservas, registro, estadisticas), panel del invitado, boton de corte siempre visible, vista local de aprobaciones y corte en el Servicio y el Escritorio, textos de ayuda, estados vacios, carga y error (Art. 12), i18n espanol e ingles (Art. 1), temas (Regla 2).
**Depende de:** Fase 5

### Fase 7: Reservas, notificaciones y exportacion
**Objetivo:** Completar el uso diario.
**Entregable:** reservas con prioridad en cola, notificaciones al propietario por el canal de avisos, exportacion del libro de estacion en CSV y ADIF con `OPERATOR`, atribucion de contactos por turnos, invitacion de emergencia con plantilla rapida.
**Depende de:** Fase 6

### Fase 8: Seguridad y cierre
**Objetivo:** Auditar y documentar.
**Entregable:** `/project:seguridad` ejecutado, pruebas con entradas maliciosas, los dos ADR de este PRP (numeros libres), `docs/specs/estacion-compartida.md`, `ARQUITECTURA.md`, CHANGELOG.md, ESTRUCTURA.md, `SCHEMA.md`, `DEUDA.md` y anotacion de lo diferido en `PENDIENTES.md`.
**Depende de:** Fase 7

---

## Pre-Mortem

1. **Riesgo tecnico (seguridad):** una cuenta de miembro o la propia web comprometida envia ordenes como otro actor, escala su rol o transmite fuera de limites; o una condicion de carrera deja a dos usuarios transmitiendo.
2. **Riesgo funcional (legal):** un propietario cree que el producto garantiza el cumplimiento legal, y un tercero transmite en una situacion no permitida en su pais, o el invitado declara una licencia falsa.
3. **Riesgo operativo:** el PTT queda transmitiendo por un corte de red, el registro crece sin control o el audio de varios oyentes satura la subida de la conexion domestica.

**Mitigaciones:**
- Riesgo 1: la estacion rechaza cualquier actor que no este en su copia firmada de la politica; los limites se aplican en la estacion con `CalculadorLimitesEfectivos`; la aprobacion de privilegios en estricto es local; arbitro de turnos con exclusion mutua y prueba de concurrencia de 1000 intentos; grupos de hub con comprobacion de membresia; rate limit por miembro; auditoria con usuario y hora, sin codigos ni claves.
- Riesgo 2: aviso legal por pais con aceptacion registrada y versionada; modo estricto por defecto con presencia del propietario; licencia declarada y confirmada por el propietario con caducidad; el producto nunca afirma verificar licencias; el propietario puede cortar siempre; el texto legal y los valores de potencia por pais se marcan como no verificados y se revisan antes de publicar.
- Riesgo 3: vigilante de 180 s y liberacion al perder el enlace en la estacion (no en la web); retencion y anonimizacion configurables con tarea periodica; tope de oyentes de audio configurable y degradacion a solo estado y decodificaciones; medicion de ancho de banda en la Fase 5 y valor por defecto conservador.

---

## Ampliaciones propuestas (3 rondas)

### Ronda 1 — Lo que falta
- Reserva de franjas con prioridad en la cola y aviso de solapes.
- Notificaciones al propietario (entrada, aprobacion pendiente, cuota agotada, proteccion activada, caducidades).
- Exportacion del libro de estacion en CSV y ADIF con el operador de cada contacto.
- Estadisticas por miembro (horas, bandas, modos, contactos atribuidos).
- Plantillas de rol propias, con permisos y limites reutilizables.
- Chat corto entre miembros y propietario ("estoy en 20 m FT8").

### Ronda 2 — Lo que se escapa a otros
- Estacion de club: varios custodios con un licenciatario responsable y suplentes.
- Invitacion de emergencia en un paso con rol operador y caducidad de 4 horas (enlace con el PRP de emergencias).
- Supervision de aprendices: el propietario o un mentor ve en vivo el panel del invitado y puede tomar el control (cubierto por la prioridad del propietario y el modo estricto).
- Textos legales y reglas de la casa en el idioma de cada invitado.
- Concurso con varios operadores que se relevan en una misma radio (relevo de turno), sin multiples radios a la vez.
- Acceso desde movil con el mismo esquema de sesion y limites.

### Ronda 3 — Lo que nadie ha pensado
- Registro de actividad encadenado por hash, que detecta alteraciones (libro de estacion a prueba de manipulaciones).
- Presencia obligatoria del propietario en modo estricto: los terceros dejan de transmitir si no hay senal de presencia.
- Proteccion del equipo: corte del PTT por SWR alto mientras transmite un tercero.
- Retencion y anonimizacion del registro para conciliar el libro de estacion con el derecho de supresion.
- Reglas de la casa aceptadas por el invitado (acuerdo de uso) con version y fecha.
- Politica firmada en la estacion y lista local de bloqueo que siempre gana, por si la web se ve comprometida.
- Modo demo con radio simulada para que un invitado pruebe el panel sin transmitir de verdad.
- Tope de oyentes de audio por capacidad de subida de la conexion domestica.

**Se incorporan al alcance** (con escenario en el Delta y fase): reservas (Fase 7), notificaciones al propietario (Fase 7), exportacion CSV y ADIF (Fase 7), estadisticas (Fase 6), plantillas de rol (Fases 1 y 6), invitacion de emergencia (Fase 7), supervision por prioridad del propietario (Fase 5), relevo de operadores por turnos (Fase 5), registro encadenado (Fase 2), presencia en modo estricto (Fase 5), proteccion por SWR (Fase 5), retencion y anonimizacion (Fase 2), reglas de la casa y aviso legal versionado (Fase 3), politica firmada y lista local (Fase 5), tope de oyentes (Fase 5).

**Pasan a PRP futuro** (anotar en `docs/prp/ROADMAP.md`): chat entre miembros, estacion de club con custodios y suplentes, varios transmisores a la vez con varias radios en concurso multi-operador, escucha anonima por enlace publico (con el PRP de SDR avanzado), modo demo para invitados (con el PRP de modo demo y grabacion), textos legales traducidos por pais revisados por una persona.

---

## Verificacion de Implementacion

- **Calidad de codigo:** compila sin errores ni warnings nuevos; sin `var`; null safety; metodos publicos con `/// <summary>`.
- **Funcionalidad:** cumple todos los Criterios de Exito de la Parte A; flujo principal y casos limite cubiertos.
- **Testing:** tests unitarios e integracion por categorias; todos pasan (`dotnet test`); el test flaky conocido `SfiAlto_BandaAlta_ProbabilidadAlta` no cuenta como regresion. Incluye matriz de roles, concurrencia de turnos, invitaciones caducadas o reutilizadas, aislamiento entre estaciones, actor desconocido, integridad del registro y corte sin web.
- **Convergencia:** el bucle (Paso 4.5) cerro con 0 escenarios del delta sin cubrir y 0 tests rojos.
- **Spec y arquitectura vivas:** `docs/specs/estacion-compartida.md` y `ARQUITECTURA.md` sincronizados en el Paso 5; `lint_specs.py` sin errores.
- **Integracion:** servicios registrados en DI de Web, Servicio y Escritorio; migracion preparada y revisada (no aplicada: diferida en `PENDIENTES.md`); `SCHEMA.md` actualizado.
- **Seguridad:** `/project:seguridad` ejecutado; 0 codigos de invitacion o claves en registros; antiforgery y `[Authorize]` en todo endpoint nuevo (Art. 6).
- **Documentacion:** CHANGELOG.md, ESTRUCTURA.md, los dos ADR de este PRP, `DEUDA.md`.
- **Consistencia de nombrado** entre capas (Art. 23) e i18n aplicado (Art. 1); temas de la Regla 2 aplicados.

---

## Aprendizajes

> Se llena DURANTE la implementacion. No borrar.

### Gotchas
- `ControladorTimeoutPtt` de la web nunca se alimenta: no hay llamadas a `RegistrarPttActivo`.
- Los hubs entregan estado con `Clients.User(usuarioId)`: solo llega al propietario.
- `UsuarioRadio` no tiene clase de licencia aunque `SCHEMA.md` la menciona.

### Anti-Patrones Descubiertos
- Aplicar limites de seguridad en la web, que no controla el hardware.
- Compartir cuenta o clave para dar acceso a otra persona.

### Soluciones Utiles
- Patron de codigo con sal y prefijo de `ClaveApi` reutilizable para invitaciones.
- `IServicioCompliance` ya calcula privilegios por banda, modo y potencia segun licencia.
