# PRP: Control de radio universal (motor Hamlib) y control remoto por perfiles

**Fecha:** 2026-11-23
**Autor:** Claude (con Felipe Costales)
**Estado:** Aprobado (v2: corregido tras `/project:analizar` del 2026-11-23)
**Veredicto:** go
**Proyecto:** RadioAficionado

---

# PARTE A — QUE (sin tecnologia)

## Objetivo

Que cualquier radioaficionado pueda conectar su radio (de una lista de al menos 300 modelos, como en WSJT-X) y controlarla con la misma calidad desde la app de casa, desde la web y desde el movil, sin tocar herramientas externas ni editar archivos.

## Por Que

| Problema | Solucion |
|----------|----------|
| Solo 41 modelos soportados; faltan radios muy comunes (FT-817/857/897, Xiegu G90/X6100, K3S, QRPLabs, FlexRadio, Icom/Yaesu antiguos) | Catalogo de al menos 300 modelos, agrupado por fabricante, que se obtiene del motor de control y no se escribe a mano |
| Cada modelo nuevo exige programar y publicar una version | El catalogo crece al actualizar el motor, sin cambiar el programa |
| El usuario debe lanzar a mano una herramienta externa y pasarle parametros | La app arranca, vigila y reinicia el motor sola |
| La configuracion del radio esta duplicada en dos apps que pueden pelear por el mismo puerto | Una unica app de casa es la duena del hardware; el resto son clientes |
| Faltan ajustes de WSJT-X (control de flujo, lineas DTR/RTS por separado, PTT con puerto propio, split simulado, botones de prueba) | Pantalla de configuracion equivalente, con prueba de CAT y de PTT |
| No se puede cambiar de radio sin reconfigurar todo | Perfiles de radio guardados; se activa uno cada vez |
| El movil no puede controlar el radio | Panel de radio en el movil, que opera el radio de casa a traves de la web |
| Configurar el radio exige estar delante del PC | Se pueden crear, editar y probar perfiles desde la web, con las salvaguardas de seguridad indicadas |

## Criterios de Exito

- [ ] El catalogo muestra al menos 300 modelos, con fabricante y nombre. Cada uno de los 41 modelos que hoy se soportan tiene un equivalente en el catalogo o sigue disponible mediante el respaldo de control directo.
- [ ] Un usuario sin conocimientos tecnicos conecta su radio en menos de 2 minutos: elige fabricante, modelo y puerto, y pulsa "Probar". *(Prueba de usuario manual, no automatica.)*
- [ ] Tras conectar, el cambio de frecuencia se refleja en la radio en menos de 500 ms (percentil 95) desde la app de casa.
- [ ] Desde la web o el movil, un cambio de frecuencia o modo se refleja en menos de 500 ms (percentil 95) y el PTT en menos de 200 ms (percentil 95), con conexion estable.
- [ ] Si el motor de control se cae, la app lo detecta y se recupera sin intervencion del usuario en menos de 10 s; si falla repetidamente, deja de insistir y avisa.
- [ ] Cero usos simultaneos del mismo puerto serie por dos aplicaciones de RadioAficionado.
- [ ] El 100 % de los parametros invalidos en una configuracion remota se rechaza sin llegar al hardware y queda registrado.

**Criterios como escenario:**

- [ ] **CUANDO** el usuario elige un modelo del catalogo y un puerto valido y pulsa "Probar CAT" **ENTONCES** la app muestra en menos de 5 s si leyo la frecuencia correctamente, o el motivo del fallo.
- [ ] **CUANDO** el usuario pulsa "Probar PTT" **ENTONCES** la radio transmite brevemente (maximo 2 s) y el PTT queda liberado siempre, aunque la prueba falle.
- [ ] **CUANDO** se pierde la conexion con quien opera el PTT (web, movil o red) mientras se transmite **ENTONCES** el PTT se libera en menos de 2 s.
- [ ] **CUANDO** el usuario activa un perfil distinto con el radio conectado **ENTONCES** la conexion anterior se cierra completamente antes de abrir la nueva y el puerto queda libre.
- [ ] **CUANDO** un usuario intenta operar o configurar el radio de otro usuario **ENTONCES** el sistema lo rechaza y lo registra.
- [ ] **CUANDO** el motor de control falla 5 veces seguidas en 60 s **ENTONCES** el sistema deja de reiniciarlo, muestra "motor no disponible" y ofrece el respaldo de control directo.
- [ ] **CUANDO** otro equipo de la red intenta conectarse al motor de control **ENTONCES** la conexion se rechaza.

## Restricciones

- Cada usuario solo controla su propio radio y solo ve sus propios perfiles. Unica excepcion prevista: los miembros que el propietario invite explicitamente con `prp-estacion-compartida-roles`, cuyas ordenes pasan siempre por la estacion de casa; sin ese PRP aplicado, la regla es absoluta.
- El PTT tiene un limite maximo de transmision continuo de 180 s que hace cumplir la app de casa (no la web). Hoy el limite de la web no llega a activarse nunca (verificado), asi que este PRP lo implanta de verdad.
- Debe funcionar en Windows como plataforma principal; Linux y macOS son secundarias.
- El movil solo opera de forma remota (no controla un radio conectado a si mismo).
- Cumplir las licencias del motor de control de terceros: aviso visible dentro de la app y acceso a su codigo fuente.
- No se elimina funcionalidad existente sin aprobacion explicita (Art. 5).
- La aprobacion de perfiles remotos solo puede darse en el PC de casa.

## Dependencias

- El control remoto actual (ADR-005): conexion de la app de casa con la web, claves API y aislamiento por usuario.
- Un motor de control de radio de terceros con su propia licencia, de repositorio oficial.
- La web publica en produccion (ham.felcos.es) para el acceso remoto.

---

## Comportamiento Esperado

### Flujo Principal

1. El usuario abre la configuracion del radio y ve fabricantes y modelos del catalogo, con aviso en los modelos que no estan marcados como estables.
2. Elige modelo y puerto; la app propone valores razonables (velocidad, control de flujo, metodo de PTT) derivados de las capacidades del modelo, y el usuario los ajusta si hace falta.
3. Pulsa "Probar CAT" y "Probar PTT"; ve el resultado.
4. Guarda el perfil con un nombre (por ejemplo "HF - FT-891").
5. Activa el perfil; la app conecta y muestra frecuencia, modo, potencia, SWR y ALC.
6. Desde la web o el movil (sesion iniciada), el usuario ve el mismo estado, cambia de perfil, ajusta frecuencia, modo y PTT. Si crea o edita un perfil, queda pendiente hasta aprobarlo en el PC de casa.

### Casos Limite

- Si el puerto esta ocupado por otro programa: se informa de que esta ocupado y no se reintenta en bucle.
- Si el radio se apaga o se desenchufa: el estado pasa a "desconectado" y se reintenta con espera creciente y con un tope.
- Si la app de casa no esta conectada a la web: la web y el movil muestran "radio no disponible" y no aceptan comandos.
- Si se activa un perfil mientras se transmite: se libera el PTT antes de cambiar.
- Si el catalogo no se puede obtener: se usa la ultima copia valida; si no hay ninguna, la app lo indica y ofrece los 41 modelos actuales.
- Si hay dos clientes remotos del mismo usuario: ambos ven el mismo estado; solo uno puede mantener el PTT a la vez.
- Si un perfil nuevo o editado llega desde la web o el movil: queda pendiente hasta que el usuario lo apruebe en el PC de casa. Una vez aprobado, activarlo de forma remota es directo. Si se vuelve a editar, vuelve a quedar pendiente.
- Si nadie esta delante del PC de casa: los perfiles pendientes siguen pendientes e inutilizables; no se aprueban solos ni desde fuera.
- Si el motor de terceros no esta disponible: se usa el control directo actual por puerto serie (41 modelos) como respaldo; no se anaden modelos nuevos a ese respaldo.
- Si se abre el cliente de escritorio y la app de casa no esta en marcha: se inicia automaticamente o se explica como iniciarla.

---

## Delta de Especificacion

> Spec viva `docs/specs/control-rig.md` no existe todavia: todo es AÑADIDO. La Fase 0 del Blueprint crea una linea base con el comportamiento actual antes de modificar nada; el archivo definitivo se completa al archivar (bucle Paso 5).

**Spec viva afectada:** `docs/specs/control-rig.md`

### AÑADIDO

#### Requisito: Catalogo de radios
El sistema DEBE ofrecer un catalogo de al menos 300 modelos de radio agrupados por fabricante. Cada uno de los 41 modelos soportados hoy DEBE tener un equivalente en el catalogo o seguir disponible mediante el respaldo de control directo.

- **CUANDO** el usuario abre la lista de modelos **ENTONCES** ve al menos 300 modelos agrupados por fabricante.
- **CUANDO** se actualiza el motor de control a una version con modelos nuevos **ENTONCES** los modelos nuevos aparecen sin cambiar el programa.
- **CUANDO** el catalogo no se puede obtener **ENTONCES** se usa la ultima copia valida o, si no existe, los 41 modelos actuales.
- **CUANDO** un modelo no esta marcado como estable **ENTONCES** la lista muestra un aviso junto a ese modelo.
- **CUANDO** uno de los 41 modelos actuales no tiene equivalente en el catalogo **ENTONCES** sigue disponible mediante el respaldo de control directo.

#### Requisito: Perfiles de radio
El sistema DEBE permitir guardar varios perfiles de radio por usuario, con un unico perfil activo a la vez.

- **CUANDO** el usuario guarda un perfil con nombre repetido **ENTONCES** el sistema lo rechaza indicando el conflicto.
- **CUANDO** el usuario activa otro perfil **ENTONCES** el perfil anterior se desconecta por completo y el nuevo se conecta.
- **CUANDO** el usuario elimina el perfil activo **ENTONCES** el radio se desconecta antes de borrarlo.
- **CUANDO** el usuario elimina un perfil o activa uno con el radio transmitiendo **ENTONCES** la app pide confirmacion antes de actuar.

#### Requisito: Migracion de la configuracion previa
El sistema DEBE convertir la configuracion de radio existente en un primer perfil, sin que el usuario pierda su ajuste actual.

- **CUANDO** existe una configuracion de radio anterior y no hay perfiles **ENTONCES** se crea un perfil con esos valores y queda activable.
- **CUANDO** existen configuraciones previas en dos sitios distintos con valores diferentes **ENTONCES** se crean dos perfiles con nombres distintos y ninguno se activa solo.

#### Requisito: Conexion gestionada del radio
El sistema DEBE arrancar, vigilar y recuperar por si mismo el motor de control del radio, sin pasos manuales, y dejar de insistir si falla repetidamente.

- **CUANDO** el usuario activa un perfil **ENTONCES** el radio queda conectado en menos de 5 s o se muestra el motivo del fallo.
- **CUANDO** el motor de control se detiene inesperadamente **ENTONCES** la app lo reinicia y reconecta en menos de 10 s.
- **CUANDO** el motor falla 5 veces seguidas en 60 s **ENTONCES** se deja de reiniciar, se muestra "motor no disponible" y se ofrece el respaldo de control directo.
- **CUANDO** se cierra la app **ENTONCES** no queda ningun proceso del motor ni ningun puerto ocupado.

#### Requisito: Acceso solo local al motor
El sistema DEBE aceptar conexiones al motor de control unicamente desde la propia maquina.

- **CUANDO** otro equipo de la red intenta conectarse al motor **ENTONCES** la conexion se rechaza.

#### Requisito: Ajustes de comunicacion completos
El sistema DEBE permitir configurar velocidad, bits de datos, paridad, bits de parada, control de flujo y el estado de las lineas DTR y RTS por separado.

- **CUANDO** el usuario elige un modelo **ENTONCES** los ajustes se rellenan con valores derivados de las capacidades de ese modelo.
- **CUANDO** el usuario cambia un ajuste **ENTONCES** se aplica al siguiente intento de conexion.

#### Requisito: PTT configurable
El sistema DEBE permitir elegir el metodo de PTT (orden al radio, linea DTR, linea RTS o VOX) y un puerto de PTT distinto al de control.

- **CUANDO** el PTT usa un puerto distinto al de control **ENTONCES** el sistema usa ambos puertos a la vez sin conflicto.
- **CUANDO** se supera 180 s de transmision continua **ENTONCES** el PTT se libera automaticamente, aunque la web o el movil se hayan desconectado.

#### Requisito: Un solo cliente mantiene el PTT
El sistema DEBE permitir que solo un cliente a la vez mantenga el PTT.

- **CUANDO** dos clientes del mismo usuario piden PTT a la vez **ENTONCES** solo el primero lo obtiene y el segundo recibe un rechazo explicado.
- **CUANDO** el cliente que mantiene el PTT se desconecta **ENTONCES** el PTT se libera y el otro cliente puede pedirlo.

#### Requisito: Modo split
El sistema DEBE ofrecer tres opciones de split: ninguno, gestionado por la radio o simulado por el programa.

- **CUANDO** el usuario elige split simulado **ENTONCES** la radio transmite en la frecuencia desplazada sin usar el split interno de la radio.

#### Requisito: Pruebas de CAT y PTT
El sistema DEBE ofrecer botones de prueba de CAT y de PTT con resultado visible.

- **CUANDO** el usuario pulsa "Probar CAT" **ENTONCES** se lee la frecuencia y se muestra exito o el motivo del fallo en menos de 5 s.
- **CUANDO** falla la prueba de PTT **ENTONCES** el PTT se libera igualmente.

#### Requisito: Una sola app duena del hardware
El sistema DEBE tener una unica app de casa que controle el radio; las demas pantallas actuan como clientes.

- **CUANDO** hay dos pantallas locales abiertas **ENTONCES** ambas ven el mismo estado y solo una conexion al radio existe.
- **CUANDO** una segunda aplicacion intenta abrir el mismo puerto **ENTONCES** el sistema lo detecta y no lo abre.
- **CUANDO** se abre el cliente de escritorio y la app de casa no esta en marcha **ENTONCES** se inicia automaticamente o se explica como iniciarla.

#### Requisito: Control remoto por perfiles
El sistema DEBE permitir, desde la web y el movil, listar el catalogo y los perfiles, crear, editar y eliminar perfiles, activar uno y probarlo.

- **CUANDO** el usuario crea un perfil desde la web con parametros validos **ENTONCES** el perfil aparece en la app de casa en menos de 2 s.
- **CUANDO** la app de casa no esta conectada **ENTONCES** la web y el movil muestran "radio no disponible" y no aceptan comandos.

#### Requisito: Seguridad de la configuracion remota
El sistema DEBE validar y registrar toda configuracion que llegue por la web o el movil, y aislarla por usuario. El registro NO DEBE contener claves ni credenciales.

- **CUANDO** llega una configuracion con modelo, puerto, velocidad u otro valor invalido **ENTONCES** se rechaza sin llegar al hardware y se registra con usuario y hora.
- **CUANDO** llega un comando de un usuario distinto al propietario de la app de casa **ENTONCES** se rechaza y se registra.
- **CUANDO** un usuario envia mas de 20 comandos por segundo **ENTONCES** se limita y se registra.

#### Requisito: Aprobacion local de perfiles remotos
El sistema DEBE exigir aprobacion en el PC de casa para todo perfil creado o editado desde la web o el movil antes de poder activarlo, y esa aprobacion NO DEBE poder darse desde la web ni desde el movil.

- **CUANDO** se crea o edita un perfil desde la web o el movil **ENTONCES** queda en estado pendiente y no se puede activar hasta que se apruebe en el PC de casa.
- **CUANDO** el usuario aprueba el perfil en el PC de casa **ENTONCES** se puede activar desde cualquier cliente remoto sin nueva confirmacion.
- **CUANDO** un perfil aprobado se edita desde la web **ENTONCES** vuelve a estado pendiente.
- **CUANDO** un cliente remoto intenta aprobar un perfil **ENTONCES** se rechaza y se registra.

#### Requisito: Respaldo de control directo
El sistema DEBE mantener el control directo actual por puerto serie como respaldo cuando el motor de terceros no este disponible.

- **CUANDO** el motor de terceros no arranca **ENTONCES** el sistema ofrece el control directo con los 41 modelos actuales.
- **CUANDO** se usa el respaldo **ENTONCES** la pantalla indica que se trabaja en modo respaldo.

#### Requisito: Panel de radio en el movil
El sistema DEBE ofrecer en el movil un panel de radio equivalente al de la web para el control remoto (este requisito lo construye el PRP `prp-movil-control-remoto`; aqui solo queda como contrato).

- **CUANDO** el usuario inicia sesion en el movil **ENTONCES** ve el estado del radio de casa y puede cambiar frecuencia, modo y PTT.
- **CUANDO** el movil pierde conexion mientras se transmite **ENTONCES** el PTT se libera en menos de 2 s.

#### Requisito: Deteccion de puertos y exportacion de perfiles
El sistema DEBE listar los puertos disponibles con el fabricante y modelo del dispositivo USB cuando se conozcan, y DEBE permitir exportar e importar perfiles como archivo.

- **CUANDO** el usuario abre la lista de puertos **ENTONCES** ve cada puerto con el nombre del dispositivo cuando el sistema lo conoce.
- **CUANDO** el usuario exporta sus perfiles y los importa en otro equipo **ENTONCES** los perfiles aparecen como pendientes de aprobacion en el PC de casa y sin credenciales ni rutas locales.

#### Requisito: Diagnostico de CAT en vivo
El sistema DEBE ofrecer una vista con los comandos y respuestas del radio en tiempo real, copiable, sin datos sensibles.

- **CUANDO** el usuario abre el diagnostico con el radio conectado **ENTONCES** ve los intercambios recientes con su hora y puede copiarlos.

#### Requisito: Compartir el radio con otras aplicaciones locales
El sistema DEBE permitir que otras aplicaciones de la misma maquina usen el radio a traves del control gestionado, sin abrir el puerto serie por su cuenta.

- **CUANDO** el usuario activa "compartir radio" y otra aplicacion local se conecta **ENTONCES** puede leer la frecuencia y el modo sin que el puerto serie se abra dos veces.
- **CUANDO** otro equipo de la red intenta usar el radio compartido **ENTONCES** se rechaza.
- **CUANDO** una aplicacion local pide PTT a traves del radio compartido **ENTONCES** la orden pasa por el mismo arbitraje de PTT y por el mismo limite de 180 s que las ordenes de la web.
- **CUANDO** una aplicacion local envia una orden que cambia la configuracion del radio (no frecuencia, modo ni PTT) **ENTONCES** se rechaza.

#### Requisito: Desplazamiento de transverter
El sistema DEBE permitir indicar un desplazamiento de frecuencia por perfil para trabajar con transverters.

- **CUANDO** un perfil tiene un desplazamiento **ENTONCES** la frecuencia mostrada al usuario es la de la banda de operacion y la enviada al radio es la de FI.

#### Requisito: Aviso de licencias de terceros
El sistema DEBE mostrar dentro de la app los avisos de licencia del motor de control de terceros y como obtener su codigo fuente.

- **CUANDO** el usuario abre "Acerca de" **ENTONCES** ve los avisos de licencia y el enlace al codigo fuente.

---

# PARTE B — COMO (tecnico)

## Contexto Tecnico

### Decisiones tomadas en el clarify

| Decision | Eleccion |
|---|---|
| Duena del hardware | `RadioAficionado.Servicio` unico; Escritorio y Lanzador pasan a clientes |
| Movil | Solo remoto via Web (Hamlib no es viable en Android: solo funciona con root) |
| Radios por usuario | Varios perfiles, uno activo a la vez (un solo `rigctld`) |
| Configuracion remota | Si, desde la Web, con validacion estricta, auditoria y aprobacion local la primera vez (y tras cada edicion) |
| CAT nativo actual | Se mantiene como respaldo, sin modelos nuevos |

### Repos oficiales y licencias

- Motor: [Hamlib/Hamlib](https://github.com/Hamlib/Hamlib) (repo oficial). Version a fijar: una 4.6.x estable (WSJT-X trae 4.6.1). Se decide en ADR-009.
- Licencia: libreria LGPL-2.1, utilidades (`rigctld`) GPL-2.0. Se lanza como **proceso aparte** y se habla por TCP (ya es lo que hace `ClienteRigctld`), sin enlazar. Hay que incluir el texto de licencia y la oferta de codigo fuente en el instalador y en "Acerca de".
- No hay wrapper .NET oficial ni se necesita: se mantiene el protocolo TCP de `rigctld`.
- El listado `rigctl -l` es texto plano sin JSON: se parsea con un parser propio y tests con una captura real (fixture) de la version fijada.
- Windows: binarios oficiales de Hamlib (release oficial del repo, nunca snapshots ni builds de terceros) empaquetados con el Servicio. Se fija version y huella SHA-256, y el build la verifica (Art. 22). Linux y macOS: Hamlib no publica binarios oficiales; se detecta `rigctld` en el PATH (paquete de la distro o Homebrew) y se guia al usuario.

### Hechos verificados contra Hamlib 4.6.1 (copia de WSJT-X)

- **`rigctld -T` escucha en cualquier interfaz por defecto** y `rigctld` no tiene autenticacion: el gestor DEBE pasar siempre `-T 127.0.0.1` y un test debe comprobar que no escucha fuera de loopback.
- **Equivalencias de los 41 modelos actuales:** no existen en 4.6.1 `IC-7400` ni `TH-D75`. `FT-1200`, `FT-3000` y `FT-5000` no aparecen con esos nombres (existen `FTDX-3000` y `FTDX-5000`). Hay modelos que cambian de nombre: `TS-890` → `TS-890S`, `TS-590` → `TS-590S`/`TS-590SG`, `TS-990` → `TS-990S`, `TS-570` → `TS-570D`/`TS-570S`, `IC-7851` → `IC-7850/7851`, `IC-756PRO3` → `IC-756PROIII`. Se crea una tabla de equivalencias `ModeloRadio` → id de Hamlib, con test que la valida contra la captura; los modelos sin equivalente quedan en el respaldo nativo.
- **Valores por defecto por modelo:** `rigctl -m N -u` da rangos y no un valor (ej. FT-891: `4800..38400 baud, 8N2, ctrl=CTS/RTS`; ojo: 2 bits de parada, el CAT nativo actual usa 1). Regla propuesta, a fijar en ADR-009: baudios = el mayor del rango anunciado; bits de datos, paridad, bits de parada y control de flujo = los del volcado de capacidades; metodo de PTT = el que anuncie el modelo. No se cura a mano un fichero de 305 modelos; solo excepciones documentadas.
- Existe el modelo `Dummy` (id 1, estable) que permite probar el gestor y el relay sin radio.

### Arquitectura Afectada

- **Capa Dominio:** `PerfilRadio` (entidad/registro: nombre, fabricante, id de modelo, puerto, serie, flujo, DTR/RTS, metodo PTT, puerto PTT, split, polling, estado `Pendiente`/`Aprobado`), `ModeloCatalogo` (id, fabricante, nombre, estado de estabilidad), interfaces `ICatalogoRadios`, `IGestorMotorRig`, `IRepositorioPerfilesRadio` e `ICoordinadorPtt` (arbitro y vigilante de PTT: un unico titular, limite de 180 s, liberacion al perder al titular; la interfaz vive en Dominio y su implementacion en Servicio, Fase 4). Sin dependencias nuevas.
- **Capa Aplicacion:** casos de uso para activar perfil, probar CAT/PTT, listar catalogo, validar perfil (`ValidadorPerfilRadio`: lista blanca de baudios, modelos del catalogo, puertos enumerados en la maquina), migrar la configuracion previa y arbitrar el PTT.
- **Capa Infraestructura / Nativo.Rig:** `GestorProcesoRigctld` (arranque con `ProcessStartInfo.ArgumentList`, nunca con shell, `-T 127.0.0.1`, puerto libre, supervision con circuit breaker, parada limpia), `ParserCatalogoHamlib`, `ClienteRigctld` ampliado (split, set_conf, niveles). `ClienteCatSerial` se mantiene sin cambios como respaldo (fabrica de protocolos incluida).
- **Servicio:** `HubRig` y `ServicioEstadoOperacion` usan perfiles en lugar de `ConfiguracionConexionDto`; `ClienteRelaySignalR` atiende los comandos nuevos; **arbitro y vigilante de PTT propio, implementado como `ICoordinadorPtt`, con limite de 180 s** (hoy ese limite vive en `Web/Servicios/ControladorTimeoutPtt`, que esta registrado en DI en `Web/Program.cs` pero nunca se alimenta, y no puede liberar el PTT si el tunel cae); todo PTT (Escritorio, relay y proxy del radio compartido) entra por `ICoordinadorPtt`. El PRP `prp-ptt-gpio-cm108` lo EXTIENDE con proveedores CM108/GPIO y con DTR/RTS reales (hoy `ClienteRigctld.CambiarPttDtrAsync` y `CambiarPttRtsAsync` solo envian la orden `T`: verificado); el PRP `prp-estacion-compartida-roles` lo extiende a varios usuarios (un titular de turno por estacion); **la aprobacion de perfiles es una ruta solo local** (no un `TipoComandoRig`), protegida con el token de sesion local del middleware de credenciales de `prp-plataforma-accesibilidad` (permiso `control`; un unico mecanismo para todo el Servicio), porque `HubRig` local no tiene autenticacion.
- **Web:** `HubRelayRig`, `HubTunelServicio`, `ControlRemotoController`, `controlRemoto.js` y la vista de gestion de perfiles. Todo endpoint nuevo con `[Authorize]` y proteccion CSRF. `ControladorTimeoutPtt` se conserva como segunda barrera y se CONECTA de verdad: `HubRelayRig` llama a `RegistrarPttActivo` y `RegistrarPttInactivo` al reenviar las ordenes de PTT (hoy no hay ninguna llamada; verificado por Grep).
- **Escritorio:** `PanelRigViewModel` (1028 lineas) deja de usar `ClienteCatSerial`/`ClienteRigctld` directos. `PanelDxClusterViewModel` y `IServicioOperacionDigital` tambien consumen `IControlRig`: se crea `ClienteRigServicio : IControlRig` que habla con el Servicio por SignalR y se registra en DI del Escritorio. El Escritorio inicia o localiza el Servicio (patron del Lanzador). El audio y la decodificacion siguen locales al Escritorio.
- **Mobile:** panel de radio remoto nuevo; cliente SignalR nuevo; autenticacion con la Web por token (ver Delta de arquitectura).
- **Compartido:** nuevos contratos y `TipoComandoRig`; consolidar DTOs (cierra la deuda de ADR-007).

### Modelo de Datos

Sin cambios en base de datos. Los perfiles se guardan en JSON local del Servicio (`perfiles-radio.json`), igual que `ConfiguracionRemoto`. Es la opcion mas simple (Art. 20), evita tocar `SCHEMA.md` y la configuracion EF compartida entre SQLite y Postgres (ADR-008). El aislamiento por usuario lo da la propia instalacion de casa (un Servicio por usuario).

### Integraciones

- `rigctld` (proceso hijo, TCP solo en 127.0.0.1, puerto dinamico).
- **Radio compartido (correccion del analisis):** las aplicaciones locales NO se conectan al `rigctld` real. Se conectan a un **proxy local del protocolo rigctl** propio del Servicio (solo loopback) que reenvia un conjunto permitido de ordenes (leer frecuencia/modo/PTT, fijar frecuencia/modo) y manda toda orden de PTT al arbitro de PTT y al vigilante de 180 s. Sin ese proxy, el limite de PTT se podria saltar.
- `rigctl -l` y `rigctl -m N -u` para generar el catalogo y los valores por defecto; se cachean en disco con la version del motor.
- Relay existente: Web (WSS) <-> Servicio, autenticado por clave API; navegador por sesion de Identity y movil por token.

### Contrato de Errores

| Escenario | Codigo HTTP | Mensaje / cuerpo |
|-----------|-------------|------------------|
| Perfil o parametro invalido (modelo fuera del catalogo, puerto no existente, baudios no permitidos) | 400 | Campo y motivo; no llega al hardware |
| No autenticado / usuario distinto al propietario / intento remoto de aprobar | 401 / 403 | "No autorizado"; se registra |
| Perfil o modelo no encontrado | 404 | "Perfil no encontrado" |
| Nombre de perfil duplicado / puerto ocupado / PTT en manos de otro cliente | 409 | Motivo concreto |
| Radio no disponible (app de casa desconectada o motor no disponible) | 503 | "Radio no disponible" |
| Limite de comandos superado | 429 | "Demasiados comandos" |
| Error interno | 500 | Mensaje generico, detalle en log con CorrelationId |

Los comandos del relay devuelven `RespuestaRemotoRig` con el mismo contenido de error.

### Delta de arquitectura

**Arquitectura vigente afectada:** `ARQUITECTURA.md` (no existe: se crea al archivar con la arquitectura vigente mas este delta; hoy la arquitectura esta en ADR-001 a ADR-008).

- **AÑADIDO:** `GestorProcesoRigctld` (con circuit breaker) y `ParserCatalogoHamlib` en `Nativo.Rig`; entidad `PerfilRadio` y `ICatalogoRadios` en Dominio; contratos remotos nuevos; proceso hijo `rigctld` (GPL, aislado, solo loopback); `ClienteRigServicio` en Escritorio; `ICoordinadorPtt` (interfaz en Dominio, arbitro y vigilante de PTT en el Servicio); ruta local de aprobacion con token de sesion; (el esquema de autenticacion por token de la Web y el cliente SignalR de Mobile los aporta `prp-movil-control-remoto`, que es su dueno); ADR-009 (Hamlib como motor, licencia y regla de valores por defecto) y ADR-010 (Servicio unico duena del hardware).
- **MODIFICADO:** Escritorio: de dueno directo del hardware a cliente del Servicio por SignalR. Servicio: pasa de `ConfiguracionConexionDto` a `PerfilRadio`. `RegistroServiciosConectados`: sin cambio de forma (un usuario, un Servicio) y con perfiles dentro del Servicio. El limite de 180 s de PTT: de la Web al Servicio (la Web conserva `ControladorTimeoutPtt` como segunda barrera, hoy inactiva, y se conecta en la Fase 4). ADR-005: se actualiza su estado de "Propuesto" a vigente.
- **ELIMINADO:** nada. El control directo por puerto serie se mantiene como respaldo (decision confirmada).

Comprobacion de invariantes: `Nativo.Rig` ya depende de Dominio y Compartido (no de capas superiores); el gestor de proceso encaja ahi. Escritorio deja de referenciar `Nativo.Rig` para el control (sigue usando Dsp, Audio y ModosDigitales), lo que refuerza la separacion (ADR-006). La Web no accede a hardware (ADR-007) y se mantiene: solo reenvia comandos validados, y no puede aprobar perfiles. No se detecta violacion; el cambio de autenticacion de la Web para el movil es un cambio de seguridad y se revisa con `/project:seguridad` al terminar la Fase 7.

---

## Blueprint (Fases)

### Fase 0: Linea base
**Objetivo:** Proteger el comportamiento actual antes de tocarlo (Art. 5 y 7).
**Entregable:** `docs/specs/control-rig.md` con el comportamiento vigente (conexion CAT/rigctld, `HubRig`, PTT, relay) y tests de caracterizacion que pasan antes de cualquier cambio. Resolver o descartar con un test el posible fallo de autodeteccion de `ClienteCatSerial` (log de 2026-04-11).

### Fase 1: Catalogo y gestor del motor
**Objetivo:** Obtener el catalogo de radios y gestionar el proceso `rigctld`.
**Entregable:** `ParserCatalogoHamlib` con tests sobre captura real; tabla de equivalencias de los 41 modelos con su test; `GestorProcesoRigctld` con `-T 127.0.0.1`, arranque, supervision con circuit breaker (5 fallos en 60 s) y backoff con tope, parada limpia; probado con el modelo `Dummy`.
**Depende de:** Fase 0

### Fase 2: Perfiles, Servicio unico y respaldo
**Objetivo:** Sustituir la configuracion duplicada por perfiles, dejar al Servicio como unico dueno del hardware y mantener el respaldo.
**Entregable:** `PerfilRadio` con persistencia JSON y validacion; `ServicioEstadoOperacion` y `HubRig` usan perfiles; migracion de la configuracion existente (Escritorio y Servicio) a perfiles; seleccion automatica del respaldo nativo cuando el motor no esta disponible, con aviso en pantalla; proteccion contra doble apertura del puerto.
**Depende de:** Fase 1

### Fase 3: Paridad con WSJT-X
**Objetivo:** Ajustes completos de comunicacion, PTT y split.
**Entregable:** (incluye ampliaciones: enumeracion de puertos con nombre de dispositivo, exportar/importar perfiles, desplazamiento de transverter y diagnostico de CAT en vivo; el radio compartido con otras aplicaciones locales pasa a la Fase 4 porque su proxy necesita el arbitro de PTT) valores por defecto derivados de `-u`, control de flujo, DTR/RTS separados, PTT con puerto propio, split ninguno/radio/simulado (el simulado lo implementa la app: cambia frecuencia antes del PTT y la restaura), pruebas de CAT y PTT. Hasta la Fase 4 el PTT conserva el comportamiento actual (sin arbitro; la prueba de PTT dura como maximo 2 s y libera siempre).
**Depende de:** Fase 2

### Fase 4: Relay y seguridad remota
**Objetivo:** Gestionar perfiles de forma remota con seguridad.
**Entregable:** comandos nuevos en el relay; validacion con lista blanca; auditoria sin credenciales; limites de frecuencia; `ICoordinadorPtt` (interfaz en Dominio, implementacion en Servicio) como arbitro y vigilante de PTT con limite de 180 s y liberacion al perder la conexion de quien lo mantiene; arbitraje de PTT entre clientes; conexion de `ControladorTimeoutPtt` de la Web como segunda barrera (con test de que recibe las llamadas); proxy local del protocolo rigctl para compartir el radio con otras aplicaciones locales (solo loopback, PTT por `ICoordinadorPtt`); ruta local de aprobacion con token de sesion; tests de aislamiento entre usuarios, de intento remoto de aprobar y de que el proxy no permite saltar el limite de 180 s.
**Depende de:** Fase 2

### Fase 5: Interfaces Web y local
**Objetivo:** Pantalla de configuracion de radio estilo WSJT-X.
**Entregable:** selector de fabricante y modelo con aviso de estabilidad, ajustes, botones de prueba y gestion de perfiles en la Web y en la pantalla local del Servicio, incluida la pantalla de aprobacion local; textos de ayuda, validacion inmediata y confirmacion antes de acciones destructivas (Art. 12); i18n (Art. 1).
**Depende de:** Fases 3 y 4

### Fase 6: Escritorio como cliente
**Objetivo:** Eliminar la duplicacion de control de hardware.
**Entregable:** `ClienteRigServicio : IControlRig` registrado en DI; `PanelRigViewModel`, `PanelDxClusterViewModel` e `IServicioOperacionDigital` funcionando contra el Servicio; inicio o localizacion automatica del Servicio; Escritorio sin control directo del hardware.
**Depende de:** Fase 5

### Fase 7: Movil
**Objetivo:** Panel de radio remoto en Android e iOS.
**Entregable:** EXTRAIDA al PRP `prp-movil-control-remoto` (autenticacion por token contra la Web, cliente SignalR, panel de control remoto con estado, frecuencia, modo, PTT y cambio de perfil). Este PRP solo garantiza que el relay y el coordinador de PTT (Fase 4) esten listos para ese cliente.
**Depende de:** Fase 4

### Fase 8: Empaquetado, licencias y cierre
**Objetivo:** Distribuir el motor cumpliendo licencias y documentar.
**Entregable:** (verificar que la distribucion oficial de Hamlib incluye `rotctld.exe`, porque lo usa `prp-satelites-doppler-rotor`: la copia de WSJT-X solo trae `rigctld-wsjtx.exe`) binarios oficiales de Hamlib incluidos en el publish de Windows con version y SHA-256 verificados en el build, avisos de licencia y oferta de codigo fuente, guia para Linux y macOS, ADR-009 y ADR-010, ESTRUCTURA.md, CHANGELOG.md, `ARQUITECTURA.md` y `docs/specs/control-rig.md`.
**Depende de:** Fases 5, 6 y 7

---

## Pre-Mortem

1. **Riesgo tecnico (seguridad):** una cuenta web comprometida envia una configuracion maliciosa (puerto o parametros manipulados) y consigue ejecutar un proceso o escribir en un dispositivo arbitrario del PC de casa; o alguien de la red local toma el PTT directamente por el motor.
2. **Riesgo funcional:** el catalogo muestra modelos que existen pero estan en estado "Beta" o "Untested", y el usuario culpa a la app cuando falla; o los valores derivados no son correctos para un modelo concreto.
3. **Riesgo operativo:** el PTT queda transmitiendo por un corte de red, un cierre del navegador o un fallo del motor; o el `rigctld` queda huerfano tras un cierre brusco y mantiene el puerto ocupado; o el motor cae en bucle de reinicios; o la actualizacion del motor cambia el formato de `rigctl -l`.

**Mitigaciones:**
- Riesgo 1: nunca se pasa texto del cliente a una linea de comandos; `ProcessStartInfo.ArgumentList`, modelo solo si esta en el catalogo, puerto solo si esta entre los enumerados en la maquina, baudios y demas parametros con lista blanca, ejecutable fijo, rate limit y auditoria con usuario y hora (sin claves ni IP). `-T 127.0.0.1` obligatorio y verificado por test. Todo perfil creado o editado remotamente queda pendiente hasta aprobarlo en el PC de casa mediante una ruta que el relay no puede invocar. Tests de seguridad con entradas maliciosas (inyeccion, rutas, valores fuera de rango).
- Riesgo 2: mostrar el estado de estabilidad de cada modelo y avisar si no es "Stable"; los valores por defecto se derivan de las capacidades del modelo y se verifican con el modelo `Dummy`; las excepciones se documentan.
- Riesgo 3: la liberacion del PTT se hace en el Servicio (no en el cliente ni en la Web) con temporizador de 180 s y deteccion de desconexion del que lo mantiene; el gestor vigila el proceso con un objeto de trabajo de Windows (el hijo muere con el padre), limpia procesos huerfanos al arrancar y corta el bucle de reinicios con un circuit breaker (Art. 19); version de Hamlib fijada y parser con test sobre captura real que falla si cambia el formato.

---

## Ampliaciones propuestas (3 rondas)

### Ronda 1 — Lo que falta
- Exportar e importar perfiles (incorporado).
- Enumerar puertos con nombre de dispositivo USB (incorporado).
- Vista de diagnostico de CAT en vivo, copiable (incorporado).
- Retardos de PTT configurables (antes y despues de transmitir) por perfil.
- Cambio automatico de perfil segun la banda (por ejemplo, VHF usa otro radio).

### Ronda 2 — Lo que se escapa a otros
- Compartir el radio con otras aplicaciones locales (WSJT-X, fldigi) por el control gestionado, sin pelear por el puerto (incorporado).
- Desplazamiento de transverter por perfil (incorporado).
- Transporte por red (radios con LAN, FlexRadio, TCI) ademas del puerto serie.
- Puente a puerto COM virtual para programas que solo entienden COM (proceso externo opcional).
- Calibracion de frecuencia del radio.

### Ronda 3 — Lo que nadie ha pensado
- Perfil de "estacion" que agrupe radio, rotor, amplificador, conmutador de antenas y dispositivo de audio.
- Historial de salud del equipo: SWR por banda, horas de transmision, reconexiones USB.
- Encendido y apagado remoto del PC de casa y del radio.
- Recuperacion automatica cuando se desenchufa y vuelve a enchufar un USB.
- Radio simulada para aprender y probar (coordinado con el PRP de modo demo).

**Se incorporan al alcance:** exportar/importar perfiles, puertos con nombre, diagnostico de CAT, compartir radio local y transverter. **Pasan a PRP futuro (mapa):** transporte por red y COM virtual (PRP de control de radio fase 2), perfil de estacion, historial de salud, encendido remoto, retardos de PTT y cambio automatico por banda (PRP de PTT y plataforma), radio simulada (PRP 19).

---

## Verificacion de Implementacion

- **Calidad de codigo:** compila sin errores ni warnings nuevos; sin `var`; null safety; metodos publicos con `/// <summary>`.
- **Funcionalidad:** cumple todos los Criterios de Exito de la Parte A; flujo principal y casos limite cubiertos.
- **Testing:** tests unitarios + integracion por categorias; todos pasan (`dotnet test`). El test flaky conocido `SfiAlto_BandaAlta_ProbabilidadAlta` no cuenta como regresion. Incluye: doble apertura del puerto, motor que cae repetidamente, escucha solo en loopback, aprobacion remota rechazada, arbitraje de PTT y migracion de configuracion.
- **Convergencia:** el bucle (Paso 4.5) cerro con 0 escenarios del delta sin cubrir y 0 tests rojos.
- **Spec y arquitectura vivas:** `docs/specs/control-rig.md` y `ARQUITECTURA.md` sincronizados en el Paso 5; `lint_specs.py` sin errores.
- **Integracion:** servicios registrados en DI en Servicio y Escritorio; sin migraciones de BD; `SCHEMA.md` sin cambios.
- **Seguridad:** `/project:seguridad` ejecutado tras las Fases 4 y 7.
- **Documentacion:** CHANGELOG.md, ESTRUCTURA.md, ADR-009 y ADR-010, avisos de licencia de terceros.
- **Consistencia de nombrado** entre capas (Art. 23) e i18n aplicado (Art. 1).

---

## Aprendizajes

> Se llena DURANTE la implementacion. No borrar.

### Gotchas
- `ClienteRigctld` ya existe y habla el protocolo TCP; se amplia, no se rehace.
- `rigctld` escucha en todas las interfaces por defecto y no autentica.
- Varios modelos actuales no existen en Hamlib 4.6.1 con el mismo nombre (ver "Hechos verificados").

### Anti-Patrones Descubiertos
- Configuracion del radio duplicada en `ConfiguracionConexionRig` (Escritorio) y `ConfiguracionConexionDto` (Servicio).
- Limite de PTT de 180 s en la Web que nunca se activa: `ControladorTimeoutPtt` esta en DI pero `RegistrarPttActivo` no se llama desde ningun sitio (verificado); y aunque se activara, la Web no puede liberar el PTT si el tunel cae.

### Soluciones Utiles
- Hamlib incluye un modelo "Dummy" que permite probar el gestor y el relay sin radio real.
