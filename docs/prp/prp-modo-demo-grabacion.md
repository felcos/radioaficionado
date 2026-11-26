# PRP: Modo demo con radio simulada y grabacion y reproduccion de sesiones

**Fecha:** 2026-11-23
**Autor:** Claude (con Felipe Costales)
**Estado:** Borrador (decisiones tomadas con las opciones recomendadas, Regla 1 del proyecto)
**Veredicto:** go
**Proyecto:** RadioAficionado

---

# PARTE A — QUE (sin tecnologia)

## Objetivo

Que cualquier persona pueda aprender, probar y hacer demostraciones de la aplicacion completa sin radio, sin antena y sin tarjeta de sonido (con una radio simulada, una banda llena de senales sinteticas y estaciones virtuales que contestan), con la garantia total de que nada de lo simulado llega al equipo real, al libro de contactos real ni a ningun servicio externo; y que pueda grabar sesiones completas de operacion (audio, decodificaciones, estado del radio y eventos), reproducirlas despues con control de tiempo y exportarlas en un formato propio, versionado y documentado.

## Por Que

| Problema | Solucion |
|----------|----------|
| Quien empieza no puede probar la aplicacion sin comprar y conectar una radio | Modo demo con radio simulada y banda sintetica |
| Las demostraciones en clubes, ferias y videos dependen de que haya propagacion y de que la radio funcione | Escenarios repetibles con los mismos resultados cada vez |
| Probar cambios y reproducir errores exige esperar a que ocurran de verdad | Grabar una sesion real y reproducirla tantas veces como haga falta |
| Un fallo del usuario no se puede analizar sin ver lo que paso | Sesion exportable y anonimizable para pedir ayuda |
| Mezclar pruebas con operacion real puede ensuciar el libro de contactos, enviar contactos falsos a servicios externos o activar el transmisor | Aislamiento total del modo demo con bloqueos que no se pueden saltar por error |
| Los decodificadores y el resto de la aplicacion no pueden probarse de forma repetible con material fijo | Sesiones grabadas como material de prueba de regresion |
| Aprender el primer contacto digital da miedo | Estaciones virtuales que contestan y un tutorial guiado del primer contacto |
| Nada de esto se puede mover entre equipos o versiones | Formato de sesion abierto, versionado y con migracion |

## Criterios de Exito

> Las cifras de esta lista son **OBJETIVOS declarados**, no medidas ya obtenidas: ninguna se ha medido todavia (la medida con el equipo de referencia se hace en las Fases 1, 4 y 5). Los de aislamiento (0 fugas) no son una meta de rendimiento sino una invariante que las pruebas automaticas hacen cumplir. Si un objetivo numerico no se alcanza, el hueco va a `DEUDA.md` con su causa.

- [ ] El modo demo arranca en menos de 10 s en un equipo sin radio, sin tarjeta de sonido y sin conexion a Internet.
- [ ] En modo demo hay 0 contactos guardados en el libro real, 0 envios a servicios externos y 0 activaciones del transmisor real (se comprueba con pruebas automaticas que fallan si una sola de estas cosas ocurre).
- [ ] Con la misma semilla y el mismo escenario, la secuencia de senales y mensajes es identica en el 100 % de las ejecuciones.
- [ ] Un escenario de banda concurrida produce al menos 20 mensajes por periodo en FT8, con la distribucion de relacion senal a ruido configurada, y el panel de decodificaciones los muestra con el mismo aspecto que con una radio real.
- [ ] Un contacto completo con una estacion virtual (llamada, informes y despedida) se completa en menos de 3 minutos sin intervencion mas alla de responder a la llamada.
- [ ] La grabacion de 1 hora de sesion no pierde ningun evento (el contador de eventos coincide con el de la sesion en vivo) y anade menos del 5 % de carga de proceso respecto a no grabar (se mide en el equipo de referencia).
- [ ] Una sesion de 1 hora con audio a 12 000 Hz, eventos y decodificaciones, sin la pista opcional de espectro, ocupa 100 MB o menos (el audio sin comprimir son unos 86 MB por hora; el espectro opcional tiene su propio limite configurable y no cuenta aqui).
- [ ] La reproduccion "tal cual" entrega el 100 % de los eventos grabados, en el mismo orden y con la misma separacion de tiempo con un error menor de 50 ms a velocidad normal.
- [ ] El 100 % de las sesiones de versiones anteriores del formato incluidas en las pruebas se abre con migracion; una sesion de una version mayor se rechaza con un mensaje que dice que version de la aplicacion hace falta.
- [ ] Una sesion exportada como anonimizada contiene 0 apariciones del indicativo y de la cuadricula propios en todas sus partes de texto (manifiesto, eventos, contactos, decodificaciones, notas, nombres de fichero y metadatos; comprobado por busqueda automatica). El audio no se puede anonimizar con esa garantia porque la propia senal digital lleva el indicativo codificado: por defecto la exportacion anonimizada no incluye audio, y incluirlo es una opcion explicita con aviso.
- [ ] En el 100 % de las pantallas, durante el modo demo y durante la reproduccion, hay un aviso permanente que indica "simulado" con texto e icono, no solo con color.
- [ ] Una sesion cortada por un cierre brusco o con el disco lleno se recupera o se reproduce hasta el ultimo evento valido, sin perder lo anterior.

**Criterios como escenario:**

- [ ] **CUANDO** el usuario elige un escenario y pulsa "Iniciar demo" **ENTONCES** la aplicacion funciona como con una radio real, con el aviso de simulacion visible y sin tocar hardware.
- [ ] **CUANDO** el usuario responde a una llamada de una estacion virtual **ENTONCES** la estacion virtual contesta siguiendo el protocolo del modo y el contacto puede completarse.
- [ ] **CUANDO** el usuario pulsa "Grabar" **ENTONCES** se guarda audio, decodificaciones, estado del radio y eventos con su hora hasta que pulse "Parar".
- [ ] **CUANDO** el usuario abre una sesion grabada y pulsa reproducir **ENTONCES** la aplicacion se comporta como en el momento de la grabacion, con control de velocidad, pausa y salto.
- [ ] **CUANDO** el usuario exporta una sesion **ENTONCES** obtiene un archivo unico que otra instalacion puede abrir, o los contactos y las decodificaciones en formatos que otros programas leen.
- [ ] **CUANDO** el usuario intenta conectar la radio real durante el modo demo **ENTONCES** la aplicacion pide salir primero del modo demo.

## Restricciones

- El modo demo y la reproduccion nunca activan el transmisor real ni ningun otro equipo real de la estacion (receptor SDR, rotor, PTT por GPIO o CM108, amplificador), nunca usan la salida de audio real para transmitir y nunca envian nada a servicios externos. "Servicio externo" es cualquier destino distinto de la propia Web del usuario; la Web propia solo recibe estado en demo si el usuario activa la demostracion a distancia, y siempre marcado como simulado.
- Los contactos de practica no se mezclan con el libro real: se guardan aparte y se pueden exportar, nunca se importan al libro real sin una orden explicita del usuario.
- Las sesiones del usuario no salen del equipo salvo exportacion expresa; las sesiones recibidas de otros se tratan como datos no confiables y nunca ejecutan nada.
- El formato de sesion es abierto, esta documentado y no depende de una version concreta de la aplicacion.
- Debe funcionar en Windows como plataforma principal; Linux y macOS son secundarias.
- No se elimina funcionalidad existente sin aprobacion explicita (Art. 5).

## Dependencias

- PRP de control de radio (`prp-control-rig-hamlib.md`): perfiles de radio, motor de control con el modelo simulado de Hamlib (Dummy), Servicio como unica duena del hardware y relay hacia la web.
- Sistema de temas (`prp-sistema-temas-ux`) para el aviso permanente y las pantallas nuevas.
- PRP de calidad de decodificadores: comparte el formato del historial de WSJT-X y el material de prueba; las sesiones grabadas sirven de caso dorado.
- PRP de SDR avanzado (opcional): referencia a grabaciones de senal; la fuente simulada de senal es comun.
- PRP de PTT por GPIO y CM108 (`prp-ptt-gpio-cm108.md`): `ICoordinadorPtt` y su dispositivo de PTT simulado (R3.6), que el modo demo usa.
- PRP de interoperabilidad de log (`prp-interoperabilidad-log.md`): emisor y receptor UDP de WSJT-X que la demo cierra, y su grabador de trafico UDP, que se integra como pista de la sesion.
- PRP de estacion compartida, de satelites, del movil y de plataforma y accesibilidad: efectos de la demo sobre invitados, seguimiento y estado remoto; el kiosco de la demo cubre las demostraciones automaticas y deja a `prp-kiosco-solo-lectura` solo el modo de solo lectura (a ajustar en `ROADMAP.md`); el paquete de soporte se coordina con el paquete de diagnostico de plataforma (esta aporta la sesion anonimizada, aquel el empaquetado).
- Decodificadores y generador de audio digital existentes; libro de contactos existente.

---

## Comportamiento Esperado

### Flujo Principal

1. El usuario abre "Modo demo" y elige un escenario (por ejemplo: banda FT8 concurrida en 20 m, primer contacto guiado, llamada general con avalancha, banda casi vacia con ruido, fallo del radio).
2. La aplicacion desconecta cualquier radio real, cambia a la radio simulada y muestra el aviso permanente de simulacion.
3. El usuario opera como siempre: ve el waterfall y las decodificaciones, filtra, elige una llamada, responde, sigue la secuencia del contacto, ajusta frecuencia, modo y potencia.
4. Las estaciones virtuales contestan, se mueven en frecuencia, aparecen y desaparecen, con la dificultad elegida (densidad, ruido, desvanecimientos, interferencias).
5. En cualquier momento pulsa "Grabar"; al parar, la sesion queda en su biblioteca con nombre, etiquetas y notas.
6. Abre una sesion grabada (suya o recibida): la reproduce tal cual, o la reprocesa con los decodificadores actuales, con velocidades, pausa, salto a un marcador y bucle de un tramo.
7. Exporta la sesion completa, o sus contactos, o sus decodificaciones, o su audio, con o sin anonimizar.
8. Sale del modo demo: se restablece la radio real y todo lo simulado desaparece sin dejar rastro en el libro real.

### Casos Limite

- Si la aplicacion se abre sin radio configurada: se ofrece el modo demo como primer paso de bienvenida.
- Si hay un contacto real en curso o el transmisor real esta activo: no se permite entrar en demo hasta liberarlo y se explica el motivo.
- Si falta la biblioteca de audio digital necesaria para generar senal FT8: se usan decodificaciones sinteticas directas (sin audio) y se avisa de que el audio no esta disponible.
- Si el disco se llena durante la grabacion: se detiene, se cierra la sesion con integridad y se avisa.
- Si la aplicacion se cierra de golpe durante una grabacion: al abrir se ofrece recuperar la sesion hasta el ultimo evento valido.
- Si la sesion es de una version del formato mas nueva: se rechaza con el motivo; si es antigua: se migra y se avisa.
- Si el archivo de sesion esta corrupto, incompleto o es sospechoso (rutas fuera de la sesion, tamanos desproporcionados): se rechaza o se abre solo lo valido, con aviso, sin tocar nada fuera de la carpeta de sesiones.
- Si el usuario pide reproducir a mas velocidad de la que el equipo puede seguir: se limita la velocidad y se avisa.
- Si el reloj de la sesion difiere del del equipo: la reproduccion usa su propio reloj y nunca cambia la hora del sistema.
- Si el usuario activa la demostracion a distancia (web o movil): el estado enviado lleva marca de simulacion y la web muestra el aviso.
- Si hay invitados u operadores remotos conectados (PRP de estacion compartida) o oyentes del SDR compartido al entrar en demo: se les avisa de que la estacion pasa a simulacion, su turno de transmision se suspende y ninguna de sus ordenes llega a la radio real; ven el estado marcado como simulado o "estacion no disponible".
- Si un seguimiento de satelite (PRP de satelites) o un receptor SDR real estan activos al entrar en demo: se detienen o pausan antes de activar la simulacion y no se reanudan solos al salir.
- Si un programa externo conectado por red local a la aplicacion (por ejemplo para registro automatico) esta activo: la demo no le envia datos salvo que el usuario lo active expresamente y con aviso de riesgo.

---

## Delta de Especificacion

> Spec viva `docs/specs/modo-demo-sesiones.md` no existe todavia: todo es AÑADIDO. La Fase 0 documenta el comportamiento actual antes de cambiar nada.

**Spec viva afectada:** `docs/specs/modo-demo-sesiones.md`

### AÑADIDO

#### Requisito: Radio simulada
El sistema DEBE ofrecer una radio simulada que se comporte como una real para frecuencia, modo, potencia, cambio de VFO, division de frecuencia, transmision y medidores, sin ningun hardware.

- **CUANDO** el usuario entra en modo demo **ENTONCES** el estado del radio responde a los cambios de frecuencia, modo y potencia como el de una radio real.
- **CUANDO** el usuario transmite en demo **ENTONCES** los medidores de potencia y ROE muestran valores plausibles y el transmisor real no se activa.
- **CUANDO** el escenario pide un fallo del radio (desconexion, retardo, transmision atascada) **ENTONCES** la radio simulada lo reproduce para que se pueda probar la reaccion de la aplicacion.

#### Requisito: Banda con senales y decodificaciones sinteticas
El sistema DEBE generar senales de audio y decodificaciones sinteticas repetibles, con densidad, relacion senal a ruido, desplazamiento, desvanecimiento e interferencias configurables.

- **CUANDO** se ejecuta un escenario con una semilla **ENTONCES** la secuencia de estaciones, mensajes y niveles es la misma en cada ejecucion.
- **CUANDO** se genera audio de un modo digital **ENTONCES** los decodificadores lo decodifican con la misma ruta que el audio real.
- **CUANDO** no es posible generar audio del modo **ENTONCES** se generan decodificaciones directas y se avisa de que no hay audio.

#### Requisito: Estaciones virtuales que contestan
El sistema DEBE simular estaciones que respondan al usuario siguiendo el protocolo del modo, para completar un contacto de practica.

- **CUANDO** el usuario llama a una estacion virtual o responde a su llamada **ENTONCES** esta contesta con el siguiente mensaje de la secuencia del modo.
- **CUANDO** el usuario se equivoca en la secuencia **ENTONCES** la estacion virtual repite o ignora segun el protocolo, como haria una real.
- **CUANDO** se completa un contacto de practica **ENTONCES** queda en el libro de practica y no en el real.

#### Requisito: Aislamiento total del mundo real
El sistema DEBE impedir que lo simulado afecte al radio real, al libro real, a los servicios externos y a los programas conectados.

- **CUANDO** se entra en modo demo **ENTONCES** la radio real se desconecta y su transmisor se libera antes de activar la simulacion.
- **CUANDO** el modo demo esta activo **ENTONCES** ningun contacto se guarda en el libro real y ninguna orden llega al transmisor real.
- **CUANDO** el modo demo esta activo **ENTONCES** ningun contacto, aviso o estado se envia a servicios externos de confirmacion, de informes de recepcion o de red de paquetes.
- **CUANDO** hay un programa externo conectado por red local **ENTONCES** no recibe datos de la demo salvo que el usuario lo active expresamente tras un aviso, y los contactos o comandos que ese programa envie hacia la aplicacion se ignoran mientras dure la demo.
- **CUANDO** el usuario intenta conectar la radio real durante la demo **ENTONCES** se pide salir antes del modo demo.
- **CUANDO** el modo demo esta activo **ENTONCES** tampoco llegan ordenes al receptor SDR real, al rotor real, al PTT por GPIO o CM108 ni a cualquier otro equipo real, y el PTT simulado pasa por el mismo coordinador de PTT con su limite de 180 s.
- **CUANDO** se anade a la aplicacion un cliente o servicio nuevo con salida al exterior **ENTONCES** una prueba automatica falla mientras no este registrado en el inventario de salidas que el modo demo cierra.

#### Requisito: Aviso permanente de simulacion
El sistema DEBE mostrar durante el modo demo y durante la reproduccion un aviso permanente, claro y no solo basado en color.

- **CUANDO** el modo demo o la reproduccion estan activos **ENTONCES** todas las pantallas muestran el aviso con texto e icono.
- **CUANDO** el estado se envia a la web o al movil durante una demostracion a distancia **ENTONCES** va marcado como simulado y esas pantallas muestran el aviso.

#### Requisito: Escenarios y control de dificultad
El sistema DEBE ofrecer escenarios predefinidos y ajustes de dificultad guardables como perfil propio.

- **CUANDO** el usuario elige un escenario predefinido **ENTONCES** se cargan sus ajustes y puede modificarlos antes de iniciar.
- **CUANDO** el usuario guarda sus ajustes como escenario propio **ENTONCES** queda disponible para repetirlo, con su semilla.
- **CUANDO** el usuario cambia la dificultad en caliente **ENTONCES** la banda se adapta sin reiniciar la demo.

#### Requisito: Tutorial guiado del primer contacto
El sistema DEBE ofrecer un tutorial en modo demo que guie, paso a paso, un primer contacto completo.

- **CUANDO** el usuario inicia el tutorial **ENTONCES** se le indica cada accion con su explicacion y se resalta el control correspondiente.
- **CUANDO** el usuario completa el tutorial **ENTONCES** se le muestra un resumen y como seguir practicando.

#### Requisito: Grabacion de sesiones
El sistema DEBE grabar, a peticion del usuario, el audio, las decodificaciones, el estado del radio y los eventos de una sesion, con su hora, sin perder eventos.

- **CUANDO** el usuario pulsa "Grabar" **ENTONCES** se registran todos los tipos de dato elegidos hasta que pulse "Parar".
- **CUANDO** el usuario anade un marcador o una nota durante la grabacion **ENTONCES** queda con su hora en la sesion.
- **CUANDO** el usuario activa la grabacion automatica de cada contacto **ENTONCES** se guarda una sesion corta alrededor de cada contacto completado.
- **CUANDO** el disco libre queda por debajo del minimo **ENTONCES** la grabacion se detiene y la sesion queda integra.

#### Requisito: Formato de sesion versionado
El sistema DEBE guardar las sesiones en un formato propio, abierto y versionado, con migracion de versiones anteriores y rechazo claro de versiones no soportadas.

- **CUANDO** se guarda una sesion **ENTONCES** incluye la version del formato, la de la aplicacion, la hora de inicio, la duracion y la huella de cada parte.
- **CUANDO** se abre una sesion de una version anterior **ENTONCES** se migra y se avisa.
- **CUANDO** se abre una sesion de una version mayor **ENTONCES** se rechaza indicando que version de la aplicacion hace falta.
- **CUANDO** el contenido de una sesion no coincide con sus huellas **ENTONCES** se avisa de que esta danada o modificada sin actualizar el manifiesto (las huellas detectan corrupcion, no autoria: quien rehace el manifiesto rehace tambien las huellas, y la firma de integridad es PRP futuro).

#### Requisito: Reproduccion con control de tiempo
El sistema DEBE reproducir una sesion con reloj propio, con velocidades, pausa, salto, marcadores y bucle, y con dos modos: tal cual y reprocesando el audio.

- **CUANDO** el usuario reproduce "tal cual" **ENTONCES** los eventos se entregan en el mismo orden y con la misma separacion de tiempo.
- **CUANDO** el usuario reprocesa el audio grabado **ENTONCES** los decodificadores actuales procesan el audio y se muestra la diferencia con lo grabado.
- **CUANDO** el usuario cambia la velocidad, salta a un marcador o repite un tramo **ENTONCES** la aplicacion responde sin perder la coherencia del estado mostrado.
- **CUANDO** la reproduccion esta activa **ENTONCES** el reloj del sistema no se modifica.

#### Requisito: Exportacion de sesiones
El sistema DEBE exportar una sesion completa en un archivo unico, y sus contactos, decodificaciones y audio en formatos que otros programas leen, con opcion de anonimizar.

- **CUANDO** el usuario exporta una sesion completa **ENTONCES** obtiene un archivo que otra instalacion puede abrir.
- **CUANDO** el usuario exporta los contactos **ENTONCES** obtiene un archivo de intercambio de contactos estandar.
- **CUANDO** el usuario exporta las decodificaciones y el audio en el formato del historial de WSJT-X **ENTONCES** obtiene una carpeta de audio por periodo con nombre de fecha y hora y un historial de texto que ese programa puede leer.
- **CUANDO** el usuario elige anonimizar **ENTONCES** el indicativo y la cuadricula propios no aparecen en ninguna parte de texto de lo exportado y el audio se excluye salvo que el usuario lo incluya expresamente tras un aviso de que la senal digital puede contener el indicativo.
- **CUANDO** el usuario exporta en el formato del historial de WSJT-X **ENTONCES** el resultado se puede leer con el importador de historial del PRP de calidad de decodificadores y reproduce las mismas lineas.

#### Requisito: Biblioteca de sesiones
El sistema DEBE gestionar las sesiones del usuario con nombre, etiquetas, notas, busqueda, cuota de espacio y borrado con confirmacion.

- **CUANDO** el usuario busca por etiqueta, fecha o indicativo **ENTONCES** ve las sesiones que coinciden.
- **CUANDO** el espacio de sesiones supera la cuota configurada **ENTONCES** se avisa y se ofrece borrar las mas antiguas, sin borrar nada sin confirmacion.
- **CUANDO** el usuario borra una sesion **ENTONCES** se pide confirmacion antes de actuar.

#### Requisito: Robustez ante cierres bruscos y archivos no confiables
El sistema DEBE recuperar las grabaciones interrumpidas y tratar los archivos de sesion recibidos como datos no confiables.

- **CUANDO** la aplicacion se cierra de golpe durante una grabacion **ENTONCES** al abrir se ofrece recuperar la sesion hasta el ultimo evento valido.
- **CUANDO** un archivo de sesion contiene rutas fuera de su carpeta, tamanos desproporcionados o estructura invalida **ENTONCES** se rechaza o se abre solo lo valido y no se escribe nada fuera de la carpeta de sesiones.

#### Requisito: Modo kiosco para demostraciones
El sistema DEBE ofrecer un modo de demostracion automatica en bucle, sin interaccion, para ferias y stands de club.

- **CUANDO** el usuario activa el modo kiosco **ENTONCES** la demo recorre sus escenarios en bucle, con contactos virtuales completos, sin pedir acciones.
- **CUANDO** alguien toca la pantalla durante el modo kiosco **ENTONCES** se muestra una pausa con la opcion de continuar o salir con una clave opcional, que se guarda solo como huella con sal (nunca en claro) y no sale en registros.

---

# PARTE B — COMO (tecnico)

## Contexto Tecnico

### Hallazgos de la investigacion (verificados el 2026-11-23)

- **No existe nada de simulacion ni de grabacion en el codigo:** una busqueda de clases con nombres de simulacion, grabacion, reproduccion, WAV, Dummy o demo en `src/` no da ninguna. No hay forma de usar la aplicacion sin audio real ni radio.
- **Modelo Dummy de Hamlib (verificado con `rigctl-wsjtx -l` y `-m 1 -u`, Hamlib 4.6.1):** modelo 1, estado Stable, tipo de puerto "None" y tipo de PTT "None" (no necesita puerto ni hardware); estado inicial por defecto 145 000 000 Hz, FM, 15 000 Hz de ancho; admite lectura y escritura de frecuencia, modo, PTT, VFO y RIT/XIT. En el volcado de capacidades, los niveles `STRENGTH`, `SWR`, `ALC` y `METER` aparecen con rango 0..0: **no se ha verificado si devuelve valores fijos o ninguno**, pero no simula medidores que dependan de la senal ni del transmisor. El estado vive mientras dure el proceso `rigctld`. Por tanto el Dummy basta para ejercitar la cadena real (gestor del motor, cliente, relay) y **no basta** para una demostracion creible (sin S-metro, ROE ni potencia dinamicos).
- **Audio:** `IAudioPipeline` (captura, suscripcion de consumidores `MuestraAudio` de `short` con tasa, transmision de audio, enumeracion de dispositivos) solo tiene la implementacion `PipelineAudioNAudio`, que exige dispositivos reales. `ServicioEstadoOperacion` recibe `IAudioPipeline` por constructor y lo expone; `ServicioOperacionDigital` genera el audio de transmision con `GeneradorAudioFt8.GenerarAudioDesdeMensaje` y lo envia con `TransmitirAudioAsync`. El generador depende de la biblioteca nativa `ft8_lib` (funcion `ft8_encode`), cuya presencia **no esta verificada** en este equipo ni en el entorno de pruebas (ver PRP de calidad de decodificadores): sin ella, la generacion de audio FT8 falla.
- **Eventos disponibles para grabar:** `ServicioEstadoOperacion.EstadoCambiado` (estado del radio) y `ConexionCambiada`; `IServicioOperacionDigital.EstadoCambiado` con `EstadoSecuencia` (fase, indicativo, mensaje de transmision actual, transmitiendo ahora); `IDecodificadorDigital.MensajeDecodificadoRecibido`; `IServicioWaterfall.LineaEspectroGenerada`; audio por `IAudioPipeline.Suscribir`. Los contactos pasan por `IRepositorioQso` (interfaz con alta, busqueda y filtros). Los avisos de DX salen de `ClienteDxClusterTelnet` (eventos exactos **no verificados**).
- **Los hilos y relojes (verificado el 2026-11-23):** `src/` contiene unas 120 apariciones de `UtcNow` y `TimeProvider` ya se usa en las clases de confirmaciones, con `TimeProvider.System` registrado en `Infraestructura/ConfiguracionServicios.cs`. No se ha verificado cuantas de las 120 alinean periodos de 15 s o marcan eventos de operacion (ClienteDxClusterTelnet y ServicioOperacionDigital tienen una cada uno). La reproduccion con reloj propio y velocidad variable exige abstraer el tiempo con `TimeProvider`; el inventario de las apariciones relevantes se hace en la Fase 0 y la adopcion en la Fase 1.
- **Salidas hacia fuera que hay que cerrar en demo:** `ClienteRelaySignalR` retransmite estado, espectro y decodificaciones a la Web como si fueran reales; `ServidorUdpWsjtx` emite mensajes de decodificacion y contacto registrado a programas como JTAlert y GridTracker (que pueden registrar contactos por su cuenta y subirlos a servicios externos: **riesgo de contaminacion fuera de la aplicacion**); clientes de LoTW, eQSL, Club Log y PSKReporter existen en la capa de infraestructura (su uso por la aplicacion esta en el PRP de confirmaciones). `ClienteDxClusterTelnet` abre una conexion telnet saliente con el indicativo del usuario. `ServidorUdpWsjtx` esta previsto que se reestructure en `EmisorUdpWsjtx` y `ReceptorUdpWsjtx` (PRP de interoperabilidad de log): el receptor admite contactos y comandos de programas externos hacia el libro, otra via de contaminacion que la demo debe cerrar. Existen ademas, o los traen otros PRP, `ClienteRotctld`, el receptor SDR, el PTT por GPIO o CM108, KISS y AGW de packet, Winlink, Wavelog, N1MM y QRZ/HamQTH: la lista completa de salidas y de equipos reales se inventaria en la Fase 0 y se mantiene al dia.
- **Persistencia:** `SCHEMA.md` contiene `Qsos` y `Activaciones` compartidas entre SQLite y Postgres (ADR-008); `Qso` no tiene campo de simulacion. Anadir uno obligaria a migrar la configuracion compartida. Se evita: el libro de practica es un repositorio en memoria aparte.
- **Formatos de WSJT-X reutilizables (verificados para el PRP de calidad):** WAV de 12 000 Hz, 16 bits, mono, 15 s con nombre `YYMMDD_HHMMSS.wav` y linea de historial `YYMMDD_HHMMSS frecuenciaMHz Rx MODO snr dt frecuenciaAudio mensaje`; la exportacion en ese formato permite reabrir sesiones en WSJT-X.

### Decisiones tomadas (opciones recomendadas)

| Decision | Eleccion |
|---|---|
| Radio simulada | Perfil "Demo" que activa el modelo Dummy de Hamlib a traves del gestor del PRP de control de radio (ejercita la cadena real), con un decorador que anade S-metro, ROE, ALC y potencia plausibles segun el escenario. Si el motor no esta disponible, respaldo `ControlRigSimulado` propio dentro del proceso (tambien usado en las pruebas unitarias y para inyectar fallos) |
| Fuente de audio | `PipelineAudioSimulado : IAudioPipeline` que no necesita dispositivos y mezcla las senales del escenario con ruido calibrado; el audio de transmision va a un sumidero propio, nunca a un dispositivo real |
| Generacion de senal | Audio real de FT8 y FT4 con el generador existente cuando la biblioteca nativa esta disponible (las decodificaciones salen del decodificador real); decodificaciones sinteticas directas como respaldo o para modos sin generador |
| Estaciones virtuales | Maquina de estados por modo (FT8 y FT4 primero) que reacciona al mensaje de transmision de `EstadoSecuencia`; semilla fija para determinismo |
| PTT en demo | El PTT simulado se enruta por `ICoordinadorPtt` (PRP de control de radio y de PTT) con el dispositivo simulado previsto en el PRP de PTT (R3.6), de modo que el limite de 180 s, el registro y la liberacion se ejercitan igual que con hardware; el metodo real queda desvinculado mientras dure la demo |
| Medidores plausibles | Perfil configurable por escenario: S-metro acorde a la intensidad de la senal, ROE entre 1,1 y 1,5 por defecto, ALC y potencia proporcionales a la potencia ordenada; el escenario de fallo puede subir la ROE para probar la proteccion |
| Inventario de salidas | La Fase 0 lista todo cliente o servidor que sale al exterior o toca hardware; un registro unico de "salidas del mundo real" lo consulta el conmutador y una prueba automatica falla si un servicio con salida no esta registrado |
| Aislamiento | Un unico conmutador (`ServicioModoDemo`) que desconecta la radio real, sustituye radio, audio y libro por sus versiones simuladas y cierra las salidas externas; no hay camino de codigo que llegue al hardware real con la demo activa. Lo que la aplicacion no pueda cerrar por si misma (programas externos de la red local) queda desactivado por defecto con aviso |
| Libro de practica | Repositorio en memoria `RepositorioQsoDemo` con exportacion; sin cambios de esquema |
| Tiempo | `TimeProvider` inyectado; en demo y reproduccion, un proveedor de tiempo propio con velocidad y salto |
| Formato de sesion | Carpeta de trabajo durante la grabacion (ficheros incrementales) empaquetada en un archivo `.rasesion` (contenedor comprimido) al cerrar; recuperacion de carpetas sin cerrar al arrancar |
| Contenido del archivo de sesion | `manifiesto.json` (version del esquema, version de la aplicacion, identificador, hora de inicio UTC, duracion, origen real o demo, escenario y semilla, estacion opcional, pistas, contadores, SHA-256 por parte), `eventos.jsonl` (un evento por linea con tiempo relativo y UTC, tipo y datos), `audio/` (segmentos PCM de 16 bits mono a 12 000 Hz de 60 s con nombre UTC), `espectro.bin` opcional y referencia opcional a una grabacion de senal del PRP de SDR |
| Versionado | Version semantica del esquema; la aplicacion migra las anteriores y rechaza las de version mayor; campos desconocidos se conservan y se ignoran |
| Seguridad del archivo | Validacion estricta al importar: rutas relativas dentro de la carpeta (proteccion contra rutas fuera de ella), limites de tamano total, de numero de ficheros y de eventos, validacion de esquema y de huellas; nada se ejecuta |
| Remoto en demo | Por defecto no se envia nada a la Web; con la demostracion a distancia activada, el estado lleva la marca de simulacion (ampliacion de los contratos de estado) |

### Arquitectura Afectada

- **Capa Dominio:** `ModoAplicacion` (Real, Demo, Reproduccion), `EscenarioDemo`, `ConfiguracionDificultad`, `EventoSesion`, `ManifiestoSesion`, interfaces `IServicioModoDemo`, `IGeneradorEscenario`, `IEstacionVirtual`, `IGrabadorSesion`, `IReproductorSesion`, `IExportadorSesion`, `IRepositorioSesiones`. Sin dependencias nuevas.
- **Capa Aplicacion:** `MotorEscenarioDemo` (semilla, densidad, ruido, desvanecimiento, interferencias), `ReaccionEstacionVirtual`, `ExportadorSesion` (formato propio, ADIF, historial al estilo de WSJT-X, WAV por periodo), `AnonimizadorSesion`, `MigradorSesion`, `ValidadorSesion`, casos de uso de grabar, reproducir, recuperar y gestionar la biblioteca.
- **Capa Infraestructura:** `PipelineAudioSimulado`, `ControlRigSimulado`, `DecoradorMedidoresDemo`, `GrabadorSesionEnDisco`, `ReproductorSesionEnDisco`, `RepositorioSesionesEnDisco`, `RepositorioQsoDemo`, `ProveedorTiempoSesion`.
- **Nativo.ModosDigitales (ADR-006; Infraestructura no lo referencia):** `GeneradorSenalSintetica` (implementa `IGeneradorSenalSintetica` de Dominio; usa `GeneradorAudioFt8` y ruido calibrado).
- **Servicio:** `ServicioModoDemo` (conmutador y bloqueos), controlador API, hub de eventos de sesion, vistas Razor locales (vanilla JS, i18n, temas) con el aviso permanente, ajustes de relay y de servidor UDP compatibles con WSJT-X para demo, perfil "Demo" en el PRP de control de radio, adopcion de `TimeProvider` en los servicios que hoy usan la hora del sistema.
- **Web publica:** aviso de simulacion en las pantallas que reciben estado marcado como demo; sin logica nueva de grabacion.
- **Escritorio:** panel de Demo y de Sesiones y aviso permanente (cliente del Servicio).
- **Mobile:** sin cambios propios en este PRP; ve la demostracion a distancia a traves de la Web. El PRP del movil preve su propia `RadioSimulada` para su modo demostracion sin servidor: debe reutilizar `ControlRigSimulado` (Infraestructura, sin dependencias de plataforma) en lugar de duplicarlo; se coordina en la Fase 1.
- **Compartido:** campo de marca de simulacion en los contratos de estado (cambio compatible hacia atras).

### Modelo de Datos

Sin cambios en base de datos: `SCHEMA.md` no se modifica. Las sesiones son ficheros en una carpeta configurable (por defecto en los datos locales de la aplicacion) y el libro de practica es un repositorio en memoria con exportacion a ADIF. Esto evita tocar la configuracion EF compartida entre SQLite y Postgres (ADR-008) y la linea base de migraciones pendiente. Si en un PRP futuro la biblioteca de sesiones necesita busqueda sobre miles de sesiones, se valora un indice.

### Integraciones

- `rigctld` con el modelo Dummy (Hamlib, GPL-2.0, proceso aparte; el aviso de licencia ya lo cubre el PRP de control de radio).
- Biblioteca nativa `ft8_lib` para generar y decodificar FT8 y FT4 (presencia a verificar; respaldo sin audio).
- Formatos de intercambio: ADIF para contactos y los de WSJT-X (WAV por periodo e historial de texto) para audio y decodificaciones.
- `System.IO.Compression` (contenedor `.rasesion`), `System.Text.Json` (manifiesto y eventos), `TimeProvider` (tiempo de sesion): todo nativo de .NET, sin paquetes nuevos.

### Contrato de Errores

| Escenario | Codigo HTTP | Mensaje / cuerpo |
|-----------|-------------|------------------|
| Parametros invalidos (escenario, semilla, velocidad, ruta) | 400 | Campo y motivo |
| No autenticado / no autorizado / orden de entrar en demo desde fuera del PC de casa | 401 / 403 | "No autorizado"; se registra |
| Sesion o escenario no encontrado | 404 | "No encontrado" |
| Radio real activa o transmitiendo / grabacion o demo ya en curso | 409 | Motivo concreto y accion |
| Sesion de version no soportada o con huellas que no coinciden | 422 | Version necesaria o partes alteradas |
| Archivo de sesion sospechoso o demasiado grande | 413 / 422 | Motivo; no se escribe nada fuera de la carpeta de sesiones |
| Disco insuficiente para grabar | 507 | "Espacio insuficiente"; la sesion se cierra integra |
| Error interno | 500 | Mensaje generico, detalle en log con CorrelationId |

### Delta de arquitectura

**Arquitectura vigente afectada:** `ARQUITECTURA.md` (no existe: se crea al archivar con la arquitectura vigente mas este delta; hoy la arquitectura esta en ADR-001 a ADR-008).

- **AÑADIDO:** `MotorEscenarioDemo`, `ReaccionEstacionVirtual`, `ExportadorSesion`, `AnonimizadorSesion`, `MigradorSesion`, `ValidadorSesion` (Aplicacion); `PipelineAudioSimulado`, `ControlRigSimulado`, `DecoradorMedidoresDemo`, `GrabadorSesionEnDisco`, `ReproductorSesionEnDisco`, `RepositorioSesionesEnDisco`, `RepositorioQsoDemo`, `ProveedorTiempoSesion` (Infraestructura); `GeneradorSenalSintetica` (Nativo.ModosDigitales); registro de salidas del mundo real; `ServicioModoDemo`, hub de sesion y paneles (Servicio y Escritorio); formato `.rasesion` v1 documentado en `docs/`; ADR (aislamiento del modo demo, formato de sesion y reloj de sesion).
- **MODIFICADO:** servicios que usan la hora del sistema pasan a `TimeProvider`; `ClienteRelaySignalR` y `ServidorUdpWsjtx` respetan el modo demo (cierre o marca); contratos de estado con la marca de simulacion; el perfil "Demo" del PRP de control de radio.
- **ELIMINADO:** nada.

Invariantes: Dominio sin dependencias de infraestructura; en modo demo no existe camino al hardware real ni a servicios externos (comprobado por pruebas); la Web publica no graba ni reproduce sesiones; archivos de sesion tratados como no confiables; sin SQL (no hay cambios de BD).

---

## Blueprint (Fases)

### Fase 0: Linea base
**Objetivo:** Proteger lo que ya funciona (Art. 5 y 7).
**Entregable:** `docs/specs/modo-demo-sesiones.md` con el comportamiento actual (sin demo, audio solo real, sin grabacion) y tests de caracterizacion de `ServicioEstadoOperacion`, `ServicioOperacionDigital`, `ClienteRelaySignalR` y `ServidorUdpWsjtx` que pasan antes de cambiar nada; inventario de usos directos de la hora del sistema que alinean periodos o marcan eventos (de las unas 120 apariciones de `UtcNow`); inventario de salidas al exterior y de equipos reales (relay, UDP, confirmaciones, PSKReporter, APRS-IS, DX cluster, rotor, SDR, PTT, y los que traigan otros PRP) que consume el registro de salidas.
**Depende de:** nada (la fase de radio del PRP de control, Fase 1, es necesaria para el perfil Demo con el Dummy)

### Fase 1: Tiempo, audio y radio simulados
**Objetivo:** Poder ejecutar la aplicacion sin hardware y con reloj controlable.
**Entregable:** adopcion de `TimeProvider` en los servicios inventariados, `PipelineAudioSimulado`, `ControlRigSimulado` con inyeccion de fallos, `DecoradorMedidoresDemo`, perfil "Demo" sobre el Dummy cuando el gestor del PRP de control de radio esta disponible; PTT simulado por `ICoordinadorPtt`; coordinacion con el PRP del movil para reutilizar `ControlRigSimulado`; tests con reloj falso.
**Depende de:** Fase 0

### Fase 2: Escenarios, senales y estaciones virtuales
**Objetivo:** Una banda creible y repetible.
**Entregable:** `MotorEscenarioDemo`, `GeneradorSenalSintetica` (audio FT8 y FT4 con la biblioteca nativa, respaldo de decodificaciones directas), `ReaccionEstacionVirtual` con la secuencia completa de FT8 y FT4, escenarios predefinidos, dificultad en caliente, estaciones virtuales que conversan entre si, propagacion simulada basica, inyeccion de fallos, determinismo por semilla; test de determinismo y de contacto completo en menos de 3 minutos.
**Depende de:** Fase 1

### Fase 3: Aislamiento total
**Objetivo:** Que lo simulado no llegue al mundo real.
**Entregable:** `ServicioModoDemo` con el conmutador y todos los bloqueos (radio real, libro real, servicios externos, relay, servidor UDP), `RepositorioQsoDemo`, registro de salidas del mundo real con su prueba de completitud, cierre del receptor UDP entrante, aviso y suspension de invitados y oyentes remotos, pausa de seguimiento de satelite y de SDR real, pruebas automaticas que fallan si un contacto de demo llega al libro real, si sale una peticion externa o si se activa el transmisor real u otro equipo real; revision con `/project:seguridad`.
**Depende de:** Fase 2

### Fase 4: Grabacion y formato de sesion
**Objetivo:** Grabar sin perder eventos y con un formato versionado.
**Entregable:** `GrabadorSesionEnDisco` (carpeta de trabajo incremental y empaquetado), formato `.rasesion` v1 documentado, marcadores y notas, grabacion automatica por contacto, cuota de disco, recuperacion tras cierre brusco, grabacion circular del ultimo minuto con un clic, pista opcional de eventos de trafico UDP (compatible con el grabador UDP del PRP de interoperabilidad: un mismo reproductor), recorte de sesiones; tests de integridad y de perdida de eventos.
**Depende de:** Fase 1

### Fase 5: Reproduccion, reprocesado y exportacion
**Objetivo:** Reproducir con control de tiempo y sacar la sesion de la aplicacion.
**Entregable:** `ReproductorSesionEnDisco` (tal cual y reprocesando audio, velocidades, pausa, salto, bucle), `ValidadorSesion` y `MigradorSesion` con sesiones de ejemplo de versiones simuladas, `ExportadorSesion` (archivo unico, ADIF, carpeta al estilo de WSJT-X con prueba de ida y vuelta contra `ParserHistorialWsjtx` del PRP de calidad, exportacion para soporte), `AnonimizadorSesion` (texto siempre; audio solo por opcion explicita), biblioteca de sesiones, velocidades de 0,25 a 16 veces con limite segun carga; tests con sesiones corruptas y maliciosas.
**Depende de:** Fases 3 y 4

### Fase 6: Interfaces, tutorial y modo kiosco
**Objetivo:** Que cualquiera lo use.
**Entregable:** panel de Demo y de Sesiones en el Servicio y en el Escritorio, aviso permanente (texto e icono, tema de la Regla 2), tutorial del primer contacto, modo kiosco, demostracion a distancia con marca de simulacion en la Web, atajos de teclado, subtitulos de los eventos de la sesion y accesibilidad (lector de pantalla, paletas aptas para daltonismo), clave de salida del kiosco guardada como huella, ayuda y estados vacio, carga y error (Art. 12), i18n (Art. 1).
**Depende de:** Fase 5

### Fase 7: Sesiones doradas y cierre
**Objetivo:** Usar las sesiones como pruebas de regresion y documentar.
**Entregable:** comprobacion automatica que reproduce sesiones de ejemplo y compara decodificaciones (con `ComparadorDecodificaciones` del PRP de calidad, sin reimplementarlo) y contactos entre versiones, ADR, `docs/specs/modo-demo-sesiones.md`, descripcion publica del formato, `ARQUITECTURA.md`, CHANGELOG.md, ESTRUCTURA.md y PENDIENTES.md.
**Depende de:** Fase 6

---

## Pre-Mortem

1. **Riesgo tecnico:** abstraer el tiempo y la fuente de audio rompe servicios que usan la hora del sistema o que asumen un dispositivo real (alineacion de periodos, temporizadores, relay), o la reproduccion acelerada desordena los eventos y las decodificaciones.
2. **Riesgo funcional y de seguridad:** un contacto, una orden de transmision, un aviso o un estado de la demo llega al libro real, a un servicio externo, a un programa externo que registra contactos por su cuenta o a la web como si fuera real; o el usuario confunde la demo con la operacion real.
3. **Riesgo operativo:** las grabaciones llenan el disco o se corrompen en un cierre brusco; un archivo de sesion de terceros ataca el equipo (rutas fuera de la carpeta, bombas de compresion); o el formato v1 es tan rigido que no puede evolucionar y rompe sesiones antiguas.

**Mitigaciones:**
- Riesgo 1: inventario de usos de la hora del sistema y adopcion de `TimeProvider` en la Fase 1 con tests de caracterizacion previos (Fase 0) para detectar regresiones; reloj de sesion con orden total de eventos (el tiempo relativo se asigna al registrarlos, no al leerlos); limite de velocidad segun carga.
- Riesgo 2: un unico conmutador, ninguna ruta al hardware o a servicios con la demo activa (la radio real se desconecta antes), libro de practica en memoria, relay y servidor UDP cerrados por defecto, pruebas automaticas que fallan ante cualquier fuga, aviso permanente con texto e icono y marca de simulacion en todo lo que sale; revision con `/project:seguridad`.
- Riesgo 3: cuota y parada por disco bajo con cierre integro, carpeta de trabajo incremental con recuperacion, validacion estricta al importar (rutas, tamanos, numero de ficheros, esquema, huellas), version semantica con migracion, campos desconocidos conservados y documentacion publica del formato.

---

## Ampliaciones propuestas (3 rondas)

### Ronda 1 — Lo que falta
- Escenarios predefinidos: banda FT8 concurrida, FT4 de concurso, llamada general con avalancha, banda casi vacia, mucho ruido e interferencias, y fallo del radio.
- Control de dificultad en caliente (densidad, ruido, desvanecimientos, deriva de frecuencia, interferencias) y escenarios propios con semilla guardables.
- Marcadores y notas durante la grabacion, recorte de sesiones y bucle de un tramo.
- Biblioteca de sesiones con etiquetas, busqueda, cuota de espacio y borrado con confirmacion.
- Grabacion automatica alrededor de cada contacto y grabacion circular del ultimo minuto con un clic.
- Velocidades de reproduccion de 0,25 a 16 veces, salto a marcador y avance por periodo.
- Atajos de teclado para grabar, marcar, pausar y saltar.

### Ronda 2 — Lo que se escapa a otros
- Exportar en el formato de WSJT-X (audio por periodo con nombre de fecha y hora e historial de texto) para reabrir una sesion en WSJT-X, JTDX u otros; se incorpora.
- Estaciones virtuales que tambien conversan entre si, para poblar listas de llamadas y estadisticas; se incorpora.
- Propagacion simulada basica (aperturas y cierres de banda, desvanecimientos, saltos de distancia) coherente con el analizador de propagacion existente; se incorpora en su forma sencilla.
- Accesibilidad: subtitulos de los eventos de la sesion, reproduccion lenta, lector de pantalla y paletas aptas para daltonismo (Regla 2); se incorpora.
- Demostracion a distancia para probar la web y el movil sin radio, con la marca de simulacion; se incorpora.
- Escenarios de concurso con intercambios de numeros de serie y zonas: PRP futuro.
- Modo clase con un instructor que comparte su sesion en vivo con alumnos: PRP futuro.
- Escenario de paso de satelite simulado, coordinado con el PRP de satelites: PRP futuro de coordinacion.

### Ronda 3 — Lo que nadie ha pensado
- Sesiones doradas: reproducir sesiones reales como pruebas de regresion de decodificadores y de la aplicacion entre versiones; se incorpora.
- Inyeccion de fallos controlada (radio que se desconecta, transmision atascada, retardo de control, audio con perdidas) para probar la degradacion elegante (Art. 19); se incorpora.
- Paquete de soporte: una sesion anonimizada y los registros recientes, listos para adjuntar a una peticion de ayuda (se coordina con el PRP de plataforma); se incorpora la exportacion, el empaquetado completo pasa al PRP de plataforma.
- Modo kiosco para ferias y stands de club con bucle de escenarios y salida protegida; se incorpora.
- Firmar la integridad de una sesion como evidencia de operacion (por ejemplo para concursos): PRP futuro.
- Compartir una sesion por enlace desde la web con permisos de solo lectura: PRP futuro.
- Seudonimizar indicativos de terceros al compartir sesiones publicamente: PRP futuro.

**Incorporado al alcance:** la Ronda 1 completa, exportacion al estilo de WSJT-X, estaciones virtuales entre si, propagacion simulada basica, accesibilidad, demostracion a distancia, sesiones doradas, inyeccion de fallos, exportacion de sesion para soporte y modo kiosco. **Pasan a PRP futuro (a anotar en `ROADMAP.md`):** escenarios de concurso, modo clase, escenario de satelite, firma de integridad, compartir por enlace y seudonimizacion de terceros.

Escenarios adicionales de lo incorporado (al Delta de este PRP en la implementacion):

- **CUANDO** el usuario activa la inyeccion de un fallo en un escenario **ENTONCES** la aplicacion se comporta como ante ese fallo real y no deja la transmision activa.
- **CUANDO** una sesion de ejemplo se reproduce en la comprobacion automatica **ENTONCES** las decodificaciones y los contactos coinciden con los guardados o la comprobacion falla indicando la diferencia.
- **CUANDO** el escenario incluye propagacion simulada **ENTONCES** el numero de estaciones audibles cambia con la apertura y el cierre de banda.
- **CUANDO** las estaciones virtuales conversan entre si **ENTONCES** sus mensajes aparecen en las decodificaciones y en la lista de llamadas.
- **CUANDO** el usuario exporta una sesion para soporte **ENTONCES** se genera una sesion anonimizada sin indicativo ni cuadricula propios.

---

## Verificacion de Implementacion

- **Calidad de codigo:** compila sin errores ni warnings nuevos; sin `var`; null safety; metodos publicos con `/// <summary>`.
- **Funcionalidad:** cumple todos los Criterios de Exito de la Parte A (aislamiento total, determinismo, reproduccion fiel, formato versionado).
- **Testing:** unitarios (estaciones virtuales, migracion, anonimizado, validacion) e integracion (aislamiento, grabacion con perdida cero, archivos maliciosos, recuperacion) con `TimeProvider` falso; todos pasan (`dotnet test`); el test flaky conocido de IA no cuenta como regresion.
- **Convergencia:** el bucle (Paso 4.5) cerro con 0 escenarios del delta sin cubrir y 0 tests rojos.
- **Spec y arquitectura vivas:** `docs/specs/modo-demo-sesiones.md` y `ARQUITECTURA.md` sincronizados; `lint_specs.py` sin errores.
- **Integracion:** servicios en DI de Servicio y Escritorio; sin migraciones; `SCHEMA.md` sin cambios.
- **Seguridad:** `/project:seguridad` ejecutado tras la Fase 3 y la Fase 5; 0 fugas de la demo al mundo real; archivos de sesion tratados como no confiables.
- **Documentacion:** CHANGELOG.md, ESTRUCTURA.md, ADR, descripcion publica del formato de sesion.
- **Consistencia de nombrado** entre capas (Art. 23) e i18n aplicado (Art. 1).

---

## Aprendizajes

> Se llena DURANTE la implementacion. No borrar.

### Gotchas
- El modelo Dummy de Hamlib no simula S-metro, ROE ni ALC: para una demostracion creible hace falta un decorador.
- El generador de audio FT8 depende de la biblioteca nativa `ft8_lib`, cuya presencia no esta verificada.
- `ServidorUdpWsjtx` puede alimentar programas externos que registran contactos por su cuenta: la demo debe cerrarlo por defecto.

### Anti-Patrones Descubiertos
- `IAudioPipeline` con una sola implementacion atada a dispositivos reales.
- Servicios que dependen de la hora del sistema sin abstraccion de tiempo.

### Soluciones Utiles
- El libro de practica en memoria evita tocar el esquema compartido entre SQLite y Postgres.
- Los nombres y formatos de WSJT-X permiten exportar sesiones que otros programas reabren.
