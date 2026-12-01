# Modos digitales: RadioAficionado frente a DM-780 (HRD)

> Fecha: 2026-11-30. Fase A1 del plan de cierre. Fuente: lectura del codigo de `RadioAficionado.Nativo.ModosDigitales` (18 decodificadores registrados) y de `ModoOperacion`. No se ha medido contra senales reales.

## Correccion de lo dicho antes

El "18 decodificadores" **no equivale a 18 modos utilizables con emisoras reales**. Se distinguen tres niveles:

| Nivel | Significado | Modos |
|---|---|---|
| **Codificacion correcta, demodulador simple** | Tabla y codificacion estandar (Morse, Baudot, Varicode), pero SIN recuperacion de reloj de simbolo ni correccion de frecuencia (AFC). Funciona con senal limpia y alineada (banco sintetico); con una emisora real es dudoso | CW, RTTY, PSK31, PSK250 |
| **Aproximado** | Detecta los tonos, pero NO implementa la codificacion del modo (entrelazado, FEC convolucional, varicode propio). No decodifica una emisora real | Olivia (Walsh-Hadamard "simplificada"), Thor y DominoEX (la diferencia de tonos IFK se mapea a ASCII), FSQ y MFSK128 (tono a ASCII directo, "sin FEC") |
| **Solo simbolos** | Detecta los simbolos, no entrega texto | JT65, JT9, Q65, WSPR, FT2 |
| **Otros** | FT8, FT4, JS8 (motor propio, ver PRP calidad-decodificadores), SSTV | Medidos aparte |

## Matriz frente a los modos de DM-780

| Modo de DM-780 | Estado aqui | Brecha |
|---|---|---|
| CW | Real | Pocas |
| RTTY | Real | Falta AFSK/FSK variantes y 45/50/75 baud medidas |
| PSK31 / PSK250 | Real | |
| PSK63, PSK125 | Real (2026-11-30, nucleo comun con AFC y sincronismo) | Contrastar con fldigi |
| **QPSK31/63/125** | Experimental (2026-11-30): Viterbi K=5 sobre el nucleo comun | Polinomios y mapa de fases sin verificar contra senal real |
| **Contestia** | Solo en el enum | **Falta** |
| **MT63** | Solo en el enum | **Falta** |
| **Hell (Feld, PSK, FM, Hell80)** | Solo en el enum | **Falta** |
| **Throb** | Solo en el enum | **Falta** |
| **MFSK4 a 64** | Solo en el enum (MFSK128 aproximado) | **Falta** |
| Olivia | Aproximado | Hay que rehacerlo con el algoritmo real |
| Thor | Aproximado | Hay que rehacerlo (varicode + FEC convolucional) |
| DominoEX | Aproximado | Hay que rehacerlo (IFK + varicode secundario + FEC en Thor) |
| FSQ | Aproximado | Hay que rehacerlo (IFK de 33 tonos + varicode) |
| SuperSweeper (hasta 40 QSO a la vez) | Existe multiflujo (`CanalDecodificacion`) | Probar en el banco con muchos canales |

DM-780 tiene ademas **transmision** de todos esos modos. Aqui la mayor parte es solo recepcion: hay generador de FT8 y material sintetico, pero no un transmisor por modo.

## Otros modos del enum sin decodificador

JT4, JT6M, JT44, MSK144, FSK441, ISCAT, FST4/FST4W, FAX, AMTOR, NAVTEX, ROS, PACKET (cubierto por el PRP packet), DIGITALVOICE (FreeDV, M17, DMR, D-STAR, P25, NXDN, C4FM: fuera del alcance de DM-780).

## Plan de implementacion (PRP `prp-modos-teclado-clasicos`)

Orden por valor y por dificultad. Cada modo lleva su receptor, su transmisor, su generador sintetico para el banco de calidad, tests de ida y vuelta, i18n y entrada en el registro de modos.

1. **PSK63, PSK125 y QPSK31/63/125.** Reutilizan el Varicode y el demodulador de PSK31; QPSK anade el codigo convolucional K=5. Es lo mas barato.
2. **Hell (Feld Hell, PSK Hell, FM Hell, Hell80).** Sin FEC; es imagen de pixeles de una fuente fija.
3. **MFSK4 a MFSK64.** Varicode secundario, codigo convolucional K=7 y entrelazado.
4. **DominoEX real, Thor real, FSQ real.** Requieren IFK, varicode secundario y, en Thor, el FEC.
5. **Olivia real y Contestia.** Walsh-Hadamard con entrelazado y aleatorizador. Contestia comparte la estructura con Olivia.
6. **MT63.** El mas pesado: 64 portadoras con entrelazado largo y Walsh-Hadamard.
7. **Throb.**
8. **Transmision** de todos los anteriores, con el generador de audio y la comprobacion de ida y vuelta.

## Criterio de verificacion (honesto)

- Los algoritmos se contrastaran con las **especificaciones publicas** de cada modo y con vectores de prueba conocidos cuando existan.
- No hay ninguna senal grabada de una emisora real en el repositorio. **Hasta contrastarlo con fldigi** (o una grabacion real), cada modo nuevo se marca `no verificado contra emisoras reales` en `PENDIENTES.md`, igual que ya se hace con LoTW.
- Los modos aproximados actuales deben **mostrarse como experimentales** en la interfaz hasta que se rehagan, para no inducir a error al operador.

## Hallazgos adicionales (2026-11-30)

1. **El demodulador PSK no sincroniza el simbolo.** `DecodificadorPsk31` integra bloques fijos de 384 muestras desde la primera muestra recibida y calcula la fase con una portadora fija de 1000 Hz. Sin recuperacion de reloj (p. ej. Gardner / early-late) ni AFC, un desfase de reloj o de frecuencia rompe la decodificacion. Antes de anadir PSK63/125/QPSK hay que construir un **demodulador PSK comun** con: bucle de portadora, sincronismo de simbolo, decision diferencial y, para QPSK, decodificador Viterbi K=5. PSK31, PSK63, PSK125 y PSK250 pasan a ser parametros de ese nucleo (hoy PSK31 y PSK250 son dos copias).
2. **Bug latente en el registro.** `PSK31` y `PSK250` declaran ambos `Modo = ModoOperacion.PSK`, y `RegistroDecodificadores.ObtenerPorModo` devuelve el primero registrado (PSK31). PSK250 es inalcanzable por modo; lo mismo ocurre con cualquier familia que comparta `Modo` (Olivia, MFSK128, Thor, DominoEX, FSQ con sus sub-modos). Hay que buscar por `SubModoOperacion` o devolver la lista. Se anota en `DEUDA.md`. **Parcialmente resuelto:** nuevo `ObtenerPorSubModo`.
3. **Modo y sub-modo.** `ModoOperacion` solo tiene la familia (`PSK`, `OLIVIA`, `MFSK`...); PSK31, PSK63, PSK125, QPSK*, OLIVIA_*, THOR*, etc. son valores de `SubModoOperacion`. Los consumidores que eligen decodificador con `ModoOperacion` (SDR, calidad, demo) no pueden pedir un sub-modo; `RegistroDecodificadores.ObtenerPorSubModo` (nuevo, 2026-11-30) lo permite, pero esos consumidores aun no lo usan (DEUDA.md).

## Avance (2026-11-30): PSK

- **Hallazgo grave:** el decodificador PSK31 anterior **nunca decodificaba ningun caracter**, ni siquiera con una senal limpia: `ProcesarBitVaricode` metia el primer cero del separador `00` dentro del codigo y ningun codigo Varicode termina en 0 (un test con texto modulado lo demostro: fallaba). Los tests antiguos solo comprobaban que no lanzaba excepciones.
- **Construido:** nucleo comun `Psk/` con `DemoduladorBpsk` (8 desfases de reloj en paralelo con eleccion por energia, AFC de +/- baudios/4 a partir de la rotacion del cuadrado de los simbolos, squelch con histeresis), `ExtractorVaricode` (separador correcto), `CodificadorBpsk` (modulador de referencia con coseno alzado, sirve tambien de transmisor) y `DecodificadorBpskVaricode` (base). `DecodificadorPsk31` y `DecodificadorPsk250` se rehacen sobre el nucleo y se anaden **`DecodificadorPsk63` y `DecodificadorPsk125`** (registrados en DI).
- **Verificacion:** senal limpia, 5 desfases de reloj, +/-6 Hz de error de frecuencia, ruido uniforme, silencio y perdida de portadora, a 31,25 / 62,5 / 125 / 250 baudios (30 tests nuevos).
- **Limite de la verificacion (importante):** modulador y demodulador los he escrito yo con las mismas convenciones (bit 0 = inversion de fase, Varicode de la tabla del repositorio). Demuestra autoconsistencia, **no interoperabilidad con fldigi ni con emisoras reales**. No hay tolerancia a multitrayecto ni al desvanecimiento, y el AFC solo cubre +/- baudios/4. Anotado en `PENDIENTES.md`.
- **Siguiente:** QPSK31/63/125 (mismo nucleo + Viterbi K=5), luego Hell, MFSK y el resto.


## Avance (2026-11-30): QPSK, FT8 gestionado y limites de verificacion

- **QPSK31/63/125** construidos y registrados como experimentales (ver PENDIENTES.md, A5).
- **Verificacion posible aqui:** WSJT-X esta instalado en esta maquina (`jt9`, `ft8code`, `jt65code`, `jt9code`, `q65code`, `wsprd`) y hay ~2098 WAV reales con su `ALL.TXT`. Sirven como referencia para FT8 y, con trabajo, para JT65/JT9/Q65/WSPR. **fldigi NO esta instalado**: PSK, QPSK, MFSK, Olivia, Thor, DominoEX, MT63, Contestia, Hell y Throb no tienen referencia local.
- **Decision de licencia (tuya):** WSJT-X es GPLv3. Portar JT65, JT9, Q65 o WSPR desde su codigo fuente (Fortran) haria GPL el codigo derivado. FT8 se porta desde `ft8_lib` (MIT segun su proyecto, a confirmar por el agente en su LICENSE). Para JT65/JT9/Q65/WSPR hay dos caminos limpios: (a) implementarlos desde la especificacion publicada (K1JT) sin mirar el Fortran y validar contra `jt65code`/`wsprd` como cajas negras, o (b) llamar a `jt9`/`wsprd` como procesos externos (ya existe ese camino en el banco de calidad).
