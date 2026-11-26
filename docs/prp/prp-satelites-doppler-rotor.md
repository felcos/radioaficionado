# PRP: Seguimiento automatico de satelites (Doppler del radio y apuntado del rotor)

**Fecha:** 2026-11-23
**Autor:** Claude (con Felipe Costales)
**Estado:** Borrador (decisiones tomadas con las opciones recomendadas, Regla 1 del proyecto)
**Veredicto:** go
**Proyecto:** RadioAficionado

---

# PARTE A — QUE (sin tecnologia)

## Objetivo

Que el radioaficionado elija un satelite, pulse "Seguir" y la aplicacion sintonice sola el radio con la correccion Doppler correcta (en FM y en transpondedores lineales, directos o invertidos) y apunte el rotor de antena durante todo el paso, con alertas de los pasos que le interesan y con garantias de seguridad para el rotor y para la transmision.

## Por Que

| Problema | Solucion |
|----------|----------|
| Hoy solo se ven predicciones de pasos: el usuario corrige el Doppler a mano girando el mando del radio, algo muy dificil en FM y en SSB | Correccion Doppler automatica de bajada y de subida, calculada para cada instante del paso |
| El rotor y el radio no se mueven con el satelite | Apuntado automatico del rotor siguiendo azimut y elevacion en tiempo real |
| Los pasos se calculan para un lugar de ejemplo fijo y no para la estacion del usuario | Todo se calcula con la ubicacion real de la estacion del usuario |
| Los elementos orbitales solo viven en memoria: sin conexion no hay predicciones y no se sabe si estan viejos | Elementos orbitales guardados, con fecha de antiguedad visible, actualizacion segura y modo sin conexion |
| No hay avisos: el usuario pierde pasos buenos | Alertas antes del paso con filtros (elevacion, satelite, franja horaria) |
| Un rotor mal gobernado puede danar la antena o el cableado, y una transmision descontrolada puede interferir | Limites de movimiento, parada de emergencia y liberacion automatica ante fallo |
| Los transpondedores lineales invertidos confunden: al subir la bajada hay que bajar la subida | El programa mantiene la relacion automaticamente al mover el mando del radio |

## Criterios de Exito

> Las cifras de esta lista son **OBJETIVOS declarados**, no medidas ya obtenidas: ninguna se ha medido todavia (la medida de referencia es la Fase 1 para el Doppler y la Fase 5 para el rotor y los tiempos). Si una no se alcanza, se registra el hueco en `DEUDA.md` con su causa; no se rebaja en silencio.

- [ ] El error de la correccion Doppler calculada es menor de 100 Hz en 435 MHz y menor de 40 Hz en 145 MHz respecto de una implementacion de referencia del modelo orbital, en el 100 % de los casos de prueba (al menos 50 instantes repartidos en 10 pasos reales).
- [ ] Durante un paso, la frecuencia de bajada recibida queda dentro de la tolerancia (+/- 200 Hz en FM, +/- 50 Hz en SSB y CW) tras cada actualizacion.
- [ ] El rotor sigue al satelite con un error de apuntado menor de 3 grados cuando su velocidad lo permite, y nunca sale de los limites configurados (0 incumplimientos en las pruebas).
- [ ] El predictor de pasos coincide con la referencia en inicio y fin de paso con un error menor de 30 s y en elevacion maxima con menos de 1 grado.
- [ ] La parada de emergencia detiene el rotor y libera la transmision en menos de 1 s desde que se pulsa.
- [ ] Si falla el radio, el rotor o el calculo en pleno paso, el sistema deja el rotor detenido y avisa en menos de 5 s.
- [ ] La alerta de paso llega con la antelacion configurada, con una desviacion menor de 10 s.
- [ ] Con elementos orbitales de mas de 7 dias, la pantalla lo indica de forma visible y propone actualizar; con mas de 30 dias, el seguimiento automatico exige confirmacion explicita.
- [ ] Sin conexion a Internet, el usuario sigue viendo predicciones y puede seguir satelites con los ultimos elementos guardados.

**Criterios como escenario:**

- [ ] **CUANDO** el usuario elige un satelite y pulsa "Seguir" antes del inicio del paso **ENTONCES** el programa prepara el radio y el rotor, espera la salida del satelite y comienza el seguimiento sin mas pasos.
- [ ] **CUANDO** el satelite alcanza la elevacion minima configurada **ENTONCES** empieza la correccion Doppler y el apuntado del rotor.
- [ ] **CUANDO** el satelite se pone **ENTONCES** el programa detiene la correccion, devuelve el rotor a su posicion de reposo y restaura la configuracion del radio.
- [ ] **CUANDO** el usuario gira el mando de bajada en un transpondedor lineal **ENTONCES** la frecuencia de subida se ajusta sola manteniendo la relacion correcta, directa o invertida.
- [ ] **CUANDO** el usuario pulsa "Parada de emergencia" **ENTONCES** el rotor se detiene, la transmision se libera y el seguimiento queda en pausa hasta que el usuario lo reanude.
- [ ] **CUANDO** el rotor deja de responder **ENTONCES** el seguimiento se pausa, se avisa al usuario y no se mandan mas ordenes de movimiento.

## Restricciones

- Cada usuario controla solo su propio radio y su propio rotor. Las ordenes de movimiento del rotor y las de iniciar, ajustar o reanudar un seguimiento no pueden darse desde la web publica ni desde el movil ni por un invitado u operador remoto de la estacion compartida (solo se ve el estado). La unica orden remota admitida es **detener** (pausa y parada de emergencia), y solo del propietario autenticado, porque reduce el riesgo en lugar de aumentarlo.
- El seguimiento nunca activa el PTT por si mismo: el usuario transmite por los medios de siempre. La transmision remota (si existe) sigue las reglas del PRP de control de radio y del de estacion compartida; este PRP solo anade que la parada de emergencia la libera.
- El limite maximo de transmision continua del proyecto (180 s) sigue vigente y lo hace cumplir la app de casa a traves del coordinador de PTT unico.
- El rotor nunca se mueve sin que el usuario haya configurado y activado ese rotor y sus limites.
- El seguimiento automatico de pasos con rotor (sin que el usuario pulse "Seguir") exige haberlo activado con una confirmacion explicita de que el usuario es responsable de que la zona de giro de la antena este despejada, y la repite cada 24 h de uso.
- Durante el modo demo o la reproduccion del PRP de modo demo no se envia ninguna orden al radio ni al rotor reales.
- No se envian datos personales ni la ubicacion exacta de la estacion a servicios externos; solo se descargan elementos orbitales.
- Debe funcionar en Windows como plataforma principal; Linux y macOS son secundarias.
- No se elimina funcionalidad existente sin aprobacion explicita (Art. 5).

## Dependencias

- PRP de control de radio (`prp-control-rig-hamlib.md`): perfiles de radio, Servicio unico duena del hardware, vigilante de PTT con limite de 180 s y modo Dummy para pruebas.
- PRP de PTT por GPIO y CM108 (`prp-ptt-gpio-cm108.md`) y la Fase 4 del de control de radio: `ICoordinadorPtt` como unico arbitro de transmision (la parada de emergencia lo usa). Si aun no existe, se usa el vigilante de PTT del Servicio y se migra despues.
- PRP de estacion compartida (`prp-estacion-compartida-roles.md`): sus reglas de operadores e invitados remotos limitan lo que pueden ordenar durante un seguimiento (ver Restricciones).
- Coordinacion con el PRP de modo demo (se implementa despues): en demo el seguimiento no toca equipos reales.
- El predictor de pasos y el catalogo de satelites ya existentes en el proyecto.
- Un rotor de antena compatible con el motor de control de rotores, si el usuario quiere apuntado automatico (el Doppler funciona sin rotor).
- Una fuente publica de elementos orbitales (hoy un servicio de CelesTrak).

---

## Comportamiento Esperado

### Flujo Principal

1. El usuario indica la ubicacion de su estacion (cuadricula o coordenadas) y, opcionalmente, conecta el rotor y define sus limites.
2. Abre el panel de satelites: ve la lista de pasos proximos de sus satelites favoritos, con hora de salida y puesta, elevacion maxima y direccion.
3. Elige un paso y un transpondedor (o deja el recomendado) y pulsa "Seguir".
4. Unos minutos antes del paso, el programa pone el radio en el modo correcto para ese transpondedor, aplica el desplazamiento de partida y posiciona el rotor en el punto de salida.
5. Durante el paso, el programa corrige el Doppler de bajada y de subida y mueve el rotor; el usuario puede sintonizar libremente y el programa mantiene la relacion de subida y bajada.
6. Al terminar el paso, el rotor vuelve a reposo y se restaura la configuracion previa del radio; se muestra un resumen del paso.
7. Si el usuario lo ha activado, el programa avisa antes de los pasos que cumplen sus filtros y puede iniciar el seguimiento solo (seguimiento automatico de pasos).

### Casos Limite

- Si no hay radio conectado: se puede seguir el satelite solo con rotor, o solo ver predicciones y la correccion calculada sin aplicarla (modo "solo mostrar").
- Si el radio no admite dos frecuencias a la vez (no tiene modo satelite o VFO dobles): se avisa y se ofrece usar solo la correccion de bajada o dos radios mas adelante (ver Ampliaciones).
- Si el paso cruza el norte y el rotor tiene recorrido limitado: se elige el sentido de giro que evita pasar por el tope y se avisa si el paso no es posible sin salir de los limites.
- Si el satelite pasa casi por el cenit (elevacion cercana a 90 grados): se limita la velocidad exigida al rotor y se avisa de la perdida de apuntado en ese tramo.
- Si el rotor tarda mas de lo previsto en llegar a una posicion: se avisa del retraso, se sigue intentando alcanzar la posicion mas reciente y no se acumulan ordenes viejas.
- Si los elementos orbitales de un satelite no estan disponibles o son muy viejos: se explica y se ofrece actualizar o importar un archivo.
- Si el usuario cambia de perfil de radio durante un seguimiento: el seguimiento se pausa y pide confirmar.
- Si dos pasos se solapan en el tiempo: se avisa y se pide elegir uno.
- Si la fuente de elementos orbitales no responde: se usa la ultima copia valida, se reintenta con espera creciente y se avisa solo cuando la copia envejece.
- Si el programa se cierra durante un paso: el rotor queda detenido y la transmision liberada.
- Si el proceso de la aplicacion muere sin poder limpiar (cierre forzado o caida): el gestor del motor del rotor y el arranque siguiente envian parada; el rotor, si su controlador lo hace, termina el ultimo movimiento ordenado (comportamiento del equipo **no verificado**: se anota en `PENDIENTES.md`).
- Si un operador o invitado remoto de la estacion compartida ordena una frecuencia sobre un VFO controlado por el seguimiento: la orden se rechaza con el motivo "seguimiento activo" y se registra; el usuario local puede girar el mando del radio, que es el unico ajuste manual admitido.
- Si el modo demo se activa durante un seguimiento: el seguimiento se pausa y no vuelve a enviar ordenes a los equipos reales; en demo solo funciona el modo "solo mostrar" o la simulacion.
- Si no hay hora fiable (sin conexion para comprobar el reloj): la comprobacion se omite con aviso, no se bloquea el seguimiento manual y el automatico pide confirmacion.

---

## Delta de Especificacion

> Spec viva `docs/specs/satelites.md` no existe todavia: todo es AÑADIDO. La Fase 0 documenta el comportamiento actual antes de cambiar nada.

**Spec viva afectada:** `docs/specs/satelites.md`

### AÑADIDO

#### Requisito: Correccion Doppler automatica
El sistema DEBE calcular y aplicar al radio la correccion Doppler de bajada y de subida para cada instante del paso, con la precision indicada en los criterios de exito.

- **CUANDO** el seguimiento esta activo y el satelite esta sobre la elevacion minima **ENTONCES** la frecuencia de bajada y la de subida se actualizan a intervalos regulares con la correccion del instante.
- **CUANDO** el satelite se acerca **ENTONCES** la frecuencia recibida es mayor que la nominal y la de subida enviada es menor que la nominal, y al alejarse ocurre lo contrario.
- **CUANDO** la variacion respecto de la ultima orden enviada es menor que el paso minimo configurado **ENTONCES** no se envia una orden nueva al radio.

#### Requisito: Transpondedores y modos
El sistema DEBE soportar satelites de FM, transpondedores lineales directos e invertidos y satelites de datos, con el modo de cada transpondedor correcto en ambos sentidos.

- **CUANDO** el transpondedor es lineal e invertido **ENTONCES** al subir la frecuencia de bajada la de subida baja en la misma cantidad, y el modo de subida es la banda lateral contraria a la de bajada.
- **CUANDO** el transpondedor es de FM **ENTONCES** se usa el modo FM y, si el satelite lo exige, el tono de acceso configurado.
- **CUANDO** el usuario cambia manualmente la frecuencia de bajada **ENTONCES** la de subida se recalcula manteniendo la relacion del transpondedor.

#### Requisito: Apuntado automatico del rotor
El sistema DEBE mover el rotor siguiendo el azimut y la elevacion del satelite durante el paso, con limites configurables y sin acumular ordenes.

- **CUANDO** el seguimiento esta activo **ENTONCES** el rotor recibe la posicion objetivo a intervalos regulares y solo la mas reciente.
- **CUANDO** la posicion objetivo queda fuera de los limites del rotor **ENTONCES** no se envia y se avisa al usuario.
- **CUANDO** termina el paso **ENTONCES** el rotor vuelve a la posicion de reposo configurada.

#### Requisito: Seguridad del rotor y de la transmision
El sistema DEBE ofrecer parada de emergencia y detener rotor y seguimiento ante cualquier fallo, y NO DEBE mover el rotor sin limites configurados.

- **CUANDO** el usuario pulsa "Parada de emergencia" **ENTONCES** el rotor se detiene, la transmision se libera y el seguimiento se pausa.
- **CUANDO** el radio, el rotor o el calculo fallan durante un paso **ENTONCES** el rotor se detiene y el usuario recibe un aviso.
- **CUANDO** el rotor no tiene limites configurados **ENTONCES** el seguimiento del rotor no se puede activar.
- **CUANDO** la aplicacion se cierra durante un seguimiento **ENTONCES** el rotor queda detenido y la transmision liberada.
- **CUANDO** el propietario pulsa "Parada de emergencia" desde la web o el movil **ENTONCES** se detiene el rotor y se pausa el seguimiento igual que en local, y cualquier otra orden de rotor o de seguimiento desde fuera del PC de casa se rechaza y se registra.
- **CUANDO** el usuario activa el seguimiento automatico de pasos con rotor **ENTONCES** se le exige confirmar que la zona de giro esta despejada y se le vuelve a pedir cada 24 h.

#### Requisito: Convivencia con otras funciones de la estacion
El sistema DEBE evitar que otras funciones (control remoto, modo demo, cambio de perfil) interfieran con un seguimiento en curso o lo hagan actuar sobre equipos que no corresponden.

- **CUANDO** un operador o invitado remoto ordena una frecuencia sobre un VFO controlado por el seguimiento **ENTONCES** la orden se rechaza con el motivo y se registra.
- **CUANDO** el modo demo o la reproduccion de sesiones se activan **ENTONCES** el seguimiento se pausa y no envia ordenes al radio ni al rotor reales.
- **CUANDO** la parada de emergencia libera la transmision **ENTONCES** lo hace a traves del coordinador de PTT unico y queda en el registro de transmisiones.

#### Requisito: Predicciones de pasos para la estacion del usuario
El sistema DEBE predecir los pasos con la ubicacion real de la estacion del usuario y permitir filtrar por satelite, elevacion minima y franja horaria.

- **CUANDO** el usuario cambia la ubicacion de su estacion **ENTONCES** las predicciones se recalculan con la nueva ubicacion.
- **CUANDO** el usuario fija una elevacion minima **ENTONCES** solo se listan pasos que la superan.
- **CUANDO** no hay ubicacion configurada **ENTONCES** el sistema pide configurarla y no usa una ubicacion de ejemplo.

#### Requisito: Elementos orbitales guardados y verificados
El sistema DEBE guardar los elementos orbitales en el equipo del usuario, mostrar su antiguedad, validarlos y actualizarlos de forma segura.

- **CUANDO** se descargan elementos orbitales **ENTONCES** se validan antes de sustituir la copia anterior y las lineas corruptas se descartan.
- **CUANDO** no hay conexion **ENTONCES** se usa la ultima copia guardada y se indica su antiguedad.
- **CUANDO** los elementos orbitales de un satelite tienen mas de 30 dias **ENTONCES** el seguimiento automatico pide confirmacion explicita.
- **CUANDO** el usuario importa un archivo de elementos orbitales **ENTONCES** se validan y se anaden a la copia local.

#### Requisito: Alertas de pasos
El sistema DEBE avisar antes de los pasos que cumplan los filtros del usuario.

- **CUANDO** falta el tiempo de antelacion configurado para un paso filtrado **ENTONCES** se muestra una alerta con satelite, hora, elevacion maxima y direccion.
- **CUANDO** el usuario desactiva las alertas **ENTONCES** no se muestra ninguna.
- **CUANDO** hay alerta de un paso y el seguimiento automatico esta activo **ENTONCES** el seguimiento comienza solo sin intervencion.

#### Requisito: Panel de seguimiento
El sistema DEBE ofrecer un panel con vista de cielo, mapa de traza, frecuencias corregidas, estado del radio y del rotor y botones de seguir, pausar y parada de emergencia.

- **CUANDO** hay un seguimiento activo **ENTONCES** el panel muestra azimut, elevacion, distancia, Doppler aplicado, frecuencias de subida y bajada y tiempo restante del paso.
- **CUANDO** el usuario abre el panel por primera vez **ENTONCES** ve un texto de ayuda y un estado vacio que explica los pasos para empezar.

#### Requisito: Registro del paso y modo solo mostrar
El sistema DEBE permitir ver la correccion calculada sin aplicarla al radio ni al rotor, y guardar un resumen de cada paso seguido.

- **CUANDO** el usuario activa el modo "solo mostrar" **ENTONCES** no se envia ninguna orden al radio ni al rotor.
- **CUANDO** termina un paso seguido **ENTONCES** se guarda un resumen con hora, satelite, elevacion maxima y resultado.

---

# PARTE B — COMO (tecnico)

## Contexto Tecnico

### Hallazgos de la investigacion (verificados en el codigo el 2026-11-23)

- `CalculadorOrbital` (532 lineas, `Infraestructura/Satelites`) parsea TLE y calcula `PosicionSatelite` (latitud, longitud, altitud, azimut, elevacion, distancia en km, visible) y `PredecirPasos`. Su cabecera lo declara "SGP4 simplificado" con objetivo de +/- 1 grado y +/- 30 s. **No devuelve velocidad radial ni Doppler**: una busqueda de "Doppler" en todo `src/` no da resultados. Si es o no SGP4 completo, **no verificado**: se mide en la Fase 1.
- `ParsearTle` **no comprueba la suma de verificacion** de las lineas 1 y 2 (no hay referencia a checksum en el fichero).
- `ServicioSatelites` guarda los TLE solo en memoria (`Dictionary<int, Tle>`), con refresco cada 360 min (valor por defecto de `ConfiguracionSatelites`) desde `celestrak.org ... GROUP=amateur`. Sin conexion y sin cache lanza excepcion; no hay antiguedad ni persistencia en disco.
- `SatelitesApiController` usa **Madrid (40.4168, -3.7038) fijo** con un TODO para leer la ubicacion del operador (error funcional real para cualquier otro usuario). **`PanelSatelitesViewModel` del Escritorio tambien trae Madrid fijo** (`_latitudObservador = 40.4168`, verificado el 2026-11-23): hay que corregir los dos sitios (otros paneles con Madrid fijo, como APRS y propagacion, quedan fuera de este PRP y se anotan en `DEUDA.md`).
- `TransponderSatelite` ya tiene `EnlaceSubida`, `EnlaceBajada`, `Modo` e `Invertido`; `CatalogoSatelites` es estatico (ISS, SO-50, AO-91...). Un transpondedor con frecuencia unica no modela un rango de transpondedor lineal (centro y ancho de banda): **a ampliar**. Los tonos de acceso de los satelites FM (por ejemplo para SO-50) **no estan en el catalogo y no se han verificado**: se verifican contra AMSAT en la Fase 2.
- `IControlRotador` y `ClienteRotctld` (376 lineas) existen: `P az el`, `p`, `S` (parada), `K 0.0` como "estacionar" (en rotctld `K` es "park"; su efecto depende del modelo, **no verificado**), polling a 1 s. `PosicionRotador` valida azimut 0 a 360 y elevacion 0 a 90 y lanza excepcion fuera de ese rango, por lo que **no puede representar una elevacion mayor de 90 (maniobra de "flip") ni recorridos de 450 grados**. `ClienteRotctld` esta registrado en DI del Servicio y del Escritorio, pero **ninguna pantalla ni servicio lo usa** (solo el registro). El proceso `rotctld` no lo gestiona nadie: no esta en la copia de WSJT-X (`C:\WSJT\wsjtx\bin` solo trae `rigctld-wsjtx.exe`), asi que se aplicara la misma gestion que el PRP de control de radio a `rotctld` (opcion `-T 127.0.0.1` por analogia, **no verificada para rotctld**: se comprueba en la Fase 3). **Origen del ejecutable `rotctld`:** no verificado; depende de que la distribucion de Hamlib que adopte el PRP de control de radio (que incluye el texto de licencia GPL-2.0 y la oferta de codigo fuente en el instalador) traiga `rotctld.exe`; si no lo trae, el rotor queda como funcion opcional con instrucciones para que el usuario lo instale, y se anota en `PENDIENTES.md`.
- `IControlRig` ya ofrece `CambiarFrecuenciaAsync`, `CambiarFrecuenciaVfoBAsync`, `ActivarSplitAsync`, `CambiarModoAsync`, `CambiarVfoAsync` y el evento `EstadoCambiado`: bastan para bajada en un VFO y subida en el otro y para detectar el giro del mando. No existe el concepto de "radio satelite" con VFO principal y secundario independientes ni de dos radios a la vez; el PRP de control de radio fija un solo `rigctld` y un perfil activo.
- `PanelSatelitesViewModel` (Escritorio) solo lista satelites, transpondedores y pasos. No hay pantalla en el Servicio ni en la Web. No hay ningun campo de satelite en `Qso` (busqueda de `sat_name`, `prop_mode` sin resultados).
- Los tests existentes en `tests/RadioAficionado.Infraestructura.Tests` cubren `Satelites`, `Rotador` y `Rig`; sirven de base de la linea base (Fase 0).
- `IServicioAlertas` evalua spots de DX contra reglas: **no esta pensado para eventos de tiempo**; se reutiliza solo su canal de notificacion si encaja (no verificado), y si no, se crea un servicio de alertas de pasos propio.

### Decisiones tomadas (opciones recomendadas)

| Decision | Eleccion |
|---|---|
| Donde corre el seguimiento | En el Servicio de casa (unica duena del hardware, PRP de control de radio). Escritorio y navegador son clientes |
| Calculo orbital | Medir primero contra referencia. Si el error de Doppler supera el criterio, implementar SGP4 completo propio (algoritmo publico, sin dependencias) y mantener la interfaz actual |
| Doppler | Velocidad radial por derivada numerica de la distancia (paso de 1 s centrado), frecuencia de bajada recibida y subida precompensada |
| Radio | Un solo radio con VFO A (bajada) y VFO B (subida) mediante `IControlRig`. Dos radios, receptor SDR como bajada y modos con radio satelite dedicado quedan como ampliaciones (PRP futuro) |
| Rotor | `rotctld` como proceso gestionado igual que `rigctld`, solo local. Limites obligatorios, velocidad maxima configurable, ordenes por "ultima gana", parada en cualquier fallo |
| Control remoto | Solo lectura del estado desde web y movil. Mover el rotor o transmitir en seguimiento solo desde el PC de casa |
| Persistencia | Sin base de datos: ajustes y resumenes de pasos en JSON local del Servicio, TLE en fichero local validado (como `perfiles-radio.json` del PRP de control de radio) |
| Ubicacion de la estacion | Del perfil de operador (cuadricula Maidenhead o coordenadas); se elimina el valor fijo de Madrid (controlador de la API y panel del Escritorio) |
| Valores por defecto (todos configurables) | Elevacion minima 5 grados; intervalo de actualizacion 1 s (rango 0,2 a 10 s); paso minimo de orden de frecuencia 10 Hz en SSB y CW y 100 Hz en FM; antelacion de alerta 5 min; reposo del rotor en el azimut y elevacion que fije el usuario (sin valor por defecto: se pide al configurar) |
| Transmision y PTT | El seguimiento no activa el PTT. La parada de emergencia libera la transmision llamando al `ICoordinadorPtt` del PRP de control de radio y del de PTT (unico arbitro, limite de 180 s y registro) |
| Control remoto durante el seguimiento | Solo lectura del estado y la orden de detener del propietario; las ordenes de frecuencia de operadores remotos sobre VFO controlados se rechazan |
| Reloj del equipo | Comprobador de hora compartido `IComprobadorRelojSistema` (servidor de hora configurable, sin enviar datos de la estacion, desactivable sin conexion); el primer PRP que se implemente lo crea y el de calidad de decodificadores lo reutiliza con su propio umbral (2 s aqui, 1 s alli) |
| Simulacion de un paso | `TimeProvider` inyectado en el servicio de seguimiento y reloj acelerado sobre el modelo Dummy de Hamlib o un doble propio; no depende del PRP de modo demo (que se implementa despues). La integracion con la radio simulada y el escenario de satelite del modo demo es el PRP futuro de coordinacion |

### Arquitectura Afectada

- **Capa Dominio:** `EstadoSeguimiento` (Inactivo, Preparando, Siguiendo, Pausado, Emergencia, Finalizado), `ConfiguracionSeguimiento` (elevacion minima, intervalo, paso minimo de Hz, reposo, limites), `LimitesRotor`, `TransponderSatelite` ampliado (centro y ancho de banda para lineales, tono de acceso), `PosicionSatelite` ampliada con velocidad radial (o un tipo nuevo `EstadoDopplerSatelite`), interfaces `IServicioSeguimientoSatelite`, `IAlmacenTle`, `IAlertasPasos`, `IComprobadorRelojSistema` (compartida con el PRP de calidad de decodificadores). Consume `ICoordinadorPtt` (Dominio, del PRP de control de radio) y `TimeProvider` (ya registrado en `Infraestructura/ConfiguracionServicios.cs`, verificado). Sin dependencias NuGet nuevas (Art. 22).
- **Capa Aplicacion:** `CalculadorDoppler` (formulas de bajada y subida), `PlanificadorSeguimiento` (secuencia de preparar, seguir, restaurar), `LimitadorRotor` (limites, sentido de giro, cenit, velocidad maxima), `ReglaRelacionTranspondedor` (directo e invertido).
- **Capa Infraestructura:** `CalculadorOrbital` ampliado con velocidad radial (y SGP4 completo si la Fase 1 lo exige), validacion de suma de verificacion en `ParsearTle`, `AlmacenTleEnDisco` (escritura atomica, validacion previa), `ServicioSatelites` con persistencia, antiguedad y reintentos con espera creciente (Art. 19), `ServicioAlertasPasos`.
- **Nativo.Rotador:** `ClienteRotctld` ampliado (lectura de limites y modelo, parada confirmada, manejo de elevacion mayor de 90 y recorrido extendido), `GestorProcesoRotctld` (arranque, vigilancia y parada, con `ArgumentList`, sin shell, solo loopback).
- **Servicio:** `ServicioSeguimientoSatelite` (`BackgroundService` con bucle de intervalo fijo, ordenes con "ultima gana" y tiempo maximo por orden), `SatelitesApiController` corregido (ubicacion real) y ampliado, hub de estado de seguimiento, vistas Razor locales con vanilla JS (i18n y temas), ruta local de parada de emergencia. Vigilante de PTT del PRP de control de radio como segunda barrera.
- **Web publica:** vista de solo lectura del estado de seguimiento por el relay existente (sin ordenes).
- **Escritorio:** `PanelSatelitesViewModel` ampliado con seguimiento, vista de cielo y mapa; consume el Servicio.
- **Mobile:** sin cambios en las fases obligatorias (alertas push a PRP de servicios en linea).

### Modelo de Datos

Sin cambios en base de datos: `SCHEMA.md` no se modifica (contiene solo `Qsos`, `Activaciones` y el contexto de identidad). Los ajustes (`seguimiento-satelites.json`), el resumen de pasos y los TLE (`tle-cache.txt` con fecha) se guardan en la carpeta de datos del Servicio. Los campos de satelite en el contacto (nombre de satelite, modo de propagacion, modo de satelite de ADIF) necesitarian una migracion de la configuracion compartida entre SQLite y Postgres (ADR-008) y quedan fuera, apuntados como PRP futuro.

### Integraciones

- `rotctld` (Hamlib, GPL-2.0, proceso aparte por TCP, igual que `rigctld`; aviso de licencia en "Acerca de" ya cubierto por el PRP de control de radio).
- Fuente de TLE: CelesTrak (hoy) con fuentes alternativas configurables (por ejemplo copia local o archivo importado). Descarga por HTTPS con tamano maximo y tiempo maximo.
- `IControlRig` del PRP de control de radio.
- Referencia de validacion: vectores de prueba publicos del modelo SGP4 (por ejemplo los de Vallado) y pasos reales comparados con una aplicacion de seguimiento de uso habitual; **no verificado que esten ya en el repositorio**: se anaden como datos de prueba en la Fase 1, tras comprobar la licencia o condiciones de uso de esos vectores (no verificada).

### Contrato de Errores

| Escenario | Codigo HTTP | Mensaje / cuerpo |
|-----------|-------------|------------------|
| Satelite, transpondedor o paso no encontrado | 404 | "No encontrado" |
| Parametros invalidos (elevacion, limites, ubicacion) | 400 | Campo y motivo |
| No autenticado / orden de movimiento desde fuera del PC de casa | 401 / 403 | "No autorizado"; se registra |
| Seguimiento ya en curso / paso solapado | 409 | Motivo concreto |
| Radio o rotor no disponible, TLE caducado sin confirmar | 503 | Causa y accion recomendada |
| Limite de comandos superado | 429 | "Demasiados comandos" |
| Error interno | 500 | Mensaje generico, detalle en log con CorrelationId |

### Delta de arquitectura

**Arquitectura vigente afectada:** `ARQUITECTURA.md` (no existe: se crea al archivar con la arquitectura vigente mas este delta; hoy la arquitectura esta en ADR-001 a ADR-008).

- **AÑADIDO:** `CalculadorDoppler`, `PlanificadorSeguimiento`, `LimitadorRotor`, `ReglaRelacionTranspondedor` (Aplicacion); `AlmacenTleEnDisco`, `ServicioAlertasPasos` y `ComprobadorRelojSistema` (Infraestructura); `GestorProcesoRotctld` (Nativo.Rotador, que solo implementa interfaces de Dominio y no referencia Aplicacion ni Infraestructura, ADR-006); `ServicioSeguimientoSatelite` y hub de seguimiento (Servicio); panel de seguimiento (Servicio y Escritorio); ADR-011 o siguiente libre (seguimiento de satelites: calculo, seguridad del rotor y relacion con el relay solo lectura).
- **MODIFICADO:** `CalculadorOrbital` (velocidad radial, checksum, posible SGP4 completo), `ServicioSatelites` (persistencia, antiguedad, reintentos), `SatelitesApiController` y `PanelSatelitesViewModel` (ubicacion real), `TransponderSatelite` y `CatalogoSatelites` (rango lineal y tonos), `ClienteRotctld` y `PosicionRotador` (elevacion mayor de 90 y limites).
- **ELIMINADO:** nada. El valor fijo de Madrid se sustituye, no se borra codigo adicional.

Invariantes: Dominio sin dependencias de infraestructura; la Web publica no accede a hardware (ADR-007) y solo ve estado; `rotctld` solo en loopback; sin SQL (no hay cambios de BD).

---

## Blueprint (Fases)

### Fase 0: Linea base
**Objetivo:** Proteger lo que ya funciona (Art. 5 y 7).
**Entregable:** `docs/specs/satelites.md` con el comportamiento actual (catalogo, TLE en memoria, pasos, controlador con ubicacion fija, cliente de rotor sin uso) y tests de caracterizacion de `CalculadorOrbital`, `ServicioSatelites`, `CatalogoSatelites` y `ClienteRotctld` que pasan antes de cambiar nada.

### Fase 1: Modelo orbital y validacion
**Objetivo:** Tener un calculo de posicion y velocidad radial con precision demostrada.
**Entregable:** velocidad radial en `CalculadorOrbital`; suma de verificacion de TLE; comparacion con vectores de referencia; decision documentada (ADR) de mantener el calculo simplificado o sustituirlo por SGP4 completo segun el criterio de 100 Hz y 40 Hz.
**Depende de:** Fase 0

### Fase 2: Doppler, transpondedores y catalogo
**Objetivo:** Calcular la frecuencia correcta en todos los modos.
**Entregable:** `CalculadorDoppler`, `ReglaRelacionTranspondedor`, catalogo ampliado (rangos lineales, tonos de acceso verificados con AMSAT, satelites de datos, ARISS de voz y APRS de la ISS y balizas de CW con su calendario), offset de calibracion Doppler manual, tests con casos FM, lineal directo, lineal invertido y datos.
**Depende de:** Fase 1

### Fase 3: Rotor seguro
**Objetivo:** Mover el rotor con seguridad.
**Entregable:** `LimitadorRotor`, `PosicionRotador` ampliada, perfil de rotor con capacidades y limites propios (incluidos rotores de solo azimut o de solo elevacion), `GestorProcesoRotctld` (con verificacion de la opcion de escucha solo local y test que lo comprueba, y resolucion documentada del origen de `rotctld.exe`), parada de emergencia, desfase de tiempo del rotor, prueba con un `rotctld` de modelo simulado (Dummy) y con un servidor TCP falso en tests.
**Depende de:** Fase 0

### Fase 4: Elementos orbitales y predicciones
**Objetivo:** Datos orbitales fiables, guardados y con la ubicacion real.
**Entregable:** `AlmacenTleEnDisco` con validacion y escritura atomica, antiguedad, reintentos, importacion de archivo, ubicacion de la estacion desde el perfil del operador, correccion del controlador de la API y del panel del Escritorio, filtros de pasos y perfiles de satelites favoritos, importar y exportar los ajustes y los favoritos.
**Depende de:** Fase 0

### Fase 5: Servicio de seguimiento
**Objetivo:** Unir radio, rotor y calculo en un seguimiento por pasos.
**Entregable:** `ServicioSeguimientoSatelite` y `PlanificadorSeguimiento` sobre `IControlRig` (PRP de control de radio, Fases 2 y 4 ya hechas) con maquina de estados, restauracion del radio al final, modo "solo mostrar", seguimiento del mando en transpondedores lineales, uso de los dos VFO internos de radios con modo satelite, watchdog de fallos y liberacion de PTT por `ICoordinadorPtt`, bloqueo de ordenes remotas de frecuencia sobre VFO controlados, pausa ante cambio de perfil de radio o activacion del modo demo, aviso y eleccion de pasos solapados, resumen de cada paso, simulacion de un paso con reloj acelerado, comprobacion de hora con `IComprobadorRelojSistema`; probado con el modelo Dummy de radio.
**Depende de:** Fases 2, 3 y 4

### Fase 6: Alertas y seguimiento automatico
**Objetivo:** Avisar y, si se desea, seguir solo.
**Entregable:** `ServicioAlertasPasos` con filtros y antelacion; seguimiento automatico de pasos (apagado por defecto); autodiagnostico previo al paso (radio, rotor, antiguedad de TLE y hora), confirmacion periodica del seguimiento automatico con rotor, calendario `.ics` y lista imprimible de pasos; avisos acordes a los temas.
**Depende de:** Fase 5

### Fase 7: Interfaces
**Objetivo:** Que el usuario lo vea y lo use.
**Entregable:** panel en el Servicio (Razor, vanilla JS, vista de cielo y mapa locales, sin CDN), panel en el Escritorio, vista de solo lectura en la Web (sin ubicacion exacta de la estacion, solo azimut, elevacion y estado) con la orden de detener del propietario, atajos de teclado para seguir, pausar y parada de emergencia, modo accesible (avisos sonoros y lectura de pantalla de elevacion y tiempo restante), ayuda y estados vacio, carga y error (Art. 12), i18n (Art. 1), temas de la Regla 2.
**Depende de:** Fase 6

### Fase 8: Cierre
**Objetivo:** Documentar.
**Entregable:** ADR, `docs/specs/satelites.md`, `ARQUITECTURA.md`, CHANGELOG.md, ESTRUCTURA.md, PENDIENTES.md con la prueba real con radio y rotor.
**Depende de:** Fase 7

---

## Pre-Mortem

1. **Riesgo tecnico:** el calculo orbital no tiene la precision que exige el Doppler (la derivada numerica amplifica errores) y el usuario oye la senal desviada cientos de hercios, o el rotor persigue una posicion con retraso acumulado.
2. **Riesgo funcional:** el radio real reacciona mal a las ordenes frecuentes de frecuencia (silencios, pulsos, perdida de modo, o el cambio de VFO durante la transmision desplaza la senal), o el transpondedor invertido se configura al reves y el usuario transmite fuera de la banda del satelite.
3. **Riesgo operativo (seguridad fisica):** el rotor se queda moviendose sin control tras un fallo del programa, choca con un tope o enreda el cable por un cruce del norte; o el radio queda transmitiendo en el seguimiento.

**Mitigaciones:**
- Riesgo 1: medir primero con vectores de referencia (Fase 1) y sustituir por SGP4 completo si no se cumple el criterio; derivada centrada y suavizada; el rotor recibe solo la ultima posicion con limite de velocidad; tests con 50 instantes y 10 pasos.
- Riesgo 2: paso minimo configurable para no enviar ordenes inutiles, frecuencia de actualizacion adaptada al tipo de modo (mas lenta en SSB con transmision), la subida solo se actualiza fuera de transmision o en saltos pequenos, pruebas con el modelo Dummy y tabla de relacion de transpondedores validada por tests de casos conocidos; la prueba con radio real queda como verificacion manual del usuario (PENDIENTES.md).
- Riesgo 3: limites obligatorios, parada ante cualquier excepcion y al cerrar, vigilancia con latido (si el bucle muere, un vigilante independiente envia parada), eleccion del sentido de giro que evita topes, vigilante de PTT de 180 s del PRP de control de radio como segunda barrera, y sin ordenes de movimiento desde la web.

---

## Ampliaciones propuestas (3 rondas)

### Ronda 1 — Lo que falta
- Perfiles de satelite favoritos con filtros (elevacion minima, solo pasos de dia, solo pasos de alta elevacion).
- Importar y exportar los ajustes de seguimiento y los favoritos.
- Calendario de pasos exportable (`.ics`) y lista imprimible.
- Vista de cielo (polar) y mapa de traza con huella de cobertura, con paleta por tema.
- Offset de calibracion Doppler manual (+/- Hz) y desfase de tiempo de seguimiento para compensar la latencia del rotor.
- Atajos de teclado para seguir, pausar y parada de emergencia.

### Ronda 2 — Lo que se escapa a otros
- Seguimiento con dos radios (uno para subida y otro para bajada) y con receptor SDR como bajada: pasa a PRP futuro, porque requiere varios perfiles de radio activos a la vez.
- Radios con modo satelite dedicado (IC-9700, IC-705, FT-847, TS-2000): usar sus dos VFO internos; se incorpora como parte de la Fase 5.
- Soporte de satelites ARISS (voz y APRS de la ISS) y balizas de CW con calendario; se incorpora al catalogo ampliado de la Fase 2.
- Modo accesible: avisos sonoros y lectura de pantalla de la elevacion y el tiempo restante; se incorpora a la Fase 7.
- Rotores de elevacion unica o de azimut unico: perfil de rotor con capacidades y limites propios; se incorpora a la Fase 3.
- Campos de satelite en el log y en ADIF (nombre, modo, propagacion) al guardar un QSO durante un seguimiento: PRP futuro por el cambio en la configuracion compartida del log.

### Ronda 3 — Lo que nadie ha pensado
- Modo simulacion de un paso completo con reloj acelerado, sobre el modelo Dummy de Hamlib o un doble propio (el PRP de modo demo se implementa despues y no es dependencia), para ensayar sin satelite ni hardware; se incorpora en la Fase 5.
- Parada de emergencia remota solo para el propietario (detener nunca aumenta el riesgo) y confirmacion periodica de que la zona de giro esta despejada en el seguimiento automatico; se incorpora en las Fases 5 y 6 (incorporado por el analisis de consistencia).
- Grabacion del paso (frecuencias, posicion, eventos) en el formato de sesiones del PRP de modo demo para reproducirlo despues; PRP futuro de coordinacion con el modo demo.
- Aviso de pasos con riesgo de interferir (por ejemplo ISS en la banda de VHF) segun el pais y la clase de licencia, apoyado en el servicio de cumplimiento existente; PRP futuro.
- Autodiagnostico antes del paso: comprueba radio, rotor, antiguedad de TLE y hora del equipo (un reloj desfasado rompe el Doppler); se incorpora en la Fase 6.
- Aviso de sincronizacion de hora con comparacion contra un servidor de hora y bloqueo del seguimiento si el desfase pasa de 2 s; se incorpora en la Fase 5.
- Telemetria opcional y anonima del error de apuntado y del Doppler para mejorar el modelo: PRP futuro de plataforma.

**Incorporado al alcance:** Ronda 1 completa; de la Ronda 2 los radios con modo satelite, ARISS, accesibilidad y rotores parciales; de la Ronda 3 la simulacion de paso, el autodiagnostico y la comprobacion de hora. **Pasan a PRP futuro (a anotar en `ROADMAP.md`):** seguimiento con dos radios y SDR, campos de satelite en el log, grabacion del paso en formato de sesion, avisos de cumplimiento por pais y telemetria.

Escenarios adicionales de lo incorporado (al Delta de este PRP en la implementacion):

- **CUANDO** el usuario activa el modo simulacion **ENTONCES** el paso se reproduce con reloj acelerado sobre la radio simulada y sin enviar ordenes al rotor real.
- **CUANDO** el reloj del equipo difiere mas de 2 s del servidor de hora **ENTONCES** se avisa y no se inicia el seguimiento automatico.
- **CUANDO** el usuario aplica un desfase de tiempo del rotor **ENTONCES** el apuntado se adelanta o retrasa esa cantidad de segundos.
- **CUANDO** el usuario aplica un offset de calibracion Doppler **ENTONCES** las frecuencias corregidas se desplazan esos hercios sin cambiar la relacion entre subida y bajada.
- **CUANDO** el usuario marca un satelite como favorito con filtros (elevacion minima, solo pasos de dia, solo pasos de alta elevacion) **ENTONCES** las predicciones y alertas usan esos filtros para ese satelite.
- **CUANDO** el usuario exporta sus ajustes de seguimiento y favoritos **ENTONCES** obtiene un fichero que, importado en otro equipo, reproduce esos ajustes sin incluir la ubicacion exacta salvo que el usuario lo elija.
- **CUANDO** el usuario exporta los pasos como calendario **ENTONCES** obtiene un fichero `.ics` con satelite, hora de salida y puesta, elevacion maxima y direccion.
- **CUANDO** el usuario pulsa "Autodiagnostico" antes de un paso **ENTONCES** se comprueban radio, rotor, antiguedad de los elementos orbitales y hora del equipo y se muestra el resultado con la accion recomendada de cada fallo.

---

## Verificacion de Implementacion

- **Calidad de codigo:** compila sin errores ni warnings nuevos; sin `var`; null safety; metodos publicos con `/// <summary>`.
- **Funcionalidad:** cumple todos los Criterios de Exito de la Parte A (Doppler dentro de tolerancia, limites del rotor, parada en menos de 1 s) o registra el hueco en `DEUDA.md` (son objetivos, no medidas previas).
- **Testing:** unitarios (formulas, limites, relacion de transpondedores, validacion de TLE) e integracion (servidor falso de `rotctld`, radio Dummy); todos pasan (`dotnet test`); el test flaky conocido de IA no cuenta como regresion.
- **Convergencia:** el bucle (Paso 4.5) cerro con 0 escenarios del delta sin cubrir y 0 tests rojos.
- **Spec y arquitectura vivas:** `docs/specs/satelites.md` y `ARQUITECTURA.md` sincronizados; `lint_specs.py` sin errores.
- **Integracion:** servicios en DI del Servicio y del Escritorio; sin migraciones; `SCHEMA.md` sin cambios.
- **Seguridad:** `/project:seguridad` ejecutado; ordenes de movimiento no accesibles desde la Web; `rotctld` solo en loopback.
- **Documentacion:** CHANGELOG.md, ESTRUCTURA.md y ADR.
- **Consistencia de nombrado** entre capas (Art. 23) e i18n aplicado (Art. 1).

---

## Aprendizajes

> Se llena DURANTE la implementacion. No borrar.

### Gotchas
- `SatelitesApiController` usa una ubicacion fija (Madrid): las predicciones solo son correctas para ese lugar.
- `PosicionRotador` rechaza elevaciones mayores de 90 y azimut fuera de 0 a 360.
- `ClienteRotctld` esta registrado en DI pero ninguna pantalla lo usa.

### Anti-Patrones Descubiertos
- Estado critico (TLE) solo en memoria, sin antiguedad ni persistencia.
- Parser de TLE sin suma de verificacion.

### Soluciones Utiles
- (pendiente)
