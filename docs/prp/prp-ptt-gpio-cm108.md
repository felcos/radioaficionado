# PRP: PTT por GPIO y por tarjetas de sonido CM108 (y resto de metodos de PTT) con liberacion garantizada

**Fecha:** 2026-11-23
**Autor:** Claude (con Felipe Costales)
**Estado:** Borrador (decisiones tomadas con las opciones recomendadas, Regla 1)
**Veredicto:** go
**Proyecto:** RadioAficionado

---

# PARTE A — QUE (sin tecnologia)

## Objetivo

Que el radioaficionado pueda activar la transmision de su radio con los mismos metodos que ofrece WSJT-X y Hamlib (orden a la radio, lineas del puerto serie, VOX), mas los que hoy faltan (interfaces de sonido USB con salida de PTT incorporada y pines de una placa tipo Raspberry Pi), con la garantia de que la radio nunca se queda transmitiendo por un fallo del programa, del equipo o de la conexion.

## Por Que

| Problema | Solucion |
|----------|----------|
| Muchas interfaces de sonido USB baratas (DMK URI, RIM Lite, tarjetas con chip CM108) se usan para el PTT y hoy no funcionan en la app | Soporte de PTT por esas tarjetas, con deteccion y listado de los dispositivos compatibles |
| Quien monta la estacion en una Raspberry Pi quiere activar el PTT con un pin de la placa | PTT por pin con elegir linea, polaridad y retardos |
| El PTT por DTR o RTS con el control actual por red de la radio no activa realmente la linea: se convierte en la orden generica de la radio | Metodo de PTT explicito por perfil que respeta lo elegido y avisa si no puede cumplirlo |
| Un fallo, un cierre brusco o un cable suelto puede dejar la radio transmitiendo | Liberacion garantizada en todos los caminos de salida, estado seguro al arrancar y limite de 180 s |
| Al abrir un puerto serie algunos adaptadores activan la linea un instante y la radio transmite sin querer | Fijar la linea en reposo antes de usarla y opcion de polaridad invertida |
| No hay forma de saber cuando y cuanto se transmitio ni por que se libero | Registro de cada transmision con su causa de liberacion |
| Probar el PTT es arriesgado: si falla puede dejar la radio transmitiendo | Prueba corta con aviso previo, liberacion siempre y modo de prueba en seco sin radio |

## Criterios de Exito

- [ ] La app ofrece 6 metodos de PTT por perfil: orden a la radio, linea DTR, linea RTS, VOX, tarjeta de sonido con PTT incorporado y pin de la placa (este ultimo solo en Linux).
- [ ] El 100 % de los caminos de salida probados (soltar, error, cierre de la app, cierre brusco, perdida del cliente, desenchufar el dispositivo, cambio de perfil) deja el PTT liberado.
- [ ] Ninguna transmision continua supera 180 s, independientemente del metodo y de quien la inicie.
- [ ] Tras un cierre brusco, al arrancar la app el PTT esta liberado en menos de 3 s, antes de aceptar ordenes de transmitir.
- [ ] Soltar el PTT libera la radio en menos de 100 ms (percentil 95) con los metodos locales (tarjeta y pin) y en menos de 200 ms con el resto. Se mide desde que el coordinador recibe la orden de soltar hasta que el controlador confirma el cambio de nivel de la linea; con dispositivos simulados la medicion es automatica (50 muestras como minimo) y con hardware real se confirma en `HW-PTT-03` de `prp-pruebas-hardware-real`.
- [ ] La prueba de PTT transmite como maximo 2 s y libera siempre, incluso si falla.
- [ ] Con el modo bloqueo activo, el 100 % de las peticiones de transmitir de cualquier cliente son rechazadas con el motivo, y el PTT activo se libera en menos de 200 ms al activarlo.
- [ ] Una transmision que llega al 60 % del limite genera un aviso visible y sonoro en el 100 % de los casos.
- [ ] 100 % de las situaciones de error (dispositivo ausente, permisos insuficientes, puerto ocupado) muestran un mensaje que dice que paso y que hacer.
- [ ] Cada transmision queda registrada con hora de inicio, duracion, metodo, quien la pidio y causa de liberacion (100 % de las transmisiones).

**Criterios como escenario:**

- [ ] **CUANDO** el usuario elige el PTT por tarjeta de sonido y pulsa "Probar PTT" **ENTONCES** la radio transmite un maximo de 2 s y el PTT queda liberado.
- [ ] **CUANDO** se desenchufa la tarjeta mientras se transmite **ENTONCES** la app marca el PTT como liberado, avisa y corta el audio de transmision.
- [ ] **CUANDO** la app se cierra de forma brusca transmitiendo **ENTONCES** al arrancar de nuevo libera el PTT antes de aceptar ordenes.
- [ ] **CUANDO** el perfil usa un metodo que la plataforma no soporta **ENTONCES** la app lo indica al elegirlo y no permite guardarlo como activo.
- [ ] **CUANDO** hay una transmision de 180 s **ENTONCES** se libera sola y se registra "limite de tiempo".
- [ ] **CUANDO** el sistema se suspende mientras se transmite **ENTONCES** el PTT se libera antes de suspender y se registra "suspension".
- [ ] **CUANDO** el modo bloqueo esta activo y un cliente pide transmitir **ENTONCES** se rechaza con el motivo y no se activa ninguna linea.

## Restricciones

- El limite maximo de 180 s es fijo; el usuario puede reducirlo (minimo 10 s) pero nunca aumentarlo.
- Nunca se transmite en una prueba sin un aviso previo que recuerde conectar carga artificial o reducir la potencia.
- Cada usuario solo controla el PTT de su propia radio y solo si el perfil esta aprobado en el PC de casa (ver `prp-control-rig-hamlib`).
- Debe funcionar en Windows (plataforma principal): orden a la radio, DTR, RTS, VOX y tarjeta de sonido; el pin de la placa solo en Linux; macOS recibe orden, lineas serie, VOX y tarjeta si la prueba real lo permite.
- Las instrucciones de montaje electrico (transistor o optoacoplador entre pin y radio) forman parte del producto; la app no puede comprobar el cableado.
- No se elimina funcionalidad existente (PTT por orden, DTR y RTS del control directo) sin aprobacion explicita (Art. 5).

## Dependencias

- `prp-control-rig-hamlib`, Fase 2 (perfiles), Fase 3 (metodo de PTT configurable con orden, DTR, RTS y VOX; puerto de PTT propio) y Fase 4 (arbitro de PTT entre clientes y vigilante de 180 s en la app de casa). Este PRP amplia el "metodo de PTT" del perfil con dos valores y sus parametros.
- **Reparto de responsabilidades con `prp-control-rig-hamlib` (decision de este PRP, a reflejar en ese PRP):** el PRP de control de radio es dueno del arbitro de PTT entre clientes, del vigilante de 180 s y de la liberacion al perder al cliente, y los entrega como `ICoordinadorPtt` minimo (firma publica: solicitar y liberar el PTT con identificador de cliente y causa, estado, titular actual y evento de cambio; por dentro llama a `IControlRig.CambiarPttAsync`). Este PRP **no crea otro coordinador**: amplia el mismo `ICoordinadorPtt` con los controladores por metodo (`IControladorPtt`), retardo previo, cola, polaridad, limite configurable de 10 a 180 s, registro de transmisiones, liberacion al arrancar y modo bloqueo. Si al llegar a la Fase 1 de este PRP el coordinador minimo aun no existe, se crea aqui con esa misma firma y el PRP de control de radio lo adopta en su Fase 4 en lugar de crear uno propio (nunca dos).
- `prp-estacion-compartida-roles` tambien declara un vigilante de PTT multiusuario y un arbitro de turnos: ese PRP debe consumir `ICoordinadorPtt` (el turno decide quien puede solicitar; el coordinador decide si se transmite y cuando se libera) y no reimplementar el limite de 180 s.
- Una tarjeta de sonido compatible o una placa con pines para probar con hardware real; sin ellos se prueba con dispositivos simulados y las pruebas reales se anotan como pendientes (Regla 4, `prp-pruebas-hardware-real`).

---

## Comportamiento Esperado

### Flujo Principal

1. El usuario abre el perfil de la radio y en "PTT" elige el metodo.
2. Segun el metodo, la app muestra solo los ajustes que aplican: para tarjeta de sonido, el dispositivo detectado y el numero de pin de la tarjeta; para pin de placa, el chip y la linea; para lineas serie, el puerto y cual linea; para todos, la polaridad, el retardo antes del audio y la cola despues de soltar.
3. Pulsa "Probar PTT": la app avisa de que va a transmitir, pide confirmacion, transmite hasta 2 s y muestra el resultado.
4. Guarda el perfil. Cada vez que se transmite, la app activa el PTT por ese metodo y lo libera al soltar.
5. En el historial de transmisiones consulta cuando, cuanto y por que acabo cada una.

### Casos Limite

- Si el dispositivo elegido no esta conectado: el perfil se puede guardar pero no activarlo; la app lo explica.
- Si faltan permisos (por ejemplo, grupo de acceso a los pines o regla de acceso a dispositivos USB en Linux): se muestra el comando o la guia exacta para concederlos.
- Si dos aplicaciones quieren el mismo puerto o dispositivo: se informa de que esta ocupado y no se reintenta en bucle.
- Si la linea de PTT se activa sola al abrir el puerto: la app fija el estado de reposo antes de abrir en cuanto es posible y ofrece "polaridad invertida" y una prueba guiada para detectarlo.
- Si hay dos tarjetas iguales conectadas: se distinguen por su ruta USB y se pide elegir.
- Si el limite de 180 s se alcanza durante una transmision legitima (por ejemplo, una baliza): se libera igualmente y se avisa.
- Si el metodo es VOX: la app no activa ninguna linea; solo envia el audio, y avisa de que depende del ajuste de la radio.
- Si el sistema esta en reposo o se suspende mientras se transmite: se libera antes de suspender.

---

## Delta de Especificacion

> Spec viva `docs/specs/ptt.md` no existe todavia: todo es AÑADIDO. La Fase 0 documenta el comportamiento actual del PTT (control directo y relay web) antes de cambiar nada.

**Spec viva afectada:** `docs/specs/ptt.md`

### AÑADIDO

#### Requisito: Metodos de PTT por perfil
El sistema DEBE permitir elegir por perfil el metodo de PTT entre orden a la radio, linea DTR, linea RTS, VOX, tarjeta de sonido con PTT incorporado y pin de la placa.

- **CUANDO** el usuario elige un metodo **ENTONCES** la pantalla muestra solo los ajustes que aplican a ese metodo.
- **CUANDO** el metodo no esta disponible en la plataforma actual **ENTONCES** se indica el motivo y no se puede guardar como activo.
- **CUANDO** el perfil usa DTR o RTS **ENTONCES** la linea se activa de verdad y no se sustituye por la orden generica de la radio.

#### Requisito: PTT por tarjeta de sonido con PTT incorporado
El sistema DEBE detectar las tarjetas de sonido USB compatibles con PTT por salida digital y activar el PTT a traves de ellas, con eleccion del numero de salida.

- **CUANDO** hay una tarjeta compatible conectada **ENTONCES** aparece en la lista de dispositivos de PTT con su nombre y ruta.
- **CUANDO** el usuario activa el PTT por tarjeta **ENTONCES** la salida elegida de la tarjeta se activa y, al soltar, se desactiva.
- **CUANDO** hay dos tarjetas iguales **ENTONCES** se distinguen por su ruta y el usuario elige una.

#### Requisito: PTT por pin de la placa
El sistema DEBE permitir activar el PTT con un pin de una placa tipo Raspberry Pi, eligiendo el chip y la linea, solo en Linux.

- **CUANDO** el usuario elige un pin valido **ENTONCES** el pin se activa al transmitir y se desactiva al soltar.
- **CUANDO** el sistema no es Linux o no hay pines accesibles **ENTONCES** el metodo aparece como no disponible con el motivo.
- **CUANDO** el usuario no tiene permiso sobre los pines **ENTONCES** se muestra la guia para concederlo.

#### Requisito: Polaridad y temporizaciones
El sistema DEBE permitir invertir la polaridad del PTT y fijar un retardo antes del audio y una cola despues de soltar.

- **CUANDO** el usuario invierte la polaridad **ENTONCES** la linea en reposo adopta el nivel contrario y el PTT activo el nivel opuesto.
- **CUANDO** hay un retardo previo configurado **ENTONCES** el audio no empieza hasta pasado ese tiempo desde la activacion del PTT.
- **CUANDO** hay una cola configurada **ENTONCES** el PTT se libera pasado ese tiempo desde que acaba el audio.

#### Requisito: Liberacion garantizada del PTT
El sistema DEBE liberar el PTT en todos los caminos de salida: soltar, error, cierre normal, cierre brusco, perdida de quien lo pidio, desconexion del dispositivo y cambio de perfil.

- **CUANDO** ocurre un error durante una transmision **ENTONCES** el PTT se libera y se registra el error.
- **CUANDO** se cierra la app normalmente transmitiendo **ENTONCES** el PTT se libera antes de salir.
- **CUANDO** se pierde la conexion con quien mantiene el PTT **ENTONCES** se libera en menos de 2 s.
- **CUANDO** el usuario cambia de perfil transmitiendo **ENTONCES** se libera antes de cambiar.
- **CUANDO** se desconecta el dispositivo de PTT transmitiendo **ENTONCES** el PTT se da por liberado y se avisa.
- **CUANDO** el sistema entra en suspension o reposo transmitiendo **ENTONCES** el PTT se libera antes de suspender y se registra "suspension".

#### Requisito: Estado seguro al arrancar
El sistema DEBE dejar liberado el PTT al arrancar la aplicacion, antes de aceptar ninguna orden de transmitir.

- **CUANDO** la app arranca tras un cierre brusco **ENTONCES** envia la liberacion por todos los metodos configurados y solo entonces acepta ordenes.
- **CUANDO** la liberacion al arrancar falla **ENTONCES** la app lo indica y no permite transmitir hasta que el usuario lo confirme.

#### Requisito: Limite de tiempo de transmision
El sistema DEBE liberar el PTT al alcanzar el limite de tiempo configurado, nunca superior a 180 s.

- **CUANDO** una transmision alcanza el limite **ENTONCES** se libera y se registra "limite de tiempo".
- **CUANDO** el usuario intenta configurar un limite superior a 180 s **ENTONCES** se rechaza indicando el maximo.
- **CUANDO** el usuario configura un limite inferior a 10 s **ENTONCES** se rechaza indicando el minimo.
- **CUANDO** una transmision alcanza el 60 % del limite **ENTONCES** se avisa con indicacion visible y sonora (y vibracion en el movil) con el tiempo restante.

#### Requisito: Prueba de PTT con aviso
El sistema DEBE ofrecer una prueba de PTT que avise antes de transmitir, dure como maximo 2 s y libere siempre.

- **CUANDO** el usuario pulsa "Probar PTT" **ENTONCES** la app muestra un aviso que pide carga artificial o baja potencia y espera confirmacion.
- **CUANDO** la prueba falla **ENTONCES** el PTT se libera igualmente y se muestra el motivo.
- **CUANDO** el usuario elige "prueba en seco" **ENTONCES** la app activa y desactiva el metodo sin audio y muestra el estado leido, sin pedir que se transmita por la antena.

#### Requisito: Registro de transmisiones
El sistema DEBE registrar cada transmision con inicio, duracion, metodo, origen y causa de liberacion.

- **CUANDO** termina una transmision **ENTONCES** se anota con esos datos.
- **CUANDO** el usuario consulta el historial **ENTONCES** ve las ultimas 500 transmisiones ordenadas por fecha.
- **CUANDO** el usuario exporta el historial **ENTONCES** obtiene un archivo sin datos de acceso.

#### Requisito: Modo bloqueo de PTT
El sistema DEBE ofrecer un interruptor que impida transmitir a todos los clientes, con el estado visible en todas las interfaces.

- **CUANDO** el usuario activa el bloqueo **ENTONCES** el PTT activo se libera y toda peticion de transmitir se rechaza con el motivo.
- **CUANDO** el usuario desactiva el bloqueo **ENTONCES** se puede volver a transmitir sin reiniciar.
- **CUANDO** la app arranca **ENTONCES** el bloqueo conserva el estado que tenia al cerrar.

#### Requisito: Deteccion de PTT pegado
El sistema DEBE contrastar su estado de PTT con el que informa la radio, cuando el metodo permite leerlo, y forzar la liberacion si discrepan.

- **CUANDO** la app cree que no transmite y la radio informa que si durante mas de 1 s **ENTONCES** se fuerza la liberacion, se avisa y se registra "PTT pegado".
- **CUANDO** el metodo no permite leer el estado de la radio **ENTONCES** la deteccion queda desactivada y la pantalla lo indica.

#### Requisito: Exportar e importar la configuracion de PTT
El sistema DEBE incluir los ajustes de PTT en la exportacion e importacion de perfiles, validandolos al importar.

- **CUANDO** el usuario exporta un perfil **ENTONCES** el archivo incluye metodo, dispositivo, pin, polaridad, retardo, cola y limite, sin datos de acceso.
- **CUANDO** el usuario importa un perfil con un metodo no disponible en este sistema **ENTONCES** se importa como inactivo y se indica el motivo.

#### Requisito: Tarjetas compatibles conocidas
El sistema DEBE distinguir las tarjetas de sonido verificadas de las no verificadas y avisar al usar una no verificada.

- **CUANDO** el usuario elige una tarjeta que no esta en la lista de compatibles conocidas **ENTONCES** se muestra el aviso "no verificada" y se recomienda la prueba en seco antes de transmitir.

#### Requisito: Deteccion y guia de dispositivos y permisos
El sistema DEBE listar los dispositivos de PTT disponibles y guiar al usuario cuando falten permisos o controladores.

- **CUANDO** el usuario abre la lista de dispositivos **ENTONCES** ve los compatibles y, aparte, los que detecta pero no puede abrir con el motivo.
- **CUANDO** falta un permiso **ENTONCES** la app muestra la instruccion exacta para concederlo.
- **CUANDO** el usuario pulsa "Actualizar" **ENTONCES** la lista se refresca sin reiniciar.

---

# PARTE B — COMO (tecnico)

## Contexto Tecnico

### Hallazgos de la investigacion

- `IControlRig` (Dominio) ya declara `CambiarPttAsync`, `CambiarPttDtrAsync` y `CambiarPttRtsAsync` (verificado). `ClienteCatSerial` implementa DTR y RTS cambiando `SerialPort.DtrEnable`/`RtsEnable`. **`ClienteRigctld.CambiarPttDtrAsync` y `CambiarPttRtsAsync` solo envian la orden generica `T`** (verificado; comentario del propio codigo: "rigctld no soporta PTT por DTR/RTS directamente"). Con Hamlib el metodo se fija por configuracion del motor (`ptt_type`, `ptt_pathname`) al lanzarlo, no por orden: si el `rigctld` externo actual se lanzo sin `ptt_type` DTR o RTS, elegir esa linea no la activa y la orden se sustituye en silencio por la generica; si se lanzo con el `ptt_type` correcto, `T` si activa la linea. Cual de los dos casos es el real en la instalacion del usuario: no verificado (la Fase 0 lo caracteriza con un test).
- `ConfiguracionConexionRig` (Escritorio) guarda `MetodoPtt` como texto libre (valor por defecto "CAT"), `RtsEnable` (true por defecto) y `DtrEnable` (false): el valor por defecto de RTS activo puede disparar el PTT al abrir en algunas interfaces.
- No hay en el repositorio ninguna dependencia de HID ni de GPIO (busqueda en `*.csproj` y `*.cs`: sin resultados). `Nativo.Rig` solo depende de `System.IO.Ports`.
- El limite de 180 s vive hoy en `Web/Servicios/ControladorTimeoutPtt` (verificado: constante de 180 s) y no puede liberar si el tunel cae; ademas `RegistrarPttActivo` no se llama desde ningun sitio fuera de esa clase (verificado), asi que hoy no se activa. El PRP de control de radio lo traslada al Servicio (vigilante propio, Fase 4).
- Tarjetas con chip CM108/CM108B/CM119 (ID de fabricante USB 0x0D8C) y similares (SSS1621/SSS1623) exponen un interfaz HID con salidas digitales (GPIO) que se escriben con un informe de salida HID. El formato exacto del informe y el mapeo de pines **se verifica en la Fase 1 contra la hoja de datos y el codigo de Hamlib/Direwolf**; no se da por sabido.
- Hamlib soporta `ptt_type` RIG, DTR, RTS, PARALLEL, CM108, GPIO, GPION y NONE; **si el modo CM108 de Hamlib funciona en Windows no esta verificado** (se comprobara con la version de Hamlib fijada por el PRP de control de radio).
- Raspberry Pi: el Servicio ya se publica para `linux-arm64`, por lo que el caso de uso es real.

### Decisiones tomadas (opciones recomendadas)

| Decision | Eleccion |
|---|---|
| Quien activa CM108 y pines | La app, con su propia implementacion (`IControladorPtt`), no Hamlib: asi el vigilante, el limite y el registro valen igual para todos los metodos y no dependemos de que Hamlib lo soporte en cada sistema |
| DTR y RTS | Un unico responsable por perfil: con el motor Hamlib, el perfil lanza `rigctld` con `ptt_type` DTR o RTS y `ptt_pathname` (lo hace el PRP de control de radio, Fase 3) y `ControladorPttLineaSerie` envia `T`; con el respaldo nativo (`ClienteCatSerial`), `ControladorPttLineaSerie` cambia `DtrEnable`/`RtsEnable`. Nunca se abre el mismo puerto por las dos vias a la vez. Si el motor activo es Hamlib y no se lanzo con el `ptt_type` pedido, la activacion falla con error explicito ("el motor no esta configurado para PTT por DTR") en lugar de sustituirla por la orden generica |
| Donde vive el coordinador | `CoordinadorPtt` en `Aplicacion` (logica pura con reloj inyectable, sin hardware, testeable) y los controladores concretos en `Nativo.Rig` (ADR-006: lo que toca hardware va en `Nativo.*` e implementa interfaces de Dominio); no va en `Nativo.Rig` porque ese proyecto no puede referenciar Aplicacion |
| Ganchos previo y posterior | `ICoordinadorPtt` admite pasos previos y posteriores registrados (por ejemplo, el split simulado de `prp-control-rig-hamlib` cambia la frecuencia antes de activar y la restaura al soltar) sin que el coordinador conozca el split |
| Orden a la radio | Sigue siendo `T` de Hamlib o la orden CAT del respaldo |
| HID | Paquete `HidSharp` (Apache-2.0) en `Nativo.Rig` tras verificar Art. 22 (mantenimiento, CVE y licencia: no verificado hoy); si no pasa, acceso nativo por P/Invoke al sistema |
| Pin de placa | `System.Device.Gpio` (Microsoft, MIT) con el controlador de libgpiod en Linux; no se usa la interfaz obsoleta `/sys/class/gpio` |
| Windows y puerto paralelo | No se soporta el puerto paralelo (obsoleto); PRP futuro si hay demanda |
| Valores por defecto | PTT por orden a la radio; RTS y DTR en reposo al abrir; polaridad normal |
| Limite | 180 s por defecto, rango 10 a 180 s; aviso a los 60 % del limite |
| Proteccion de los endpoints locales | Los endpoints de dispositivos, prueba y bloqueo del Servicio solo escuchan en loopback y exigen el mismo token de sesion local que la aprobacion de perfiles de `prp-control-rig-hamlib` (el `HubRig` local no tiene autenticacion propia); la prueba de PTT que transmite nunca se acepta sin ese token |
| Esquema del perfil | `ConfiguracionPtt` se incrusta en `PerfilRadio` (campo `Ptt`) con numero de version del esquema del JSON; si la Fase 3 de control de radio ya creo campos planos de PTT, esta fase los agrupa leyendo el formato anterior (compatibilidad hacia atras) |
| Pruebas sin hardware | Abstracciones `IDispositivoHid` e `IPuertoGpio` con dobles de prueba; las pruebas reales van a `prp-pruebas-hardware-real` |

### Arquitectura Afectada

- **Capa Dominio:** `MetodoPtt` (enumeracion: OrdenRadio, LineaDtr, LineaRts, Vox, TarjetaCm108, PinGpio; los cuatro primeros valores los fija `prp-control-rig-hamlib` Fase 3 y este PRP anade los dos ultimos), `ConfiguracionPtt` (metodo, dispositivo, pin, chip, polaridad, retardo previo, cola, limite), interfaz `IControladorPtt` (`ActivarAsync`, `LiberarAsync`, `EstaActivo`, `Capacidades`), `ICatalogoDispositivosPtt`, y la ampliacion de `ICoordinadorPtt` (que crea `prp-control-rig-hamlib`, ver Dependencias). `IDispositivoHid` e `IPuertoGpio` (abstracciones para dobles de prueba). Sin dependencias nuevas.
- **Capa Aplicacion:** `CoordinadorPtt` (unico punto que activa o libera: aplica retardo, cola, polaridad, limite, bloqueo exclusivo, bloqueo global, registro y liberacion al arrancar; extiende el coordinador minimo de control de radio), casos de uso de probar PTT (con aviso y prueba en seco), listar dispositivos, y `ValidadorConfiguracionPtt` (rangos, plataforma, dispositivo existente).
- **Nativo.Rig:** `ControladorPttOrdenRadio`, `ControladorPttLineaSerie`, `ControladorPttVox`, `ControladorPttCm108`, `ControladorPttGpio`, `CatalogoDispositivosHid`. Paquetes nuevos: `HidSharp`, `System.Device.Gpio` (Linux).
- **Capa Infraestructura:** `RegistroTransmisiones` (JSON Lines local, sin hardware).
- **Servicio:** el `HubRig`, el proxy de radio compartida y el vigilante de PTT del PRP de control de radio usan `ICoordinadorPtt`; endpoints locales de dispositivos, prueba y bloqueo (loopback y token de sesion local); `HostedService` que libera al arrancar y al parar (`StopAsync` y manejo de cierre del proceso).
- **Escritorio:** campos en la pantalla de perfil (los provee el PRP de control de radio) y panel de historial de transmisiones.
- **Web:** campos del perfil en la pantalla de gestion remota con el mismo validador; el PTT por pin o tarjeta solo se configura en el PC de casa (la aprobacion local ya lo exige).
- **Compartido:** valores nuevos del metodo de PTT en los contratos del perfil.

### Modelo de Datos

Sin cambios en la base de datos relacional (`SCHEMA.md` no cambia). Los parametros viven dentro del perfil en JSON local del Servicio (`perfiles-radio.json`, definido por el PRP de control de radio); el historial se guarda en un fichero JSON Lines local rotado (`transmisiones.jsonl`, maximo 500 entradas visibles y 10 MB), porque la Web no recibe estos datos.

### Integraciones

- HID por `HidSharp` (CM108 y similares).
- libgpiod via `System.Device.Gpio` (Linux).
- Hamlib (`ptt_type`, `ptt_pathname`) para DTR y RTS cuando aplique; `rigctld` ya gestionado por el PRP de control de radio.
- Reglas de acceso del sistema: reglas udev para `hidraw` y grupo `gpio` en Linux (se documentan, no se instalan solas).

### Contrato de Errores

| Escenario | Codigo HTTP | Mensaje / cuerpo |
|-----------|-------------|------------------|
| Metodo, pin, polaridad o limite invalidos | 400 | Campo y motivo |
| No autenticado / sin permiso sobre el perfil | 401 / 403 | "No autorizado"; se registra |
| Dispositivo de PTT no encontrado | 404 | "Dispositivo no encontrado" |
| Dispositivo ocupado por otra aplicacion o PTT ya en manos de otro cliente | 409 | Motivo concreto |
| Metodo no disponible en la plataforma o faltan permisos | 422 | Motivo y accion recomendada |
| PTT bloqueado por el modo bloqueo | 423 | "PTT bloqueado" con quien y cuando lo activo |
| Radio no disponible | 503 | "Radio no disponible" |
| Error interno | 500 | Mensaje generico, detalle en log con CorrelationId; en caso de duda, el PTT se libera |

### Delta de arquitectura

**Arquitectura vigente afectada:** `ARQUITECTURA.md` (se crea en `prp-saneamiento-tecnico`; este delta se suma).

- **AÑADIDO:** `IControladorPtt`, `ICoordinadorPtt` y sus implementaciones por metodo; `CatalogoDispositivosHid`; `RegistroTransmisiones`; paquetes `HidSharp` y `System.Device.Gpio`; liberacion al arrancar y al parar; ADR nuevo "Coordinador unico de PTT con liberacion garantizada" (numero siguiente libre al archivar).
- **MODIFICADO:** `ClienteRigctld.CambiarPttDtrAsync` y `CambiarPttRtsAsync` (conservan el envio de `T`, correcto con `ptt_type` configurado, pero dejan de sustituir en silencio: fallan con error explicito si el motor no esta configurado para esa linea; linea base en Fase 0), `ConfiguracionConexionRig.MetodoPtt` (de texto libre a enumeracion: si `prp-control-rig-hamlib` Fase 2 ya migro la configuracion a perfiles, solo se mapea el texto "CAT", "DTR", "RTS", "VOX" al leer el perfil; un valor desconocido se conserva como OrdenRadio con aviso) y los valores por defecto de DTR y RTS del respaldo nativo (en reposo al abrir; hoy `RtsEnable = true` en `ConfiguracionPuertoSerie` y en `ConfiguracionConexionRig`, verificado: es un cambio de comportamiento que se documenta en la linea base y se avisa en pantalla).
- **ELIMINADO:** nada (el comportamiento antiguo se mantiene mediante la compatibilidad de lectura del perfil y se anota la propuesta de borrado).

Invariantes: todo PTT pasa por `ICoordinadorPtt` (un solo coordinador en todo el producto, ver Dependencias); ningun metodo activa la linea sin pasar por el limite y el registro; Dominio sin dependencias de HID ni GPIO; la Web no toca hardware (ADR-007).

---

## Blueprint (Fases)

### Fase 0: Linea base
**Objetivo:** Proteger el PTT actual (Art. 5 y 7) y descubrir lo que no funciona.
**Entregable:** `docs/specs/ptt.md` con el comportamiento vigente (PTT por orden, DTR y RTS del respaldo, relay, limite de la Web); tests de caracterizacion de `ClienteCatSerial` y `ClienteRigctld` (incluido el hallazgo de DTR y RTS convertidos en `T` y el valor por defecto `RtsEnable = true`); verificacion Art. 22 de `HidSharp` y `System.Device.Gpio` (version, mantenimiento, CVE y licencia).

### Fase 1: Nucleo de PTT y coordinador
**Objetivo:** Un unico punto que activa y libera con garantias.
**Entregable:** `MetodoPtt` (valores nuevos), `ConfiguracionPtt`, `IControladorPtt`, ampliacion de `CoordinadorPtt` (retardo, cola, polaridad, limite configurable, exclusion mutua, ganchos previo y posterior, liberacion en todos los caminos incluida la suspension del sistema), controladores de orden, serie y VOX, `ValidadorConfiguracionPtt`, simulador de PTT como dispositivo simulado, esquema versionado del perfil; verificacion del formato del informe HID contra documentacion; tests unitarios con dobles, incluida la medicion de latencia de liberacion (50 muestras como minimo).
**Depende de:** Fase 0 y `prp-control-rig-hamlib` Fases 3 y 4 (coordinador minimo, arbitro y vigilante)

### Fase 2: Tarjetas CM108 por HID
**Objetivo:** PTT por tarjeta de sonido.
**Entregable:** `ControladorPttCm108`, `CatalogoDispositivosHid` (distincion por ruta USB), lista de tarjetas compatibles conocidas con aviso "no verificada", deteccion de desconexion, guia de permisos de Linux y macOS, tests con `IDispositivoHid` simulado.
**Depende de:** Fase 1

### Fase 3: Pin de la placa por GPIO
**Objetivo:** PTT por pin en Linux.
**Entregable:** `ControladorPttGpio`, eleccion de chip y linea, polaridad, guia electrica y de permisos, tests con `IPuertoGpio` simulado, degradacion elegante fuera de Linux.
**Depende de:** Fase 1

### Fase 4: Estado seguro, vigilancia y registro
**Objetivo:** Que nada quede transmitiendo.
**Entregable:** liberacion al arrancar y al parar el Servicio, manejo de cierre brusco y de suspension del sistema, integracion con el vigilante del PRP de control de radio (el limite configurable se aplica en el mismo vigilante, no en uno segundo), aviso a los 60 % del limite, modo bloqueo de PTT con estado persistente, deteccion de PTT pegado por lectura de la radio, historial JSON Lines y exportacion, aviso de desconexion de dispositivo, exportar e importar ajustes de PTT con el perfil, endpoints locales protegidos con el token de sesion local.
**Depende de:** Fases 2 y 3

### Fase 5: Interfaces
**Objetivo:** Configurar y probar sin editar archivos.
**Entregable:** selector de metodo y ajustes dependientes en la pantalla local y en la web, "Probar PTT" con aviso y "prueba en seco", lista de dispositivos con actualizar, interruptor de bloqueo y avisos de limite visibles y accesibles (texto y vibracion), historial; textos de ayuda y confirmaciones (Art. 12), i18n (Art. 1), temas (Regla 2).
**Depende de:** Fase 4

### Fase 6: Pruebas reales y cierre
**Objetivo:** Documentar y preparar las comprobaciones con hardware.
**Entregable:** entradas en `PENDIENTES.md` y checklist para `prp-pruebas-hardware-real`, ADR, `docs/specs/ptt.md`, `ARQUITECTURA.md`, CHANGELOG.md, ESTRUCTURA.md, DEUDA.md.
**Depende de:** Fase 5

---

## Pre-Mortem

1. **Riesgo tecnico:** el informe HID o el mapeo de pines no coincide con el de la tarjeta real del usuario (hay clones y variantes) y el PTT no se activa, o se activa el pin equivocado.
2. **Riesgo funcional (seguridad):** una ruta de salida olvidada deja la radio transmitiendo (cierre brusco, suspension del sistema, adaptador que activa la linea al abrir el puerto).
3. **Riesgo operativo:** permisos y controladores distintos por sistema (reglas udev, grupo gpio, controlador del adaptador) hacen que funcione en el equipo del desarrollador y no en el del usuario.

**Mitigaciones:**
- Riesgo 1: formato del informe verificado contra dos fuentes en la Fase 1, prueba "en seco" que lee el estado de la salida, numero de pin configurable, lista de tarjetas compatibles conocidas y del resto como "no verificada", y prueba con hardware real en `prp-pruebas-hardware-real`.
- Riesgo 2: un unico coordinador con liberacion en `finally`, en cierre normal y en cierre brusco, estado de reposo fijado al abrir y liberacion al arrancar, temporizador de 180 s independiente de los clientes, tests de cada camino de salida y de la suspension del sistema.
- Riesgo 3: la lista de dispositivos distingue "compatibles" y "detectados pero no accesibles" con el motivo y la instruccion exacta; guias por sistema; fallo claro y no bloqueante cuando faltan permisos.

---

## Ampliaciones propuestas (3 rondas)

### Ronda 1 — Lo que falta

- **R1.1 Retardo previo y cola de PTT configurables** (como el retardo de transmision de WSJT-X). *Incorporada* (Polaridad y temporizaciones, Fase 1).
- **R1.2 Polaridad invertida por perfil.** *Incorporada* (Fase 1).
- **R1.3 Prueba en seco sin transmitir por la antena.** *Incorporada* (Prueba de PTT con aviso, Fase 5).
- **R1.4 Limite de transmision reducible por perfil (10 a 180 s).** *Incorporada* (Limite de tiempo, Fase 1).
- **R1.5 Exportar e importar la configuracion de PTT junto con el perfil.** *Incorporada* dentro del perfil (Exportar e importar la configuracion de PTT, Fase 4; la pantalla, Fase 5).
- **R1.6 Lista de tarjetas compatibles conocidas con un aviso para clones.** *Incorporada* (Deteccion y guia de dispositivos, Fase 2).

### Ronda 2 — Lo que se escapa a otros programas y usuarios

- **R2.1 Guia de montaje electrico** (transistor u optoacoplador, limites de corriente del pin, esquemas de interfaces comunes). *Incorporada* como documentacion (Fase 3 y Fase 6).
- **R2.2 Reglas de acceso para Linux y macOS** listas para copiar (udev, grupo gpio). *Incorporada* (Deteccion y guia de dispositivos, Fases 2 y 3).
- **R2.3 PTT por puerto paralelo** como en programas antiguos. *PRP futuro* (`prp-ptt-heredado`): obsoleto y requiere acceso privilegiado.
- **R2.4 Interfaces de sonido con PTT por audio (SignaLink y similares, que usan VOX interno):** documentar cual metodo corresponde a cada interfaz comun. *Incorporada* como tabla de guia (Fase 6).
- **R2.5 Salida de PTT por red a una caja externa** (por ejemplo, un microcontrolador con protocolo sencillo). *PRP futuro* (`prp-ptt-por-red`).
- **R2.6 Accesibilidad:** el estado del PTT se anuncia por texto y vibracion en las interfaces que lo permitan. *Incorporada* (Fase 5).

### Ronda 3 — Lo que nadie ha pensado

- **R3.1 Interruptor de seguridad por hardware ("hombre muerto"):** un microcontrolador que corta el PTT si deja de recibir latidos, para el caso de que cuelgue el propio PC. *PRP futuro* (`prp-ptt-hombre-muerto`): la solucion por software no cubre un PC colgado.
- **R3.2 Registro de transmisiones con causa de liberacion, exportable:** sirve de prueba ante una incidencia de interferencias. *Incorporada* (Registro de transmisiones, Fase 4).
- **R3.3 Aviso de transmision prolongada (a los 60 % del limite) con sonido y vibracion en movil.** *Incorporada* (Limite de tiempo, Fase 4).
- **R3.4 Modo bloqueo de PTT:** un interruptor que impide transmitir a todos los clientes (util en pruebas, con ninos o tras una alerta). *Incorporada* (Fase 4).
- **R3.5 Deteccion de "PTT pegado" por lectura de la radio:** si la app cree que no transmite pero la radio informa que si, se fuerza la liberacion y se avisa. *Incorporada* para los metodos que permiten leer el estado (Fase 4).
- **R3.6 Simulador de PTT para el modo demo y para pruebas de otras funciones.** *Incorporada* como dispositivo simulado (Fase 1).

**Para ROADMAP (PRP futuros a anotar):** `prp-ptt-heredado`, `prp-ptt-por-red`, `prp-ptt-hombre-muerto`.

---

## Verificacion de Implementacion

- **Calidad de codigo:** compila sin errores ni warnings nuevos; sin `var`; null safety; metodos publicos con `/// <summary>`.
- **Funcionalidad:** cumple todos los Criterios de Exito de la Parte A; todos los caminos de salida con test.
- **Testing:** tests unitarios con dispositivos simulados y de integracion con el modelo `Dummy` de Hamlib (`[Trait("Category", "Integration")]`); las pruebas con hardware real son manuales y quedan en `PENDIENTES.md`. El test flaky conocido de IA no cuenta como regresion.
- **Convergencia:** el bucle (Paso 4.5) cerro con 0 escenarios del delta sin cubrir y 0 tests rojos.
- **Spec y arquitectura vivas:** `docs/specs/ptt.md` y `ARQUITECTURA.md` sincronizados; `lint_specs.py` sin errores.
- **Integracion:** coordinador y controladores registrados en DI del Servicio y del Escritorio; sin migraciones de BD; `SCHEMA.md` sin cambios.
- **Seguridad:** `/project:seguridad`; el PTT nunca queda activo tras ningun test de salida; sin comandos construidos con texto del cliente. Los endpoints locales rechazan peticiones sin el token de sesion local (test) y la prueba que transmite nunca se ejecuta sin el.
- **Documentacion:** CHANGELOG.md, ESTRUCTURA.md, ADR, guia de montaje y permisos.
- **Consistencia de nombrado** entre capas (Art. 23) e i18n aplicado (Art. 1).

---

## Aprendizajes

> Se llena DURANTE la implementacion. No borrar.

### Gotchas
- `ClienteRigctld` convierte DTR y RTS en la orden generica `T`: elegir esos metodos con Hamlib no activa la linea.
- El valor por defecto `RtsEnable = true` del respaldo puede disparar el PTT al abrir con algunos adaptadores.
- No hay hoy ninguna dependencia de HID ni de GPIO.

### Anti-Patrones Descubiertos
- `MetodoPtt` como texto libre sin validacion.

### Soluciones Utiles
- (pendiente)
