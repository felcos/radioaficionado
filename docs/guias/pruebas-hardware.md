# Pruebas con hardware real: guia general de ra-pruebas

> Guia del PRP `prp-pruebas-hardware-real`. La herramienta `ra-pruebas` se construyo y se probo **contra dispositivos simulados**; lo que depende de tu radio, tu receptor SDR, tu telefono o tu Mac queda como pendiente en `PENDIENTES.md` (identificadores `HW-*`) hasta que lo compruebes tu.

Formato pensado para lector de pantalla: sin imagenes, encabezados jerarquicos, pasos numerados y tablas con cabecera. El estado de cada prueba se escribe siempre con texto y simbolo, nunca solo con color.

## 1. Que es y que no es

- Es una aplicacion de consola que **verifica tu entorno**, **ejecuta pruebas** (automaticas, manuales y de fallo guiado), **mide latencias**, **genera un informe sin secretos** y **anade el resultado al final de `PENDIENTES.md`**.
- No cambia el codigo de la app, no envia nada a Internet y no guarda contrasenas.
- Nunca transmite si tu no lo ordenas de forma explicita (ver la guia de transmision con carga artificial).

## 2. Como se ejecuta

Desde la carpeta del proyecto:

| Sistema | Orden |
|---|---|
| Windows (PowerShell) | `dotnet run --project tools\RadioAficionado.PruebasHardware -c Release -- <orden> [opciones]` |
| Linux y macOS | `dotnet run --project tools/RadioAficionado.PruebasHardware -c Release -- <orden> [opciones]` |
| Atajo del verificador | `.\scripts\pruebas-hardware\entorno.ps1` (Windows) o `scripts/pruebas-hardware/entorno.sh` (Linux y macOS) |

Para publicar un ejecutable `ra-pruebas`: `dotnet publish tools/RadioAficionado.PruebasHardware -c Release -o publish-pruebas`.

## 3. Ordenes

| Orden | Para que sirve |
|---|---|
| `entorno` | Semaforo del equipo: motor de la radio, puertos serie, SDR, Android y virtualizacion. Para cada elemento que falta dice que es y como instalarlo en tu sistema. |
| `rig` | Pruebas `HW-RIG`: conectar, CAT, frecuencia (percentil 95 contra 500 ms), modo, banda, split y fallos guiados. |
| `ptt` | Pruebas `HW-PTT`: metodos de PTT, limite de tiempo y latencia. Solo con `--transmitir`. |
| `sdr` | Pruebas `HW-SDR`: listar, abrir, capturar 10 s, estimar muestras perdidas, desviacion en ppm. |
| `movil` | Pruebas `HW-MOV` (casi todas manuales). |
| `remoto` | Pruebas `HW-E2E`: radio, casa, web y movil. |
| `tnc` | Pruebas `HW-TNC`: bucle KISS y escucha de un TNC real (nunca le envia tramas). |
| `latencia` | Solo la medicion de latencia de frecuencia (y de PTT si pides `--transmitir`). |
| `guiada <escenario|todo>` | Recorre un escenario entero pidiendote cada paso. Si lo interrumpes (Ctrl+C o cierras la entrada) se guardan los resultados obtenidos y el resto queda no probado. |
| `informe` | Vuelve a generar el informe de la ultima sesion. |
| `supuestos` | Genera la matriz de supuestos leyendo `PENDIENTES.md`. |
| `anadir-pendientes` | Anade la seccion de resultados **al final** de `PENDIENTES.md` sin tocar las lineas existentes. |
| `exportar` | Crea un `.zip` con los informes (sin registros de la app salvo `--incluir-registros`). |
| `verificar-sello <informe.json>` | Comprueba que un informe no se edito a mano. |
| `catalogo [escenario]` | Muestra la lista de comprobacion con identificador, accion y resultado esperado. |

## 4. Opciones

| Opcion | Efecto |
|---|---|
| `--simulado` | Usa dispositivos simulados: no toca hardware ni red. El informe lo marca como simulado y **no cuenta como confirmado**. Sirve para entrenarte sin riesgo. |
| `--solo-lectura` | Omite todas las pruebas que transmiten (por ejemplo para probar con la radio de un amigo en 10 minutos). |
| `--transmitir` | Orden explicita de transmitir. Ademas hacen falta la variable `RA_HW_PERMITIR_TX=SI`, el aviso y la confirmacion escrita. |
| `--larga` | Prueba de 8 horas sin transmitir (`HW-RIG-10`): reconexiones, memoria y muestras perdidas. `--horas N` cambia la duracion. |
| `--idioma es\|en` | Idioma de los mensajes (por defecto el del sistema, espanol si no se reconoce). |
| `--rig host:puerto` | Donde esta `rigctld` (por defecto `localhost:4532`). |
| `--muestras N` | Muestras de las mediciones de latencia (minimo 50 para que sean concluyentes). |
| `--referencia-hz HZ` / `--referencia-mhz MHZ` | Frecuencia de una emisora conocida para `HW-SDR-04`. |
| `--tasa-sdr HZ`, `--duracion-captura S` | Tasa (2,4 Msps por defecto) y duracion (10 s) de la captura del SDR. |
| `--grabar`, `--grabar-en CARPETA` | Graba la captura IQ para repetir la prueba sin receptor. |
| `--reproducir CAPTURA.iq` | Usa una captura grabada en lugar de un receptor. |
| `--adaptador TEXTO` | Fabricante del adaptador serie o de audio para la ficha de compatibilidad. |
| `--indicativo CALL` | Tu indicativo: se **oculta** en los informes salvo que anadas `--incluir-indicativo`. |
| `--resultados CARPETA`, `--pendientes RUTA`, `--sesion CARPETA`, `--destino RUTA` | Rutas de trabajo. |
| `--incluir-registros`, `--incluir-capturas` | Incluyen en el paquete exportado los registros o las capturas IQ (por defecto no). |

Las credenciales **nunca** se aceptan como argumento (`--clave`, `--password`, `--token`, `--usuario`... se rechazan): quedarian en el historial del terminal. Se piden de forma interactiva o por variable de entorno.

## 5. Codigos de salida

| Codigo | Significado |
|---|---|
| 0 | Todas las pruebas ejecutadas superadas. |
| 1 | Alguna prueba fallada. |
| 2 | Entorno incompleto o pruebas obligatorias sin probar. |
| 3 | Uso incorrecto. |
| 4 | Abortada por seguridad (sin confirmacion, sin variable de permiso o cancelada); el PTT queda liberado. |

Una prueba es obligatoria cuando pertenece al escenario que pediste. En `dotnet test` ninguna lo es (se saltan solas).

## 6. Que genera

Cada ejecucion crea una carpeta en `pruebas-hardware/resultados/` (ignorada por git) con un JSON por prueba, `informe.json` (con sello SHA-256), `informe.md`, `pendientes-bloque.md` (lista de comprobacion lista para pegar) y, tras las pruebas de radio, `ficha-<modelo>.md`.

El historial de latencias (`historial-latencias.json`) avisa si el percentil 95 empeora mas de un 20 % respecto a la medicion anterior.

## 7. Variables de entorno

| Variable | Para que |
|---|---|
| `RA_HW_RIG` | Destino de `rigctld` (`host:puerto`); activa las pruebas de `dotnet test` de la radio. |
| `RA_HW_SDR` | Indica que hay un receptor SDR; activa las pruebas de `dotnet test` del SDR. |
| `RA_HW_ANDROID` | Indica que hay un SDK de Android. |
| `RA_HW_TNC` | `host:puerto` de un TNC por KISS TCP (solo escucha). |
| `RA_HW_GPIO` | `chip:linea` del pin para `HW-PTT-04` (por ejemplo `gpiochip0:17`). |
| `RA_HW_WEB_URL` | Direccion de la web local o publica (para `remoto`). |
| `RA_HW_PERMITIR_TX` | Debe valer `SI` para poder transmitir. |
| `RA_IDIOMA` | `es` o `en`. |

## 8. Pruebas de dotnet test

`dotnet test tests/RadioAficionado.Hardware.Tests` ejecuta las pruebas de la herramienta con dispositivos simulados y salta (sin fallar) las marcadas `[Trait("Category","Hardware")]` si no hay hardware: el motivo del salto lleva el identificador `HW-*`. Ninguna prueba `Hardware` transmite. Nunca se ejecutan en la integracion continua.

## 9. Guias por escenario

1. [Radio real](radio-real.md)
2. [Transmision con carga artificial](transmision-carga-artificial.md)
3. [SDR real](sdr-real.md)
4. [Emulador Android](emulador-android.md)
5. [Simulador iOS](simulador-ios.md)
6. [Extremo a extremo](extremo-a-extremo.md)
7. [Listas de comprobacion](listas-de-comprobacion.md)
8. [Estado del entorno de desarrollo](estado-entorno.md)
