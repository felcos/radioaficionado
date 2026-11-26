# Formato de sesion `.rasesion` (version 1.0)

Descripcion publica del formato de sesion de RadioAficionado. Es abierto, esta versionado y no depende de una version concreta de la aplicacion. Una sesion recibida de otra persona es un **dato no confiable**: nunca se ejecuta nada y no se extrae nada al disco al validarla.

## Contenedor

Un archivo ZIP con extension `.rasesion`. Las rutas dentro del ZIP son relativas y con `/`; se rechaza cualquier ruta absoluta, con `..`, con `\`, con unidad (`C:`) o con caracteres de control.

| Parte | Obligatoria | Contenido |
|---|---|---|
| `manifiesto.json` | si | Metadatos de la sesion (abajo) |
| `eventos.jsonl` | no | Un evento JSON por linea, en orden |
| `audio/AAAAMMDDTHHMMSSZ.pcm` | no | Segmentos de audio PCM de 16 bits, little endian, mono, 12 000 Hz, de 60 s como maximo; el nombre es el instante UTC de inicio |
| `espectro.bin` | no | Espectro opcional |
| `udp.jsonl` | no | Trafico UDP (compatible con el grabador UDP de interoperabilidad) |

Las partes desconocidas se ignoran con un aviso.

## `manifiesto.json`

JSON con nombres en camelCase. Campos:

| Campo | Tipo | Descripcion |
|---|---|---|
| `versionEsquema` | texto | `"1.0"`. La parte mayor decide la compatibilidad |
| `versionAplicacion` | texto | Version de la aplicacion que grabo |
| `id` | GUID | Identificador de la sesion |
| `nombre`, `notas` | texto | Dados por el usuario |
| `inicioUtc` | fecha ISO 8601 | Inicio de la sesion |
| `duracionSegundos` | numero | Duracion |
| `origen` | texto | `real` o `demo` |
| `escenario`, `semilla` | texto, entero | Solo en demo: escenario y semilla (misma semilla, misma banda) |
| `indicativo`, `cuadricula` | texto | Opcionales; la anonimizacion los elimina |
| `etiquetas` | lista de texto | Etiquetas |
| `pistas` | lista de texto | `eventos`, `audio`, `espectro`, `udp` |
| `contadores` | objeto | Numero de eventos por tipo |
| `huellas` | objeto | SHA-256 en hexadecimal minuscula de cada parte (menos el manifiesto), por ruta |

Cualquier campo desconocido de una version `1.x` se conserva al volver a guardar.

## `eventos.jsonl`

Una linea por evento:

```json
{"n":12,"t":15.201,"utc":"2026-11-20T12:00:15.201+00:00","tipo":"decodificacion","datos":{"texto":"CQ K1ABC FN42","snr":-10,"hz":1500,"dt":0.2,"modo":"FT8","emisor":"K1ABC","localizador":"FN42"}}
```

- `n`: orden total dentro de la sesion (se asigna al registrar el evento, no al leerlo).
- `t`: segundos desde el inicio. `utc`: instante UTC.
- `tipo`: `estado_rig` (`frecuenciaHz`, `modo`, `potencia`, `transmitiendo`, `nivelS`, `swr`, `alc`, `vfo`), `decodificacion`, `tx` (`texto`), `contacto` (`indicativo`, `localizador`, `inicio`, `snrEnviado`, `snrRecibido`, `frecuenciaHz`, `modo`, `practica`), `marcador` y `nota` (`texto`), `modo` (`modo`, `escenario`), `audio` (`archivo`, `tasaHz`: aviso de un segmento nuevo).
- Los tipos o campos desconocidos se conservan y se ignoran al reproducir.

Una linea invalida se trata asi: si es la ultima (cierre brusco) se abre la sesion hasta el ultimo evento valido con un aviso; si no, se rechaza.

## Versionado

- Version mayor mas nueva que la soportada (hoy 1): se rechaza con un mensaje que dice que version de la aplicacion hace falta (`versionAplicacion` de la sesion).
- Version mayor anterior: se migra y se avisa. La version `0.9` llamaba `version` a la del esquema, `app` a la de la aplicacion, `inicio` al inicio y `duracion` a la duracion, y sus eventos no tenian `n` ni `utc` (se completan desde el manifiesto).
- Las huellas detectan corrupcion, no autoria: quien rehace el manifiesto rehace tambien las huellas. La firma de integridad de una sesion es un PRP futuro.

## Limites al abrir una sesion recibida

Por defecto: 4000 partes, 1 GiB en total, 512 MiB por parte, 1 MiB de manifiesto, 2 000 000 de eventos y 64 KiB por linea de evento. Ademas, una parte que contenga mas bytes de los que declara el contenedor se rechaza (bombas de compresion). Rechazos: `Demo_Err_RutaSospechosa`, `Demo_Err_DemasiadosFicheros`, `Demo_Err_TamanoDesproporcionado`, `Demo_Err_ArchivoCorrupto`, `Demo_Err_VersionNoSoportada`, `Demo_Err_HuellaNoCoincide`.

## Anonimizacion

La exportacion anonimizada elimina el indicativo propio (incluidas sus variantes portables, como `/P`) y la cuadricula (los 4 primeros caracteres) de todas las partes de texto y verifica por busqueda que no queda ninguna aparicion antes de entregar el archivo. **El audio no se puede anonimizar con esa garantia**: la senal digital lleva el indicativo codificado. Por defecto se excluye (y con el el espectro y los eventos de audio); incluirlo exige aceptar un aviso expreso.

## Exportaciones relacionadas

- Contactos: ADIF 3.1.x, con el comentario `Contacto de practica (modo demo)` para los de la demo.
- Estilo WSJT-X: `ALL.TXT` (`yyMMdd_HHmmss MHz Rx MODO snr dt hz mensaje`) y `audio/yyMMdd_HHmmss.wav` (PCM de 16 bits, mono, 12 000 Hz, 15 s por periodo con decodificaciones).
