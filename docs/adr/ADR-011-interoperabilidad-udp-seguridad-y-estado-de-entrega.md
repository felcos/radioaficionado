# ADR-011: Interoperabilidad del log: roles emisor y receptor del UDP, seguridad de entrada y estado de entrega

**Estado:** Aceptada
**Fecha:** 2026-11-24
**PRP:** `prp-interoperabilidad-log`

## Contexto

El Servicio local tenia un unico servidor UDP (`ServidorUdpWsjtx`) que abria el puerto 2237, escuchaba y emitia por el mismo socket y difundia a la red. Eso choca con GridTracker, JTAlert y otras aplicaciones que escuchan en ese puerto del mismo equipo, moria ante la primera excepcion de red, no avisaba de los contactos guardados, no atendia casi ninguna orden y aceptaba cualquier datagrama sin validar. Ademas no habia forma de traer a la aplicacion lo que hacen WSJT-X, JTDX o MSHV, ni de subir contactos a Wavelog, ni de hablar con N1MM+.

Se verifico contra fuentes oficiales: `NetworkMessage.hpp` de WSJT-X (esquemas 2 y 3, 17 tipos de mensaje), la documentacion de mensajes UDP de N1MM Logger+, el codigo fuente de la API de Wavelog (`Api.php`) y el estandar ADIF (3.1.6, 2025-09-15).

## Decision

1. **Dos roles UDP independientes y configurables.** El *emisor* hace que la aplicacion se comporte como WSJT-X para otras aplicaciones: puerto efimero (nunca ocupa el 2237), destinos unicast configurables (por defecto solo 127.0.0.1:2237), multicast opcional, negociacion de esquema por destino y las ordenes que le llegan se reciben por ese mismo socket. El *receptor* hace de "GridTracker": escucha a WSJT-X, JTDX y MSHV; esta **desactivado por defecto** y escucha solo en loopback salvo decision expresa. `ServidorUdpWsjtx` se conserva en el codigo pero ya no se registra (Art. 5: el borrado se propone en `PENDIENTES.md`).
2. **Entrada no confiable.** Todo datagrama pasa por `AnalizadorMensajesWsjtx` (lector estricto: longitudes de texto, rangos, valores finitos, fechas y horas razonables, UTF-8 valido, sin lecturas fuera del datagrama, campos nuevos al final tolerados), con limite de tamano (2048 bytes) y de frecuencia (100 por segundo), y nunca se ejecuta nada a partir del contenido. El XML de N1MM+ se lee con DTD prohibido y sin resolutor. Los descartes se cuentan y se muestran.
3. **Ordenes con efecto real y comprobacion de origen.** Clear, Replay, HaltTx y HighlightCallsign se atienden siempre; Reply y FreeText con envio solo desde un origen autorizado (el propio equipo por defecto; la red local solo con permiso expreso). La transmision sigue sujeta a las comprobaciones vigentes (`IServicioOperacionDigital`, `ICoordinadorPtt`).
4. **Estado de entrega propio.** Tabla `EntregasQso` (contacto, destino, estado, fecha, motivo, intentos) con indice unico `(QsoId, Destino)` para la idempotencia. No se reutiliza `RegistrosConfirmacion`: entregar un contacto a un log de terceros no es una confirmacion de la otra estacion. El valor `Wavelog` se anade al FINAL de `ServicioExterno` para reutilizar `IAlmacenCredenciales` (esto obliga a reconstruir el CHECK de `RegistrosConfirmacion`; la migracion conserva los datos).
5. **Campos ADIF desconocidos conservados** en la tabla `CamposAdifQsos` (JSON por contacto), no ampliando `Qso`, para que un contacto no pierda datos al pasar por la aplicacion.
6. **Motor de necesidades puro y compartido.** `IndiceLogbook` (conjuntos con contadores, seguro entre hilos), `EvaluadorNecesidades`, `RosterEnVivo` y `DetectorDuplicados` viven en Aplicacion sin dependencias de red ni de presentacion; el Servicio y el Escritorio los reutilizan. El indice usa el prefijo principal como clave de entidad (el catalogo interno repite numeros).
7. **Nada borra datos del usuario.** Un contacto borrado o editado en N1MM+ se marca con una nota; los contactos de una grabacion reproducida no se guardan en el logbook.
8. **Credenciales de Wavelog** solo en `IAlmacenCredenciales` (cifrado en el equipo); el cliente HTTP se registra sin registradores de peticiones y la clave solo viaja en el cuerpo.
9. **Mapa sin teselas externas:** fondo local de contornos de paises (Natural Earth, dominio publico); las teselas en linea son una excepcion explicita del usuario desactivada por defecto (Art. 4).

## Consecuencias

- (+) GridTracker, JTAlert y compania pueden fiarse de lo que se emite y la aplicacion convive con ellos en el mismo equipo.
- (+) Superficie de red nueva acotada, validada y probada con datagramas hostiles (200 casos por el lector, el procesador y un socket real).
- (+) El estado de entrega es auditable y reintentable sin duplicar.
- (-) El Escritorio y la Web publica no notifican aun los contactos que guardan (`IPublicadorQsoGuardado`): solo el Servicio local lo hace (`DEUDA.md`).
- (-) Los ajustes por programa de ADIF (Log4OM, N1MM+), la forma exacta de `exchange` de N1MM+ y los caracteres de modo de las decodificaciones (`~`, `+`...) son hipotesis sin probar con el programa real (`PENDIENTES.md`).
- (-) Reemplazo de un contacto en N1MM+: solo se marca el original y se importa el nuevo si cambio la clave (indicativo u hora); los cambios de otros campos no se aplican porque `Qso` no tiene mutadores.

## Alternativas descartadas

- Mantener un unico socket en el 2237: es la causa del choque con otras aplicaciones.
- Reutilizar la tabla de confirmaciones para la entrega: mezcla conceptos y fuerza estados que no aplican.
- Borrar el contacto cuando N1MM+ lo borra: destructivo sin aprobacion; se marca.
