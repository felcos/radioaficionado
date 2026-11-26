# Especificacion: Modo demo y sesiones (radio simulada, banda sintetica, grabacion, reproduccion y exportacion)

> **Spec viva del PRP `prp-modo-demo-grabacion`.** Describe el comportamiento ACTUAL. La parte 1 es la linea base anterior (sin demo, audio solo real, sin grabacion) y la parte 2 lo construido. Se actualiza al archivar un PRP con delta de demo o de sesiones. Todo lo que exige una radio, un SDR, un TNC, un lector de pantalla o una prueba de rendimiento queda en `PENDIENTES.md`.

**Area:** Demo (radio y banda simuladas, estaciones virtuales, libro de practica), sesiones (grabar, biblioteca, reproducir, exportar, anonimizar) y kiosco
**Ultima actualizacion:** 2026-11-26 (PRP `prp-modo-demo-grabacion`: fases 0 a 5 y 7 construidas; fase 6 construida en el Servicio local y la Web propia, sin panel de Escritorio)

---

# PARTE 1 — LINEA BASE (antes de este PRP)

## Requisito: Operacion solo con hardware real

El sistema DEBE conservar el funcionamiento con una radio real (`ClienteRigctld` o CAT nativo), con audio por tarjeta de sonido (`PipelineAudioNAudio`) y con el libro de contactos real. Antes de este PRP no habia radio ni audio simulados, ni grabacion, ni reproduccion de sesiones. Esa ruta se conserva intacta (Art. 5): en modo real todo se comporta como antes.

### Escenario: Operacion real sin demo
- **CUANDO** la aplicacion esta en modo real **ENTONCES** el audio, el radio y el libro son los de siempre (los conmutadores delegan al 100 % en lo real; test `ConmutadoresDemoTests`)

> Pruebas de caracterizacion previas (Fase 0): `ServicioEstadoOperacionCaracterizacionTests`, `ServicioOperacionDigitalTests`, `ControlRigRegistroCaracterizacionTests`, `UdpLoopbackIntegracionTests` y los de `ClienteRelaySignalR` (`Servicio.Tests/Remoto`). Pasan igual con el modo demo instalado.

---

# PARTE 2 — LO CONSTRUIDO

## Requisito: Radio simulada

El sistema DEBE ofrecer una radio simulada (`ControlRigSimulado`) que se comporte como una real para frecuencia, modo, potencia, VFO, split, PTT y medidores, sin ningun hardware, con un decorador (`DecoradorMedidoresDemo`) que anade S-metro, ROE, ALC y potencia plausibles.

### Escenario: Cambios de estado
- **CUANDO** el usuario entra en modo demo **ENTONCES** el estado del radio responde a los cambios de frecuencia, modo y potencia como el de una radio real y `ConectarAsync` no abre ninguna conexion (ignora host y puerto)

### Escenario: Medidores al transmitir
- **CUANDO** el usuario transmite en demo **ENTONCES** la ROE esta entre 1,1 y 1,5 (perfil por defecto), la potencia es proporcional a la ordenada y el ALC es positivo; el S-metro sigue a la senal mas fuerte de la banda y el transmisor real no se activa

### Escenario: Fallo del radio
- **CUANDO** el escenario pide desconexion, retardo de control (1,5 s por orden) o transmision atascada **ENTONCES** la radio simulada lo reproduce; con transmision atascada la orden de soltar el PTT no surte efecto hasta retirar el fallo y al retirarlo o cerrar la radio el PTT se suelta (la simulacion no deja la transmision activa)

## Requisito: Banda con senales y decodificaciones sinteticas

El sistema DEBE generar senales y decodificaciones sinteticas repetibles (`MotorEscenarioDemo`) con densidad, SNR, deriva, desvanecimiento, interferencias y propagacion configurables.

### Escenario: Determinismo
- **CUANDO** se ejecuta un escenario con una semilla **ENTONCES** la secuencia de estaciones, mensajes y niveles es identica en cada ejecucion (60 periodos comparados; roster de 64 estaciones unicas derivado de la semilla)

### Escenario: Banda concurrida
- **CUANDO** se ejecuta el escenario `ft8-concurrida-20m` **ENTONCES** hay al menos 20 mensajes por periodo en 200 periodos consecutivos

### Escenario: Audio real o decodificaciones directas
- **CUANDO** el generador `GeneradorSenalSintetica` esta disponible (hace falta el codificador externo `ft8code`) y el ajuste `Demo:UsarAudioSintetico` esta activo **ENTONCES** se genera audio FT8 de 15 s a 12 000 Hz con ruido calibrado, que pasa por los decodificadores reales
- **CUANDO** no hay generador, o el modo no lo admite (FT4) **ENTONCES** las decodificaciones se publican directamente, el waterfall recibe ruido sintetico y la API informa del motivo (`motivoSinAudio`)

### Escenario: Dificultad en caliente y propagacion
- **CUANDO** el usuario cambia la dificultad (los valores se sanean a rangos validos) **ENTONCES** la banda se adapta desde el periodo siguiente sin reiniciar
- **CUANDO** el escenario activa la propagacion simulada **ENTONCES** el numero de estaciones audibles sube y baja con un ciclo de apertura y cierre

## Requisito: Estaciones virtuales que contestan

El sistema DEBE simular estaciones que sigan la secuencia de FT8 y FT4 (`ReaccionEstacionVirtual`).

### Escenario: Contacto completo
- **CUANDO** el usuario llama CQ o responde a una llamada **ENTONCES** la estacion contesta con el siguiente mensaje de la secuencia (localizador, reporte, R-reporte, RR73, 73) y el contacto completo ocupa menos de 3 minutos de sesion

### Escenario: Secuencia equivocada
- **CUANDO** el usuario manda un mensaje que no corresponde **ENTONCES** la estacion repite su ultimo mensaje hasta 3 veces y despues ignora

### Escenario: Libro de practica
- **CUANDO** se completa un contacto **ENTONCES** queda en `RepositorioQsoDemo` (en memoria, sin cambios de esquema) y nunca en el libro real; se borra al salir de la demo (se puede exportar a ADIF antes)

## Requisito: Aislamiento total del mundo real

El sistema DEBE impedir que lo simulado afecte al radio real, al libro real, a los servicios externos y a los programas conectados (`ServicioModoDemo`, `EstadoModoDemo`, conmutadores y filtro de la API).

### Escenario: Entrar en demo
- **CUANDO** se entra en demo **ENTONCES** se pausan los satelites (via `RegistroModoDemo`), el SDR real y el TNC (participantes), se detiene la captura de audio real, la radio real se cierra del todo (puerto, motor y PTT) y la simulada pasa por el mismo `ICoordinadorPtt`
- **CUANDO** el transmisor real esta activo o hay un contacto real en curso **ENTONCES** se rechaza con 409 (`Demo_Err_Transmitiendo`, `Demo_Err_ContactoEnCurso`)

### Escenario: Mientras dura la demo
- **CUANDO** el modo demo o la reproduccion estan activos **ENTONCES** `IAudioPipeline` e `IRepositorioQso` delegan en las versiones simuladas (ningun contacto llega al libro real, ninguna orden de captura o transmision llega al dispositivo real), el relay con la Web calla (salvo la demostracion a distancia), el emisor UDP y N1MM no emiten (salvo permiso expreso), el receptor UDP ignora contactos y ordenes externos, el DX Cluster no abre conexion, la automatizacion de LoTW, eQSL, Club Log y Wavelog no envia y Packet no abre TNC ni emite balizas ni iGate
- **CUANDO** el usuario intenta conectar la radio real durante la demo **ENTONCES** se rechaza (`modo_demo_activo`) y las llamadas de la API que cambian el estado de confirmaciones, interoperabilidad, correo, Packet, SDR, satelites o conexion del radio responden 409 `Demo_Err_BloqueadoEnDemo` (las lecturas siguen permitidas)

### Escenario: Salir de la demo
- **CUANDO** el usuario sale **ENTONCES** la simulacion se cierra (PTT suelto), el libro de practica se vacia, el aviso desaparece y nada real se reanuda solo: la radio real queda desconectada hasta que el usuario la conecte

### Escenario: Inventario de salidas
- **CUANDO** se anade a la aplicacion un cliente, servidor, emisor, receptor o enlace con salida al exterior **ENTONCES** una prueba automatica (`InventarioSalidasMundoRealTests`) falla mientras no este en `InventarioSalidasMundoReal` con su cierre en demo (o exento con motivo)

## Requisito: Aviso permanente de simulacion

El sistema DEBE mostrar durante la demo y la reproduccion un aviso permanente con texto e icono.

### Escenario: Todas las pantallas
- **CUANDO** el modo demo o la reproduccion estan activos **ENTONCES** todas las pantallas del Servicio muestran la banda `SIMULADO` con icono y texto (parcial `_AvisoSimulacion` en `_LayoutApp`; script `demoAviso.js` la actualiza sin recargar; colores solo con tokens `--tema-aviso`)

### Escenario: Demostracion a distancia
- **CUANDO** el usuario activa la demostracion a distancia **ENTONCES** `EstadoRigRemotoDto.Simulado` es true en todo estado enviado a la Web (campo compatible hacia atras) y las ordenes remotas se responden 409 `estacion_en_demo`

## Requisito: Escenarios y control de dificultad

El sistema DEBE ofrecer escenarios predefinidos (banda FT8 concurrida en 20 m, primer contacto guiado, FT4 de concurso, llamada general con avalancha, banda casi vacia, mucho ruido e interferencias y fallo del radio) y ajustes de dificultad.

### Escenario: Semilla y escenario propio
- **CUANDO** el usuario cambia la semilla o envia un escenario propio **ENTONCES** la demo arranca con esos valores y repite la misma banda con la misma semilla

## Requisito: Tutorial guiado del primer contacto

El sistema DEBE guiar paso a paso un primer contacto completo.

### Escenario: Pasos
- **CUANDO** el usuario inicia el tutorial **ENTONCES** ve 6 pasos con su explicacion y el control correspondiente resaltado con contorno discontinuo y flecha (no solo color); al terminar ve el resumen y como seguir practicando

## Requisito: Grabacion de sesiones

El sistema DEBE grabar audio, decodificaciones, estado del radio, transmisiones, contactos, marcadores y notas con su hora, sin perder eventos (`GrabadorSesionEnDisco`, `ServicioSesiones`).

### Escenario: Sin perdida de eventos
- **CUANDO** se graban 1000 eventos **ENTONCES** el contador del manifiesto, el de la sesion en vivo y el numero de lineas del archivo coinciden y el orden se asigna al registrar

### Escenario: Disco bajo y cierre brusco
- **CUANDO** el espacio libre baja del minimo (100 MB por defecto; se comprueba cada 100 eventos y al abrir cada segmento de audio) **ENTONCES** la grabacion se detiene y la sesion queda integra con aviso
- **CUANDO** la aplicacion se cierra de golpe **ENTONCES** la carpeta de trabajo (`*.trabajo`) aparece en la biblioteca como "sin cerrar" y se puede recuperar hasta el ultimo evento valido

### Escenario: Ultimo minuto y contacto
- **CUANDO** el usuario pulsa "guardar el ultimo minuto" **ENTONCES** se guarda una sesion con los ultimos 60 s de eventos y audio; con la grabacion automatica de contactos se guarda una sesion corta (180 s) alrededor de cada contacto completado

## Requisito: Formato de sesion versionado

El sistema DEBE guardar las sesiones en el formato abierto `.rasesion` (ver `docs/referencia/formato-rasesion.md`).

### Escenario: Versiones
- **CUANDO** se abre una sesion de una version anterior (0.9) **ENTONCES** se migra y se avisa; **CUANDO** es de una version mayor **ENTONCES** se rechaza indicando la version de la aplicacion necesaria; los campos desconocidos de la misma version mayor se conservan

### Escenario: Huellas
- **CUANDO** el contenido no coincide con las huellas SHA-256 del manifiesto **ENTONCES** se avisa de que esta danada o modificada (las huellas detectan corrupcion, no autoria); en modo tolerante se abre solo lo valido

## Requisito: Reproduccion con control de tiempo

El sistema DEBE reproducir una sesion con reloj propio (`ProveedorTiempoSesion`, `ReproductorSesion`).

### Escenario: Tal cual
- **CUANDO** el usuario reproduce **ENTONCES** los eventos salen en el mismo orden y con la misma separacion de tiempo (en la prueba, con una tolerancia holgada de 300 ms para no depender de la carga de la maquina; el objetivo de 50 ms se mide en el equipo de referencia), con velocidades de 0,25 a 16, pausa, salto, siguiente marcador, siguiente periodo y bucle de un tramo
- **CUANDO** salta a otra posicion **ENTONCES** se vuelve a entregar el ultimo estado del radio anterior para mantener la coherencia
- **CUANDO** la reproduccion esta activa **ENTONCES** el reloj del sistema no se modifica y la aplicacion esta en modo reproduccion con el mismo aislamiento y aviso que la demo

## Requisito: Exportacion y anonimizacion

El sistema DEBE exportar la sesion completa, los contactos en ADIF y la carpeta al estilo de WSJT-X, con opcion de anonimizar (`ExportadorSesion`, `AnonimizadorSesion`).

### Escenario: Anonimizada
- **CUANDO** el usuario anonimiza **ENTONCES** el indicativo y la cuadricula propios no aparecen en ninguna parte de texto (manifiesto, eventos, notas, nombres de fichero; comprobado por busqueda automatica antes de entregar el archivo) y el audio se excluye salvo que el usuario lo incluya aceptando el aviso de que la senal digital puede llevar el indicativo codificado (la API rechaza con 400 `Demo_Err_AvisoAudio` si no lo acepta)

### Escenario: Estilo WSJT-X
- **CUANDO** el usuario exporta al estilo de WSJT-X **ENTONCES** obtiene `ALL.TXT` con las decodificaciones (el `ParserHistorialWsjtx` del PRP de calidad lo lee y reproduce las mismas lineas) y, si hay audio, un WAV de 12 000 Hz, 16 bits, mono y 15 s por periodo con nombre `yyMMdd_HHmmss.wav`

### Escenario: Soporte
- **CUANDO** el usuario exporta para soporte **ENTONCES** se genera una sesion anonimizada sin audio

## Requisito: Biblioteca de sesiones y archivos no confiables

El sistema DEBE gestionar las sesiones (nombre, etiquetas, busqueda, cuota y borrado con confirmacion) y tratar los archivos recibidos como datos no confiables.

### Escenario: Importacion segura
- **CUANDO** se importa una sesion con rutas fuera de su carpeta, demasiados ficheros, tamanos desproporcionados, estructura invalida o un contenedor que miente sobre su tamano **ENTONCES** se rechaza con codigo (`Demo_Err_RutaSospechosa`, `DemasiadosFicheros`, `TamanoDesproporcionado`, `ArchivoCorrupto`) y no se escribe nada fuera de la carpeta de sesiones; nada se extrae al disco al validar

### Escenario: Cuota y borrado
- **CUANDO** el espacio supera la cuota **ENTONCES** se avisa y se propone borrar las mas antiguas sin borrar nada; **CUANDO** se borra una sesion **ENTONCES** la API exige `confirmar=true`

## Requisito: Modo kiosco

El sistema DEBE ofrecer una demostracion automatica en bucle (`ServicioKiosco`).

### Escenario: Bucle y salida
- **CUANDO** el usuario activa el kiosco **ENTONCES** la demo recorre los escenarios (sin los de fallo) en bucle, con contactos virtuales completos, y alguien que toque la pantalla ve una pausa con continuar o salir
- **CUANDO** hay clave de salida **ENTONCES** solo se guarda su huella PBKDF2-SHA256 con sal (`pbkdf2$iteraciones$sal$huella`), nunca en claro ni en los registros, y salir con una clave incorrecta responde 403

## Contrato de errores (`/api/demo/*`)

| Escenario | Codigo | `codigoMensaje` |
|---|---|---|
| Sin cabecera `X-Panel-Rig` o fuera del equipo | 403 | `no_autorizado` |
| Parametros invalidos | 400 | `Demo_Err_ParametrosInvalidos` y las de anonimizacion |
| Escenario o sesion no encontrado | 404 | `Demo_Err_EscenarioNoEncontrado`, `Demo_Err_SesionNoEncontrada` |
| Demo, grabacion o kiosco ya en curso; radio real transmitiendo; sin demo | 409 | `Demo_Err_YaActiva`, `YaGrabando`, `Transmitiendo`, `ContactoEnCurso`, `NoActiva`, `KioscoActivo`, `BloqueadoEnDemo` |
| Archivo demasiado grande | 413 | `Demo_Err_TamanoDesproporcionado` |
| Version no soportada, huellas que no coinciden, archivo sospechoso o corrupto | 422 | `Demo_Err_VersionNoSoportada`, `HuellaNoCoincide`, `RutaSospechosa`, `ArchivoCorrupto` |
| Disco insuficiente | 507 | `Demo_Err_DiscoInsuficiente` |
| Error interno | 500 | `error_interno` (detalle en el registro con el identificador de la peticion) |

## Limites conocidos

- El reloj del sistema sigue usando `DateTime.UtcNow` en los servicios existentes (la demo alinea sus periodos con el reloj real); la adopcion de `TimeProvider` en todos ellos esta en `DEUDA.md`.
- La demo no tiene panel de Escritorio (Avalonia) ni de movil: el Servicio local y la Web propia son las superficies construidas.
- La reproduccion "reprocesando el audio" con los decodificadores actuales y la comparacion de sesiones doradas dependen del codificador externo y del banco de calidad; ver `PENDIENTES.md`.
