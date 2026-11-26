# ADR-024 — Modo demo: aislamiento por conmutadores, formato `.rasesion` versionado y reloj de sesion

**Fecha:** 2026-11-26
**Estado:** Aceptada (la prueba con una radio, un SDR y un TNC reales, el rendimiento de la grabacion de 1 hora y los paneles de Escritorio estan en `PENDIENTES.md` y `DEUDA.md`)
**PRP:** `prp-modo-demo-grabacion`
**Relacionadas:** ADR-007 (la Web publica no graba ni reproduce), ADR-008 (sin cambios de esquema compartido), ADR-010 (el Servicio es el unico dueno del hardware), ADR-015 (coordinador unico de PTT), ADR-017 (comparador unico de decodificaciones)

> Numero: el PRP pedia "el siguiente libre" justo antes de crear el ADR; el 023 lo tomo emergencias, este es el 024.

## Contexto

Aprender, hacer demostraciones y reproducir errores exige poder usar la aplicacion sin radio ni antena, con la garantia de que lo simulado no llega nunca al transmisor real, al libro de contactos real ni a ningun servicio externo. Ademas hace falta grabar sesiones y reproducirlas con control de tiempo, en un formato que otra instalacion pueda abrir y que no sea un riesgo cuando viene de un tercero.

## Decision

### Aislamiento
1. **Un estado unico, `EstadoModoDemo : IServicioModoDemo`** (Real, Demo, Reproduccion), que lo escribe solo el orquestador `ServicioModoDemo` y leen todos los demas. No hay otra bandera.
2. **Conmutadores en lugar de ramas en cada servicio:** `PipelineAudioConmutable` e `RepositorioQsoConmutable` decoran `IAudioPipeline` e `IRepositorioQso` en DI (conservan el tiempo de vida). El resto de la aplicacion sigue pidiendo las interfaces de siempre y recibe la fuente real o la simulada segun el estado. No existe un camino de codigo que llegue al dispositivo de audio o al libro real con la simulacion activa (probado con dobles que verifican `Times.Never`).
3. **La radio real se cierra, no se esconde.** `ServicioConexionRig.ActivarControlSimuladoAsync` cierra la conexion real (puerto, motor Hamlib, PTT) y monta la radio simulada **en la misma cadena** (coordinador de PTT incluido), de modo que el limite de 180 s, el registro y la liberacion se ejercitan igual que con hardware. Mientras dura, `ActivarPerfilAsync` rechaza conectar el radio real. Al salir la radio real queda desconectada: nada real se reanuda solo.
4. **El gancho de interoperabilidad ya existente se reutiliza, no se duplica:** `RegistroModoDemo` (emisor UDP, N1MM, seguimiento de satelites) lo activa el orquestador. Los servicios con salida propia (relay, DX Cluster, receptor UDP, automatizaciones de confirmaciones y Wavelog, Packet) reciben `IServicioModoDemo?` como parametro opcional del constructor y consultan `EsSimulado`. SDR y TNC se pausan con `IParticipanteModoDemo`.
5. **Segunda barrera en la API:** un filtro global (`FiltroModoDemo`) responde 409 `Demo_Err_BloqueadoEnDemo` a toda llamada que no sea de lectura en los controladores con salida al exterior.
6. **Inventario de salidas con prueba de completitud** (`InventarioSalidasMundoReal`): una prueba recorre los ensamblados y falla si hay un cliente, servidor, emisor, receptor o enlace sin inventariar. Las excepciones llevan motivo.
7. **Libro de practica en memoria** (`RepositorioQsoDemo`), sin campo de simulacion en `Qso` ni cambio de esquema (la configuracion EF es compartida entre SQLite y Postgres, ADR-008). Se vacia al salir; se exporta a ADIF antes si se quiere.
8. **La Web publica no cambia** salvo el campo `Simulado` de `EstadoRigRemotoDto` (aditivo): sin demostracion a distancia no sale nada hacia la Web; con ella, todo estado va marcado y las ordenes remotas se rechazan con 409.

### Formato de sesion
9. **Carpeta de trabajo incremental + archivo `.rasesion` (ZIP) al cerrar.** Cada evento se vuelca antes de volver (cero perdidas) y el audio va en segmentos PCM de 60 s con nombre UTC; los segmentos son continuos aunque el reloj no avance (evita colisiones de nombre). Una carpeta `*.trabajo` es una grabacion sin cerrar y se recupera hasta el ultimo evento valido. Esquema, claves y migracion en `docs/referencia/formato-rasesion.md`.
10. **Version semantica del esquema** (`1.0`): se migra lo anterior (0.9), se rechaza una version mayor indicando la version de la aplicacion necesaria y los campos desconocidos de la misma version mayor se conservan (`[JsonExtensionData]`).
11. **El archivo es un dato no confiable.** Se valida sin extraer nada al disco: rutas relativas seguras (sin `..`, `/`, `\`, unidad ni controles), limites de ficheros, de tamano total, por parte, de manifiesto, de eventos y de linea, y un flujo de lectura que falla si una parte tiene mas bytes de los que declara (bombas de compresion). Las huellas SHA-256 detectan corrupcion, **no autoria**: quien rehace el manifiesto rehace las huellas; la firma de integridad es PRP futuro.
12. **Anonimizacion con garantia solo para el texto.** El indicativo y la cuadricula propios se eliminan de toda parte de texto y la exportacion se verifica por busqueda antes de entregarla (si queda algo, se borra y se falla). El audio no se puede anonimizar con esa garantia (la senal digital lleva el indicativo codificado): se excluye por defecto y la API exige aceptar el aviso para incluirlo.
13. **Exportacion al estilo de WSJT-X** (`ALL.TXT` + WAV de 15 s por periodo con nombre `yyMMdd_HHmmss`) comprobada de ida y vuelta con `ParserHistorialWsjtx`; las sesiones doradas y el reprocesado reutilizan `ComparadorDecodificaciones` (no se reimplementa).

### Reloj
14. **`ProveedorTiempoSesion : TimeProvider`** con velocidad (0,25 a 16), pausa y salto, sin tocar nunca la hora del sistema; los temporizadores escalan con la velocidad. La reproduccion (`ReproductorSesion`) tiene un nucleo determinista y sin hilos (`AvanzarHasta`) y un bucle de 10 ms que solo consulta el reloj; ante mas de 2000 eventos por tick baja la velocidad a la mitad y avisa.
15. **Adopcion de `TimeProvider` en los servicios existentes: parcial.** Las clases nuevas lo reciben; los servicios que hoy usan `DateTime.UtcNow` (unas 412 apariciones en 158 ficheros; las que alinean periodos o marcan eventos son `ServicioOperacionDigital` y `ClienteDxClusterTelnet`) no se cambian en este PRP porque la demo usa el reloj real alineado a 15 s y cambiarlos sin pruebas de caracterizacion previas arriesga regresiones (Art. 5). Esta en `DEUDA.md`.

## Consecuencias

- Positivas: una sola ruta de aislamiento (estado + conmutadores) revisable en un fichero; los servicios nuevos solo tienen que consultar `IServicioModoDemo` y registrarse en el inventario; las sesiones sirven de material de regresion; ningun cambio de esquema ni de Web publica.
- Negativas: la lista de servicios que consultan el estado se mantiene a mano (la prueba de inventario exige registrarlos pero no comprueba que cada uno consulte el estado, solo los listados en `LasSalidasQueElServicioRespeta_ConsultanElConmutadorDeDemo`); la radio real no se reconecta sola al salir (decision de seguridad); no hay panel de Escritorio ni de movil todavia.
- Riesgos abiertos: los servicios de otros PRP en construccion (estacion compartida, emergencias, pruebas con hardware real) deben registrarse en el inventario y consultar `IServicioModoDemo` si abren salidas; ver `PENDIENTES.md`.
