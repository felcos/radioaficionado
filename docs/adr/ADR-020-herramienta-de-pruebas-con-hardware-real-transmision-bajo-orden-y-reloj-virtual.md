# ADR-020 — Herramienta de pruebas con hardware real: transmision solo bajo orden, coordinador minimo propio y reloj virtual

**Fecha:** 2026-11-25
**Estado:** Aceptada
**PRP:** `prp-pruebas-hardware-real`
**Relacionadas:** ADR-006 (proyectos nativos aislados), ADR-007 (la Web publica no toca hardware), ADR-010 (el Servicio es el unico dueno del hardware), ADR-015 (coordinador unico de PTT con liberacion garantizada), ADR-018 (transmision opt-in), ADR-019 (SDR avanzado)

## Contexto

Todo el codigo de control de radio, SDR y movil se habia probado solo con dobles. El usuario necesita comprobar con su equipo real que funciona, sin conocimientos tecnicos, con riesgo cero de transmitir por error y con un registro de resultados que se pueda pegar en `PENDIENTES.md`. Ademas, la construccion se hizo sin el usuario ni el hardware: el mismo plan debe poder ejecutarse contra dispositivos simulados.

## Decision

1. **Herramienta de consola aparte, fuera de `src/`.** `tools/RadioAficionado.PruebasHardware` (ejecutable `ra-pruebas`) y `tests/RadioAficionado.Hardware.Tests`. Referencian `Compartido`, `Dominio`, `Nativo.Rig` y `Nativo.Sdr`; **ningun proyecto del producto las referencia** (lo comprueba una prueba). Sin paquetes de terceros nuevos: analisis de argumentos propio, JSON y ZIP del propio .NET.
2. **La transmision pasa por `ICoordinadorPtt`, pero con un coordinador minimo propio.** El coordinador real vive en el Servicio (ADR-010) y la herramienta no lo referencia. `CoordinadorPttDePrueba` implementa la misma interfaz (un titular, limite de tiempo configurable de 10 a 180 s, liberacion por falta de latido, orden de soltar siempre enviada) sobre una `ISalidaPtt` (CAT, DTR, RTS, CM108 o pin, reutilizando los controladores del producto). La unica puerta de transmision es `GuardiaTransmision`: duracion acotada (2 s; 12 s como tope duro en las cuatro excepciones confirmadas dos veces), liberacion en `finally` con tres reintentos y liberacion forzada final, y verificacion de que quedo liberado. Se desvia del PRP (que decia reutilizar el coordinador del producto) porque referenciar el Servicio arrastraria ASP.NET y la herramienta quedaria acoplada a su arranque.
3. **Cuatro cerrojos antes de transmitir:** orden `--transmitir`, variable `RA_HW_PERMITIR_TX=SI` (salvo en simulado), aviso (carga artificial, licencia, duracion) y confirmacion escrita por prueba, con una segunda frase en las excepciones de duracion. Sin orden, la prueba queda "no probada"; con orden pero sin variable o sin frase, "cancelada" y codigo de salida 4. Las pruebas automaticas de `dotnet test` no transmiten nunca (no hay ninguna que lo haga) y un test lo vigila.
4. **"No probada" es un estado de primera clase.** Sin hardware ninguna prueba falla; el resumen separa superadas, falladas, no probadas y canceladas, nunca suma las no probadas a las superadas, y la salida es 2 si hay obligatorias sin probar. Las ejecuciones simuladas se marcan y no cuentan como confirmadas (0 % confirmado, semaforo "simulado").
5. **Reloj virtual (`IReloj`).** Las pruebas de tiempo (limite de 10 s, 2 s de liberacion, 8 horas) se ejecutan en simulado comprimiendo el tiempo con una escala; con escala menor que 1 las esperas las sirve un hilo de espera activa, porque los temporizadores de Windows (unos 15 ms) falsean el reloj. Los tiempos informados son siempre virtuales. Con escala 1 (hardware real) es el reloj normal.
6. **Informes sin secretos y con sello.** Todo texto que sale (resultados, informe, bloque, ficha, paquete) pasa por `FiltroSecretos` (claves, tokens, IP, correos, indicativo opcional). El informe lleva una huella SHA-256 del contenido para detectar ediciones a mano. `anadir-pendientes` abre `PENDIENTES.md` solo en modo anadir y comprueba que los bytes previos siguen iguales. Las credenciales nunca se aceptan como argumento (se rechazan `--clave`, `--password`, `--token`, `--usuario`...).
7. **Muestras perdidas del SDR: estimadas.** `IReceptorSdr` no cuenta perdidas; se estiman comparando muestras recibidas con las esperadas por marca de tiempo y tasa, con tolerancia por variacion de las marcas, y asi se informan. Un contador real queda para `prp-sdr-avanzado` o `DEUDA.md`.
8. **Pruebas sin hardware que se saltan solas.** `FactHardwareAttribute` y `[Trait("Category","Hardware")]`: sin la variable del dispositivo (`RA_HW_RIG`, `RA_HW_SDR`, `RA_HW_ANDROID`, `RA_HW_TNC`, `RA_HW_WEB_URL`) la prueba se salta con un motivo que lleva el identificador `HW-*`. Ninguna prueba `Hardware` transmite.
9. **Ampliaciones respecto al PRP:** `HW-PTT-07` (latencia de PTT), `HW-E2E-05` (corte de red del movil con PTT), `HW-RIG-10` (larga duracion, solo con `--larga`), `HW-TNC-01` y `HW-TNC-02` (bucle KISS y escucha pasiva de un TNC real: nunca se le envia una trama) y simulador de TNC KISS en memoria.

## Consecuencias

- El usuario recorre el plan con `ra-pruebas guiada <escenario>` o `--simulado` para entrenarse; los resultados quedan en `pruebas-hardware/resultados/` (ignorado por git).
- Los tiempos medidos en las pruebas de corte tienen una tolerancia declarada de 0,5 s (sondeo y pulsacion de Intro): se dan por buenos hasta 2,5 s.
- Las pruebas del reloj virtual se ejecutan en serie (`DisableTestParallelization`) para no competir por la CPU.
- Lo que no se puede comprobar sin hardware (CAT real, SDR real, emulador, iOS) queda en `PENDIENTES.md` con su identificador.
