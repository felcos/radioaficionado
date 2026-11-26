# ADR-030: Confirmaciones de QSO - firma con TQSL externo, credenciales cifradas locales, estado en tabla propia y sincronizacion opcional solo del estado

**Fecha:** 2026-11-26
**Estado:** Aceptada (PRP `prp-confirmaciones-qso`)
**Relacionada con:** ADR-007 (la Web publica no recibe credenciales), ADR-008 (nomenclatura del contexto compartido), ADR-012 (esquema de produccion versionado y aplicacion manual), `docs/specs/confirmaciones.md`.

## Contexto

LoTW solo acepta contactos firmados, y el cliente original subia ADIF plano, de modo que nada se aceptaba. La descarga de confirmaciones devolvia siempre una lista vacia, no habia estado por contacto ni interfaz, y los premios contaban como confirmado lo que solo estaba "sincronizado". Las credenciales de LoTW, eQSL y Club Log no tenian un sitio seguro donde vivir. Ademas se quiere, de forma opcional, ver el estado en el logbook privado de la Web sin dar a la Web credenciales de ningun servicio.

## Decision

1. **Firma con el TQSL oficial como proceso**, sin reimplementar la criptografia: `FirmadorTqsl` usa `ArgumentList` (sin shell), sin entrada interactiva, con tiempo maximo, archivos temporales en carpeta privada y borrado garantizado. Se firma a archivo (`.tq8`) y se sube con el cliente HTTP propio para conservar el analisis de la respuesta, los reintentos y el disyuntor. Los argumentos salen de una plantilla configurable porque las banderas no se contrastaron con una instalacion real (anotado en `PENDIENTES.md`).
2. **Credenciales cifradas en el equipo** con Data Protection (`AlmacenCredencialesProtegido`, interfaz `IAlmacenCredenciales`, enum `ServicioExterno` ampliable solo por el final). Nunca en `appsettings`, nunca a la Web, nunca en registros ni en URLs registradas (los clientes se registran sin registro de peticiones).
3. **Estado en una tabla propia `RegistrosConfirmacion`** (un registro por contacto y servicio, indice unico, CHECK de servicio, estado y motivo), no columnas sueltas en `Qso`. El nombre deriva del `DbSet` sin `ToTable` (ADR-008). Los ajustes sin secretos viven en `configuracion.json`.
4. **Un cruce unico y determinista** (`CruzadorConfirmaciones`): indicativo normalizado, tolerancia de tiempo configurable, banda y grupo de modo; ante ambiguedad se elige el contacto mas cercano y se avisa. Solo cuentan para premios las confirmaciones reales; "enviado" y Club Log no cuentan.
5. **Una fachada para dos pantallas** (`IServicioPanelConfirmaciones`): el Servicio local y el Escritorio hacen exactamente lo mismo; las operaciones que cambian estado en la API local exigen la cabecera `X-Panel-Confirmaciones: 1`.
6. **Automatizacion opcional y desactivada por defecto**, con un solo ejecutor a la vez entre Servicio y Escritorio (bloqueo de fichero).
7. **Sincronizacion opcional del solo estado hacia la Web (Fase 7).** La app de casa envia `POST /api/confirmaciones/sincronizar` con la clave de API del relay (cabecera `X-Api-Key`, ya guardada cifrada) y lotes de hasta 200 estados (contacto, servicio, estado, fechas, motivo). Nada mas: ni credenciales, ni usuarios de los servicios, ni ADIF. La direccion debe ser HTTPS salvo localhost. La Web acepta un estado solo si el contacto existe y su indicativo propio es el del dueno de la clave, y responde igual si el contacto no existe o es ajeno (no revela cual). Es idempotente por (contacto, servicio). La app de casa recuerda en memoria una huella por registro para enviar solo novedades; al reiniciar reenvia todo una vez. Un contacto que la Web aun no tiene queda pendiente y se reintenta. Un fallo de red nunca lanza ni bloquea la app.
8. **Postgres sin cambio de modelo en esta fase.** La tabla `registros_confirmacion` ya forma parte de la linea base de migraciones EF de Postgres preparada por el PRP de saneamiento y **no aplicada** en produccion (ADR-012; la Web no llama a `Migrate()`). Hasta que el usuario aplique la linea base, el endpoint de la Web fallara al consultar la tabla y el detalle del logbook omitira el bloque (degradacion elegante, Art. 19).

## Consecuencias

- La subida a LoTW ya no depende de que el usuario genere archivos firmados a mano, pero necesita TQSL instalado y un certificado sin contrasena (o que TQSL no la pida). La prueba extremo a extremo con certificado real es manual.
- Hay dos bases de datos locales (Escritorio y Servicio); cada una tiene su propio estado hasta que se unifiquen. La sincronizacion con la Web parte del estado de la app que la lance.
- El sincronizador depende de que el contacto exista en la Web con el mismo identificador. La sincronizacion de contactos hacia la Web tiene un desajuste de contrato conocido (`docs/specs/sincronizacion.md`); mientras no se corrija, los estados de contactos que la Web no tiene quedaran pendientes sin dano.
- El CHECK de servicio del modelo actual de EF ya incluye valores anadidos por otros PRP (`Qrz`, `HamQth`, `Webhook`) que la linea base de Postgres aun no recoge: la siguiente migracion de Postgres debe incluirlo (ver `docs/migraciones/postgres-confirmaciones-web.md`).
- Si en el futuro se quiere que la Web escriba estados por su cuenta, hay que decidir quien gana ante un conflicto; hoy la fuente de verdad es siempre la app de casa.
