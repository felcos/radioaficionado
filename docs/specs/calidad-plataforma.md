# Especificacion: Calidad de la plataforma (esquema, dependencias, secretos, salud, contratos y documentacion)

> **Spec viva creada al construir el PRP `prp-saneamiento-tecnico`.** Describe el comportamiento ACTUAL tras las fases construibles. Lo preparado y no aplicado en produccion se indica expresamente (la linea base de migraciones y las fechas nativas estan DIFERIDAS, ver `PENDIENTES.md`).

**Area:** Calidad de la plataforma
**Ultima actualizacion:** 2026-11-24 (PRP: saneamiento-tecnico)

---

## Requisito: Esquema de produccion versionado y reproducible

El sistema DEBE tener una linea base de migraciones que reproduzca el esquema real de la base de datos de produccion, sin ejecutarse nunca de forma automatica contra ella.

### Escenario: Migraciones de PostgreSQL coherentes con el modelo
- **CUANDO** se comparan las migraciones de `Infraestructura.Postgres` con el modelo actual
- **ENTONCES** no hay cambios pendientes y existen la linea base y la migracion de fechas
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Postgres/EsquemaPostgresTests.cs (Migraciones_ElSnapshotCoincideConElModeloActual)

### Escenario: La Web no aplica migraciones al arrancar
- **CUANDO** la aplicacion web arranca en produccion
- **ENTONCES** no llama a `Migrate()` ni a `MigrateAsync()`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Postgres/EsquemaPostgresTests.cs (LaWeb_NoAplicaMigracionesAlArrancar)

### Escenario: Registro de la linea base sin recrear las tablas existentes
- **CUANDO** se prepara la aplicacion de la linea base en produccion
- **ENTONCES** existe un script que registra la linea base como aplicada sin crear `qsos` ni `activaciones`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Postgres/EsquemaPostgresTests.cs (ElMotorDeLaLineaBase_NoCreaQsosNiActivacionesEnElScriptDeRegistro)

### Escenario: Equivalencia con el esquema exportado de produccion (carencia conocida)
- **CUANDO** se genera el esquema desde las migraciones sobre una base vacia
- **ENTONCES** debe compararse con la exportacion real de solo esquema; esa comparacion NO se ha hecho porque no hubo acceso a produccion (Paso 0 del runbook)
- **Test:** (sin test)

---

## Requisito: Fechas nativas solo en produccion

El sistema DEBE guardar las fechas de los contactos y activaciones con el tipo de fecha nativo en PostgreSQL y mantener el formato actual en la base local del escritorio.

### Escenario: Fechas de PostgreSQL con tipo nativo
- **CUANDO** se construye el modelo para PostgreSQL
- **ENTONCES** las ocho columnas de fecha de `qsos` y `activaciones` son `timestamp with time zone`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Postgres/EsquemaPostgresTests.cs (Postgres_LasOchoFechasSonTimestamptz)

### Escenario: SQLite sin cambios
- **CUANDO** se guarda un contacto en el escritorio
- **ENTONCES** la fecha sigue siendo texto ISO y la tabla se llama `Qsos`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Postgres/EsquemaPostgresTests.cs (Sqlite_ConservaLasFechasComoTexto)

### Escenario: El instante no cambia al guardar
- **CUANDO** se guarda una fecha con desfase horario distinto de cero
- **ENTONCES** se normaliza a UTC y representa el mismo instante
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Postgres/EsquemaPostgresTests.cs (Postgres_ElConvertidorNormalizaAUtcYConservaElInstante)

### Escenario: Busqueda por rango con base de datos real
- **CUANDO** se busca un mes sobre 100 000 contactos en PostgreSQL
- **ENTONCES** la consulta tarda menos de 100 ms (percentil 95); la prueba se salta sin base de datos y NO se ha ejecutado en esta maquina
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Postgres/PostgresRealTests.cs (Rendimiento_ConsultaDeUnMesSobreCienMilContactos_TardaMenosDe100msP95)

---

## Requisito: Dependencias sin vulnerabilidades altas

El sistema DEBE mantener las dependencias sin vulnerabilidades conocidas de severidad alta o critica, salvo excepcion documentada.

### Escenario: Vulnerabilidad alta sin excepcion
- **CUANDO** una dependencia directa o transitiva tiene una vulnerabilidad alta sin excepcion
- **ENTONCES** la puerta de integracion continua falla y nombra el paquete y el aviso
- **Test:** tests/RadioAficionado.Compartido.Tests/Repositorio/PuertaDeVulnerabilidadesTests.cs (SinExcepcion_FallaYNombraElPaquete)

### Escenario: Excepcion vigente
- **CUANDO** existe una excepcion documentada vigente
- **ENTONCES** la puerta la tolera y lista la fecha de revision
- **Test:** tests/RadioAficionado.Compartido.Tests/Repositorio/PuertaDeVulnerabilidadesTests.cs (ConExcepcionVigente_Pasa)

### Escenario: Excepcion vencida
- **CUANDO** vence la fecha de revision de una excepcion
- **ENTONCES** la puerta vuelve a fallar
- **Test:** tests/RadioAficionado.Compartido.Tests/Repositorio/PuertaDeVulnerabilidadesTests.cs (ConExcepcionVencida_VuelveAFallar)

---

## Requisito: Vigilancia automatica de dependencias e imagenes

El sistema DEBE proponer automaticamente actualizaciones de dependencias y de imagenes base, y usar imagenes base estables con identificador fijo.

### Escenario: Propuestas semanales
- **CUANDO** hay una version nueva de una dependencia NuGet, de una accion de GitHub o de una imagen base
- **ENTONCES** Dependabot abre una propuesta de actualizacion con periodicidad semanal (`.github/dependabot.yml`)
- **Test:** (sin test)

### Escenario: Imagenes base estables con digest
- **CUANDO** se construye la imagen del servicio
- **ENTONCES** las imagenes base son `10.0` estables con `@sha256` fijo (no se ha construido la imagen en esta maquina: sin Docker)
- **Test:** (sin test)

---

## Requisito: Secretos fuera del repositorio

El sistema NO DEBE contener contrasenas ni claves reales en ficheros versionados y DEBE guardar cifradas las claves de acceso de la app de casa.

### Escenario: Revision automatica de los ficheros versionados
- **CUANDO** se revisan los ficheros versionados o nuevos no ignorados
- **ENTONCES** no contienen contrasenas en cadenas de conexion, claves de acceso en claro, claves privadas ni tokens conocidos
- **Test:** tests/RadioAficionado.Compartido.Tests/Repositorio/RepositorioSinSecretosTests.cs (FicherosVersionados_NoContienenContrasenasNiClavesReales)

### Escenario: Clave de la app de casa cifrada
- **CUANDO** hay una clave de acceso a la web en la configuracion o en el almacen
- **ENTONCES** se copia al almacen cifrado (`ServicioExterno.RelayWeb`) y se lee de ahi; la copia en claro del fichero no se borra sola
- **Test:** tests/RadioAficionado.Servicio.Tests/Remoto/ResolutorClaveRelayTests.cs (Resolver_ConClaveEnConfiguracion_LaDevuelveYLaCopiaAlAlmacenCifrado)

### Escenario: Un fichero versionado vuelve a contener un secreto
- **CUANDO** un fichero versionado contiene una contrasena de verdad
- **ENTONCES** el detector la senala y la prueba falla
- **Test:** tests/RadioAficionado.Compartido.Tests/Repositorio/RepositorioSinSecretosTests.cs (Detector_DistingueSecretosRealesDeMarcadores)

### Escenario: Falta la cadena de conexion de la web
- **CUANDO** falta la cadena de conexion `RadioAficionado` de la web
- **ENTONCES** la aplicacion no arranca y el mensaje explica donde configurarla sin mostrar valores
- **Test:** (sin test)

---

## Requisito: Comprobaciones de salud reales

El sistema DEBE ofrecer comprobaciones de salud que verifiquen la base de datos y los servicios asociados, y que no filtren datos internos.

### Escenario: Base de datos que no responde
- **CUANDO** la base de datos no responde en 3 s
- **ENTONCES** la comprobacion indica "no disponible"
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Salud/ComprobacionesDeSaludTests.cs (BaseDeDatos_QueNoRespondeEnElLimite_DevuelveUnhealthyDentroDelLimite)

### Escenario: Servicio opcional caido
- **CUANDO** un servicio opcional (DX Cluster, relay con la web, motor de radio) esta caido
- **ENTONCES** la comprobacion indica "degradado" y no "no disponible"
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Salud/ComprobacionesDeSaludTests.cs (ServicioOpcional_Caido_EsDegradedYNoUnhealthy)

### Escenario: Respuesta sin datos internos
- **CUANDO** se consulta la comprobacion desde fuera con la base de datos caida
- **ENTONCES** responde 503 con el cuerpo "Unhealthy", sin cadenas de conexion ni rutas
- **Test:** tests/RadioAficionado.Servicio.Tests/Integracion/SaludIntegracionTests.cs (HealthReady_ConBaseDeDatosCaida_Devuelve503SinFiltrarRutasNiCadenas)

### Escenario: Compatibilidad con el lanzador
- **CUANDO** el lanzador consulta `/health` con el servicio en marcha
- **ENTONCES** recibe 200
- **Test:** tests/RadioAficionado.Servicio.Tests/Integracion/SaludIntegracionTests.cs (Health_ConBaseDeDatosDisponible_DevuelveOkConCuerpoMinimo)

---

## Requisito: Web sin dependencias no usadas

El sistema DEBE mantener la web sin referencias a capas que no usa.

### Escenario: Web sin la capa de modos digitales
- **CUANDO** se compila la web sin `Nativo.ModosDigitales`
- **ENTONCES** compila y sus pruebas pasan
- **Test:** tests/RadioAficionado.Compartido.Tests/Repositorio/ArquitecturaDeDependenciasTests.cs (Web_NoReferenciaNingunProyectoNativo)

### Escenario: Referencia nueva no permitida
- **CUANDO** se anade una referencia de proyecto no permitida por `ARQUITECTURA.md`
- **ENTONCES** la prueba de arquitectura falla y nombra el par
- **Test:** tests/RadioAficionado.Compartido.Tests/Repositorio/ArquitecturaDeDependenciasTests.cs (ReferenciasDeProyecto_RespetanLasDependenciasPermitidas)

---

## Requisito: Contrato unico de intercambio

El sistema DEBE definir cada estructura de intercambio entre el servicio local y la web protegida por una prueba de contrato sobre el JSON. La unificacion en un unico tipo NO esta hecha (carencia conocida, ver DEUDA.md).

### Escenario: Campos del JSON local protegidos
- **CUANDO** se serializa el estado de la radio, una linea de espectro o una decodificacion del servicio local
- **ENTONCES** los nombres y tipos de campo que consume el JavaScript local no cambian
- **Test:** tests/RadioAficionado.Servicio.Tests/Dtos/ContratosJsonTests.cs (EstadoRigDto_ConservaLosCamposQueLeeElJavaScriptLocal)

### Escenario: Campos del contrato remoto protegidos
- **CUANDO** se serializan los contratos compartidos del relay
- **ENTONCES** sus campos y el tipo `long` de la frecuencia minima del espectro se conservan
- **Test:** tests/RadioAficionado.Servicio.Tests/Dtos/ContratosJsonTests.cs (LineaEspectroRemotaDto_ConservaSusCamposYElTipoLongDeLaFrecuenciaMinima)

### Escenario: Estructuras duplicadas (carencia conocida)
- **CUANDO** se busca una estructura duplicada entre el servicio local y el contrato compartido
- **ENTONCES** siguen existiendo tres pares con nombres y tipos distintos (estado, espectro, decodificacion)
- **Test:** (sin test)

---

## Requisito: Documentacion de la API publica

El sistema DEBE tener documentacion XML en los miembros publicos de los proyectos de biblioteca y el compilador avisa si falta.

### Escenario: Aviso del compilador
- **CUANDO** se anade un miembro publico sin documentar en un proyecto de biblioteca
- **ENTONCES** el compilador emite el aviso CS1591 (`GenerateDocumentationFile` activo en los 13 proyectos de biblioteca; hoy 0 avisos)
- **Test:** (sin test)

---

## Requisito: Escrituras de identidad atomicas por una sola puerta

El sistema DEBE confirmar las escrituras de foro y de claves de acceso por una unica puerta que garantice atomicidad.

### Escenario: Una sola puerta
- **CUANDO** se revisa el codigo de la web
- **ENTONCES** ninguna escritura llama a `SaveChanges` fuera de la unidad de trabajo de identidad
- **Test:** tests/RadioAficionado.Web.Tests/Servicios/UnidadDeTrabajoIdentidadTests.cs (CodigoDeLaWeb_SoloConfirmaEscriturasPorLaUnidadDeTrabajo)

### Escenario: Operacion en transaccion
- **CUANDO** una operacion de foro modifica varias entidades
- **ENTONCES** se confirman en una transaccion explicita (en proveedores relacionales; la atomicidad real no se probo contra PostgreSQL)
- **Test:** tests/RadioAficionado.Web.Tests/Servicios/UnidadDeTrabajoIdentidadTests.cs (EjecutarEnTransaccion_SinTransaccionesEnElProveedor_EjecutaYDevuelveElResultado)

---

## Requisito: Pruebas deterministas

El sistema DEBE tener pruebas cuyo resultado no dependa de la hora, del azar ni del numero de hilos.

### Escenario: Prediccion con reloj fijo
- **CUANDO** se entrena el modelo de propagacion con un reloj fijo y un solo hilo
- **ENTONCES** da el mismo resultado en 100 ejecuciones seguidas
- **Test:** tests/RadioAficionado.IA.Tests/AnalizadorPropagacionMlNetTests.cs (SfiAlto_BandaAlta_ProbabilidadAlta_CienEjecucionesSeguidas)

### Escenario: Dos entrenamientos coinciden
- **CUANDO** se entrena el modelo dos veces con los mismos datos y el mismo reloj
- **ENTONCES** las predicciones coinciden
- **Test:** tests/RadioAficionado.IA.Tests/AnalizadorPropagacionMlNetTests.cs (EntrenarDosVeces_ConLosMismosDatosYElMismoReloj_DaLasMismasPredicciones)

### Escenario: Bloqueo transitorio de archivo
- **CUANDO** el archivo de perfiles de radio esta bloqueado un instante (antivirus o indexador)
- **ENTONCES** se reintenta y no se aparta como corrupto
- **Test:** tests/RadioAficionado.Servicio.Tests/ControlRig/RepositorioYMigracionTests.cs (Listar_ConArchivoBloqueadoUnInstante_ReintentaYNoLoApartaComoCorrupto)

---

## Requisito: Pruebas contra la base de datos de produccion real

El sistema DEBE ejecutar en la integracion continua pruebas contra PostgreSQL real y saltarlas sin fallar cuando no haya base de datos.

### Escenario: Con base de datos
- **CUANDO** la variable `RADIOAFICIONADO_PG_PRUEBAS` apunta a un PostgreSQL de pruebas
- **ENTONCES** las pruebas validan nombres en minusculas, tipos de fecha y restricciones en un esquema temporal propio
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Postgres/PostgresRealTests.cs (Esquema_UsaNombresEnMinusculasConGuionesBajosYFechasTimestamptz)

### Escenario: Sin base de datos
- **CUANDO** el equipo local no tiene la variable
- **ENTONCES** esas pruebas se saltan sin fallar y se listan como no ejecutadas
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Postgres/PostgresRealTests.cs (Restricciones_ElServicioDeConfirmacionDesconocidoSeRechazaEnLaBaseDeDatos)

---

## Requisito: Consultas de contactos acotadas

El sistema DEBE ofrecer una consulta acotada de contactos recientes.

### Escenario: Solo los N ultimos
- **CUANDO** se piden los N contactos mas recientes
- **ENTONCES** se devuelven solo N, del mas reciente al mas antiguo
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Persistencia/RepositorioQsoRecientesTests.cs (ObtenerRecientes_ConMasContactosQueElLimite_DevuelveSoloLosNMasRecientes)

### Escenario: La exportacion sigue completa
- **CUANDO** una exportacion necesita todos los contactos
- **ENTONCES** sigue usando la consulta completa, sin cambios de resultado (ninguna llamada existente necesitaba solo los ultimos: las 18 llamadas son estadisticas, indices, mapas o exportaciones)
- **Test:** (sin test)

---

## Requisito: Artefactos de publicacion fuera del repositorio

El sistema NO DEBE versionar carpetas de salida de publicacion.

### Escenario: Carpetas de publicacion ignoradas
- **CUANDO** se genera una carpeta `publish-*`
- **ENTONCES** el control de versiones la ignora
- **Test:** tests/RadioAficionado.Compartido.Tests/Repositorio/RepositorioSinSecretosTests.cs (GitIgnore_IgnoraLasCarpetasDePublicacion)

---

## Requisito: Arquitectura y especificaciones vivas

El sistema DEBE mantener un documento de arquitectura vigente y una especificacion viva por area que describa el comportamiento actual.

### Escenario: Arquitectura vigente
- **CUANDO** se consulta `ARQUITECTURA.md`
- **ENTONCES** describe todos los proyectos de `src/`, sus dependencias permitidas y las integraciones
- **Test:** tests/RadioAficionado.Compartido.Tests/Repositorio/ArquitecturaDeDependenciasTests.cs (TodosLosProyectosDeSrc_TienenReglas)

### Escenario: Validador de especificaciones
- **CUANDO** se ejecuta el validador de especificaciones sobre `docs/specs`
- **ENTONCES** da 0 errores y 0 avisos
- **Test:** (sin test)
