# ERRORES.md — Historial de errores resueltos (Art. 33)

> Consultar antes de diagnosticar. Registrar aquí cada error no trivial al resolverlo: síntoma, causa raíz, solución y cómo prevenirlo.

| Fecha | Síntoma | Causa raíz | Solución | Prevención |
|---|---|---|---|---|
| 2026-XX-XX | _(plantilla)_ | | | |
| 2026-11-24 | `AnalizadorPropagacionMlNetTests.SfiAlto_BandaAlta_ProbabilidadAlta` fallaba a veces (0,2553 frente a mas de 0,3) | La causa descrita antes (falta de semilla) ya no era cierta: la semilla estaba fijada. Causa real: la **hora y el mes del reloj** son caracteristicas del modelo (`DateTime.UtcNow`), asi que de noche 10 m cae por debajo de 0,3 de forma legitima; ademas FastTree entrenaba con varios hilos (no reproducible) | `AnalizadorPropagacionMlNet(TimeProvider)` con reloj inyectable (el constructor sin parametros usa el del sistema), `NumberOfThreads = 1` y `Seed = 42`; los tests usan un reloj fijo (mediodia UTC) | Prueba `..._CienEjecucionesSeguidas` (100 reentrenamientos, 0 fallos) y `EntrenarDosVeces_...` |
| 2026-11-24 | `RepositorioYMigracionTests.EscriturasConcurrentes_NoPierdenPerfiles` fallaba de forma intermitente | `RepositorioPerfilesRadioJson` trataba cualquier `IOException` al LEER como "archivo corrupto": lo apartaba y devolvia una lista vacia. Un bloqueo transitorio (antivirus, indexador) tras el `File.Move` bastaba para perder todos los perfiles | Lectura y escritura con reintentos ante `IOException` o `UnauthorizedAccessException` (8 intentos con espera creciente); un fallo de E/S persistente se propaga (no vacia); solo `JsonException` aparta el archivo | Test `Listar_ConArchivoBloqueadoUnInstante_ReintentaYNoLoApartaComoCorrupto` (rojo antes del arreglo) |
| 2026-11-24 | El boton "Exportar ADIF" del logbook local daba 404 | `logbook.js` navegaba a `/api/logbook/exportar-adif` que nunca existio en `LogbookApiController` | Endpoint `GET exportar-adif` con `GeneradorAdif` | Tests `ExportarAdif_*` |
| 2026-11-24 | Importar un ADIF en el Escritorio no persistia los contactos | `ImportarAdifAsync` agregaba al repositorio pero no llamaba a `GuardarCambiosAsync` | `ImportarDesdeFlujoAsync` guarda con `IUnidadDeTrabajo` | Tests `PanelLogbookViewModelImportacionTests` |
| 2026-11-24 | El APRS real (`EA4ABC-9`) se descartaba | `Indicativo` no admite guion y `ParserAprs` capturaba la excepcion y devolvia null | El parser separa el SSID (0 a 15) y valida solo el indicativo | Tests `ParserAprsSsidTests` |
| 2026-11-24 | El waterfall del SDR mostraba imagenes falsas y espectro plegado | IQ a magnitud a PCM 16 bits a FFT real: la magnitud pierde el signo de la frecuencia | `ProcesadorEspectroIq`: FFT compleja con fftshift | Tests `EspectroIqComplejoTests` (tono +f y -f) |
| 2026-11-24 | `RelayWeb` en `ServicioExterno` cambiaba la restriccion CHECK de `RegistrosConfirmacion` y habria roto `Migrate()` de SQLite (modelo distinto al snapshot) | La restriccion se genera con `Enum.GetNames<ServicioExterno>()` | `RelayWeb` se excluye de la restriccion | `dotnet ef migrations has-pending-model-changes` y `Migraciones_ElSnapshotCoincideConElModeloActual` |

---

## Errores conocidos pendientes de documentar
- Tests de integración: se usa InMemory en lugar de SQLite para evitar problemas con `DateTimeOffset` (ver MEMORY del proyecto). **Intento de documentar la causa raiz (2026-11-24, saneamiento-tecnico): NO reproducida.** Con SQLite real en memoria (`ContextoSqliteEnMemoria`) el contexto principal funciona porque todas las fechas se convierten a texto ISO. La limitacion conocida del proveedor SQLite de EF Core es que no admite `DateTimeOffset` nativo en `ORDER BY` ni en comparaciones (`SQLite does not support expressions of type 'DateTimeOffset'`); eso solo afecta a columnas `DateTimeOffset` SIN conversion. Hipotesis no verificada: alguna entidad o consulta de la Web o del Servicio usaba una columna sin convertir. InMemory ademas ignora la nomenclatura de columnas (ADR-008), por eso las pruebas contra PostgreSQL real (categoria `Postgres`) cubren lo que InMemory no ve.
- **Test IA FLAKY: RESUELTO 2026-11-24** (ver la tabla de arriba y `DEUDA.md`).

## 2026-11-26 — Test con reloj fijo dependiente de la fecha real
- **Sintoma:** `ProveedorInvitacionesSdrEstacionTests.Archivo_LaRevocacion...` fallaba desde el 26-11 (reloj de prueba fijo al 25-11).
- **Causa raiz:** `AlmacenInvitacionesJson.Guardar` descartaba caducadas con `DateTimeOffset.UtcNow`, no con el reloj inyectado.
- **Arreglo:** el almacen recibe un `TimeProvider` opcional; el test le pasa su reloj. Revisar otros usos de `UtcNow` en almacenes con tests de reloj fijo.

## 2026-11-27 — Test intermitente solo en la suite completa de Web
- **Sintoma:** `BuzonEmergenciasMovilIntegracionTests.Post_RafagaSuperiorAlLimite_Da429ConRetryAfter` falla en la suite completa de `Web.Tests` (visto en 3 tandas) y pasa siempre solo y en el grupo `Movil` (126/126, 3 de 3).
- **Hipotesis (sin verificar):** estado compartido entre clases de test, probablemente el limitador global (`RateLimitingMiddleware`, estatico por IP, 20 peticiones por segundo en /api/) o el limitador de cuenta nuevo, que cuenta la misma IP de loopback en todo el proceso de test; la rafaga de 61 POST acaba en un 429 del limitador global sin `Retry-After`, o la ventana ya estaba consumida.
- **Siguiente paso:** capturar el mensaje exacto del fallo en la suite completa (`--logger "console;verbosity=detailed"`), aislar el limitador por prueba (instancia por `WebApplicationFactory`) y eliminar el estado estatico.
