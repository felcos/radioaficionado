# ADR-017 — Motor externo de WSJT-X como proceso aparte y banco de pruebas reproducible de decodificadores

**Fecha:** 2026-11-25
**Estado:** Aceptada
**PRP:** `prp-calidad-decodificadores`
**Relacionadas:** ADR-006 (proyectos nativos aislados), ADR-010 (el Servicio es el unico dueno del hardware), ADR-013 (localizacion con diccionario de scripts)

## Contexto

La aplicacion no tenia ninguna medida de calidad de sus decodificadores. Al medir por primera vez (2026-11-25) aparecieron hechos que cambian el planteamiento del PRP:

- La biblioteca nativa `ft8_lib` no esta en el repositorio ni se despliega en este entorno: los decodificadores propios de FT8 y FT4 devuelven siempre cero mensajes sin avisar.
- JT65, JT9, Q65, WSPR y FT2 no decodifican mensajes: su salida es el texto `"<MODO> simbolos: [...]"`, una lista de simbolos detectados por Goertzel, no un decodificador completo (no hay Reed-Solomon, Fano ni LDPC en el repositorio).
- `jt9` de WSJT-X 2.7.0 si funciona por fichero. El "0 decodificaciones" que vio el PRP original no era un fallo del programa: **231 de los 2089 WAV de `save` estan truncados** (audio solo en el primer segundo y el resto a cero), por lo que no hay nada que decodificar. Con los WAV completos `jt9 -8 -p 15 -d 3` recupera todos los mensajes del historial y mas.

WSJT-X es GPL-3.0: no se puede copiar su codigo ni enlazarlo sin cumplir esa licencia.

## Decision

1. **El motor externo es siempre un proceso aparte.** `MotorExternoWsjtx` (Infraestructura) lanza `jt9`, `wsprd` y `ft8code` de la instalacion del usuario con `ArgumentList` (sin shell), una carpeta temporal propia por llamada que se borra siempre, tiempo maximo y terminacion del arbol de procesos (`EjecutorProcesos`, que ademas termina todos los procesos vivos al liberarse). Nunca se referencia como ensamblado, no se copia al repositorio ni al instalador y no se usa su memoria compartida. Un test falla si aparece un binario de WSJT-X en el repositorio o un `.csproj` o script de empaquetado que lo nombre.
2. **Ruta validada.** `ValidadorRutaMotor`: nombre exacto (`jt9`, `wsprd`, `ft8code`), ruta local absoluta (nunca de red ni relativa) y existencia. `DetectorInstalacionWsjtx` mira la carpeta configurada y las habituales; la version sale de `wsjtx_app_version -v`.
3. **Los fallos del motor no son excepciones ni ceros.** Fallo, cuelgue, salida sin la marca `<DecodeFinished>` o nombre de fichero fuera del patron dan `ResultadoMotorExterno(Fallo=true, Motivo)`; el banco los cuenta y los avisa.
4. **Honestidad de estados.** `IDecodificadorAutodescrito` (Dominio) lo implementan los decodificadores propios: `MensajesCompletos`, `SoloSimbolos` o `NoDisponible`. El informe marca "no disponible" o "solo simbolos" con su motivo y nunca lo cuenta como recuperacion del 0 %.
5. **Referencia doble.** Historial real de WSJT-X (`ALL.TXT`, importado de forma idempotente) y el motor reejecutado sobre el mismo audio (referencia viva). La referencia es una comparacion, no la verdad; la verdad solo existe en el material sintetico.
6. **Material sintetico propio.** `GeneradorMaterialSintetico` (Nativo.ModosDigitales): senales 8-GFSK de FT8 sintetizadas con codigo propio (`SintetizadorFt8`, el algoritmo publico de modulacion), ruido blanco gaussiano con semilla fija y calibrado a la SNR de WSJT-X en 2500 Hz. Los tonos de canal los da `ft8code` como programa aparte opcional (`ICodificadorTonos`): sin el, el generador esta "no disponible". No se reimplementa el codigo LDPC.
7. **Informe reproducible.** Todo lo funcional del informe (recuentos, emparejado, recuperacion, extras, curvas, errores de estimacion, omitidos) es determinista y tiene una huella (`HuellaFuncional`); fecha, equipo y costes van aparte y no cuentan.
8. **Umbrales que no retroceden.** `umbrales-calidad.json` (versionado en `docs/calidad/`) y `VerificadorUmbrales` comprueban recuperacion, extras y casos dorados; subirlos exige una orden explicita (`subir-umbrales`) y nunca baja un umbral existente.
9. **Multiflujo.** `CanalDecodificacion` (cola acotada, decodificador y estado propios por flujo, subbanda opcional) y `PoliticaCarga` (baja la profundidad de los flujos menos prioritarios antes de saltar periodos).
10. **Superficie.** Herramienta de consola `RadioAficionado.Benchmark` (raiz de composicion) y, en el Servicio, `CalidadApiController` (loopback, cabecera del panel) y la pantalla "Calidad de decodificadores" con tokens de tema, es y en. Sin base de datos: informes, historial importado (`AAAA-MM.jsonl.gz`), ajustes y casos dorados son ficheros en la carpeta de datos.

## Alternativas descartadas

- **Enlazar `libwsjt` o copiar rutinas de WSJT-X:** obligaria a distribuir la aplicacion bajo GPL-3.0.
- **Reescribir los decodificadores de JT65, JT9, Q65 o WSPR sin evidencia:** el banco demuestra la brecha, pero cerrarla es un PRP propio (Reed-Solomon, Fano, QRA); queda en `DEUDA.md` en lugar de improvisarse aqui.
- **Mover `ProcesoJt9` a Nativo.ModosDigitales:** es E/S y procesos, no codigo nativo del criterio de ADR-006; vive en Infraestructura y Nativo no la referencia.
- **Base de datos para el historial:** 100 000 lineas se importan en menos de 1 s con ficheros por mes; se pasa a tabla solo si crece a millones (con migracion revisada, ADR-008).
- **Generar FT8 sintetico sin codificador externo:** exigiria el generador LDPC(174,91) y su matriz completa; se dejo como deuda en vez de reproducirla de memoria.

## Consecuencias

- La calidad ya se puede medir y vigilar; los numeros reales estan en el informe de linea base y en `CHANGELOG.md`.
- Mientras `ft8_lib` no este, el motor externo es la unica forma de decodificar FT8 con texto: la pantalla permite elegirlo por modo (se sugiere, no se cambia solo).
- El banco depende de una instalacion opcional de WSJT-X para la referencia viva y el material sintetico; sin ella funciona con el historial importado.
