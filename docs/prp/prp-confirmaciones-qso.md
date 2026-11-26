# PRP: Confirmaciones de QSO (LoTW firmado, eQSL y Club Log) conectadas a la app

**Fecha:** 2026-11-23
**Autor:** Claude (con Felipe Costales)
**Estado:** Construido y archivado (fases 0 a 8, 2026-11-26; ADR-030 en lugar del ADR-011 previsto, que ya estaba ocupado; spec viva `docs/specs/confirmaciones.md`; pruebas con TQSL, LoTW, eQSL y Club Log reales y migracion de Postgres de produccion pendientes en `PENDIENTES.md`)
**Veredicto:** go
**Proyecto:** RadioAficionado

---

# PARTE A — QUE (sin tecnologia)

## Objetivo

Que el radioaficionado envie sus contactos a LoTW, eQSL y Club Log, y vea en su logbook cuales estan enviados y cuales confirmados, sin pasos manuales, con envios que LoTW realmente acepta y con premios (DXCC, WAS, etc.) calculados sobre confirmaciones reales.

## Por Que

| Problema | Solucion |
|----------|----------|
| Los envios a LoTW salen sin firma y LoTW solo acepta contactos firmados con el certificado del operador: los envios fallan o no cuentan | Todo envio a LoTW se firma con el certificado del usuario |
| Las confirmaciones nunca se leen: la consulta devuelve siempre una lista vacia | Se descargan, se cruzan con los contactos locales y se marcan como confirmados |
| El contacto no guarda si fue enviado ni confirmado, ni por que servicio | Estado por contacto y por servicio (sin enviar, enviado, confirmado, rechazado) |
| Nada de esto es accesible desde la app: no hay pantalla para credenciales, envio ni estado | Panel de confirmaciones en la app de escritorio y en la app de casa |
| Los premios no pueden usar confirmaciones reales | DXCC y demas premios cuentan solo contactos confirmados de verdad |
| El usuario debe acordarse de enviar y de consultar | Envio y descarga automaticos opcionales, con aviso de resultados |
| Las contrasenas de estos servicios no tienen un sitio seguro | Se guardan cifradas en el equipo del usuario y nunca salen de el |

## Criterios de Exito

- [ ] El 100 % de los contactos enviados a LoTW van firmados; ninguno se envia sin firma.
- [ ] Enviar dos veces el mismo contacto al mismo servicio produce 0 duplicados.
- [ ] En un conjunto de 50 casos de prueba de cruce (variaciones de hora, banda, modo, indicativo con sufijos), el cruce acierta el 100 % y no marca como confirmado ningun contacto que no corresponda.
- [ ] Preparar el envio de 1000 contactos tarda menos de 60 s (sin contar el procesado del servicio externo).
- [ ] 0 apariciones de contrasenas, claves o tokens en los registros de la aplicacion.
- [ ] Los recuentos de premios usan unicamente contactos con confirmacion registrada.
- [ ] Cada error del usuario (certificado caducado, credenciales incorrectas, herramienta de firma ausente, sin conexion) muestra un mensaje que dice que paso y que hacer, sin perder contactos.

**Criterios como escenario:**

- [ ] **CUANDO** el usuario envia contactos a LoTW **ENTONCES** se firman con su certificado antes de enviarse y el estado de cada uno pasa a "enviado".
- [ ] **CUANDO** el usuario descarga confirmaciones **ENTONCES** cada contacto local que coincide se marca "confirmado" con la fecha de la confirmacion.
- [ ] **CUANDO** el usuario repite un envio **ENTONCES** solo se envian los contactos que aun no estan enviados a ese servicio.
- [ ] **CUANDO** falla el envio por falta de conexion **ENTONCES** los contactos siguen "sin enviar" y se reintentan despues.
- [ ] **CUANDO** el servicio externo rechaza un contacto **ENTONCES** queda "rechazado" con el motivo visible.

## Restricciones

- Las credenciales y el certificado del usuario permanecen en su equipo; no se envian a la web publica ni a ningun servidor propio.
- No se envia ningun contacto a un servicio externo sin que el usuario haya configurado y activado ese servicio.
- No se elimina funcionalidad existente sin aprobacion explicita (Art. 5).
- Debe funcionar en Windows; Linux y macOS como plataformas secundarias.

## Dependencias

- Una cuenta del usuario en cada servicio y, para LoTW, un certificado de operador ya emitido por el servicio.
- La herramienta oficial de firma de LoTW instalada en el equipo del usuario.
- El logbook existente (contactos, import/export, premios).

---

## Comportamiento Esperado

### Flujo Principal

1. El usuario abre el panel de confirmaciones y activa los servicios que usa (LoTW, eQSL, Club Log), introduciendo credenciales y, para LoTW, indicando su certificado y ubicacion de estacion.
2. Pulsa "Probar" y ve si la configuracion es correcta o que corregir.
3. Pulsa "Enviar pendientes": el sistema prepara solo los contactos no enviados, los firma (LoTW), los envia y muestra el resultado por contacto.
4. Pulsa "Descargar confirmaciones": el sistema obtiene las confirmaciones, las cruza con el logbook y actualiza el estado.
5. En el logbook ve una columna de estado por servicio y puede filtrar por "sin enviar", "enviado" o "confirmado".
6. Los premios se recalculan con las confirmaciones nuevas.
7. Si activa el modo automatico, el envio ocurre al guardar un contacto o cada cierto tiempo, y la descarga se repite periodicamente, con aviso de novedades.

### Casos Limite

- Si el certificado esta caducado o no existe: se explica como renovarlo; no se envia nada.
- Si la herramienta de firma no esta instalada: se explica como instalarla y donde indicar su ubicacion.
- Si un contacto no tiene los datos que exige el servicio (por ejemplo cuadricula o ubicacion): se marca "rechazado" localmente con el motivo, sin enviarlo.
- Si la descarga trae confirmaciones que no corresponden a ningun contacto local: se ignoran y se cuentan en el resumen.
- Si hay varios contactos locales que podrian coincidir con una confirmacion: se confirma el mas cercano en tiempo y se avisa de la ambiguedad.
- Si el servicio externo esta caido: se reintenta con espera creciente y con tope; tras varios fallos seguidos se pausa y se avisa.
- Si el usuario cambia de equipo: las credenciales no se trasladan; debe configurarlas de nuevo.

---

## Delta de Especificacion

> Spec viva `docs/specs/confirmaciones.md` (linea base de la Fase 0, ya creada): los requisitos nuevos son AÑADIDO y los que cambian una carencia documentada son MODIFICADO o ELIMINADO.

**Spec viva afectada:** `docs/specs/confirmaciones.md`

### AÑADIDO

#### Requisito: Envio firmado a LoTW
El sistema DEBE firmar con el certificado del usuario todo contacto antes de enviarlo a LoTW y NO DEBE enviar contactos sin firmar.

- **CUANDO** el usuario envia contactos a LoTW **ENTONCES** se firman con su certificado y el estado pasa a "enviado".
- **CUANDO** el certificado esta caducado o ausente **ENTONCES** no se envia nada y se explica como resolverlo.
- **CUANDO** la herramienta de firma no esta disponible **ENTONCES** no se envia nada y se explica como instalarla.

#### Requisito: Estado de confirmacion por contacto y servicio
El sistema DEBE guardar para cada contacto y cada servicio su estado (sin enviar, enviado, confirmado, rechazado), las fechas relevantes y el motivo de un rechazo.

- **CUANDO** se envia un contacto a un servicio **ENTONCES** queda "enviado" con la fecha de envio.
- **CUANDO** se recibe su confirmacion **ENTONCES** queda "confirmado" con la fecha de confirmacion.
- **CUANDO** el servicio lo rechaza **ENTONCES** queda "rechazado" con el motivo.

#### Requisito: Envio incremental e idempotente
El sistema DEBE enviar a cada servicio solo los contactos que aun no estan enviados a el y NO DEBE crear duplicados al repetir un envio.

- **CUANDO** se repite un envio **ENTONCES** solo se envian los contactos pendientes.
- **CUANDO** un envio se interrumpe a medias **ENTONCES** al repetirlo no se duplican los ya enviados.

#### Requisito: Descarga y cruce de confirmaciones
El sistema DEBE descargar las confirmaciones, cruzarlas con los contactos locales por indicativo, fecha y hora con tolerancia, banda y grupo de modo, y actualizar el estado.

- **CUANDO** una confirmacion coincide con un contacto local **ENTONCES** ese contacto queda "confirmado".
- **CUANDO** una confirmacion no coincide con ningun contacto **ENTONCES** se ignora y se cuenta en el resumen.
- **CUANDO** varias confirmaciones coinciden con un mismo contacto **ENTONCES** se registra una sola.
- **CUANDO** un contacto de FT8 se confirma con modo agrupado como datos **ENTONCES** el cruce lo considera equivalente.

#### Requisito: Credenciales protegidas
El sistema DEBE guardar las credenciales cifradas en el equipo del usuario, no enviarlas a ningun servidor propio y no escribirlas en registros ni en direcciones registradas.

- **CUANDO** el usuario guarda credenciales **ENTONCES** se almacenan cifradas y no aparecen en ningun archivo de configuracion legible.
- **CUANDO** la aplicacion registra una peticion a un servicio externo **ENTONCES** el registro no contiene contrasenas ni claves.

#### Requisito: Validacion previa y vista previa del envio
El sistema DEBE revisar los contactos antes de enviarlos y mostrar una vista previa, para evitar envios con errores.

- **CUANDO** el usuario pulsa "Vista previa" **ENTONCES** ve cuantos contactos se enviaran, cuales tienen datos que faltan y cuales parecen duplicados o con fechas imposibles.
- **CUANDO** un contacto tiene un error de datos **ENTONCES** no se envia y se explica como corregirlo.

#### Requisito: Varios indicativos y certificados
El sistema DEBE permitir configurar mas de un indicativo (portatil, club, antiguo), cada uno con su certificado y ubicacion.

- **CUANDO** el usuario tiene dos indicativos configurados **ENTONCES** cada contacto se firma y envia con el que le corresponde.

#### Requisito: QSL en papel
El sistema DEBE permitir registrar manualmente QSL de papel enviadas y recibidas por contacto, y listar las pendientes.

- **CUANDO** el usuario marca una QSL de papel como recibida **ENTONCES** el contacto cuenta como confirmado por ese medio en los premios que lo admiten.

#### Requisito: Panel de confirmaciones
El sistema DEBE ofrecer un panel con configuracion por servicio, botones de probar, enviar y descargar, y resumen de resultados.

- **CUANDO** el usuario pulsa "Probar" **ENTONCES** ve si la configuracion es valida o el motivo del fallo en menos de 10 s.
- **CUANDO** termina un envio o una descarga **ENTONCES** ve un resumen con enviados, rechazados, confirmados nuevos e ignorados.
- **CUANDO** el usuario pulsa "Exportar pendientes" **ENTONCES** obtiene un fichero con los contactos aun por enviar y los enviados sin confirmar, por servicio, con indicativo, fecha, banda y modo.

#### Requisito: Estado visible y filtrable en el logbook
El sistema DEBE mostrar en el logbook el estado por servicio y permitir filtrar por el.

- **CUANDO** el usuario filtra por "confirmado en LoTW" **ENTONCES** solo ve contactos con esa confirmacion.
- **CUANDO** el usuario filtra por servicio y por rango de fecha del ultimo envio **ENTONCES** solo ve los contactos cuyo ultimo envio a ese servicio cae en el rango.

#### Requisito: Automatizacion opcional
El sistema DEBE ofrecer envio automatico al guardar un contacto o periodico, y descarga periodica, siempre desactivados por defecto.

- **CUANDO** el modo automatico esta activo y se guarda un contacto **ENTONCES** se envia en menos de 60 s a los servicios activados.
- **CUANDO** el modo automatico esta desactivado **ENTONCES** no se envia ni descarga nada sin accion del usuario.

#### Requisito: Premios sobre confirmaciones reales
El sistema DEBE calcular los recuentos de premios con los contactos que tengan una confirmacion registrada del tipo exigido por cada premio.

- **CUANDO** se registra una confirmacion nueva **ENTONCES** los recuentos de premios se actualizan.
- **CUANDO** un contacto solo esta "enviado" **ENTONCES** no cuenta como confirmado para premios.

#### Requisito: Resiliencia ante fallos del servicio externo
El sistema DEBE reintentar con espera creciente y con tope y pausar tras fallos repetidos.

- **CUANDO** el servicio externo falla 5 veces seguidas **ENTONCES** se pausan los reintentos automaticos y se avisa al usuario.

### MODIFICADO

#### Requisito: Envio firmado a LoTW
(Nombre original: "Envio a LoTW sin firma (carencia conocida)"; renombrado en la spec viva al archivar.)
**Antes:** el ADIF se envia a LoTW tal cual, sin firma de certificado.
**Despues:** todo envio a LoTW se firma con el certificado del usuario y no se envia nada sin firmar.

- **CUANDO** se envia un ADIF a LoTW **ENTONCES** se firma antes con el certificado del usuario y solo se envia el archivo firmado.

#### Requisito: Descarga y cruce de confirmaciones
(Nombre original: "Descarga de confirmaciones sin cruce (carencia conocida)"; renombrado en la spec viva al archivar.)
**Antes:** se descarga el ADIF de confirmaciones y se devuelve siempre una lista vacia.
**Despues:** se descarga, se cruza con los contactos locales y se devuelven y guardan las confirmaciones coincidentes.

- **CUANDO** se consultan las confirmaciones de LoTW o eQSL **ENTONCES** el resultado contiene las confirmaciones que coinciden con contactos locales y cada contacto queda "confirmado".

### ELIMINADO

#### Retirado al archivar: "Sin estado por contacto (carencia conocida)" (ya no esta en la spec viva)
**Motivo:** pasa a existir estado de confirmacion por contacto y servicio, con interfaz de usuario (requisitos "Estado de confirmacion por contacto y servicio" y "Panel de confirmaciones").

---

# PARTE B — COMO (tecnico)

## Contexto Tecnico

### Hallazgos de la investigacion

- `ClienteLoTW.SubirAdifAsync` sube ADIF plano a `/lotwuser/upload` con el campo `upfile`. LoTW solo acepta ficheros firmados con TQSL (`.tq8`/`.tq7`), asi que esa subida no funciona. `ConfiguracionLoTW.RutaTqsl` y `CertificadoActivo` existen pero no se usan en ningun sitio.
- `ServicioConfirmaciones.ConsultarConfirmacionesAsync` descarga el ADIF y devuelve **siempre una lista vacia** (comentario "por ahora").
- `Qso` no tiene campos de confirmacion y `SCHEMA.md` no menciona LoTW, eQSL ni Club Log.
- Nada fuera de `Infraestructura` y los tests usa `IServicioConfirmaciones`: no hay UI.
- `DescargarConfirmacionesAsync` pone `login` y `password` en la query de la URL (es el formato de la API de LoTW sobre HTTPS). Con `IHttpClientFactory`, el registro por defecto de las peticiones incluye la URL completa: riesgo de fugar la contrasena a los registros (Art. 6).
- TQSL no esta instalado en este equipo de desarrollo: la prueba de extremo a extremo requiere el certificado real del usuario; los tests automaticos usan un ejecutable falso.

### Decisiones tomadas (opciones recomendadas)

| Decision | Eleccion |
|---|---|
| Alcance | LoTW, eQSL y Club Log, con la misma infraestructura de estado y panel |
| Firma LoTW | Invocar el TQSL oficial instalado como proceso; NO reimplementar la criptografia de firma |
| Credenciales | Cifradas con Data Protection de .NET en el equipo del usuario; nunca en `appsettings`, nunca a la Web publica (Art. 6 y 16) |
| Donde vive la UI | Escritorio y app de casa (Servicio). La Web publica no recibe credenciales |
| Almacen del estado | Tabla propia `RegistrosConfirmacion` (multi-servicio e historial), no columnas sueltas en `Qso` |
| Estado en la Web publica | Fuera del alcance de las fases obligatorias; Fase 7 opcional, tras la linea base de migraciones de Postgres (DEUDA 🟠) |

### Arquitectura Afectada

- **Capa Dominio:** `EstadoConfirmacion` (SinEnviar, Enviado, Confirmado, Rechazado), entidad `RegistroConfirmacion` persistente (el record `ConfirmacionQso` de Dominio.Dxcc ya existe para premios y NO se reutiliza) (QsoId, Servicio, Estado, FechaEnvio, FechaConfirmacion, Motivo), interfaces `IFirmadorLoTW`, `IAlmacenCredenciales` (enumeracion `ServicioExterno` ampliable: `prp-interoperabilidad-log` y `prp-servicios-en-linea` anaden valores al final, sin cambiar los existentes), `IRepositorioConfirmaciones`. Sin dependencias nuevas.
- **Capa Aplicacion:** casos de uso para enviar pendientes, descargar y cruzar, probar configuracion; `CruzadorConfirmaciones` (indicativo normalizado, tolerancia de tiempo, banda, grupo de modo).
- **Capa Infraestructura:** `FirmadorTqsl` (proceso con `ArgumentList`, sin shell, sin stdin interactivo, timeout, archivos temporales en carpeta privada y borrado garantizado), `AlmacenCredencialesProtegido` (Data Protection), `ParserConfirmacionesAdif`, `RepositorioConfirmaciones`; `ClienteLoTW` modificado; `ServicioConfirmaciones` completado (parsea y persiste). Registro de peticiones HTTP de estos clientes sin URL con credenciales.
- **Infraestructura.Sqlite:** migracion EF para `RegistrosConfirmacion` (Art. 15) con SQL revisado.
- **Servicio:** controlador API y panel Razor local de confirmaciones (vanilla JS, i18n); tarea en segundo plano para la automatizacion.
- **Escritorio:** `PanelConfirmacionesViewModel` + vista Avalonia; columna de estado en el logbook.
- **Web publica:** sin cambios en las fases obligatorias.

### Modelo de Datos

Verificar contra `SCHEMA.md` antes de escribir SQL (Art. 21). `RegistrosConfirmacion` entra en el contexto compartido; no se fija `ToTable(...)` para respetar ADR-008 (SQLite deriva el nombre del `DbSet`; Postgres lo mapea a snake_case si algun dia se migra). La Web no ejecuta `Migrate()`, asi que Postgres no se ve afectado.

| Tabla | Columna | Tipo | Descripcion |
|-------|---------|------|-------------|
| RegistrosConfirmacion | Id | guid, PK | Identificador |
| RegistrosConfirmacion | QsoId | guid, FK a Qsos | Contacto |
| RegistrosConfirmacion | Servicio | texto, CHECK (LoTW, EQsl, ClubLog, QslPapel) | Servicio externo o QSL en papel (registro manual: Enviado = enviada, Confirmado = recibida), coherente con `ServicioExterno` |
| RegistrosConfirmacion | Estado | texto, CHECK (SinEnviar, Enviado, Confirmado, Rechazado) | Estado actual |
| RegistrosConfirmacion | FechaEnvio | texto ISO "O", nulo | Coherente con el resto del modelo (ver DEUDA 🟡 de fechas) |
| RegistrosConfirmacion | FechaConfirmacion | texto ISO "O", nulo | Fecha de la confirmacion |
| RegistrosConfirmacion | Motivo | texto, nulo | Motivo del rechazo |
| RegistrosConfirmacion | (QsoId, Servicio) | indice unico | Garantiza un registro por contacto y servicio (idempotencia) |

### Integraciones

- TQSL oficial (proceso local). **Decision del analisis:** firmar **a archivo** (`.tq8`) y subir con el cliente HTTP propio, para conservar el analisis de la respuesta, el backoff y el circuit breaker; el modo alternativo (subida hecha por la propia herramienta) queda como respaldo. Los argumentos se construyen desde una **plantilla configurable** en `ConfiguracionLoTW`, porque las banderas exactas no se han podido verificar (TQSL no esta instalado en el equipo de desarrollo): se contrastan con la documentacion oficial de TQSL y se anota la prueba real en `PENDIENTES.md`.
- API de LoTW (descarga de confirmaciones), eQSL y Club Log por HTTPS.
- `Microsoft.AspNetCore.DataProtection` (paquete oficial; a verificar con Art. 22: mantenimiento y vulnerabilidades).

### Contrato de Errores

| Escenario | Codigo HTTP | Mensaje / cuerpo |
|-----------|-------------|------------------|
| Configuracion o parametros invalidos | 400 | Campo y motivo |
| No autenticado / no autorizado | 401 / 403 | "No autorizado" |
| Servicio o contacto no encontrado | 404 | "No encontrado" |
| Envio ya en curso para ese servicio | 409 | "Envio en curso" |
| Herramienta de firma ausente, certificado caducado o servicio externo caido | 503 | Causa y accion recomendada |
| Credenciales rechazadas por el servicio externo | 502 | "El servicio rechazo las credenciales" |
| Error interno | 500 | Mensaje generico, detalle en log con CorrelationId, sin credenciales |

### Delta de arquitectura

**Arquitectura vigente afectada:** `ARQUITECTURA.md` (no existe: se crea al archivar con la arquitectura vigente mas este delta).

- **AÑADIDO:** `FirmadorTqsl`, `AlmacenCredencialesProtegido`, `ParserConfirmacionesAdif`, `CruzadorConfirmaciones`, `RepositorioConfirmaciones`; entidad y tabla `RegistrosConfirmacion`; paquete `Microsoft.AspNetCore.DataProtection` en Infraestructura; panel local y de escritorio; ADR-011 (firmar con TQSL externo y almacenar credenciales cifradas).
- **MODIFICADO:** `ClienteLoTW` (de subida plana a subida firmada), `ServicioConfirmaciones` (de lista vacia a cruce y persistencia), `ConfiguracionLoTW` (deja de guardar la contrasena en claro).
- **ELIMINADO:** nada.

Invariantes: Dominio sin dependencias de infraestructura (las interfaces estan en Dominio); credenciales fuera de la Web publica (ADR-007); sin SQL concatenado.

---

## Blueprint (Fases)

### Fase 0: Linea base
**Objetivo:** Proteger lo que ya funciona (Art. 5 y 7).
**Entregable:** `docs/specs/confirmaciones.md` con el comportamiento actual y tests de caracterizacion de `ClienteLoTW`, `ClienteEQsl`, `ClienteClubLog` y `ServicioConfirmaciones` que pasan antes de cambiar nada.

### Fase 1: Seguridad y firma
**Objetivo:** Credenciales protegidas y firma de LoTW operativa.
**Entregable:** `AlmacenCredencialesProtegido`; `FirmadorTqsl` con deteccion de la herramienta, banderas verificadas contra su documentacion, timeout y limpieza de temporales; registro HTTP sin credenciales; tests con un ejecutable falso. La prueba de extremo a extremo con certificado real queda como verificacion manual del usuario.
**Depende de:** Fase 0

### Fase 2: Modelo de estado
**Objetivo:** Guardar el estado por contacto y servicio.
**Entregable:** `RegistrosConfirmacion` con migracion EF revisada, indice unico, repositorio, `SCHEMA.md` actualizado.
**Depende de:** Fase 0

### Fase 3: Envio
**Objetivo:** Envio incremental e idempotente a los tres servicios.
**Entregable:** casos de uso de envio, reintentos con backoff y circuit breaker (Art. 19; el limitador de ritmo y el circuit breaker se construyen como componentes reutilizables y no como codigo privado de estos clientes, porque `prp-servicios-en-linea` los reutiliza), resumen por contacto, validacion previa y vista previa del envio, soporte de varios indicativos con su certificado y ubicacion (la configuracion de LoTW pasa a ser una lista por indicativo).
**Depende de:** Fases 1 y 2

### Fase 4: Descarga, cruce y premios
**Objetivo:** Leer confirmaciones y usarlas.
**Entregable:** `ParserConfirmacionesAdif`, `CruzadorConfirmaciones` con los 50 casos de prueba, persistencia, integracion con DXCC y premios (solo cuentan los contactos Confirmados; Club Log no confirma premios), registro manual de QSL en papel enviadas y recibidas con la lista de pendientes.
**Depende de:** Fases 2 y 3

### Fase 5: Interfaces
**Objetivo:** Que el usuario lo vea y lo use.
**Entregable:** panel en la app de casa y en Escritorio, columna de estado y filtros en el logbook (por servicio, estado y fecha de ultimo envio), informe exportable de pendientes (CSV), textos de ayuda y confirmaciones (Art. 12), i18n (Art. 1); usa los temas del sistema de diseno cuando exista.
**Depende de:** Fase 4

### Fase 6: Automatizacion
**Objetivo:** Envio y descarga automaticos opcionales.
**Entregable:** tarea en segundo plano, ajustes, avisos de novedades; desactivado por defecto.
**Depende de:** Fase 5

### Fase 7 (opcional): Estado en la Web
**Objetivo:** Ver el estado en el logbook privado web.
**Entregable:** sincronizacion del estado por contacto, solo tras resolver la linea base de migraciones de Postgres.
**Resultado (2026-11-26):** CONSTRUIDA. `SincronizadorConfirmaciones` + `PuertaConfirmacionesWebHttp` (app de casa), `ConfirmacionesWebApiController` y `EstadoConfirmacionesViewComponent` (Web), API local `api/confirmaciones/web/*`. Opcional y desactivada por defecto; solo viaja el estado; probada con un doble en memoria y un manejador HTTP falso (sin red). La Postgres de produccion NO se toco: la tabla ya estaba en la linea base de EF (no aplicada); sin cambios de modelo; runbook en `docs/migraciones/postgres-confirmaciones-web.md`.
**Depende de:** Fase 6 y DEUDA 🟠 de migraciones

### Fase 8: Cierre
**Objetivo:** Documentar.
**Entregable:** ADR-011, `docs/specs/confirmaciones.md`, `ARQUITECTURA.md`, CHANGELOG.md, ESTRUCTURA.md, SCHEMA.md.
**Resultado (2026-11-26):** CONSTRUIDA. El ADR-011 ya lo ocupaba interoperabilidad: la decision esta en `docs/adr/ADR-030-*`. Spec viva reescrita (los tres requisitos "carencia conocida" pasan a MODIFICADO/ELIMINADO con su "Antes" en Notas; `lint_specs.py` sin errores). `ARQUITECTURA.md`, `ESTRUCTURA.md`, `SCHEMA.md`, `CHANGELOG.md`, `DEUDA.md` y `PENDIENTES.md` al dia.
**Depende de:** Fase 6

---

## Pre-Mortem

1. **Riesgo tecnico:** TQSL se comporta distinto de lo esperado (pide contrasena del certificado, abre dialogos, cambia banderas) y el proceso se cuelga o falla en silencio.
2. **Riesgo funcional:** el cruce marca como confirmado un contacto equivocado (modo agrupado, diferencia horaria, sufijos de indicativo) y los premios salen mal.
3. **Riesgo operativo:** la contrasena se filtra a los registros por la URL de descarga; o un envio se repite y duplica contactos; o hay dos bases de datos locales (Escritorio y Servicio) con estados distintos.

**Mitigaciones:**
- Riesgo 1: ejecucion sin dialogos con timeout, salida capturada, error claro si el certificado exige contrasena; banderas verificadas contra la documentacion oficial; ejecutable falso en tests; verificacion manual con certificado real.
- Riesgo 2: tolerancia de tiempo configurable, normalizacion de indicativo y de modo en el cruce, 50 casos de prueba como criterio de cierre, y ante ambiguedad se elige el mas cercano y se avisa; el premio solo cuenta lo confirmado.
- Riesgo 3: desactivar el registro de peticiones de estos clientes y redactar URLs, con un test que falla si aparece una contrasena; indice unico `(QsoId, Servicio)` para idempotencia; el estado es por base de datos y se documenta que cada app usa la suya hasta que se unifique (ver DEUDA).

---

## Ampliaciones propuestas (3 rondas)

### Ronda 1 — Lo que falta
- Vista previa y validacion antes de enviar (incorporado).
- Registro manual de QSL en papel enviadas y recibidas (incorporado).
- Informe de pendientes exportable (que falta por enviar y por confirmar).
- Filtro por fecha de ultimo envio y por servicio.

### Ronda 2 — Lo que se escapa a otros
- Varios indicativos y certificados (portatil, club) (incorporado).
- Credito DXCC que devuelve LoTW por contacto, para premios sin recalcular.
- Subida en tiempo real a Club Log al guardar cada contacto.
- Estado de autenticidad garantizada de eQSL por contacto.
- Etiquetas y lista de envio para el buro a partir de las QSL de papel pendientes.

### Ronda 3 — Lo que nadie ha pensado
- Comprobacion de salud del log antes de enviar: duplicados, cuadriculas dudosas, zonas CQ/ITU incoherentes, saltos de hora.
- Historial auditable de todos los envios y descargas, exportable.
- Ventana de envio programable (por ejemplo, de madrugada) y limite de ritmo para no saturar el servicio.
- Aviso de caducidad del certificado con antelacion.

**Se incorporan al alcance:** vista previa y validacion, QSL en papel, varios indicativos, informe exportable de pendientes y filtro por servicio y fecha de ultimo envio (Fase 5). **Pasan a PRP futuro:** credito DXCC por contacto, tiempo real de Club Log, estado de autenticidad de eQSL, etiquetas y lista de envio para el buro, salud del log, historial auditable exportable, ventana de envio programable y aviso de caducidad del certificado, todos juntos en un futuro PRP de confirmaciones fase 2 (anotar en `docs/prp/ROADMAP.md`; `prp-servicios-en-linea` NO los incluye, y tampoco la subida de Cabrillo ni del logbook a QRZ, que van a ese mismo PRP).

---

## Verificacion de Implementacion

- **Calidad de codigo:** compila sin errores ni warnings nuevos; sin `var`; null safety; metodos publicos con `/// <summary>`.
- **Funcionalidad:** cumple todos los Criterios de Exito de la Parte A.
- **Testing:** tests unitarios + integracion; todos pasan (`dotnet test`); el test flaky conocido de IA no cuenta como regresion.
- **Convergencia:** el bucle (Paso 4.5) cerro con 0 escenarios del delta sin cubrir y 0 tests rojos.
- **Spec y arquitectura vivas:** `docs/specs/confirmaciones.md` y `ARQUITECTURA.md` sincronizados; `lint_specs.py` sin errores.
- **Integracion:** servicios en DI de Servicio y Escritorio; migracion aplicada; `SCHEMA.md` actualizado.
- **Seguridad:** `/project:seguridad` ejecutado; 0 credenciales en registros ni en archivos legibles.
- **Documentacion:** CHANGELOG.md, ESTRUCTURA.md, ADR-011.
- **Consistencia de nombrado** entre capas (Art. 23) e i18n aplicado (Art. 1).

---

## Aprendizajes

> Se llena DURANTE la implementacion. No borrar.

### Gotchas
- La subida actual de LoTW envia ADIF plano; LoTW exige firma.
- `ConsultarConfirmacionesAsync` devuelve vacio siempre.

### Anti-Patrones Descubiertos
- Funcionalidad completa en Infraestructura sin ningun punto de entrada en la UI.

### Soluciones Utiles
- Para probar clientes que salen a Internet sin red real: un `HttpMessageHandler` falso que guarda la peticion (cabecera, direccion, cuerpo) y un doble de la "puerta" de salida; el sincronizador no sabe de HTTP.
- El modo demo se respeta en el propio sincronizador (parametro opcional `IServicioModoDemo`), no solo en el bucle, para que la accion manual de la API tampoco envie nada.
- Un registro remoto se copia con `CrearDesdeFotoRemota`/`AplicarFotoRemota` (valida coherencia, no aplica el grafo de transiciones): la Web refleja, no decide.
- Un modelo con "cambios pendientes" en Postgres puede venir de otros PRP: comparar el script del modelo (`dotnet ef dbcontext script`) con la linea base antes de atribuirlo a nadie.

### Gotchas (Fases 7 y 8)
- El numero de ADR previsto en el PRP (ADR-011) puede estar ocupado cuando llega el cierre: comprobar `docs/adr` justo antes de crearlo.
- La sincronizacion de contactos hacia la Web tiene un desajuste de contrato (ver `docs/specs/sincronizacion.md`): los estados de contactos que la Web no tiene quedan pendientes sin dano, pero hasta que se corrija esa carencia el estado en la Web solo aparece para los contactos que ya esten alli con el mismo identificador.
