# Decodificador FT8 100 % gestionado

Fecha: 2026-12-01. Carpeta: `src/RadioAficionado.Nativo.ModosDigitales/Ft8Gestionado/` (namespace `RadioAficionado.Nativo.ModosDigitales.Ft8Gestionado`).
Clase de entrada: `DecodificadorFt8Gestionado : IDecodificadorDigital`. **No esta registrada en DI** (el registro lo hace quien integre; no se ha tocado `ConfiguracionServiciosModosDigitales.cs`).

## Licencia

ft8_lib (kgoba/ft8_lib) es **MIT** (Copyright (c) 2018 Karlis Goba), comprobado en su `LICENSE`. El aviso y la licencia estan en
`docs/licencias-terceros/ft8_lib.md` y los ficheros portados llevan cabecera de atribucion. No se ha copiado codigo de WSJT-X (GPL);
solo se han usado sus ejecutables (`ft8code.exe`, `hash22calc.exe`) como referencia en las pruebas.

## Que se porto de ft8_lib

| Fichero C# | Origen en ft8_lib |
|---|---|
| `TablasLdpc174_91.cs` | `ft8/constants.c` (matriz generadora, Nm, Mn, NumFilas). Generado por script a partir del fuente, sin transcribir a mano. |
| `Ldpc174_91.cs` | `ft8/ldpc.c` (`bp_decode`, `ldpc_check`, tanh/atanh racionales) + codificador sistematico (`ft8/encode.c`). |
| `Crc14.cs` | `ft8/crc.c` |
| `DesempaquetadorMensajeFt8.cs` | `ft8/message.c` + `ft8/text.c`: i3=1/2 (estandar, /R /P, CQ nnn, CQ abcd, reportes, RRR/RR73/73, grids), i3=4 (no estandar), texto libre, hashes de 22/12/10 bits con tabla de indicativos vistos. Resto de tipos: `"<tipo no soportado>"`. |
| `EspectrogramaFt8.cs` | `common/monitor.c` (cascada con sobremuestreo 2x2, ventana de Hann, magnitudes a 0,5 dB). |
| `BuscadorCandidatosFt8.cs` | `ft8/decode.c` (`ft8_sync_score`, `ftx_find_candidates`). |
| `ExtractorLlrFt8.cs` | `ft8/decode.c` (`ft8_extract_likelihood`, `ftx_normalize_logl`). |
| `CodificadorFt8.cs`, `SustractorSenalFt8.cs` (forma de onda) | `ft8/encode.c` y `demo/gen_ft8.c` (`synth_gfsk`). |

## Lo que NO es ft8_lib (anadido para llegar a la calidad pedida)

El porte literal (cascada + Costas + LLR por maximos + BP) recupero solo el **63 %** de lo decodificado por WSJT-X sobre el mismo material.
Se anadio, midiendo cada paso con el mismo conjunto de WAVs:

1. **Demodulador coherente** (`DemoduladorCoherenteFt8.cs`, `FftMixto.cs`): FFT de la ranura una vez, banda base compleja de 200 Hz por candidato,
   sincronismo fino de Costas (5 ms / 0,25 Hz) y amplitud compleja de los 8 tonos por simbolo con ventana rectangular de un simbolo (tonos ortogonales).
   LLR con suma coherente de 1, 2 y 3 simbolos (como WSJT-X). 63 % -> 68 %.
2. **Resta de senales y pasadas multiples** (`SustractorSenalFt8.cs`): tras decodificar, regenera la onda GFSK (pulso gaussiano BT=2), estima su amplitud compleja
   con media movil de un simbolo y la resta; hasta 3 pasadas. 68 % -> 78 %. Es lo que mas aporta en bandas llenas.
3. **A priori de "CQ"** (bits de `CQ` y de `i3=1` fijados), con comprobacion de forma del indicativo para evitar falsos positivos. +0,5 punto.
4. Supresion de no-maximos en los candidatos, normalizacion del nivel del audio (los WAV de WSJT-X tienen ruido por debajo del suelo de -120 dB de la cascada de ft8_lib),
   BP con productos prefijo/sufijo y abandono temprano opcional, y FFT de dos marcos reales por transformada compleja.

## Cifra de recuperacion (real)

Material: `%LOCALAPPDATA%\WSJT-X\save\*.wav` + `ALL.TXT` / `2025-*-ALL.TXT` (lineas `Rx FT8`). Ver advertencias de muestra mas abajo.

| Conjunto | Mensajes WSJT-X | Recuperados con el mismo texto | % |
|---|---|---|---|
| 250 periodos (todos los WAV completos con audio y con mensajes en ALL.TXT) | 457 | 372 | **81,4 %** |
| idem, solo mensajes que WSJT-X decodifico sin a priori | 426 | 367 | **86,2 %** |
| 40 periodos del test de caracterizacion (muestreo uniforme y determinista) | 78 | 61 | **78,2 %** (84,5 % sin a priori) |

- Rendimiento (Release): **0,30 s de media por periodo, 0,89 s el peor** (3 pasadas). En Debug (como corren los tests) ~1,2 s de media.
- Ademas decodifica mensajes que WSJT-X no registro (689 en los 250 periodos): WSJT-X de esta maquina parece haber decodificado solo por debajo de ~1200 Hz;
  los mensajes de mas arriba tienen CRC valido. No hay forma de comprobar cuantos de esos 689 son legitimos mas alla del CRC de 14 bits
  (el CRC de 14 bits deja un riesgo teorico de falsos positivos de unos pocos por ciento por periodo; solo el a priori de CQ lleva un filtro de plausibilidad del indicativo).
- Calibracion: error medio de DT 0,003 s, de frecuencia -0,05 Hz y de SNR 0,0 dB (tras ajustar la constante a -23 dB); |error| medio de SNR ~3,8 dB.

### Dónde está la perdida (~19 % global, ~14 % sin a priori)

Lo perdido (85 de 457) son casi todo senales muy debiles (-17 a -24 dB), donde WSJT-X usa decodificacion profunda (OSD) y a priori con indicativos propios;
y algunas fuertes tapadas por otra senal que a su vez no se decodifica (por ejemplo `ZR6PE IU8TIH JN70`, +7 dB, con interferencia en los simbolos 7-16).
No es por candidatos: bajar la puntuacion minima de 10 a 5 o subir el maximo de candidatos de 300 a 500 no recupera nada mas y cuadruplica el tiempo.
Tampoco por iteraciones LDPC (30 -> 60 no cambia). Falta: OSD, a priori con `MyCall`/`DxCall`, y resta con estimacion de amplitud mas fina.

## Limites conocidos

- **Muestra**: de los ~2098 WAV, solo 250 tienen mensajes en ALL.TXT **y** audio en todo el periodo. Muchos WAV de 15 s estan rellenos de ceros salvo el principio
  (grabacion interrumpida) y se descartan (`TieneAudioEnTodoElPeriodo`). La referencia incluye marcas a1..a7 (a priori) de WSJT-X que no podemos reproducir.
- **jt9.exe no se pudo usar como segunda referencia**: en modo fichero (`jt9 -8 -p 15 ...`) devuelve 0 decodificaciones incluso con WAV que ALL.TXT dice decodificados; se uso `ft8code.exe`
  (79 tonos, 77 bits, CRC y paridad) y `hash22calc.exe`, que si funcionan, para validar CRC, LDPC, mapeo a tonos, desempaquetado y hash.
- Tipos de mensaje no soportados (devuelven `"<tipo no soportado>"`): DXpedition (i3=0 n3=1), EU VHF, ARRL Field Day, telemetria, ARRL RTTY RU, WWROF. En el material real son <1 %.
- Los indicativos con hash (`<...>`) solo se resuelven si el indicativo se ha visto antes en esta instancia (tabla en memoria, sin persistir). WSJT-X tiene un historial persistente.
- Ventana de 15 s alineada con el inicio de la ranura: `ProcesarAudioAsync` acumula 180000 muestras y decodifica; no sincroniza con el reloj UTC (igual que `DecodificadorFt8`).
- Desplazamiento temporal soportado: DT aproximado de -2,3 s a +2,5 s (rango de busqueda de ft8_lib); busqueda de frecuencia 200-3000 Hz.
- La resta parte del inicio de 5 ms y lo refina por correlacion a ~0,2 ms; y no modela deriva de frecuencia dentro del mensaje.
- Las 689 decodificaciones "extra" no se han validado contra una segunda referencia (ver arriba).

## Pruebas

`tests/RadioAficionado.Infraestructura.Tests/ModosDigitales/Ft8Gestionado/` (90 pruebas, todas verdes):

- `Crc14Ldpc174_91Tests`: CRC-14, paridad LDPC y 79 tonos contra 10 vectores capturados de `ft8code.exe`; LDPC con codeword limpio, con 12 errores inyectados, y ruido puro.
- `DesempaquetadorMensajeFt8Tests`: 10 mensajes de referencia (estandar, /R, CQ DX, CQ nnn, reportes, RR73, texto libre, no estandar), tipos no soportados, hash22 contra `hash22calc.exe`, resolucion de `<indicativo>`.
- `DecodificadorFt8GestionadoTests`: ida y vuelta completa con senal GFSK sintetica (sin ruido para los 10 vectores, con ruido a -10 dB, dos senales, senal debil junto a una fuerte, tiempo, evento asincrono), resta, FFT.
- `CaracterizacionFt8GestionadoTests`: ~40 WAV reales contra ALL.TXT; escribe la fraccion recuperada, las perdidas y los extras. Se omite dinamicamente
  (`HechoSiHayMaterialWsjtx`) si faltan los ficheros. Variable de entorno `FT8_GESTIONADO_WAVS` (0 = todos).
