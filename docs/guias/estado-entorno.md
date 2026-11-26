# Estado del entorno de desarrollo para las pruebas con hardware (Fase 0)

**Fecha:** 2026-11-25. Linea base de `prp-pruebas-hardware-real`.

## Lo que hay y lo que falta en el equipo de desarrollo

| Elemento | Estado | Consecuencia |
|---|---|---|
| `rigctld` y `rigctl` en el PATH | No estan | Las pruebas que necesitan el motor se saltan o quedan no probadas. |
| `adb` y emulador de Android | No estan en el PATH | Los scripts de Android se revisaron pero no se ejecutaron. |
| SoapySDR y `rtl_test` | No estan | `HW-SDR` solo se ejecuta con el receptor simulado. |
| Receptor SDR, radio, TNC, telefono | No hay | Todo Nivel C queda en `PENDIENTES.md`. |
| Workloads de .NET `android`, `ios`, `maccatalyst` | Instalados | Se puede compilar la app movil de Android; iOS solo en un Mac. |
| Virtualizacion | No verificable desde Windows con las sondas actuales | Se marca "no verificable"; no se da por buena. |

`ra-pruebas entorno` vuelve a calcular este estado en menos de 10 s y explica como instalar lo que falte en tu sistema.

## Linea base de pruebas

- Las pruebas de integracion existentes usan `[Trait("Category", "Integration")]` con `WebApplicationFactory` e InMemory; no existia el trait `Hardware`, que ahora se anade en `tests/RadioAficionado.Hardware.Tests`.
- El test conocido y no determinista `IA.Tests.AnalizadorPropagacionMlNetTests.SfiAlto_BandaAlta_ProbabilidadAlta` no cuenta como regresion.
- Esta construccion no modifica codigo del producto: solo anade `tools/`, `tests/RadioAficionado.Hardware.Tests`, `scripts/pruebas-hardware/`, `docs/guias/` y documentacion.

## Niveles de construccion

| Nivel | Que | Estado |
|---|---|---|
| A | Automatico con simulados (se ejecuta al construir) | Hecho: ver `CHANGELOG.md`. |
| B | Scripts y emulador (se preparan y se compilan) | Preparados, no ejecutados contra emulador. |
| C | Hardware real | Anotado en `PENDIENTES.md` con su identificador `HW-*`. |
