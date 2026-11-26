# PRP: Saneamiento tecnico (baseline de migraciones, fechas nativas, CVE, secretos, health checks, contratos unicos, specs y arquitectura)

**Fecha:** 2026-11-23
**Autor:** Claude (con Felipe Costales)
**Estado:** Borrador (decisiones tomadas con las opciones recomendadas, Regla 1)
**Veredicto:** go
**Proyecto:** RadioAficionado

---

# PARTE A — QUE (sin tecnologia)

## Objetivo

Que la base tecnica de la plataforma quede ordenada y verificable antes de seguir creciendo: el esquema de la base de datos de produccion versionado y reproducible, fechas con tipo nativo donde la base de datos lo permite, dependencias sin vulnerabilidades altas, ningun secreto en el repositorio, comprobaciones de salud que dicen la verdad, contratos de intercambio sin duplicados, pruebas deterministas y la documentacion viva (arquitectura y especificaciones por area) que hoy no existe.

## Por Que

| Problema | Solucion |
|----------|----------|
| El esquema de produccion no esta versionado: se creo y renombro con SQL a mano, y no se puede reconstruir desde el codigo | Linea base de migraciones que reproduce el esquema real, con comprobacion de que es equivalente |
| Las fechas de los contactos se guardan como texto en produccion y las busquedas por rango empeoran con el volumen | Tipo de fecha nativo en produccion, sin tocar la base de datos local del escritorio |
| Dos dependencias de terceros tienen vulnerabilidades altas conocidas | Actualizarlas a versiones parcheadas o justificar y documentar la excepcion |
| Hay una contrasena de desarrollo en un fichero versionado y claves de acceso guardadas en claro en la configuracion local | Sacar los secretos del repositorio y guardar los de la app de casa cifrados |
| La comprobacion de salud del servicio responde "bien" aunque la base de datos este caida, y la web no tiene ninguna | Comprobaciones reales de base de datos y de servicios asociados, con respuesta que no filtra datos |
| La web carga una capa de modos digitales que no usa, y las estructuras de intercambio estan duplicadas entre el servicio local y el contrato compartido | Quitar la dependencia innecesaria y dejar un unico contrato por concepto |
| Un test de prediccion falla unas veces si y otras no, y esconde regresiones reales | Pruebas deterministas: 100 ejecuciones seguidas sin un fallo |
| Algunas operaciones de escritura de usuarios y claves no se confirman de forma atomica | Una unica puerta de confirmacion para las escrituras de identidad |
| No hay documento de arquitectura ni especificaciones por area, y los PRP no pueden calcular diferencias contra ellas | `ARQUITECTURA.md` real y una especificacion base por area, con trazabilidad a los tests existentes |
| El proceso de integracion continua no detecta dependencias vulnerables ni usa la imagen estable de la plataforma | Vigilancia automatica de dependencias, escaneo de vulnerabilidades y imagenes base fijadas |

## Criterios de Exito

- [ ] Reconstruir el esquema de la base de datos de produccion desde las migraciones sobre una base vacia produce 0 diferencias frente al esquema real exportado (comparacion de solo esquema).
- [ ] Una consulta de contactos de un mes sobre 100 000 contactos tarda menos de 100 ms (percentil 95) en la base de datos de produccion de pruebas.
- [ ] 0 vulnerabilidades de severidad alta o critica en dependencias directas y transitivas, o excepcion documentada con motivo, enlace del aviso y fecha de revision.
- [ ] 0 contrasenas o claves reales en ficheros versionados (revision automatica en cada integracion).
- [ ] La comprobacion de salud responde "no disponible" en menos de 5 s si la base de datos no responde, y "disponible" en menos de 200 ms (percentil 95) si todo esta bien.
- [ ] 0 pares de estructuras de intercambio duplicadas entre el servicio local y el contrato compartido.
- [ ] 100 ejecuciones consecutivas del test de prediccion de propagacion sin ningun fallo.
- [ ] El 100 % de las escrituras de usuarios, foro y claves de acceso se confirman por una unica puerta.
- [ ] `ARQUITECTURA.md` existe y describe el 100 % de los proyectos de `src/`; existen al menos 15 especificaciones por area con al menos 3 requisitos y un escenario por requisito, y al menos el 80 % de los escenarios cita un test existente.
- [ ] 0 avisos nuevos de compilacion y 0 tests nuevos en rojo tras cada fase.

**Criterios como escenario:**

- [ ] **CUANDO** la base de datos de produccion no responde **ENTONCES** la comprobacion de salud devuelve "no disponible" sin exponer la cadena de conexion ni detalles internos.
- [ ] **CUANDO** una dependencia con vulnerabilidad alta entra en el proyecto **ENTONCES** la integracion continua falla y nombra el paquete.
- [ ] **CUANDO** se ejecuta el test de prediccion cien veces seguidas **ENTONCES** da el mismo resultado las cien.
- [ ] **CUANDO** un fichero versionado contiene una contrasena **ENTONCES** la revision automatica lo senala antes de integrar.
- [ ] **CUANDO** se aplica la migracion de produccion **ENTONCES** primero se hace una copia de seguridad, se ejecuta en una transaccion y se verifica; si algo falla se revierte.

## Restricciones

- Ninguna migracion ni cambio de esquema se ejecuta en produccion durante la construccion: se preparan scripts y guias y se anotan como diferidos en `PENDIENTES.md` (Art. 15, Regla 4).
- No se elimina funcionalidad existente (Art. 5): quitar una dependencia sin uso no es borrar funcionalidad, pero cada quita queda justificada por una prueba; el codigo que sobre se deja y se anota la propuesta de borrado.
- La base de datos local del escritorio (SQLite) no cambia de forma: solo la de produccion.
- No se sobrescribe la configuracion de produccion del servidor (`appsettings.Production.json`).
- Las fechas siguen siendo instantes (con zona): convertir al tipo nativo no puede cambiar el momento representado.
- Ningun saneamiento puede dejar el servidor compartido con 11 aplicaciones mas sin servicio: toda accion sobre el servidor es manual, con copia previa y plan de vuelta atras.
- Cada saneamiento verifica contra el codigo actual si el problema sigue existiendo; lo que ya no aplica se declara y se retira de `DEUDA.md`.

## Dependencias

- `docs/migraciones/postgres-qsos-snakecase.md` (estado del esquema de produccion tras la nomenclatura en minusculas con guiones bajos, ADR-008).
- `prp-confirmaciones-qso` (almacen de credenciales cifradas que se reutiliza). Verificado hoy: la interfaz `IAlmacenCredenciales` ya existe en `Dominio/Interfaces` (sin versionar aun, en curso de ese PRP) y su firma exige un valor de la enumeracion `ServicioExterno` (LoTW, EQsl, ClubLog, QslPapel); su implementacion con Data Protection: no verificado. La clave de la app de casa hacia la web no es un servicio externo de confirmaciones, asi que este PRP anade a esa enumeracion un valor propio (`RelayWeb`) coordinandose con el otro PRP, y no crea una segunda interfaz ni un segundo almacen.
- `prp-control-rig-hamlib` (sustituye `ConfiguracionConexionDto` por perfiles: este PRP no lo toca).
- Acceso del usuario al servidor de produccion para aplicar los scripts al final (accion diferida).
- **Ficheros compartidos con otros PRP, modificados sin pisar su trabajo:** `ARQUITECTURA.md` (varios PRP la crean o amplian al archivarse: si ya existe, este PRP la amplia y verifica contra el codigo, nunca la sobrescribe), `.github/workflows/ci.yml` (`prp-pruebas-hardware-real` anade un job nuevo; este PRP anade pasos propios sin tocar los jobs ajenos), `.gitignore` y `docs/specs/` (reparto de areas en la Fase 8). Este PRP no modifica nada que otros PRP creen (`PerfilRadio`, `ICoordinadorPtt`, `dispositivos_movil`, tablas de confirmaciones) salvo lo declarado aqui; si un PRP posterior anade columnas de fecha a `ContextoRadioAficionado`, decide el en su propio PRP si usan texto o `timestamptz`.

---

## Comportamiento Esperado

### Flujo Principal

1. Se verifica contra el codigo actual cada elemento de `DEUDA.md` y `ERRORES.md`; los que ya no aplican se retiran con una nota y los demas entran en el plan.
2. Se arreglan, por orden de riesgo, los elementos de bajo riesgo (vulnerabilidades, secretos, comprobaciones de salud, documentacion de codigo, pruebas deterministas, integracion continua).
3. Se preparan, sin ejecutarlos en produccion, la linea base de migraciones y la conversion de fechas, con sus scripts de aplicacion, comprobacion y vuelta atras.
4. Se unifican los contratos de intercambio y se centralizan las escrituras de identidad.
5. Se redactan `ARQUITECTURA.md` y las especificaciones base por area a partir del codigo y de los tests.
6. Se anotan en `PENDIENTES.md` las acciones diferidas (aplicar migraciones, rotar credenciales, activar escaneo de secretos en el repositorio remoto).

### Casos Limite

- Si una dependencia vulnerable no tiene version parcheada: se documenta la excepcion con el aviso, el motivo por el que no afecta y una fecha de revision, y la integracion continua la tolera solo con esa excepcion explicita.
- Si el esquema real de produccion difiere del que genera la linea base: se documenta la diferencia y se decide, caso por caso, si se corrige el modelo o el esquema; nunca se fuerza.
- Si la tabla de contactos de produccion ya tiene datos al convertir fechas: el script convierte en una transaccion con copia previa y una comprobacion de recuento y de fechas minima y maxima antes y despues.
- Si un contacto antiguo tiene una fecha con un desfase horario distinto de cero: se conserva el instante, no el desfase, y se documenta.
- Si quitar una dependencia de la web hace fallar algo que se usaba de forma indirecta: se restaura la dependencia y se anota el uso real.
- Si el test de prediccion sigue siendo no determinista tras fijar el reloj: se investiga la causa (hilos de entrenamiento) antes de relajar ninguna comprobacion.
- Si las migraciones no se pueden aplicar con el servidor en marcha: se programa una ventana de mantenimiento corta y se anota en pendientes.

---

## Delta de Especificacion

> Spec viva `docs/specs/calidad-plataforma.md` no existe todavia: todo es AÑADIDO. Las especificaciones base por area (Fase 8) se redactan como linea base del comportamiento actual y no se listan aqui como requisitos nuevos.

**Spec viva afectada:** `docs/specs/calidad-plataforma.md`

### AÑADIDO

#### Requisito: Esquema de produccion versionado y reproducible
El sistema DEBE tener una linea base de migraciones que reproduzca el esquema real de la base de datos de produccion, sin ejecutarse nunca de forma automatica contra ella.

- **CUANDO** se genera el esquema desde las migraciones sobre una base vacia **ENTONCES** es equivalente al esquema real exportado de produccion.
- **CUANDO** la aplicacion arranca en produccion **ENTONCES** no aplica migraciones de forma automatica.
- **CUANDO** se prepara la aplicacion de la linea base en produccion **ENTONCES** existe un script que registra la linea base como ya aplicada sin ejecutar su creacion de tablas.

#### Requisito: Fechas nativas solo en produccion
El sistema DEBE guardar las fechas de los contactos y activaciones con el tipo de fecha nativo en la base de datos de produccion y mantener el formato actual en la base local del escritorio.

- **CUANDO** se guarda un contacto en produccion **ENTONCES** su fecha se almacena como instante con tipo nativo.
- **CUANDO** se guarda un contacto en el escritorio **ENTONCES** el formato local no cambia.
- **CUANDO** se busca por rango de fechas en produccion **ENTONCES** la busqueda usa el indice de la fecha.
- **CUANDO** se lee un contacto guardado antes de la conversion **ENTONCES** representa el mismo instante.

#### Requisito: Dependencias sin vulnerabilidades altas
El sistema DEBE mantener las dependencias sin vulnerabilidades conocidas de severidad alta o critica, salvo excepcion documentada.

- **CUANDO** una dependencia directa o transitiva tiene una vulnerabilidad alta **ENTONCES** la integracion continua falla y nombra el paquete y el aviso.
- **CUANDO** existe una excepcion documentada vigente **ENTONCES** la integracion continua la tolera y lista la fecha de revision.
- **CUANDO** vence la fecha de revision de una excepcion **ENTONCES** la integracion continua vuelve a fallar.

#### Requisito: Vigilancia automatica de dependencias e imagenes
El sistema DEBE proponer automaticamente actualizaciones de dependencias y de imagenes base, y usar imagenes base estables con identificador fijo.

- **CUANDO** hay una version nueva de una dependencia o de una imagen base **ENTONCES** se abre una propuesta de actualizacion automatica con periodicidad semanal.
- **CUANDO** se construye la imagen del servicio **ENTONCES** las imagenes base son versiones estables con identificador fijo.

#### Requisito: Secretos fuera del repositorio
El sistema NO DEBE contener contrasenas ni claves reales en ficheros versionados y DEBE guardar cifradas las claves de acceso de la app de casa.

- **CUANDO** se revisan los ficheros versionados **ENTONCES** no contienen contrasenas ni claves reales.
- **CUANDO** el usuario guarda la clave de acceso de la app de casa a la web **ENTONCES** se almacena cifrada y no aparece en ningun fichero de configuracion legible.
- **CUANDO** falta la cadena de conexion de la web **ENTONCES** la aplicacion no arranca y explica donde configurarla sin mostrar valores.
- **CUANDO** un fichero versionado vuelve a contener un secreto **ENTONCES** la revision automatica falla.

#### Requisito: Comprobaciones de salud reales
El sistema DEBE ofrecer comprobaciones de salud que verifiquen la base de datos y los servicios asociados, y que no filtren datos internos.

- **CUANDO** la base de datos no responde en 3 s **ENTONCES** la comprobacion indica "no disponible".
- **CUANDO** un servicio opcional (cluster de DX, relay con la web) esta caido **ENTONCES** la comprobacion indica "degradado" y no "no disponible".
- **CUANDO** se consulta la comprobacion desde fuera **ENTONCES** la respuesta no contiene cadenas de conexion, rutas ni mensajes internos.
- **CUANDO** el lanzador consulta la comprobacion de arranque **ENTONCES** sigue recibiendo respuesta correcta en cuanto el servicio esta en marcha.

#### Requisito: Web sin dependencias no usadas
El sistema DEBE mantener la web sin referencias a capas que no usa.

- **CUANDO** se compila la web sin la capa de modos digitales **ENTONCES** compila y sus pruebas pasan, o la dependencia queda justificada por el uso real encontrado.
- **CUANDO** se anade una referencia nueva a la web **ENTONCES** una prueba de arquitectura comprueba que respeta las dependencias permitidas.

#### Requisito: Contrato unico de intercambio
El sistema DEBE definir cada estructura de intercambio entre el servicio local y la web una sola vez.

- **CUANDO** se serializa el estado de la radio, una linea de espectro o una decodificacion **ENTONCES** se usa el contrato compartido unico.
- **CUANDO** la interfaz local del servicio recibe esos datos **ENTONCES** los nombres y tipos de campos que consume no cambian (prueba de contrato sobre el JSON).
- **CUANDO** se busca una estructura duplicada entre el servicio local y el contrato compartido **ENTONCES** no existe ninguna.

#### Requisito: Documentacion de la API publica
El sistema DEBE tener documentacion XML en el 100 % de los miembros publicos de los proyectos de biblioteca y que el compilador avise si falta.

- **CUANDO** se anade un miembro publico sin documentar en un proyecto de biblioteca **ENTONCES** el compilador emite un aviso.
- **CUANDO** se compila el proyecto **ENTONCES** hay 0 avisos de documentacion pendiente.

#### Requisito: Escrituras de identidad atomicas por una sola puerta
El sistema DEBE confirmar las escrituras de usuarios, foro y claves de acceso por una unica puerta que garantice atomicidad.

- **CUANDO** una operacion de foro o de claves de acceso modifica varias entidades **ENTONCES** se confirman todas o ninguna.
- **CUANDO** falla una escritura intermedia **ENTONCES** no queda ningun cambio parcial.

#### Requisito: Pruebas deterministas
El sistema DEBE tener pruebas cuyo resultado no dependa de la hora, del azar ni del numero de hilos.

- **CUANDO** se ejecuta el test de prediccion de propagacion con un reloj fijo **ENTONCES** da el mismo resultado en 100 ejecuciones consecutivas.
- **CUANDO** se entrena el modelo dos veces con los mismos datos **ENTONCES** las predicciones coinciden.

#### Requisito: Pruebas contra la base de datos de produccion real
El sistema DEBE ejecutar en la integracion continua un conjunto de pruebas contra una base de datos real del mismo tipo que produccion, y saltarlas sin fallar cuando no haya base de datos disponible.

- **CUANDO** la integracion continua dispone de la base de datos **ENTONCES** las pruebas validan nombres en minusculas con guiones bajos, tipos de fecha y restricciones.
- **CUANDO** el equipo local no tiene base de datos **ENTONCES** esas pruebas se saltan sin fallar y se listan como no ejecutadas.

#### Requisito: Consultas de contactos acotadas
El sistema DEBE ofrecer una consulta acotada de contactos recientes y usarla donde no se necesita la lista completa.

- **CUANDO** una pantalla solo necesita los ultimos N contactos **ENTONCES** pide solo N y no la lista completa.
- **CUANDO** una exportacion necesita todos los contactos **ENTONCES** sigue usando la consulta completa sin cambios de resultado.

#### Requisito: Artefactos de publicacion fuera del repositorio
El sistema NO DEBE versionar carpetas de salida de publicacion.

- **CUANDO** se genera una carpeta de publicacion **ENTONCES** el control de versiones la ignora.

#### Requisito: Arquitectura y especificaciones vivas
El sistema DEBE mantener un documento de arquitectura vigente y una especificacion viva por area que describa el comportamiento actual.

- **CUANDO** se consulta `ARQUITECTURA.md` **ENTONCES** describe todos los proyectos, sus dependencias permitidas y las integraciones.
- **CUANDO** se consulta la especificacion de un area **ENTONCES** cada requisito tiene escenarios y, cuando existe, el test que lo cubre.
- **CUANDO** se ejecuta el validador de especificaciones **ENTONCES** da 0 errores y 0 avisos.

---

# PARTE B — COMO (tecnico)

## Contexto Tecnico

### Inventario verificado contra el codigo actual (2026-11-23)

| Elemento de `DEUDA.md` o `ERRORES.md` | Estado verificado | Accion |
|---|---|---|
| Sin migracion EF formal de `ContextoRadioAficionado` en PostgreSQL (🟠) | **Sigue vigente.** `Infraestructura.Postgres` solo contiene `ConfiguracionPostgres.cs` (sin carpeta de migraciones ni `MigrationsAssembly`); `Web/Migrations` solo tiene `20260517112250_Inicial` del contexto de identidad; `Web/Program.cs` no llama `Migrate()` | Linea base preparada (Fase 2) |
| `SaveChangesAsync` fuera de UoW (🟠) | **Sigue vigente y ampliado.** `ForoController.cs` lineas 204 y 262; `ServicioApiKeys.cs` lineas 97, 138 y 174 (5 puntos). `IUnidadDeTrabajoIdentidad` no existe; `IUnidadDeTrabajo` cubre solo `ContextoRadioAficionado` | Fase 6 |
| `ObtenerTodosAsync` sin paginacion (🟡) | **Sigue vigente y es mayor de lo anotado.** 18 llamadas en 11 ficheros (verificado con busqueda en `src`): Escritorio (`PanelContestViewModel` x2, `PanelDxccViewModel`, `PanelLogbookViewModel`), Infraestructura (`ServicioSincronizacion` x2), Mobile (`PanelMapaMobileViewModel`), Servicio (`ContestApiController`, `DxccApiController`) y Web (`EstadisticasController` x5, `LogbookController`, `OperadoresController`, `AdifApiController`) | Fase 0: clasificar cada llamada (necesita todos o solo los ultimos N); Fase 6: consulta acotada donde baste. Las estadisticas de la web que necesitan todos los contactos quedan anotadas para un PRP futuro de calculo en la base de datos |
| Fechas como texto ISO en PostgreSQL (🟡) | **Sigue vigente.** Verificado en el codigo: `QsoConfiguracion` convierte a texto `FechaHoraInicio`, `FechaHoraFin`, `FechaCreacion` y `FechaModificacion`, y `ActivacionConfiguracion` convierte `FechaInicio`, `FechaFin`, `FechaCreacion` y `FechaModificacion` (8 columnas en total) | Fase 3 (preparado, diferido) |
| `postgres/postgres` en `Web/appsettings.json` (🟡) | **Sigue vigente y tambien en `appsettings.Development.json`** (ambos versionados). `docker-compose.yml` ya usa `${DB_PASSWORD}`; la contrasena de CI es solo de pruebas | Fase 4 |
| `ClaveApi` de la app de casa en configuracion (hallazgo nuevo) | `Servicio/appsettings.json` guarda `Remoto:ClaveApi` en texto (verificado: vacia en el repositorio, en claro cuando el usuario la rellena; no verificado donde guarda el Servicio la copia que rellena el usuario) | Fase 4 (almacen cifrado) |
| `System.Security.Cryptography.Xml 9.0.0` (NU1903) | **Sigue vigente.** Aparece en `project.assets.json` de `Infraestructura.Sqlite` e `Infraestructura.Postgres` como dependencia transitiva. Estado actual del aviso: no verificado (se comprueba con `dotnet list package --vulnerable --include-transitive` en la Fase 0) | Fase 1 |
| `Tmds.DBus.Protocol 0.20.0` (NU1903, GHSA-xrw6-gwf8-vvr9) | **Sigue vigente** en `Escritorio` (assets); no aparece en Web ni en Mobile (no verificado fuera de Escritorio) | Fase 1 |
| `Dockerfile` con imagen `preview` sin digest (🟡) | **Sigue vigente.** Lineas 7 y 38 usan `10.0-preview`; `ci.yml` usa `dotnet-quality: 'preview'`. .NET 10 ya es estable en la fecha de este PRP: el digest se obtiene al implementar (requiere red; si no, queda en pendientes) | Fase 1 |
| Sin escaneo CVE en CI (🟡) | **Sigue vigente.** No existe `.github/dependabot.yml` ni paso de vulnerabilidades en `ci.yml`. Ademas el servicio `postgres` de CI se levanta pero ninguna prueba lee `ConnectionStrings__DefaultConnection` (busqueda en `src` y `tests`: sin resultados) | Fases 1 y 7 |
| Health check trivial en el Servicio (🟡) | **Sigue vigente.** `Servicio/Program.cs:96` `AddHealthChecks()` sin comprobaciones; `:176` mapea `/health`. **La Web no tiene ninguno.** `Lanzador` usa `/health` para saber que el Servicio arranco | Fase 5 |
| Web referencia `Nativo.ModosDigitales` (🟡) | **Sigue vigente.** `Web.csproj:25` y uso unico en `Web/Program.cs:56` (`AgregarModosDigitales()`), y el ADR-006 ya lo senala como violacion (solo usa enums presentes en Dominio). La busqueda de usos directos en la Web no encuentra ninguno; si algun servicio de la Web resuelve algo registrado ahi: no verificado | Fase 6 (prueba por eliminacion) |
| DTOs duplicados Servicio y Compartido | **Sigue vigente.** `EstadoRigDto`/`EstadoRigRemotoDto`, `LineaEspectroDto`/`LineaEspectroRemotaDto` (cambia el tipo de `FrecuenciaMinHz`: double frente a long) y `MensajeDecodificadoDto`/`MensajeDecodificadoRemotoDto`; `ConversorEstadoRemoto` los convierte. `ConfiguracionConexionDto` queda para `prp-control-rig-hamlib` | Fase 6 |
| Metodos publicos sin `/// <summary>` (🟡) | **Casi resuelto** (conteos de un barrido heuristico, no del compilador; no verificados con exactitud). Un barrido heuristico (no del compilador) encuentra unos 28 miembros publicos sin documentar de unos 2 400: `Infraestructura` 20, `Web` 5, `Mobile.Android` 2, `Escritorio` 1; las interfaces de `Dominio` estan completas. `GenerateDocumentationFile` no esta activo en ningun `.csproj` | Fase 1 (activar el aviso del compilador y documentar lo que salga) |
| Test flaky `SfiAlto_BandaAlta_ProbabilidadAlta` | **La causa descrita ya no es correcta.** `AnalizadorPropagacionMlNet` ya fija `new MLContext(seed: 42)` y `Random(42)` para los datos. Causas probables aun abiertas: (a) `RealizarPrediccion` usa `DateTime.UtcNow` (hora y mes) como caracteristicas, por lo que el resultado cambia con la hora de ejecucion; (b) `FastTree` entrena con varios hilos. Ninguna esta confirmada | Fase 0 (reproducir) y Fase 1 |
| `ERRORES.md`: tests de integracion con InMemory por `DateTimeOffset` en SQLite | Vigente; la causa exacta esta sin documentar y InMemory ignora la nomenclatura de columnas (ADR-008) | Fase 7 (documentar y cubrir con pruebas contra PostgreSQL real) |
| Carpetas `publish-deploy/`, `publish-servicio-*` sin ignorar | **Hallazgo nuevo.** Aparecen como no versionadas en el estado de git; el patron `**/[Pp]ublish/` no las cubre | Fase 1 |
| Tablas `AspNet*` en PascalCase | **Descartado con motivo:** es el valor por defecto de Identity y ADR-008 lo deja fuera de alcance | No se toca |
| i18n de textos en `wwwroot/js` (🟡) | **Fuera de este PRP:** pertenece a `prp-i18n-web` (PRP 11) | Remitido |
| Pendientes del PRP de control de radio (PTT GPIO y CM108, split simulado, Android e iOS directo, guia Linux y macOS, radios sin CAT) | **Fuera de este PRP:** los cubren `prp-ptt-gpio-cm108`, la Fase 3 y la Fase 8 de `prp-control-rig-hamlib` y el roadmap | Remitido |
| Falsos positivos descartados de la auditoria de 2026-06-12 | No se tocan | Ninguna |

### Decisiones tomadas (opciones recomendadas)

| Decision | Eleccion |
|---|---|
| Baseline EF | Migracion `LineaBaseContextoRadioAficionado` en `Infraestructura.Postgres` con su propia tabla de historial (`__ef_historial_radioaficionado`) para no mezclarla con la del contexto de identidad; en produccion NO se ejecuta su `Up()`: se registra como aplicada con un script |
| Migraciones al arrancar | La Web sigue sin llamar `Migrate()` (servidor compartido, Art. 15); se aplican a mano con scripts idempotentes revisados |
| Fechas | Conversion a `timestamptz` (las 8 columnas de `qsos` y `activaciones`) solo con `Database.IsNpgsql()` dentro de la configuracion compartida (cambia lo que ADR-008 deja intacto: se anota como actualizacion de ADR-008); los valores se escriben en UTC (Npgsql exige desfase cero); se pierde el desfase horario original, que no se usa en ADIF; conversion de datos por script preparado y diferido |
| CVE | Referencia directa a la version parcheada para forzar la transitiva; si no hay version parcheada, `NuGetAuditSuppress` con motivo, mas entrada en `DEUDA.md`. Como `NuGetAuditSuppress` no caduca, las excepciones viven ademas en un fichero versionado (`docs/seguridad/excepciones-vulnerabilidades.json`: paquete, aviso, motivo, fecha de revision) que lee el paso de CI: el paso ejecuta `dotnet list package --vulnerable --include-transitive`, falla ante cualquier paquete alto o critico que no tenga excepcion vigente, y vuelve a fallar cuando vence la fecha |
| Auditoria de NuGet | `Directory.Build.props` nuevo solo con `NuGetAudit`, `NuGetAuditMode=all` y `NuGetAuditLevel=high`; no se activan otros ajustes globales para no generar avisos nuevos de golpe |
| Documentacion XML | `GenerateDocumentationFile` en los proyectos de biblioteca (`Dominio`, `Aplicacion`, `Compartido`, `Infraestructura`, `Infraestructura.Sqlite`, `Infraestructura.Postgres`, `IA` y los `Nativo.*`); no se activa el aviso del compilador en las aplicaciones (`Web`, `Servicio`, `Escritorio`, `Mobile*`, `Lanzador`), pero lo pendiente que ya se detecto en ellas (Web 5, Mobile.Android 2, Escritorio 1) se documenta igualmente por la regla global del usuario; se documenta lo pendiente en la misma fase |
| Secretos de desarrollo | Quitar la contrasena de ambos `appsettings`; la cadena de conexion de desarrollo va por User Secrets o variable de entorno; guia en `docs/` |
| Clave de la app de casa | Almacen cifrado con Data Protection reutilizando `IAlmacenCredenciales` de `prp-confirmaciones-qso` (con un valor nuevo `RelayWeb` en `ServicioExterno`); el paquete `Microsoft.AspNetCore.DataProtection` lo incorpora ese PRP y pasa por Art. 22 alli; si este PRP se ejecuta antes, lo verifica aqui y el otro lo reutiliza |
| Health checks | Comprobaciones propias con `IHealthCheck` (sin paquetes nuevos): `/health` (compatible con el lanzador), `/health/live` y `/health/ready`; respuesta minima sin detalles hacia fuera; la comprobacion de base de datos tiene un tiempo maximo de 3 s y la respuesta completa tarda menos de 5 s |
| UoW de identidad: alcance | Las escrituras directas del contexto (`ForoController`, `ServicioApiKeys`); las de usuarios las hace `UserManager` de Identity, que ya confirma por si mismo y queda fuera del alcance |
| Web y modos digitales | Prueba por eliminacion: si nada falla, se quita la referencia y el registro (el codigo no se borra); si falla, se documenta el uso y se mantiene |
| DTOs | Contratos de `Compartido` como unicos para estado, espectro y decodificaciones; `Servicio.Dtos` correspondiente queda obsoleto (se marca y se anota la propuesta de borrado); prueba de contrato sobre el JSON para proteger el JavaScript local |
| UoW de identidad | `IUnidadDeTrabajoIdentidad` en la Web (el contexto vive en `Web/Data`), con transaccion explicita para operaciones multi-entidad |
| Test flaky | Reloj inyectable (`TimeProvider`) en `AnalizadorPropagacionMlNet` con valor por defecto del sistema, y entrenamiento de un solo hilo si la prueba de 100 ejecuciones lo exige; el aserto no se relaja |
| Pruebas contra PostgreSQL | Categoria `Postgres` con atributo que se salta sin variable de entorno; el servicio `postgres` ya existente en `ci.yml` se aprovecha |
| `.gitignore` | Anadir `publish-*/` |

### Arquitectura Afectada

- **Raiz del repositorio:** `Directory.Build.props` nuevo, `.github/dependabot.yml` nuevo, cambios en `.github/workflows/ci.yml` y en `Dockerfile`, `.gitignore`, `docs/migraciones/` (dos runbooks nuevos), `docs/guias/secretos-desarrollo.md`, `CONTRIBUIR.md`, `ARQUITECTURA.md`, `docs/specs/*.md` (sin tocar las specs de areas de otros PRP).
- **Capa Compartido:** contratos unicos (cambio de tipo en un campo, ver Riesgos).
- **Capa Dominio / Aplicacion:** documentacion XML pendiente; consulta acotada `ObtenerRecientesAsync(int)` en `IRepositorioQso`; sin dependencias nuevas.
- **Capa Infraestructura:** `RepositorioQso`, configuracion por proveedor de fechas, documentacion.
- **Infraestructura.Postgres:** migracion de linea base, tabla de historial propia, fabrica de contexto en diseno, conversion de fechas.
- **Infraestructura.Sqlite:** sin cambios de esquema.
- **IA:** `AnalizadorPropagacionMlNet` con reloj inyectable (constructor adicional; el actual se mantiene).
- **Servicio:** comprobaciones de salud, almacen cifrado de la clave de acceso, contratos unicos.
- **Web:** comprobaciones de salud, `IUnidadDeTrabajoIdentidad` y cambios en `ForoController` y `ServicioApiKeys`, referencia y registro de modos digitales (prueba por eliminacion), configuracion sin secretos.
- **Escritorio:** actualizacion de la dependencia con vulnerabilidad y llamadas a la consulta acotada.
- **Mobile:** llamada a la consulta acotada.
- **Tests:** pruebas nuevas por fase, atributo de pruebas contra PostgreSQL, prueba de arquitectura de dependencias, prueba de contrato JSON, prueba determinista de IA.

### Modelo de Datos

Verificado contra `SCHEMA.md` (estado del 2026-06-12 mas la nomenclatura aplicada el 2026-06-13): `qsos` y `activaciones` en produccion con columnas en minusculas con guiones bajos y fechas como `text`. No hay tablas nuevas. Cambios de esquema **preparados y diferidos** (Art. 15):

| Tabla | Columna | Cambio | Descripcion |
|-------|---------|--------|-------------|
| qsos | fecha_hora_inicio | de text a timestamptz, `USING fecha_hora_inicio::timestamptz` (la conversion con `::` de un texto con desfase respeta el instante; se comprueba en la Fase 3) | Instante en UTC; el indice `ix_qsos_fecha_hora_inicio` se recrea por el cambio de tipo |
| qsos | fecha_hora_fin | de text (nulo) a timestamptz (nulo) | Idem |
| qsos | fecha_creacion, fecha_modificacion (nulo) | de text a timestamptz | Idem |
| activaciones | fecha_inicio, fecha_fin (nulo), fecha_creacion, fecha_modificacion (nulo) | de text a timestamptz | Idem; el inventario se confirma contra la base real en la Fase 0 |
| (esquema) | `__ef_historial_radioaficionado` | tabla nueva de historial de migraciones del contexto principal | Evita mezclar con el historial del contexto de identidad |

Runbooks nuevos: `docs/migraciones/postgres-baseline-ef.md` y `docs/migraciones/postgres-fechas-timestamptz.md`, ambos con Paso 0 (copia con `pg_dump`, estado del servidor y recuento de filas), transaccion, verificacion y vuelta atras, y marcados como "NO EJECUTADO". `SCHEMA.md` se actualiza al preparar cada migracion y de nuevo cuando el usuario confirme la aplicacion.

### Integraciones

- `dotnet ef` (migraciones y scripts idempotentes), `pg_dump` (copia y exportacion del esquema), NuGet Audit, Dependabot y Docker (digest de imagenes).
- ASP.NET Core Health Checks (nativo), Data Protection (almacen de credenciales).
- PostgreSQL 17 del servicio de CI para las pruebas reales.

### Contrato de Errores

| Escenario | Codigo HTTP | Mensaje / cuerpo |
|-----------|-------------|------------------|
| Comprobacion de salud: todo correcto | 200 | "Healthy" |
| Comprobacion de salud: servicio opcional caido | 200 | "Degraded" (sin detalles hacia fuera) |
| Comprobacion de salud: base de datos no disponible | 503 | "Unhealthy" (sin cadena de conexion ni rutas) |
| Falta la cadena de conexion al arrancar la web | n/a (la aplicacion no arranca) | Mensaje que indica donde configurarla, sin valores |
| Escritura de identidad que falla a medias | 500 | Mensaje generico, detalle en log con CorrelationId; sin cambios parciales |
| Contrato compartido con campo desconocido o invalido | 400 | Campo y motivo |

### Delta de arquitectura

**Arquitectura vigente afectada:** `ARQUITECTURA.md` (no existe: este PRP la crea con la arquitectura real y los deltas de los PRP anteriores que ya se hayan archivado).

- **AÑADIDO:** `ARQUITECTURA.md`; `docs/specs/*.md` base por area y `docs/specs/calidad-plataforma.md`; `Directory.Build.props`; `.github/dependabot.yml`; migracion de linea base y tabla de historial propia en `Infraestructura.Postgres`; `IUnidadDeTrabajoIdentidad`; comprobaciones de salud (`/health/live` y `/health/ready`) en Web y Servicio; almacen cifrado de la clave de acceso del Servicio; prueba de arquitectura de dependencias; categoria de pruebas `Postgres`; ADR nuevo "Esquema de produccion versionado con linea base y aplicacion manual" (numero siguiente libre al archivar; ADR-009 y ADR-010 los reserva `prp-control-rig-hamlib`) y nota de actualizacion en ADR-008 (fechas nativas por proveedor) y en ADR-006 (referencia de la Web a `Nativo.ModosDigitales` resuelta).
- **MODIFICADO:** `Web.csproj` (si la prueba por eliminacion lo permite, sin `Nativo.ModosDigitales`), configuracion de fechas por proveedor, `AnalizadorPropagacionMlNet` (reloj inyectable), `ci.yml` (imagen estable, escaneo de vulnerabilidades, pruebas contra PostgreSQL), `Dockerfile` (imagen estable con digest), `ForoController` y `ServicioApiKeys` (UoW), contratos de estado, espectro y decodificaciones (unicos en `Compartido`), `.gitignore`.
- **ELIMINADO:** nada. Los `Servicio.Dtos` sustituidos y la registracion de modos digitales sobrante se dejan marcados y se proponen para borrado en `PENDIENTES.md`.

Invariantes: el esquema de produccion solo cambia con scripts revisados y aplicados a mano; SQLite no cambia; ninguna capa interna depende de una externa; la Web sigue sin acceso a hardware (ADR-007); los contratos compartidos no dependen del Servicio.

---

## Blueprint (Fases)

### Fase 0: Linea base y verificacion de la deuda
**Objetivo:** Proteger lo que funciona y confirmar que cada elemento del inventario sigue vigente (Art. 5 y 7).
**Entregable:** bateria completa en verde antes de tocar nada; informe de `dotnet list package --vulnerable --include-transitive` y de avisos del compilador; reproduccion del test flaky (50 ejecuciones con hora real y con hora fija) y causa identificada; inventario exacto de propiedades de fecha convertidas a texto; clasificacion de las 18 llamadas a `ObtenerTodosAsync` (necesita todos o solo los ultimos N); actualizacion de `DEUDA.md` marcando como "ya no aplica" lo que corresponda (por ejemplo, la causa descrita del test flaky).

### Fase 1: Higiene de bajo riesgo
**Objetivo:** Vulnerabilidades, imagen estable, documentacion XML, determinismo de IA y repositorio limpio.
**Entregable:** versiones parcheadas o excepciones documentadas (con su fichero de excepciones y fecha de revision); `Directory.Build.props` con NuGet Audit; paso de CI que falla ante vulnerabilidades altas o criticas sin excepcion vigente y nombra el paquete; `Dockerfile` y `ci.yml` en .NET 10 estable con digest (o pendiente si no hay red); `.github/dependabot.yml` (NuGet, GitHub Actions y Docker, semanal); `GenerateDocumentationFile` y documentacion en `Dominio`, `Aplicacion`, `Compartido` e `Infraestructura`; `AnalizadorPropagacionMlNet` con reloj inyectable y prueba de 100 ejecuciones; `.gitignore` con `publish-*/` (sin quitar las lineas existentes); informe de licencias y paso de CI que genera el inventario de paquetes (SBOM); tests de cada cambio.
**Depende de:** Fase 0

### Fase 2: Linea base de migraciones de PostgreSQL (preparada)
**Objetivo:** Que el esquema de produccion sea reproducible desde el codigo.
**Entregable:** `MigrationsAssembly` y tabla de historial propia en `AgregarPostgres`, fabrica de contexto en diseno para PostgreSQL, migracion `LineaBaseContextoRadioAficionado`, script idempotente y script de registro como aplicada, runbook `postgres-baseline-ef.md` (diferido), comparacion del esquema generado con el exportado de produccion (si el usuario lo aporta; si no, contra `SCHEMA.md` y el runbook de nomenclatura), `SCHEMA.md`.
**Depende de:** Fase 0

### Fase 3: Fechas nativas en PostgreSQL (preparada)
**Objetivo:** `timestamptz` solo en produccion.
**Entregable:** configuracion por proveedor con `Database.IsNpgsql()`, conversion a UTC al escribir, migracion y script de conversion con recuento y fechas minima y maxima antes y despues, runbook `postgres-fechas-timestamptz.md` (diferido), pruebas contra PostgreSQL real y de ida y vuelta sin cambio de instante, SQLite intacto con test.
**Depende de:** Fase 2

### Fase 4: Secretos
**Objetivo:** Ningun secreto en el repositorio ni en claro en la app de casa.
**Entregable:** `appsettings` sin contrasena, guia de User Secrets y variable de entorno, mensaje claro si falta la cadena de conexion, almacen cifrado de `Remoto:ClaveApi` con migracion del valor existente (la copia en claro no se borra automaticamente: se deja y se anota en `PENDIENTES.md` para que el usuario la retire tras comprobar que el almacen la lee bien, Art. 5), valor `RelayWeb` en `ServicioExterno`, revision automatica de secretos en `ci.yml` (sin acciones de terceros no verificadas: una prueba propia que busca patrones en los ficheros versionados), entradas en `PENDIENTES.md` (rotar la contrasena si alguna vez se uso fuera de desarrollo; activar el escaneo de secretos del repositorio remoto).
**Depende de:** Fase 0 (y `prp-confirmaciones-qso` para el almacen)

### Fase 5: Comprobaciones de salud reales
**Objetivo:** Que "disponible" signifique disponible.
**Entregable:** `IHealthCheck` de base de datos (con tiempo maximo de 3 s), de cluster de DX, de relay y de motor de radio (degradado) en el Servicio; `/health/live` y `/health/ready` en Web y Servicio; `/health` compatible con `Lanzador`; respuestas sin detalles hacia fuera; tests.
**Depende de:** Fase 0

### Fase 6: Contratos unicos, atomicidad y dependencias de la Web
**Objetivo:** Quitar duplicados y asegurar escrituras.
**Entregable:** contratos de `Compartido` como unicos para estado, espectro y decodificaciones y prueba de contrato del JSON que consume el JavaScript local; `IUnidadDeTrabajoIdentidad` y refactor de `ForoController` y `ServicioApiKeys`; consulta acotada `ObtenerRecientesAsync` aplicada a las pantallas que solo necesitan los ultimos; prueba por eliminacion de `Nativo.ModosDigitales` en la Web; prueba de arquitectura de dependencias; tests.
**Depende de:** Fase 1

### Fase 7: Pruebas contra PostgreSQL real y documentacion del error historico
**Objetivo:** Que lo que InMemory no ve se compruebe.
**Entregable:** categoria `Postgres` con salto sin variable de entorno, paso de `ci.yml` que la usa con el servicio existente, pruebas de nomenclatura en minusculas con guiones bajos (ADR-008), de tipos de fecha y de restricciones; prueba de rendimiento con 100 000 contactos (consulta de un mes en menos de 100 ms, percentil 95) y plan de ejecucion de las consultas por indicativo, banda y fecha; causa raiz de `DateTimeOffset` con SQLite documentada en `ERRORES.md`.
**Depende de:** Fases 2 y 3

### Fase 8: Arquitectura y especificaciones vivas
**Objetivo:** Crear la documentacion de la que dependen los demas PRP.
**Entregable:** `ARQUITECTURA.md` (diagrama Mermaid, capas, dependencias permitidas, modulos, integraciones, stack real, invariantes, ADR relacionados; si el documento ya existe porque otro PRP lo creo al archivarse, se amplia y se contrasta con el codigo sin borrar sus deltas) y las especificaciones base por area a partir del codigo y de los tests: `logbook-adif.md`, `dx-cluster.md`, `alertas.md`, `compliance-bandas.md`, `contests.md`, `activaciones.md`, `dxcc-diplomas.md`, `propagacion.md`, `tarjetas-qsl.md`, `waterfall-audio.md`, `ia.md`, `sincronizacion.md`, `web-identidad.md`, `web-foro.md`, `configuracion-copias.md` y `calidad-plataforma.md` (16 ficheros; el minimo exigido es 15); cada requisito con escenarios y referencia al test existente; los requisitos sin test van a `DEUDA.md`. **Reparto con otros PRP:** estas especificaciones no tocan las areas cuyo fichero reservan otros PRP (`control-rig.md` incluido el relay actual, `confirmaciones.md`, `ptt.md`, `movil-control-remoto.md`, `pruebas-hardware.md`, `sdr.md`, `packet-aprs.md`, `satelites.md`, `decodificadores.md` para los modos digitales, `i18n.md`, `interfaz-temas.md`): cada uno de esos PRP documenta su linea base en su Fase 0. Antes de crear una spec se comprueba que el fichero no exista; si existe, no se sobrescribe.
**Depende de:** Fases 1 a 7

### Fase 9: Cierre
**Objetivo:** Dejar el estado limpio y las acciones diferidas anotadas.
**Entregable:** `DEUDA.md` depurado (resueltos, ya no aplican y pendientes), `PENDIENTES.md` con las acciones diferidas (aplicar linea base y fechas en produccion, rotar credenciales, activar escaneo del repositorio remoto, obtener digest si no hubo red), ADR, `CONTRIBUIR.md` breve con la plantilla de incidencias, CHANGELOG.md, ESTRUCTURA.md, `ARQUITECTURA.md` y specs sincronizadas.
**Depende de:** Fase 8

---

## Pre-Mortem

1. **Riesgo tecnico:** el esquema generado por la linea base no coincide con el real de produccion (indices, restricciones, tipos), o la conversion de fechas deja la tabla bloqueada o con datos alterados.
2. **Riesgo funcional:** unificar los contratos cambia un nombre o tipo (por ejemplo, el tipo de la frecuencia minima del espectro) y rompe el JavaScript de la interfaz local o de la web de forma silenciosa; quitar una dependencia de la web rompe algo que se resolvia de forma indirecta.
3. **Riesgo operativo:** una accion de saneamiento toca el servidor compartido (migracion, rotacion de claves) sin copia ni vuelta atras, o el cambio de secretos deja el entorno de desarrollo sin conexion a la base de datos y nadie sabe configurarlo.

**Mitigaciones:**
- Riesgo 1: comparacion de solo esquema contra una exportacion real antes de aprobar; la linea base se registra sin ejecutar su `Up()`; conversion de fechas en una transaccion con copia previa, recuento y fechas minima y maxima antes y despues, y vuelta atras escrita; nada de esto se ejecuta en la construccion.
- Riesgo 2: prueba de contrato sobre el JSON real de los hubs y de la web (campos y tipos), revision del JavaScript local y de la web que consume cada campo, y la prueba por eliminacion de la dependencia con restauracion inmediata si algo falla.
- Riesgo 3: scripts y guias con Paso 0 (copia y estado), aplicacion manual en ventana de mantenimiento, guia de User Secrets con los comandos exactos, mensaje de arranque que dice donde configurar la cadena de conexion y entradas completas en `PENDIENTES.md`.

---

## Ampliaciones propuestas (3 rondas)

### Ronda 1 — Lo que falta

- **R1.1 Prueba de arquitectura de dependencias:** una prueba que falla si una capa referencia a otra no permitida (por ejemplo, Web referenciando Nativo.*). *Incorporada* (Web sin dependencias no usadas, Fase 6).
- **R1.2 Analizadores de calidad y de seguridad de .NET como avisos informativos**, sin romper la compilacion. *Incorporada* de forma informativa en `Directory.Build.props` (Fase 1); activarlos como errores pasa a PRP futuro.
- **R1.3 Copia de seguridad y restauracion probadas de la base de datos de produccion** (con prueba de restauracion en una base temporal). *Incorporada* como guia y script en el runbook (Fase 2).
- **R1.4 Indices revisados contra las consultas reales** (contactos por indicativo, banda, fecha) con plan de ejecucion en PostgreSQL. *Incorporada* en las pruebas contra PostgreSQL real (Fase 7).
- **R1.5 Registro de migraciones aplicadas visible en la web de administracion o en la comprobacion de salud (version del esquema).** *Incorporada* en `/health/ready` solo localmente, nunca hacia fuera (Fase 5).

### Ronda 2 — Lo que se escapa a otros programas y usuarios

- **R2.1 Despliegue reproducible:** script de publicacion con comprobacion previa (version, pruebas verdes, copia) para el servidor ARM64. *PRP futuro* (`prp-despliegue-reproducible`): toca produccion y requiere decision del usuario.
- **R2.2 Inventario de materiales de software (SBOM) por version publicada**, util para auditorias de licencias y vulnerabilidades. *Incorporada* como paso de CI que genera la lista de paquetes (Fase 1).
- **R2.3 Revision de licencias de dependencias** (por ejemplo, las que impone el aviso de Hamlib o de bibliotecas nativas). *Incorporada* como informe de licencias en `docs/` (Fase 1).
- **R2.4 Reglas de contribucion y plantilla de incidencias** para quien quiera colaborar (otro idioma, otro sistema). *Incorporada* como `CONTRIBUIR.md` breve (Fase 9).
- **R2.5 Verificacion de que los ficheros de configuracion de usuario del escritorio y del servicio local no se exponen en copias de seguridad en claro.** *Incorporada* en la revision de secretos (Fase 4).
- **R2.6 Compatibilidad con otras bases de datos (por ejemplo, un servidor MySQL en alojamientos baratos).** *PRP futuro* (`prp-otros-proveedores-bd`): hoy el producto soporta dos proveedores y anadir un tercero es un proyecto aparte.

### Ronda 3 — Lo que nadie ha pensado

- **R3.1 Modo "solo lectura" de emergencia de la web** si la base de datos esta degradada (leer logbook, no escribir), con aviso en pantalla. *PRP futuro* (`prp-resiliencia-web`).
- **R3.2 Tiempo de arranque y consumo de memoria como metricas con umbral en CI** (regresion de rendimiento). *Incorporada* como prueba informativa (Fase 7).
- **R3.3 Rotacion y caducidad de claves de acceso de la app de casa** con aviso previo al usuario. *PRP futuro* (se enlaza con `prp-plataforma-accesibilidad`).
- **R3.4 Fecha de caducidad en las excepciones de vulnerabilidades** para que no se queden para siempre. *Incorporada* (Dependencias sin vulnerabilidades altas, Fase 1).
- **R3.5 Registro de decisiones de saneamiento:** cada elemento de `DEUDA.md` retirado conserva motivo y fecha en una seccion de "Resuelto" o "Ya no aplica". *Incorporada* (Fases 0 y 9).
- **R3.6 Prueba de recuperacion ante desastre:** reconstruir la base desde copia y migraciones en un entorno limpio y comprobar que la aplicacion arranca. *Incorporada* como guia (Fase 2); la automatizacion pasa al PRP de despliegue.

**Para ROADMAP (PRP futuros a anotar):** `prp-despliegue-reproducible`, `prp-otros-proveedores-bd`, `prp-resiliencia-web`, `prp-estadisticas-en-bd` (las estadisticas de la web cargan todos los contactos en memoria; moverlas a agregaciones en la base de datos); la rotacion de claves se anota dentro de `prp-plataforma-accesibilidad`.

---

## Verificacion de Implementacion

- **Calidad de codigo:** compila sin errores ni warnings nuevos; sin `var`; null safety; 0 avisos de documentacion XML en los proyectos de biblioteca.
- **Funcionalidad:** cumple todos los Criterios de Exito de la Parte A; cada elemento del inventario esta resuelto, marcado "ya no aplica" o remitido a su PRP.
- **Testing:** tests unitarios, de contrato JSON, de arquitectura y de integracion; pruebas `Postgres` que se saltan sin base de datos; test de IA 100 veces seguidas; todo pasa (`dotnet test`). Tras corregir su causa, el test de IA deja de ser "flaky conocido".
- **Convergencia:** el bucle (Paso 4.5) cerro con 0 escenarios del delta sin cubrir y 0 tests rojos.
- **Spec y arquitectura vivas:** `ARQUITECTURA.md` y las especificaciones base sincronizadas; `lint_specs.py` sin errores ni avisos sobre `docs/specs` y `docs/prp`.
- **Integracion:** migraciones preparadas, no aplicadas en produccion (diferidas en `PENDIENTES.md`); `SCHEMA.md` actualizado; `ci.yml` con escaneo de vulnerabilidades, imagen estable y pruebas contra PostgreSQL.
- **Seguridad:** `/project:seguridad`; 0 secretos en ficheros versionados; respuesta de salud sin datos internos; clave de la app de casa cifrada.
- **Documentacion:** CHANGELOG.md, ESTRUCTURA.md, ADR, runbooks, guia de secretos de desarrollo, `DEUDA.md` depurado.
- **Consistencia de nombrado** entre capas (Art. 23) e i18n aplicado a los mensajes nuevos (Art. 1).

---

## Aprendizajes

> Se llena DURANTE la implementacion. No borrar.

### Gotchas
- La causa descrita en `DEUDA.md` y `ERRORES.md` del test de IA (falta de semilla) ya no es correcta: la semilla esta fijada; sospechosos reales son la hora del sistema usada como caracteristica y el entrenamiento multihilo.
- Dos contextos de base de datos en la misma base comparten por defecto la tabla de historial de migraciones.
- `Npgsql` exige desfase cero para `timestamptz` con `DateTimeOffset`.
- El servicio `postgres` de `ci.yml` existe pero ninguna prueba lo usa.

### Anti-Patrones Descubiertos
- Esquema de produccion creado y renombrado a mano sin version.
- Estructuras de intercambio duplicadas con tipos distintos entre servicio y contrato compartido.
- Secretos en ficheros de configuracion versionados y en claro en la configuracion local.

### Soluciones Utiles
- (pendiente)
