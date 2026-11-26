# PRP: SDR avanzado (demodulacion completa, varios receptores, fuentes IQ por red, grabacion y compartir por la web)

**Fecha:** 2026-11-23
**Autor:** Claude (con Felipe Costales)
**Estado:** Borrador (decisiones tomadas con las opciones recomendadas, Regla 1 del proyecto)
**Veredicto:** go
**Proyecto:** RadioAficionado

---

# PARTE A — QUE (sin tecnologia)

## Objetivo

Que el radioaficionado use un receptor SDR dentro de la aplicacion como en los mejores programas del sector: ver un espectro correcto, escuchar varias senales a la vez con demodulacion de calidad (AM, FM estrecha y ancha, banda lateral y CW), grabar lo que pasa por el receptor y reproducirlo despues, conectar receptores de varias marcas (incluidos los que se comunican por red) y, si quiere, compartir su receptor por la web con otras personas con limites y control.

## Por Que

| Problema | Solucion |
|----------|----------|
| Hoy el SDR solo muestra un espectro, no se puede escuchar nada: no hay demodulacion de audio | Demodulacion completa con ajustes de ancho de banda, silenciador y control automatico de ganancia |
| El espectro que se dibuja se calcula sobre la envolvente de la senal y no sobre la senal compleja: aparece plegado y con imagenes falsas | Espectro correcto, con prueba que lo demuestra con tonos de frecuencia conocida |
| Solo se puede escuchar un punto del espectro y solo hay un receptor | Varios receptores virtuales a la vez dentro del mismo ancho de banda capturado |
| Solo se admite una familia de dispositivos | Fuentes adicionales: receptores por red de uso habitual en radioaficion y archivos de grabacion |
| No se puede grabar lo que ocurre ni revisarlo despues | Grabacion de la senal completa y del audio, y reproduccion como si fuese un receptor real |
| El SDR no alimenta a los decodificadores digitales | Cada receptor virtual puede enviar su audio a un decodificador (FT8, WSPR, CW, etc.) |
| Nadie mas puede usar mi receptor aunque yo este fuera | Compartir el receptor por la web con invitados, con limites, cuotas y revocacion inmediata |
| Compartir un receptor plantea riesgos de seguridad, de ancho de banda y legales | Roles, limites, filtro de bandas y avisos legales por pais |

## Criterios de Exito

> Las cifras de esta lista son **OBJETIVOS declarados**, no medidas ya obtenidas: ninguna se ha medido todavia (la base de rendimiento se mide en la Fase 1 y el equipo de referencia se documenta entonces). Si una no se alcanza, se registra el hueco en `DEUDA.md` con su causa; no se rebaja en silencio.

- [ ] Una senal de prueba (tono puro a un desplazamiento conocido) aparece en el espectro en la posicion correcta, con un error menor de 1 casilla de la transformada y sin imagen espejo con mas de -40 dB respecto al tono.
- [ ] En senales sinteticas sin ruido, la demodulacion de AM, FM estrecha, FM ancha, banda lateral superior e inferior y CW da una relacion senal a ruido y distorsion mayor o igual a 30 dB (distorsion total menor del 3 %).
- [ ] Un tono CW de 700 Hz se recupera con un error menor de 1 Hz con el filtro estrecho activo.
- [ ] Con 4 receptores virtuales activos a una tasa de muestreo de 2,4 millones de muestras por segundo, hay 0 perdidas de muestras en 10 minutos en el equipo de referencia (se mide en la Fase 1 y se documenta el equipo).
- [ ] Desde el cambio de frecuencia de un receptor virtual hasta oir el audio nuevo pasan menos de 150 ms (percentil 95), y la latencia de audio total es menor de 200 ms.
- [ ] La reproduccion de una grabacion de senal produce el mismo espectro y las mismas decodificaciones que en directo (comparacion exacta con una grabacion de prueba).
- [ ] Un invitado nunca puede cambiar la frecuencia central, la ganancia ni cerrar el receptor del propietario (0 casos en las pruebas de seguridad).
- [ ] Al revocar una invitacion, el invitado pierde el audio y el espectro en menos de 5 s.
- [ ] El audio de cada invitado consume menos de 32 kbit/s de subida del propietario con el codec de baja tasa (condicionado a que su dependencia supere la verificacion del Art. 22; con el codec actual de 64 kbit/s el limite de invitados se recalcula con esa tasa) y el numero de invitados simultaneos nunca supera el limite configurado (por defecto 3).
- [ ] Antes de grabar, la aplicacion estima el espacio por hora y avisa si el disco libre no alcanza para 1 hora; si el disco queda con menos de 1 GB libre, la grabacion se detiene sola.

**Criterios como escenario:**

- [ ] **CUANDO** el usuario crea un receptor virtual en una frecuencia y modo **ENTONCES** oye la senal demodulada y ve su marca en el espectro.
- [ ] **CUANDO** el usuario crea un segundo receptor virtual **ENTONCES** ambos suenan o se envian a destinos distintos sin interferirse.
- [ ] **CUANDO** el usuario pulsa "Grabar" **ENTONCES** la senal se guarda con su frecuencia, tasa y hora en un archivo que se puede reproducir y exportar.
- [ ] **CUANDO** el usuario invita a alguien **ENTONCES** esa persona ve el espectro y escucha su propio receptor virtual con los limites fijados, sin acceso al control del hardware.
- [ ] **CUANDO** el receptor se desconecta o se agota el disco **ENTONCES** la aplicacion cierra la grabacion con integridad y avisa.

## Restricciones

- Solo recepcion: no se transmite con el SDR en este PRP.
- El receptor lo controla un solo programa a la vez; los demas actuan como clientes.
- Compartir por la web nunca abre puertos en la casa del usuario accesibles desde Internet: toda la comunicacion con la web sale desde la casa. Solo se admiten escuchas locales en la propia maquina (loopback) o en la red local cuando la fuente lo exige (por ejemplo, un receptor de la familia HPSDR).
- Los invitados, sus roles y sus invitaciones siguen el modelo del PRP de estacion compartida cuando este exista; este PRP solo define lo especifico del SDR (espectro, receptor virtual por invitado, bandas) y una invitacion minima transitoria.
- Por defecto, solo se comparten las bandas de aficionado de la region del usuario; ampliar esa lista requiere una accion explicita con aviso legal.
- Los programas de referencia (GQRX, SDR++, SDR Console, OpenWebRX+) se estudian como inspiracion de uso; no se copia su codigo, que tiene licencias que no lo permiten (en particular OpenWebRX+, AGPL-3.0).
- Debe funcionar en Windows como plataforma principal; Linux y macOS son secundarias.
- No se elimina funcionalidad existente sin aprobacion explicita (Art. 5).

## Dependencias

- PRP de control de radio (`prp-control-rig-hamlib.md`): una app de casa unica duena del hardware, relay hacia la web, seguridad remota y ruta local de aprobacion.
- PRP de estacion compartida y roles (`prp-estacion-compartida-roles.md`): define roles (solo escucha), invitaciones con caducidad, tope de oyentes de audio y el reparto por grupo y permiso en los hubs de la Web; el SDR compartido se acopla a el (ver Decisiones). Dicho PRP traslada al de SDR el acceso anonimo de solo escucha, que aqui queda fuera de alcance (solo invitados con sesion).
- PRP de calidad de decodificadores (`prp-calidad-decodificadores.md`): `CanalDecodificacion` es el consumidor de decodificacion por flujo; el destino "decodificador" de un receptor virtual lo usa.
- Sistema de temas (`prp-sistema-temas-ux`) para el espectro y los paneles nuevos (paletas por tema).
- Un receptor SDR fisico para la prueba real (en las pruebas automaticas se usan fuentes sinteticas y archivos de grabacion).
- La web publica en produccion (ham.felcos.es) para compartir.

---

## Comportamiento Esperado

### Flujo Principal

1. El usuario abre el panel de SDR y elige una fuente: un receptor conectado, un receptor por red o un archivo de grabacion.
2. Configura frecuencia central, ancho capturado y ganancia; ve el espectro y el waterfall correctos.
3. Hace clic en una senal: se crea un receptor virtual con el modo sugerido por el plan de bandas y su ancho de filtro; ajusta ancho, silenciador y control automatico de ganancia.
4. Anade mas receptores virtuales (por ejemplo, uno en FT8 enviado al decodificador y otro escuchando una repetidora).
5. Pulsa "Grabar" para guardar la senal o el audio; despues puede reproducirla, exportarla y compartirla.
6. Si quiere compartir, crea una invitacion con limites (numero de oyentes, tiempo, bandas) y envia el enlace; ve quien esta conectado y puede expulsarlo o revocar.
7. Con una grabacion circular activa, puede guardar "lo que acaba de pasar" con un solo clic, o dejar que un aviso (por ejemplo un spot de DX) la guarde sola.

### Casos Limite

- Si el dispositivo se desenchufa mientras se escucha: se avisa, se detienen los receptores virtuales sin dejar procesos ni audio colgados y se ofrece reconectar.
- Si hay mas receptores virtuales de los que el equipo puede mantener: se rechaza el siguiente con el motivo y se muestra el uso de CPU; nunca se pierden muestras del resto.
- Si el usuario pide un receptor fuera del ancho capturado: se avisa y se ofrece recentrar.
- Si la grabacion llena el disco: se detiene y se cierra el archivo correctamente.
- Si un invitado intenta salir de las bandas permitidas: el receptor se limita al borde y se avisa al invitado.
- Si la subida del propietario no alcanza para los oyentes actuales: se baja la calidad del audio antes de rechazar a nadie, y se avisa.
- Si se pierde la conexion con la web: los invitados ven "estacion no disponible", sin que el receptor local se vea afectado.
- Si dos programas intentan abrir el mismo receptor fisico: el segundo recibe un aviso claro y no lo abre.
- Si un archivo de grabacion esta incompleto o danado: se reproduce hasta donde sea valido y se indica.
- Si se activa el modo de baja tasa de datos (conexion movil): se reduce el espectro compartido (menos resolucion y menos imagenes por segundo).

---

## Delta de Especificacion

> Spec viva `docs/specs/sdr.md` no existe todavia: todo es AÑADIDO. La Fase 0 documenta el comportamiento actual antes de cambiar nada.

**Spec viva afectada:** `docs/specs/sdr.md`

### AÑADIDO

#### Requisito: Espectro correcto
El sistema DEBE calcular el espectro y el waterfall a partir de la senal compleja del receptor, con la frecuencia correcta y sin imagenes espejo falsas.

- **CUANDO** se inyecta un tono a un desplazamiento conocido **ENTONCES** aparece una sola vez en la posicion correcta con un error menor de una casilla.
- **CUANDO** el usuario cambia la frecuencia central **ENTONCES** el eje del espectro se actualiza y los receptores virtuales conservan su frecuencia absoluta.
- **CUANDO** el espectro se muestra con un tema distinto **ENTONCES** la paleta de colores del waterfall sigue el tema elegido.

#### Requisito: Demodulacion completa
El sistema DEBE demodular AM, FM estrecha, FM ancha, banda lateral superior, banda lateral inferior y CW, con ancho de filtro ajustable, silenciador y control automatico de ganancia.

- **CUANDO** el usuario elige un modo para un receptor virtual **ENTONCES** el audio resultante cumple la calidad de los criterios de exito para ese modo.
- **CUANDO** el usuario cambia el ancho del filtro **ENTONCES** el cambio se oye en menos de 150 ms sin interrumpir el audio.
- **CUANDO** la senal baja del umbral del silenciador **ENTONCES** el audio se silencia y vuelve al subir.
- **CUANDO** el usuario activa reductor de ruido, supresor de impulsos o notch **ENTONCES** el audio resultante mejora en la senal de prueba con ruido y el cambio es reversible.

#### Requisito: Varios receptores virtuales
El sistema DEBE permitir varios receptores virtuales simultaneos dentro del mismo ancho capturado, cada uno con frecuencia, modo, ancho, volumen y destino propios.

- **CUANDO** el usuario crea un receptor virtual **ENTONCES** aparece su marca en el espectro y puede ajustarlo de forma independiente.
- **CUANDO** hay mas receptores de los que el equipo soporta **ENTONCES** se rechaza el nuevo con el motivo y los demas no pierden muestras.
- **CUANDO** el usuario elimina un receptor virtual **ENTONCES** se liberan sus recursos y su audio se detiene.

#### Requisito: Destinos de audio y decodificacion
El sistema DEBE enviar el audio de cada receptor virtual al altavoz, a un decodificador digital, a una grabacion o a un invitado.

- **CUANDO** un receptor virtual se dirige a un decodificador **ENTONCES** el decodificador recibe el audio a la tasa que necesita (12 000 Hz por defecto) a traves del canal de decodificacion por flujo y los mensajes decodificados aparecen como los de la radio.
- **CUANDO** un receptor virtual tiene varios destinos **ENTONCES** todos reciben el mismo audio sin duplicar el calculo.

#### Requisito: Fuentes de senal intercambiables
El sistema DEBE aceptar como fuente de senal el receptor fisico, un receptor por red de uso habitual en radioaficion, un archivo de grabacion y un generador de senales sinteticas.

- **CUANDO** el usuario cambia de fuente **ENTONCES** los receptores virtuales y la grabacion siguen funcionando con la nueva fuente sin cambiar de pantalla.
- **CUANDO** la fuente es un archivo de grabacion **ENTONCES** se puede pausar, avanzar y volver atras.
- **CUANDO** la fuente por red no responde **ENTONCES** se muestra el motivo y se reintenta con espera creciente y con tope.

#### Requisito: Grabacion y reproduccion de senal
El sistema DEBE grabar la senal completa y el audio demodulado en formatos abiertos, con metadatos de frecuencia, tasa y hora, y reproducirlas fielmente.

- **CUANDO** el usuario graba **ENTONCES** el archivo incluye frecuencia central, tasa de muestreo, formato y hora de inicio.
- **CUANDO** se reproduce una grabacion **ENTONCES** el espectro y las decodificaciones coinciden con los de la grabacion original.
- **CUANDO** el disco libre queda por debajo del minimo **ENTONCES** la grabacion se detiene y el archivo queda integro.
- **CUANDO** el usuario exporta una grabacion **ENTONCES** se genera un archivo legible por otros programas de SDR de uso habitual.

#### Requisito: Grabacion circular con disparo
El sistema DEBE mantener, si el usuario lo activa, un historial circular reciente de la senal y guardarlo bajo demanda o por un aviso.

- **CUANDO** el usuario pulsa "Guardar lo ultimo" **ENTONCES** se guardan los ultimos minutos configurados con su frecuencia y hora.
- **CUANDO** salta un aviso configurado (por ejemplo un spot de DX en la banda capturada) **ENTONCES** se guarda el historial sin intervencion.

#### Requisito: Acompanamiento del radio (panadapter)
El sistema DEBE poder mostrar la frecuencia del radio sobre el espectro del SDR y sintonizarla con un clic cuando hay radio conectado.

- **CUANDO** hay radio y SDR conectados **ENTONCES** el espectro marca la frecuencia del radio y se actualiza al cambiarla.
- **CUANDO** el usuario hace clic derecho en una senal **ENTONCES** el radio se sintoniza a esa frecuencia, con confirmacion si la banda no esta permitida por su licencia.

#### Requisito: Correcciones de frecuencia
El sistema DEBE permitir corregir el desvio del receptor y aplicar desplazamientos de conversores externos.

- **CUANDO** el usuario configura un desplazamiento de conversor **ENTONCES** el eje muestra la frecuencia real de la senal.
- **CUANDO** el usuario aplica una correccion de desvio en partes por millon **ENTONCES** un tono de referencia aparece en su frecuencia nominal.

#### Requisito: Exploracion y memorias
El sistema DEBE ofrecer memorias de frecuencias y exploracion de rangos con silenciador.

- **CUANDO** el usuario lanza la exploracion de un rango **ENTONCES** se detiene en las senales que superan el umbral y continua al desaparecer.
- **CUANDO** el usuario guarda una memoria **ENTONCES** conserva frecuencia, modo, ancho y nombre, y se puede importar y exportar.

#### Requisito: Compartir el receptor por la web
El sistema DEBE permitir compartir el receptor por la web con invitados, sin abrir puertos en casa, con espectro compartido y un receptor virtual propio por invitado.

- **CUANDO** el propietario crea una invitacion con limites **ENTONCES** solo quien la presente y haya iniciado sesion puede conectarse, hasta el limite de oyentes.
- **CUANDO** un invitado se conecta **ENTONCES** ve el espectro y escucha su propio receptor virtual dentro de las bandas permitidas.
- **CUANDO** el propietario revoca una invitacion o expulsa a un invitado **ENTONCES** este deja de recibir datos en menos de 5 s.
- **CUANDO** la invitacion caduca **ENTONCES** deja de funcionar sin accion del propietario.

#### Requisito: Seguridad y limites de la comparticion
El sistema DEBE validar y limitar toda accion de los invitados, aislarlos del control del hardware y registrar los accesos sin datos sensibles.

- **CUANDO** un invitado envia un comando fuera de los permitidos (frecuencia central, ganancia, grabacion, cierre) **ENTONCES** se rechaza y se registra.
- **CUANDO** un invitado supera la cuota de tiempo o de datos **ENTONCES** se le corta con un aviso.
- **CUANDO** el usuario amplia las bandas compartidas mas alla de las de aficionado **ENTONCES** se muestra un aviso legal por pais y se exige confirmacion explicita.
- **CUANDO** un invitado supera 20 comandos por segundo **ENTONCES** se limita y se registra.
- **CUANDO** el Servicio de casa se reinicia **ENTONCES** las invitaciones revocadas antes del reinicio siguen sin funcionar y los registros no contienen tokens ni direcciones de red.
- **CUANDO** el modo demo del PRP de modo demo se activa **ENTONCES** el receptor fisico se desconecta, el reparto a invitados se pausa con el aviso "estacion no disponible" y ninguna invitacion llega al SDR real.

#### Requisito: Rendimiento y degradacion elegante
El sistema DEBE vigilar su carga y degradarse sin perder muestras ni colgarse.

- **CUANDO** la carga de proceso supera el limite configurado **ENTONCES** se reduce la resolucion del espectro y se avisa antes de rechazar receptores.
- **CUANDO** la subida de red es insuficiente **ENTONCES** se reduce la calidad del audio compartido antes de expulsar a nadie.

#### Requisito: Panel de SDR
El sistema DEBE ofrecer un panel con espectro, waterfall, lista de receptores virtuales, grabacion y comparticion, con ayuda y estados vacio, carga y error.

- **CUANDO** el usuario abre el panel sin fuente **ENTONCES** ve un estado vacio que explica como conectar un receptor o abrir una grabacion.
- **CUANDO** ocurre un error de fuente **ENTONCES** el panel muestra causa y accion recomendada.

---

# PARTE B — COMO (tecnico)

## Contexto Tecnico

### Hallazgos de la investigacion (verificados en el codigo el 2026-11-23)

- **Que demodula hoy `ConvertidorIqAAudio`:** solo calcula la **magnitud** `sqrt(I^2+Q^2)` de cada muestra, la escala por una ganancia y la normaliza a [0, 1]. Es, como mucho, un detector de envolvente (AM sin quitar la componente continua). No hay FM, SSB ni CW, ni filtrado, ni cambio de frecuencia, ni diezmado.
- **Que hace `ServicioWaterfallSdr`:** convierte IQ a esa magnitud, la pasa a 16 bits y alimenta `ProcesadorEspectro.Procesar(ReadOnlySpan<short>)`, que trabaja con muestras **reales**. Es decir, el waterfall del SDR es el espectro de la envolvente, **no el espectro de la senal compleja**: el eje de frecuencia (`frecuencia central +/- tasa/2`) no corresponde a lo dibujado. Es un **defecto funcional** (deducido del codigo; **no verificado visualmente** con un SDR real). La Fase 0 lo reproduce con un test de caracterizacion y la Fase 1 lo corrige.
- **No se demodula audio en ninguna parte:** `PanelSdrViewModel` solo se suscribe a `MuestrasRecibidas` para escribir un log de nivel Trace; no hay salida de audio ni receptores virtuales.
- **Un solo receptor:** `IReceptorSdr` es un singleton con un dispositivo y un flujo (`CF32` en `ReceptorSoapySdr`). El flujo entrega `double[] MuestrasI/MuestrasQ` por bloque (se convierte desde el buffer nativo de floats): cada bloque reserva dos arreglos de `double`, lo que a 2,4 MS/s son decenas de MB por segundo de memoria gestionada (**no medido**; se mide en la Fase 1).
- **SoapySDR via P/Invoke** (`SoapySdrNativo`, biblioteca `SoapySDR`). **No se ha verificado que la biblioteca nativa ni los modulos de dispositivo vayan empaquetados**: no hay ningun `SoapySDR*.dll` en el arbol de codigo. Sin la biblioteca, el receptor no conecta (se evalua el mensaje de error en la Fase 0).
- **Servicio registra el SDR (`AgregarCapaDeSdr()`) pero nadie lo usa alli:** `IReceptorSdr` solo se consume en `PanelSdrViewModel` (Escritorio). El relay a la Web (`ClienteRelaySignalR`) solo retransmite el waterfall de **audio** (`IServicioWaterfall`, limitado a unos 8 imagenes por segundo), no el del SDR.
- **WebRTC actual:** `AdaptadorWebRtcAudio` (SIPSorcery 6.2.4) mantiene **una sola** `RTCPeerConnection`: sirve a un unico par, no a varios invitados. Ademas anuncia **solo PCMU (G.711 mu-law, 64 kbit/s mas cabecera RTP)**, verificado en el codigo el 2026-11-23: el objetivo de menos de 32 kbit/s por invitado exige otro codec (por ejemplo Opus), cuya disponibilidad en SIPSorcery o como paquete aparte **no esta verificada** y que, si requiere un paquete NuGet nuevo, pasa por la verificacion del Art. 22.
- **Web:** `HubTunelServicio` (autenticado por clave API del Servicio, no por sesion de usuario) recibe `ReportarLineaEspectro` y reenvia al navegador; `HubRelayRig` exige `[Authorize]`. El PRP de estacion compartida cambia ese reparto a grupos por estacion y permiso. `SCHEMA.md` contiene `usuarios.region_itu`: sirve para elegir las bandas compartidas por defecto.
- **Cumplimiento:** `IServicioCompliance` y `PlanDeBandaItu` ya conocen planes de banda por region ITU (a reutilizar para bandas compartidas y marcas del espectro).
- **Dsp:** `Nativo.Dsp` tiene `TransformadaCooleyTukey`, `TransformadaFftw3` (nativo opcional), `VentanasDsp` y `ProcesadorEspectro`. `TransformadaCooleyTukey.Calcular` recibe `ReadOnlySpan<double>` **real** y `ProcesadorEspectro.Procesar` recibe `ReadOnlySpan<short>` (verificado el 2026-11-23): hace falta una transformada de entrada compleja nueva; si `TransformadaFftw3` la admite, **no verificado** (Fase 1).
- Decodificadores digitales (`IDecodificadorDigital`) reciben `MuestraAudio` de 16 bits a 12 000 Hz por defecto: el canal virtual debe poder entregar ese formato.

### Decisiones tomadas (opciones recomendadas)

| Decision | Eleccion |
|---|---|
| Duena del SDR | El Servicio de casa (misma regla que el radio en el PRP de control de radio). El motor de receptores es una biblioteca reutilizable; solo una aplicacion abre un dispositivo a la vez, con aviso si otra lo tiene |
| Fuente de senal | Interfaz comun `IFuenteIq` con cuatro implementaciones: SoapySDR (se mantiene como principal), TCI, archivo de grabacion y generador sintetico. HPSDR (protocolos 1 y 2) como fase opcional |
| TCI frente a SoapySDR | **No sustituir**: SoapySDR ya existe y cubre RTL-SDR, Airspy, HackRF, SDRplay, PlutoSDR, LimeSDR (a verificar por controlador). TCI se anade porque es un protocolo abierto de texto y binario sobre WebSocket, implementable sin dependencias nativas, y lo usan receptores y programas de uso habitual (ExpertSDR, Thetis, entre otros: **a confirmar en la Fase 5**). HPSDR se evalua en la Fase 8 |
| Demodulacion | Cadena DSP propia en C# (oscilador, mezclador, diezmado, filtro de canal, demodulador, AGC, silenciador), sin dependencias nuevas. Referencias de diseno: tecnicas de dominio publico; el codigo de GQRX, SDR++ y OpenWebRX+ no se copia |
| Formatos de grabacion | SigMF (abierto: datos y metadatos JSON) como formato principal y WAV de dos canales con metadatos como exportacion de compatibilidad (convencion de otros programas de SDR: **a verificar en la Fase 4**) |
| Compartir | El Servicio demodula un receptor virtual por invitado (el navegador no demodula). Espectro del Servicio a la Web por `HubTunelServicio` (clave API) y de la Web a los invitados por `HubRelaySdr` (sesion de Identity). Audio por WebRTC con un par por invitado mediante un gestor de pares `GestorParesWebRtc` **unico y compartido con el PRP de estacion compartida** (que tambien necesita un par por oyente): el primero que se implemente lo crea y el otro lo reutiliza. Respaldo de audio comprimido por el relay si falla la conexion directa (**a evaluar**) |
| Invitaciones | Se acopla al PRP de estacion compartida: una invitacion de SDR es una invitacion con rol "solo escucha" y permisos `VerEspectro` y `EscucharAudio` (mas el permiso del receptor virtual propio), en su tabla `invitaciones_estacion` (codigo con hash y sal, nunca en claro). Como el PRP de SDR se implementa antes, la Fase 7 define la interfaz `IProveedorInvitacionesSdr` con una implementacion minima transitoria (token firmado con caducidad emitido y validado por el Servicio; lista de revocacion persistida en `invitaciones-sdr.json` solo con identificadores y caducidad, nunca los tokens) que se sustituye por la de estacion compartida cuando exista, sin cambiar la politica de limites. ADR-007: la Web solo enruta |
| Roles | Minimos en este PRP: propietario e invitado de escucha. El modelo general (operador, multioperador, cuotas globales, plantillas) es de `prp-estacion-compartida-roles`; no se duplica aqui |
| Codec de audio para invitados | PCMU actual como respaldo (64 kbit/s). Codec de baja tasa (Opus) solo si su dependencia es mantenida, sin vulnerabilidades y de nuget.org (Art. 22); si no se aprueba, el objetivo de 32 kbit/s se descarta y se registra en `DEUDA.md` |
| Ubicacion de componentes (ADR-006) | Bloques DSP y transformada compleja en `Nativo.Dsp` (rendimiento y `unsafe`); `FuenteIqSoapy`, `FuenteIqSintetica` y `MotorReceptores` en `Nativo.Sdr` (hardware y DSP; solo implementan interfaces de Dominio). Fuentes TCI, HPSDR y de archivo, grabadores, reproductor y politica de comparticion no son nativos: van en `Infraestructura/Sdr` y `Aplicacion` |
| Bandas compartidas por defecto | Las bandas de aficionado de la region ITU del usuario (de `PlanDeBandaItu`) |

### Arquitectura Afectada

- **Capa Dominio:** `IFuenteIq` (con bloques de muestras `ReadOnlyMemory<float>` entrelazadas, no `double[]`), `ModoDemodulacion`, `ConfiguracionCanalReceptor` (frecuencia absoluta, modo, ancho, silenciador, AGC, destinos), `ICanalReceptor`, `IMotorReceptores`, `IGrabadorIq`, `IReproductorIq`, `InvitacionSdr`, `LimitesComparticionSdr`, `IServicioComparticionSdr`. `IReceptorSdr` y `IConvertidorIqAAudio` se mantienen (compatibilidad).
- **Capa Aplicacion:** casos de uso de crear y gestionar receptores virtuales, grabar y reproducir, explorar, crear y revocar invitaciones; `PoliticaComparticionSdr` (cuotas, bandas permitidas, rechazo de comandos).
- **Nativo.Dsp:** bloques DSP nuevos (`OsciladorNumerico`, `Diezmador`, `FiltroFir`, `DemoduladorAm`, `DemoduladorFm`, `DemoduladorBandaLateral`, `DemoduladorCw`, `ControlAutomaticoGanancia`, `Silenciador`, `ReductorRuido`, `SupresorImpulsos`, `Notch`, `Remuestreador`) y transformada compleja para el espectro.
- **Nativo.Sdr (ADR-006: solo hardware y DSP, interfaces de Dominio):** `FuenteIqSoapy` (adaptador de `ReceptorSoapySdr`), `FuenteIqSintetica`, `MotorReceptores`, `ServicioWaterfallSdr` corregido, bloqueo de dispositivo entre aplicaciones.
- **Infraestructura (`Sdr/`):** `FuenteIqTci`, `FuenteIqArchivo`, `FuenteIqHpsdr` (opcional), `GrabadorIqSigMf`, `GrabadorIqWav`, `GrabadorAudioDemodulado`, `GrabadorCircular`, `ReproductorIq`, `ProveedorInvitacionesSdrMinimo`.
- **Servicio:** `HubSdr` (`/hubs/sdr`), API de SDR, ampliacion del relay para el espectro del SDR y los canales de invitados, `GestorParesWebRtc` (compartido con estacion compartida), vistas Razor locales (vanilla JS, i18n, temas, sin CDN), registro del SDR realmente en uso.
- **Web publica:** `HubRelaySdr` con `[Authorize]` (sesion de Identity) y comprobacion de origen y antiforgery en los puntos de entrada web de invitados, vista de invitado, limites de comandos; sin acceso a hardware. El espectro llega a la Web por el canal existente `HubTunelServicio` (clave API del Servicio).
- **Escritorio:** `PanelSdrViewModel` ampliado con receptores virtuales, grabacion y comparticion (cliente del Servicio, o local si el usuario no usa el Servicio).
- **Mobile:** sin cambios en las fases obligatorias (escucha de invitado en el movil queda para el PRP del movil).

### Modelo de Datos

Sin cambios en base de datos: `SCHEMA.md` no se modifica. Ajustes y memorias en JSON local del Servicio (`sdr.json`, `memorias-sdr.json`); grabaciones en una carpeta configurable con cuota; invitaciones transitorias como tokens firmados con lista de revocacion persistida en `invitaciones-sdr.json` (solo identificadores y caducidad, nunca los tokens; asi un reinicio no reactiva una invitacion revocada) hasta que las sustituya la tabla de invitaciones del PRP de estacion compartida. Esto evita tocar la configuracion EF compartida entre SQLite y Postgres (ADR-008) y la linea base de migraciones pendiente.

### Integraciones

- SoapySDR y sus modulos de dispositivo (Boost; biblioteca y modulos externos al repositorio; aviso de licencias de terceros en "Acerca de").
- TCI por WebSocket (`System.Net.WebSockets`, nativo de .NET); servidor TCI falso en los tests.
- HPSDR por UDP (fase opcional; probado solo contra un simulador).
- SigMF y WAV como formatos de intercambio con otros programas.
- Relay existente: Web (WSS) <-> Servicio, clave API del propietario; invitados con sesion de Identity.
- WebRTC con SIPSorcery (ya en el proyecto).
- `IControlRig` (panadapter) y `IDxCluster`/`IServicioCompliance` (marcas en el espectro y bandas).

### Contrato de Errores

| Escenario | Codigo HTTP | Mensaje / cuerpo |
|-----------|-------------|------------------|
| Parametros invalidos (frecuencia fuera del ancho, modo, ancho de filtro) | 400 | Campo y motivo |
| No autenticado / invitacion invalida, caducada o revocada / comando de invitado no permitido | 401 / 403 | "No autorizado"; se registra |
| Receptor, grabacion o invitacion no encontrada | 404 | "No encontrado" |
| Dispositivo ocupado por otra aplicacion / limite de receptores o de oyentes alcanzado | 409 | Motivo concreto |
| Fuente no disponible (dispositivo, biblioteca nativa o servidor TCI) | 503 | Causa y accion recomendada |
| Limite de comandos superado | 429 | "Demasiados comandos" |
| Error interno | 500 | Mensaje generico, detalle en log con CorrelationId, sin tokens |

### Delta de arquitectura

**Arquitectura vigente afectada:** `ARQUITECTURA.md` (no existe: se crea al archivar con la arquitectura vigente mas este delta; hoy la arquitectura esta en ADR-001 a ADR-008).

- **AÑADIDO:** `IFuenteIq` y sus implementaciones (`FuenteIqSoapy`, `FuenteIqSintetica` y `MotorReceptores` en Nativo.Sdr; TCI, HPSDR, archivo, grabadores y reproductor en Infraestructura), bloques DSP en Nativo.Dsp, `HubSdr`, `GestorParesWebRtc` (compartido), `HubRelaySdr` en la Web, `PoliticaComparticionSdr`, `IProveedorInvitacionesSdr`; ADR para SDR (fuentes IQ, demodulacion propia, formatos de grabacion y modelo de comparticion sin tablas).
- **MODIFICADO:** `ServicioWaterfallSdr` (de espectro de la envolvente a espectro de la senal compleja); `PanelSdrViewModel` (de visor a panel completo); `ClienteRelaySignalR` (retransmite tambien el espectro del SDR y los canales de invitados); `AdaptadorWebRtcAudio` se mantiene para el control de radio y se anade el gestor de varios pares compartido; el reparto de espectro a invitados respeta los grupos y permisos del PRP de estacion compartida.
- **ELIMINADO:** nada. `ConvertidorIqAAudio` y `IReceptorSdr` se mantienen por compatibilidad; si quedan sin uso se propone su retirada en `PENDIENTES.md`, sin borrarlos.

Invariantes: Dominio sin dependencias de infraestructura; la Web no accede a hardware (ADR-007) ni demodula; el Servicio no abre puertos accesibles desde Internet (solo loopback o red local cuando la fuente lo exige); sin SQL concatenado (no hay cambios de BD).

---

## Blueprint (Fases)

### Fase 0: Linea base
**Objetivo:** Proteger lo que ya funciona (Art. 5 y 7) y documentar el defecto del espectro.
**Entregable:** `docs/specs/sdr.md` con el comportamiento actual (conversion a magnitud, espectro de la envolvente, un solo receptor, sin audio) y tests de caracterizacion de `ConvertidorIqAAudio`, `ServicioWaterfallSdr` y `ReceptorSoapySdr` (con la capa nativa sustituida por un doble). Un test de caracterizacion deja constancia del defecto del espectro. Se anota en `PENDIENTES.md` la prueba con un SDR real y el empaquetado de SoapySDR.

### Fase 1: Nucleo DSP, espectro correcto y medidas
**Objetivo:** Espectro correcto y base de rendimiento.
**Entregable:** transformada compleja en `Nativo.Dsp` (la actual solo admite entrada real); `ServicioWaterfallSdr` corregido (con el test del tono como criterio); `IFuenteIq` con bloques de `float` y `FuenteIqSintetica`; medicion de memoria y CPU a 2,4 MS/s con el equipo de referencia documentado.
**Depende de:** Fase 0

### Fase 2: Demoduladores
**Objetivo:** Audio de calidad en todos los modos.
**Entregable:** bloques DSP, demoduladores AM, FM estrecha, FM ancha, banda lateral superior e inferior y CW, AGC, silenciador, reductor de ruido, supresor de impulsos y notch; tests con senales sinteticas y los umbrales de SINAD y distorsion.
**Depende de:** Fase 1

### Fase 3: Motor de receptores virtuales y destinos
**Objetivo:** Varios receptores a la vez con destinos.
**Entregable:** `MotorReceptores` con canal por receptor, salida de audio local, envio a decodificadores a 12 000 Hz (via `CanalDecodificacion` del PRP de calidad de decodificadores, o un adaptador minimo si aun no existe), limite de receptores segun carga con reduccion de resolucion del espectro antes de rechazar receptores, correcciones de frecuencia (desvio y conversor), exploracion y memorias con importacion y exportacion.
**Depende de:** Fase 2

### Fase 4: Grabacion y reproduccion de IQ
**Objetivo:** Grabar y reproducir con fidelidad.
**Entregable:** `GrabadorIqSigMf`, `GrabadorIqWav`, `GrabadorCircular`, `FuenteIqArchivo` con pausa, avance y retroceso, `GrabadorAudioDemodulado`, cuota de disco aviso previo y parada, reproduccion hasta donde un archivo incompleto es valido, exportacion legible por otros programas; test de equivalencia espectro y decodificacion entre directo y reproduccion.
**Depende de:** Fase 1

### Fase 5: Fuente TCI
**Objetivo:** Receptores por red.
**Entregable:** `FuenteIqTci` (verificacion del protocolo contra su documentacion oficial), reintentos con espera creciente (Art. 19), servidor TCI falso para tests; prueba real anotada en `PENDIENTES.md`.
**Depende de:** Fase 1

### Fase 6: Servicio dueno, interfaces y acompanamiento del radio
**Objetivo:** Que el usuario lo use desde todas las pantallas.
**Entregable:** el Servicio es dueno del SDR con bloqueo entre aplicaciones, `HubSdr`, panel Razor y panel de Escritorio, panadapter con clic para sintonizar via `IControlRig`, marcas de plan de banda y de spots de DX, grabacion circular y guardado por aviso, arrastre de los bordes del filtro sobre el espectro, atajos de teclado (sintonia fina, modo, silenciador), operacion por teclado y lectura de frecuencia y modo por lector de pantalla, ayuda y estados vacio, carga y error (Art. 12), i18n (Art. 1), temas de la Regla 2 con paletas de datos (incluida la apta para daltonismo).
**Depende de:** Fases 3 y 4 (y PRP de control de radio, Fase 2)

### Fase 7: Compartir por la web
**Objetivo:** Compartir el receptor con control y seguridad.
**Entregable:** `GestorParesWebRtc` (compartido con estacion compartida, y codec de baja tasa solo si pasa el Art. 22), espectro compartido por el relay, `IProveedorInvitacionesSdr` (implementacion transitoria con revocacion persistida, o la del PRP de estacion compartida si ya existe), cuotas y expulsion, filtro de bandas con aviso legal por pais, limites de comandos, auditoria sin tokens, `HubRelaySdr` con `[Authorize]` y CSRF, modo de baja tasa de datos; `/project:seguridad` al terminar.
**Depende de:** Fase 6 (y PRP de control de radio, Fase 4)

### Fase 8 (opcional): Fuente HPSDR
**Objetivo:** Receptores de la familia HPSDR.
**Entregable:** `FuenteIqHpsdr` de los protocolos 1 y 2 con simulador para tests; si el alcance crece, se extrae a un PRP propio.
**Depende de:** Fase 5

### Fase 9: Cierre
**Objetivo:** Documentar.
**Entregable:** ADR, `docs/specs/sdr.md`, `ARQUITECTURA.md`, CHANGELOG.md, ESTRUCTURA.md, PENDIENTES.md con pruebas reales, aviso de licencias de terceros.
**Depende de:** Fases 7 y 8

---

## Pre-Mortem

1. **Riesgo tecnico:** el rendimiento no alcanza (arreglos de `double` por bloque, varios canales a 2,4 MS/s) y se pierden muestras o se disparan las pausas del recolector de basura; o la biblioteca nativa de SoapySDR no esta o no coincide con la version esperada.
2. **Riesgo funcional:** la demodulacion suena mal en senales reales (ruido, fading, frecuencia mal centrada) aunque pase con senales sinteticas; o el protocolo TCI de un fabricante difiere de la documentacion.
3. **Riesgo operativo y legal:** compartir el receptor expone la casa (ancho de banda de subida, CPU) o permite escuchar servicios que no se deben retransmitir; o una grabacion llena el disco del usuario.

**Mitigaciones:**
- Riesgo 1: `IFuenteIq` con `float` y buffers reciclados, medicion en la Fase 1 antes de construir el resto, limite de receptores segun carga con degradacion elegante, contadores de perdida de muestras visibles, y mensaje claro y guia de instalacion si falta SoapySDR (Art. 19).
- Riesgo 2: pruebas con grabaciones reales aportadas (ademas de las sinteticas, anotadas en `PENDIENTES.md` para escucha del usuario), parametros por modo configurables con preajustes, y TCI verificado contra la documentacion oficial con un servidor falso; la prueba con receptor real queda como verificacion manual del usuario.
- Riesgo 3: sin puertos entrantes, cuotas y limites por defecto conservadores (3 oyentes, 32 kbit/s por oyente), bandas compartidas limitadas por defecto a las de aficionado de la region, aviso legal por pais con confirmacion (redaccion final a revisar por el usuario, `PENDIENTES.md`), revocacion en menos de 5 s, cuota de disco con parada automatica y aviso previo.

---

## Ampliaciones propuestas (3 rondas)

### Ronda 1 — Lo que falta
- Reductor de ruido, supresor de impulsos y notch, ademas del silenciador y el AGC base.
- Panadapter con la frecuencia del radio y clic derecho para sintonizarlo.
- Correccion de desvio por ppm y desplazamiento de conversores y transversores externos.
- Memorias de frecuencias con importacion y exportacion y exploracion de rangos con silenciador.
- Grabacion de audio demodulado ademas de la senal completa.
- Arrastrar los bordes del filtro en el espectro para cambiar el ancho; atajos de teclado para sintonia fina, modo y silenciador.
- FM ancha con estereo y nombre de emisora cuando la senal lo permita (a evaluar).

### Ronda 2 — Lo que se escapa a otros
- Marcas del plan de bandas por region ITU y de spots de DX sobre el espectro (como SDR Console).
- Formatos de intercambio abiertos para grabaciones y para memorias, de modo que se lleve lo grabado a otros programas.
- Compartir al estilo de los receptores web publicos: sala con invitados y un unico espectro, con expulsion y cuotas (se incorpora, con limites por defecto bajos).
- Modo de baja tasa de datos para invitados en conexion movil (menos resolucion y menos imagenes por segundo).
- Accesibilidad: sintonia y modo operables por teclado, lectura de la frecuencia y del modo por lector de pantalla y paletas de espectro aptas para daltonismo (Regla 2).
- Varios dispositivos SDR a la vez y listado publico de receptores compartidos: PRP futuro (el listado publico exige moderacion y privacidad).
- Escucha de invitado desde el movil: PRP futuro del movil.

### Ronda 3 — Lo que nadie ha pensado
- Grabacion circular con disparo: guardar "lo que acaba de pasar" a mano o por un aviso (por ejemplo un spot de DX); se incorpora.
- Aviso legal por pais y filtro de bandas compartidas con confirmacion explicita; se incorpora.
- Fuente de senal en archivo y generador sintetico que sirven tambien al modo demo y a los tests sin hardware (PRP de modo demo); se incorpora.
- Skimmer de banda: decodificar FT8 y CW en todos los canales de una banda a la vez desde un solo SDR y reportar a PSKReporter: PRP futuro.
- Calibracion automatica del desvio con una senal de referencia conocida (baliza horaria, emisora de FM): PRP futuro.
- El SDR como sensor de propagacion: medir el ruido y la fuerza de balizas para alimentar el analizador de propagacion existente: PRP futuro.
- Telemetria opcional y anonima de rendimiento (perdidas de muestras, carga): PRP futuro de plataforma.

**Incorporado al alcance:** la Ronda 1 completa (salvo estereo de FM ancha, a evaluar en la Fase 2), las marcas de plan de banda y spots, la comparticion tipo sala con limites bajos, el modo de baja tasa, la accesibilidad, la grabacion circular con disparo, el aviso legal y filtro de bandas, y la fuente de archivo y sintetica para el modo demo. **Pasan a PRP futuro (a anotar en `ROADMAP.md`):** varios dispositivos y listado publico, escucha de invitado en el movil, skimmer de banda, calibracion automatica, SDR como sensor de propagacion y telemetria.

---

## Verificacion de Implementacion

- **Calidad de codigo:** compila sin errores ni warnings nuevos; sin `var`; null safety; metodos publicos con `/// <summary>`; sin asignaciones en el camino caliente del DSP.
- **Funcionalidad:** cumple todos los Criterios de Exito de la Parte A (espectro correcto, SINAD, perdidas de muestras, latencia, seguridad de invitados).
- **Testing:** unitarios (bloques DSP, demoduladores, cuotas, politica de comparticion) e integracion (fuentes falsas, servidor TCI falso, relay); todos pasan (`dotnet test`); el test flaky conocido de IA no cuenta como regresion.
- **Convergencia:** el bucle (Paso 4.5) cerro con 0 escenarios del delta sin cubrir y 0 tests rojos.
- **Spec y arquitectura vivas:** `docs/specs/sdr.md` y `ARQUITECTURA.md` sincronizados; `lint_specs.py` sin errores.
- **Integracion:** servicios en DI de Servicio y Escritorio; sin migraciones; `SCHEMA.md` sin cambios.
- **Seguridad:** `/project:seguridad` ejecutado tras la Fase 7; 0 tokens en registros; invitado sin acceso al hardware.
- **Documentacion:** CHANGELOG.md, ESTRUCTURA.md, ADR, avisos de licencias de terceros.
- **Consistencia de nombrado** entre capas (Art. 23) e i18n aplicado (Art. 1).

---

## Aprendizajes

> Se llena DURANTE la implementacion. No borrar.

### Gotchas
- El espectro del SDR se calcula sobre la magnitud de la senal, no sobre la senal compleja.
- `AdaptadorWebRtcAudio` mantiene un unico par: no sirve para varios invitados.
- `IReceptorSdr` entrega `double[]` por bloque: coste de memoria a alta tasa.
- No hay biblioteca nativa de SoapySDR en el repositorio.

### Anti-Patrones Descubiertos
- SDR registrado en el Servicio pero sin ningun consumidor alli.
- Relay que retransmite el waterfall de audio pero no el del SDR.

### Soluciones Utiles
- (pendiente)
