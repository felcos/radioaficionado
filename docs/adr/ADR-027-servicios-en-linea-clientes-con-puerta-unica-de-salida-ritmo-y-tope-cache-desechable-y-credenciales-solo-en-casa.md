# ADR-027: Servicios en linea — clientes con puerta unica de salida, ritmo y tope, cache desechable y credenciales solo en casa

**Fecha:** 2026-11-26
**Estado:** Aceptada (PRP `prp-servicios-en-linea`)
**Relacionada con:** ADR-007 (web publica sin credenciales de usuario), ADR-010 (el Servicio es el unico dueno del hardware y de las salidas), ADR-024 (modo demo).

## Contexto

El PRP anade cinco fuentes externas nuevas (QRZ.com, HamQTH, calendario de concursos, spots de POTA y de SOTA) y dos canales de salida (webhook y push al movil). Tres riesgos mandan sobre el diseno: filtrar una contrasena a los registros o a un servidor que no es el suyo, incumplir los terminos de un servicio (cupo, ritmo, extraccion masiva, redistribucion) y que una fuente caida o con el formato cambiado rompa la aplicacion.

## Decision

1. **Las consultas se hacen solo en la estacion de casa (Servicio).** La Web publica no usa credenciales de usuario ni consulta estos servicios. La cache de corresponsales nunca viaja a la Web.
2. **Una puerta unica de salida** (`IPuertaDeSalida`, `PuertaDeSalida`): una fuente solo sale si el usuario la activo, no esta el modo sin conexion y no esta el modo demo (`IServicioModoDemo`). Todo arranca desactivado. Los clientes se inventarian en `InventarioSalidasMundoReal` con cierre `servicio_lo_respeta`.
3. **Guardas comunes** en `EjecutorFuente`: circuito (`InterruptorDeCircuito`: 5 fallos seguidos pausan con espera de 1 min que se duplica hasta 1 h; el formato no reconocido deja de insistir hasta nueva prueba manual), ritmo y tope diario (`LimitadorDeRitmo`: 1 peticion por segundo y tope por fuente, respeta `Retry-After`) y contadores en `IEstadoFuentes` (ultimo exito y error sin datos sensibles, aviso de reloj desfasado de mas de 2 minutos). Los clientes **nunca lanzan** por fallos de red: devuelven `ResultadoFuente`.
4. **Direcciones fijas por cliente** (constantes `https`); las credenciales solo viajan a la direccion de su propio servicio. Los `HttpClient` se crean con `RemoveAllLoggers()` y los mensajes de error se sanean (`SanitizadorMensajes`: sin URL ni parametros). Un test de integracion con el contenedor real y los registradores de .NET activos comprueba que ni los registros ni los ficheros contienen la contrasena.
5. **Credenciales** en el `IAlmacenCredenciales` existente (Data Protection), con tres valores nuevos al final de `ServicioExterno` (`Qrz`, `HamQth`, `Webhook`). La configuracion JSON no contiene secretos. Borrar credenciales borra tambien la cache de esa fuente y cierra la sesion.
6. **Cache de indicativos desechable** (hoy un fichero JSON propio, no la base compartida), con caducidad de 7 dias (1 dia para "no encontrado"), modo estricto sin cache y descarte de direccion y correo salvo activacion expresa.
7. **Cadena de indicativos** configurable (QRZ, HamQTH, datos del prefijo como ultimo recurso), con tiempo maximo de 5 s por servicio. El autocompletado solo rellena campos vacios y con aceptacion del usuario.
8. **Alertas**: las reglas ampliadas viven en `ServicioNotificaciones` y no sustituyen a `ServicioAlertas` (las reglas antiguas siguen intactas); los valores nuevos de `TipoAlerta` van al final del enum. Push: el Servicio entrega a la Web por el tunel y la Web al proveedor; el webhook sale directo del Servicio. Contenido minimo configurable (sin indicativos ni frecuencias).

## Alternativas descartadas

- Consultar desde la Web con una cache publica compartida: carga y terminos de uso inciertos; queda en `ROADMAP.md`.
- Un cliente HTTP generico con registro por defecto: filtraria direcciones con credenciales.
- Tabla SQLite para la cache en esta construccion: la migracion compartida choca con otros PRP en paralelo; se difiere (`DEUDA.md`).

## Consecuencias

- Un servicio nuevo con salida exige entrada en el inventario (lo comprueba una prueba existente) y pasa por `PuertaDeSalida`.
- El formato, los terminos y los limites de cada fuente siguen **no verificados**: estan marcados en `PENDIENTES.md` y el cliente falla de forma controlada si cambian.
- Las credenciales no se trasladan al cambiar de equipo.
