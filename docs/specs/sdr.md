# Especificacion: SDR avanzado (espectro de la senal compleja, demodulacion, varios receptores, fuentes IQ, grabacion y comparticion por la web)

> **Spec viva del PRP `prp-sdr-avanzado`.** Describe el comportamiento ACTUAL del SDR: la parte 1 es la linea base anterior (que ya no es el comportamiento vigente salvo lo que se conserva) y la parte 2 lo construido. Se actualiza al archivar un PRP con delta de SDR. Todo lo que exige un receptor, un radio o una cuenta reales queda en `PENDIENTES.md`.

**Area:** SDR (fuentes IQ, espectro y waterfall, receptores virtuales y demodulacion, grabacion y reproduccion, exploracion, memorias y perfiles, comparticion con invitados)
**Ultima actualizacion:** 2026-11-27 (puesta al dia: pagina web del invitado y panadapter interactivo; antes 2026-11-25, PRP `prp-sdr-avanzado`: fases 0 a 8 construibles sin SDR real)

---

# PARTE 1 — LINEA BASE (antes de este PRP)

## Requisito: Comportamiento conservado

El sistema DEBE conservar `IReceptorSdr` (SoapySDR por P/Invoke), `IConvertidorIqAAudio` (detector de envolvente) y `IServicioWaterfallSdr` por compatibilidad: no se ha borrado nada (Art. 5).

### Escenario: Conversion a magnitud
- **CUANDO** se convierten muestras IQ con `ConvertidorIqAAudio` **ENTONCES** se obtiene la magnitud normalizada de cada par (solo un detector de envolvente; no hay FM, SSB ni CW)

### Escenario: Espectro del waterfall del SDR (corregido el 2026-11-24)
- **CUANDO** `ServicioWaterfallSdr` recibe IQ **ENTONCES** calcula el espectro con una FFT compleja con ventana de Hann (`ProcesadorEspectroIq`), de -fs/2 a +fs/2, sin plegado ni imagenes falsas (antes se calculaba sobre la magnitud)

---

# PARTE 2 — LO CONSTRUIDO

## Requisito: Espectro correcto

El sistema DEBE calcular el espectro y el waterfall a partir de la senal compleja de la fuente, con la frecuencia correcta y sin imagen espejo.

### Escenario: Tono de frecuencia conocida
- **CUANDO** se inyecta un tono a un desplazamiento conocido **ENTONCES** aparece una vez en su frecuencia ABSOLUTA con error menor de una casilla de la transformada y la imagen espejo queda por debajo de -40 dB (medido: error de 0 casillas en la rejilla y imagen a -108 dB con 2048 puntos a 240 kS/s)

### Escenario: Recentrado de la fuente
- **CUANDO** el usuario cambia la frecuencia central **ENTONCES** el eje del espectro se actualiza (cada bloque informa su centro) y los receptores virtuales conservan su frecuencia absoluta (prueba: el pico sigue en la misma frecuencia y el audio del receptor sigue con SINAD mayor de 30 dB)

### Escenario: Paleta por tema
- **CUANDO** el usuario cambia de tema **ENTONCES** el waterfall se redibuja con la rampa del tema activo (`RaTemas.rampaWaterfall`, sin colores fijos en `sdr.css` ni `sdr.js`)

## Requisito: Demodulacion completa

El sistema DEBE demodular AM, FM estrecha, FM ancha, banda lateral superior e inferior y CW con filtro ajustable, silenciador y control automatico de ganancia, y ofrecer reductor de ruido, supresor de impulsos y notch.

### Escenario: Calidad por modo (IQ sintetico sin ruido, 240 kS/s; FM ancha a 960 kS/s)
- **CUANDO** el usuario elige un modo **ENTONCES** el audio supera los 30 dB de SINAD. Medido: AM 61,6 dB (amplitud 0,499 para m = 0,5), FM estrecha 51,5 dB (amplitud 0,599 para 3 kHz de 5 kHz), FM ancha 98,5 dB, USB 69,4 dB, LSB 69,4 dB, CW 66,0 dB
- **CUANDO** el receptor esta en USB y llega un tono en la banda lateral inferior **ENTONCES** se rechaza con 72,5 dB de diferencia

### Escenario: Tono de CW
- **CUANDO** hay una portadora de CW en la frecuencia del receptor con filtro de 500 Hz **ENTONCES** se oye un tono de 700 Hz con error de 0,000 Hz (medido por barrido fino) y una portadora 300 Hz fuera cae al menos 30 dB por debajo

### Escenario: Cambio de ancho en caliente
- **CUANDO** el usuario cambia el ancho del filtro **ENTONCES** los coeficientes se sustituyen sin cortar la senal (el audio sigue con SINAD mayor de 30 dB y sin NaN); un ancho mayor que el diseno de las etapas reconstruye la cadena

### Escenario: Silenciador
- **CUANDO** la potencia del canal baja del umbral **ENTONCES** el audio se silencia con histeresis, retencion y rampa de 5 ms (portadora de -6 dBFS abierta con -9,0 dB de audio; de -66 dBFS cerrada con menos de -70 dB)

### Escenario: Reductor de ruido, supresor de impulsos y notch
- **CUANDO** se activa el reductor de ruido (NLMS en realzador de lineas) sobre un tono con ruido **ENTONCES** el SINAD mejora (+13,8 dB con la senal de prueba del bloque y +3,5 dB en el canal con SNR de 10 dB)
- **CUANDO** se activa el supresor de impulsos (a tasa completa, antes de diezmar) con impulsos de amplitud 30 **ENTONCES** el SINAD pasa de 9,1 a 30,1 dB
- **CUANDO** se configura un notch de audio **ENTONCES** atenua 69 dB el tono elegido y 0,01 dB uno a 2 kHz; con frecuencia 0 se apaga (reversible)

## Requisito: Varios receptores virtuales

El sistema DEBE permitir varios receptores simultaneos sobre el mismo flujo IQ, cada uno con frecuencia, modo, ancho, volumen y destino propios, sin interferirse.

### Escenario: Tres receptores a la vez
- **CUANDO** hay un receptor AM, uno USB y uno FM sobre tres senales **ENTONCES** cada uno demodula la suya con SINAD mayor de 30 dB (AM 55,2 dB, USB 68,2 dB, FM 51,3 dB medidos)

### Escenario: Limites y rechazos
- **CUANDO** se pide un receptor fuera del ancho capturado **ENTONCES** se rechaza con 400 y el motivo "recentre la fuente"; **CUANDO** se supera el maximo (8 por defecto) o la carga estimada **ENTONCES** se rechaza con 409 y el motivo, sin afectar a los demas; **CUANDO** la carga supera el 60 % se reduce la resolucion del espectro y se avisa antes de rechazar
- **CUANDO** se elimina un receptor **ENTONCES** se liberan sus recursos y su audio se detiene

### Escenario: Perdidas
- **CUANDO** el motor no da abasto (cola de 16 bloques llena) o la fuente salta de secuencia **ENTONCES** se cuentan las muestras perdidas, se avisa y la fuente nunca se bloquea

### Rendimiento medido (equipo de desarrollo, sin hardware: ver `PENDIENTES.md` para la medicion de 10 minutos)
- 4 receptores (AM, FM estrecha, USB, CW) y espectro a 2,4 MS/s: 3 s de senal procesadas en 0,81 a 1,60 s segun la carga de la maquina (27 % a 53 % del tiempo real), 0 muestras perdidas; carga media medida por el motor 45 % a 49 %

## Requisito: Destinos de audio y decodificacion

El sistema DEBE enviar el audio de cada receptor al altavoz, a un decodificador, a una grabacion o a un invitado sin duplicar el calculo.

### Escenario: Varios destinos
- **CUANDO** un receptor tiene altavoz y decodificador **ENTONCES** el motor emite el audio a 48 000 Hz y, remuestreado una vez, a 12 000 Hz (relacion 4:1 verificada, SINAD de 1 kHz mayor de 30 dB a 12 kHz)
- **CUANDO** el destino es un decodificador **ENTONCES** el Servicio lo conecta a un `CanalDecodificacion` del modo digital elegido (uno por modo) y los mensajes llegan por `HubSdr.Decodificacion`

## Requisito: Fuentes de senal intercambiables

El sistema DEBE aceptar como fuente un receptor fisico, uno por red, un archivo de grabacion y un generador sintetico, con reintentos de espera creciente.

### Escenario: Fuentes
- **CUANDO** el usuario elige la fuente **ENTONCES** puede ser: generador sintetico (modo demo), SoapySDR (`FuenteIqSoapy`), `rtl_tcp` (`FuenteIqRtlTcp`), programa externo de una lista cerrada (`rtl_sdr`, `rx_sdr`, `hackrf_transfer`, `airspy_rx`, `sdrplay_rx`, `FuenteIqProcesoExterno`), TCI (`FuenteIqTci`), HPSDR protocolo 1 (`FuenteIqHpsdr`) o archivo (`FuenteIqArchivo`)
- **CUANDO** la fuente por red no responde **ENTONCES** pasa a Reintentando con el motivo y la espera crece 1, 2, 4... hasta 30 s; una sesion que llego a entregar datos reinicia la espera; los fallos de protocolo (cabecera que no es `RTL0`, formato TCI no admitido) pasan a Error sin reintentar
- **CUANDO** la fuente es un archivo **ENTONCES** se puede pausar, avanzar y retroceder

### Escenario: Correcciones de frecuencia
- **CUANDO** se configura un desvio en ppm **ENTONCES** un tono de referencia aparece en su frecuencia nominal (sin corregir: error de 1450 Hz con 10 ppm a 145 MHz; corregido: menos de una casilla)
- **CUANDO** se configura un conversor **ENTONCES** el eje muestra la frecuencia real (`real = hardware x (1 + ppm x 10^-6) + oscilador`) y los cambios de frecuencia se traducen al hardware

## Requisito: Grabacion y reproduccion de senal

El sistema DEBE grabar la senal completa y el audio demodulado en formatos abiertos con metadatos y reproducirlos fielmente.

### Escenario: Formatos y fidelidad
- **CUANDO** el usuario graba **ENTONCES** se escribe SigMF (`.sigmf-data` cf32 y `.sigmf-meta` con frecuencia, tasa, hora y segmentos si cambia la frecuencia) o WAV de dos canales con fragmento `auxi`
- **CUANDO** se reproduce una grabacion SigMF **ENTONCES** el audio y las lineas de espectro son IGUALES bit a bit a los del directo con el mismo motor

### Escenario: Disco y archivos danados
- **CUANDO** el disco libre queda por debajo de 1 GB **ENTONCES** la grabacion se detiene sola con el motivo y el archivo queda integro; antes de grabar se estima el espacio por hora y se avisa si no alcanza para una
- **CUANDO** un archivo esta incompleto o con la cabecera sin completar **ENTONCES** se reproduce hasta donde es valido y se indica

### Escenario: Historial circular
- **CUANDO** el usuario pulsa "Guardar lo ultimo" **ENTONCES** se guardan los ultimos segundos en SigMF (en cs16, con tope de memoria de 256 MB); **CUANDO** salta un spot de DX en la banda capturada (`AlSpotAsync`) se guarda sin intervencion

## Requisito: Memorias, perfiles y exploracion

El sistema DEBE ofrecer memorias de frecuencias con importacion y exportacion, perfiles que restauran fuente y receptores, y exploracion de rangos con silenciador.

### Escenario: Memorias
- **CUANDO** el usuario guarda una memoria **ENTONCES** conserva frecuencia, modo, ancho, grupo y notas, y se exporta e importa en JSON y CSV sin perder datos (lineas invalidas se cuentan y se saltan)

### Escenario: Exploracion con silenciador
- **CUANDO** se lanza la exploracion de un rango **ENTONCES** se detiene en la senal que supera el umbral y continua al desaparecer (prueba: se detiene en 7,130 MHz y sigue despues)

### Escenario: Perfiles
- **CUANDO** se aplica un perfil **ENTONCES** se conecta su fuente con su correccion y se recrean sus receptores

## Requisito: Compartir el receptor por la web

El sistema DEBE permitir compartir el receptor con invitados con sesion de Identity, sin abrir puertos de entrada, con espectro filtrado y un receptor virtual propio por invitado.

### Escenario: Invitacion y union
- **CUANDO** el propietario crea una invitacion **ENTONCES** recibe un token firmado (HMAC-SHA256, con caducidad y limites) que se muestra una sola vez y no se guarda; solo se persisten identificadores y caducidad en `invitaciones-sdr.json`
- **CUANDO** el invitado la presenta por `HubRelaySdr` (con `[Authorize]`, comprobacion de origen y longitudes) **ENTONCES** el Servicio la valida; hasta 3 oyentes por defecto (o los que admita la subida con 64 kbit/s por oyente del codec de respaldo)
- **CUANDO** el invitado se conecta **ENTONCES** ve el espectro filtrado a sus bandas (el resto, a -120 dB) y tiene su receptor virtual propio limitado a esas bandas (recorte al borde de banda con aviso)

### Escenario: Seguridad
- **CUANDO** un invitado envia frecuencia central, ganancia, grabar, cerrar o cualquier comando fuera de la lista cerrada **ENTONCES** se rechaza con 403 y se audita (0 casos que cambien la fuente en las pruebas)
- **CUANDO** supera 20 comandos por segundo **ENTONCES** se limita con 429 (en la Web y en el Servicio)
- **CUANDO** se revoca o se expulsa **ENTONCES** el invitado se corta al instante y su receptor se libera; la revocacion sobrevive a un reinicio; los registros no contienen tokens ni direcciones de red
- **CUANDO** supera la cuota de tiempo (60 min por defecto) o de datos **ENTONCES** se le corta con aviso; **CUANDO** la invitacion caduca deja de funcionar sin accion del propietario (comprobacion cada segundo)
- **CUANDO** el propietario amplia las bandas mas alla de las de aficionado **ENTONCES** se muestra el aviso legal de su region y se exige confirmacion explicita (redaccion provisional)
- **CUANDO** se desconecta la fuente o el modo demo la pausa **ENTONCES** los invitados reciben "Estacion no disponible" y las nuevas uniones se rechazan con 503
- El SDR es de solo recepcion: no usa `ICoordinadorPtt`

## Requisito: Panel de SDR

El sistema DEBE ofrecer un panel con espectro, waterfall, receptores virtuales, grabacion y comparticion, con ayuda y estados vacio, carga y error.

### Escenario: Pantallas
- **CUANDO** el usuario abre el panel sin fuente **ENTONCES** ve un estado vacio que explica como conectar; **CUANDO** hay un error de fuente **ENTONCES** ve la causa y la accion recomendada; el estado se dice con texto o simbolo (`[OK]`, `[X]`, `[...]`, `[REC]`, `[SILENCIADO]`), no solo con color
- La pantalla Razor `/{cultura}/Operacion/Sdr` (es y en, 124 claves `Sdr_*`, tokens de tema, operable con teclado: flechas para sintonizar, Intro para crear un receptor en el centro, lectura de frecuencia y modo en una region `aria-live`) y el panel de Escritorio (receptores virtuales, modo demo y audio local con NAudio)

## Requisito: Pagina web del invitado

El sistema DEBE ofrecer en la Web una pagina de solo escucha para el invitado de un SDR compartido, con controles limitados por la invitacion y sin exponer el token.

### Escenario: Unirse
- **CUANDO** el invitado con sesion abre `/Sdr/Invitado?propietario=...&token=...` y pulsa Unirse
- **ENTONCES** la pagina se une por `HubRelaySdr`, muestra panadapter y waterfall de solo escucha y reproduce el audio G.711 del relay con un colchon de 120 ms; el token se guarda solo en `sessionStorage` y se retira de la URL (tambien se acepta `#token=`)
- **Test:** tests/RadioAficionado.Web.Tests/Sdr/SdrInvitadoPaginaTests.cs

### Escenario: Controles limitados
- **CUANDO** el invitado cambia frecuencia, modo o ancho de su receptor virtual
- **ENTONCES** la pagina solo ofrece lo que permite la invitacion y limita los comandos a unos 14 por segundo
- **Test:** tests/RadioAficionado.Web.Tests/Sdr/SdrInvitadoPaginaTests.cs

### Escenario: Estados
- **CUANDO** la sesion esta vacia, cargando, en error, caducada, revocada, expulsada, sin cuota, con la estacion completa o no disponible
- **ENTONCES** la pagina lo explica con texto (no solo color), con la marca ETER, sin script en linea y con `Cache-Control: no-store` y `Referrer-Policy: no-referrer`
- **Test:** tests/RadioAficionado.Web.Tests/Sdr/SdrInvitadoPaginaTests.cs

## Requisito: Panadapter interactivo

El sistema DEBERIA ofrecer un panadapter con espectro y waterfall que se maneje con raton y teclado y use los tokens del tema.

### Escenario: Gestos
- **CUANDO** el usuario hace clic en el espectro, Ctrl+clic o clic derecho, arrastra o usa la rueda
- **ENTONCES** se sintoniza el receptor activo, se crea un receptor nuevo, se desplaza el espectro o se hace zoom en el cursor; arrastrar los bordes del filtro cambia su ancho
- **Test:** tests/RadioAficionado.Servicio.Tests/Sdr/SdrPanadapterTests.cs

### Escenario: Teclado y marcas
- **CUANDO** el usuario usa flechas, +, -, 0, Inicio o corchetes
- **ENTONCES** sintoniza, hace zoom o cambia el paso con anuncios en una region `aria-live`; se dibujan marcas de bandas, memorias y receptores con texto, picos mantenidos y contraste del waterfall ajustable
- **Test:** tests/RadioAficionado.Servicio.Tests/Sdr/SdrPanadapterTests.cs

---

# Contrato de errores de `/api/sdr/*`

| Escenario | Codigo | Cuerpo |
|---|---|---|
| Parametros invalidos (frecuencia, modo, ancho, host, puerto, ejecutable no permitido) | 400 | Campo y motivo |
| No autorizado (no es loopback o falta `X-Panel-Rig`) / comando de invitado no permitido | 403 | "No autorizado." |
| Receptor, grabacion, memoria o archivo no encontrado | 404 | "No encontrado." |
| Limite de receptores o de oyentes, grabacion ya en curso, historial apagado | 409 | Motivo concreto |
| Fuente no disponible | 503 | Causa y accion recomendada |
| Demasiados comandos de un invitado | 429 | "Demasiados comandos." |
| Error interno | 500 | Mensaje generico (el detalle va al registro) |

# Limites conocidos (ver `DEUDA.md` y `PENDIENTES.md`)

- Nada de lo anterior se ha probado con un SDR, una emisora, un TNC o una cuenta externa reales: SoapySDR, `rtl_tcp`, TCI y HPSDR solo contra servidores o simuladores propios.
- WebRTC con un par por invitado (`GestorParesWebRtc`) y el codec de baja tasa (Opus) NO estan construidos: el audio de invitados va por el relay en G.711 mu-law a 8 kHz (64 kbit/s), no menos de 32 kbit/s.
- La pagina web del invitado y el panadapter interactivo estan construidos (2026-11-27); sin probar con un navegador real ni con invitados reales (`PENDIENTES.md`).
- FM ancha con estereo y nombre de emisora, el clic para sintonizar el radio fisico por `IControlRig` (el clic crea un receptor virtual), el pellizco tactil y las marcas de spots sobre el espectro quedan pendientes; las bandas del panadapter son orientativas.
