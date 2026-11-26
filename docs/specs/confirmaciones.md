# Especificacion: Confirmaciones de QSO (LoTW, eQSL, Club Log)

> **Spec viva (PRP `prp-confirmaciones-qso`, archivado el 2026-11-26).** Describe el comportamiento ACTUAL tras las Fases 0 a 7. La linea base original (Fase 0) y sus carencias estan resumidas en "Notas" con su "Antes".

**Area:** Confirmaciones de QSO
**Ultima actualizacion:** 2026-11-26 (PRP: prp-confirmaciones-qso, archivado: Fases 0 a 8)

---

## Requisito: Envio de contactos a un servicio externo

El sistema DEBE convertir los contactos a formato ADIF y enviarlos al servicio elegido (LoTW, eQSL o Club Log).

### Escenario: Envio con contactos
- **CUANDO** se pide enviar una lista de contactos a un servicio soportado
- **ENTONCES** se genera el ADIF y se delega en el cliente de ese servicio

### Escenario: Lista vacia
- **CUANDO** se pide enviar una lista vacia
- **ENTONCES** el resultado es no exitoso con el mensaje "No hay QSOs para subir."

---

## Requisito: Envio firmado a LoTW

El sistema DEBE firmar con el certificado del usuario (herramienta TQSL oficial, invocada como proceso sin shell) todo contacto antes de enviarlo a LoTW y NO DEBE enviar contactos sin firmar.

### Escenario: Envio firmado
- **CUANDO** se envia un ADIF a LoTW con la herramienta de firma disponible
- **ENTONCES** se firma antes con el certificado del indicativo y solo se sube el archivo firmado (`.tq8`, campo `upfile`), nunca el ADIF plano
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/ClienteLoTWFirmadoTests.cs (SubirAdifAsync_ConFirmaCorrecta_SubeElFicheroFirmadoYNoElAdifPlano)

### Escenario: Firma fallida o certificado ausente
- **CUANDO** TQSL falla, el certificado esta caducado o no hay ubicacion para el indicativo
- **ENTONCES** no se envia nada por HTTP y se devuelve el motivo con la accion recomendada
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/ClienteLoTWFirmadoTests.cs (SubirAdifAsync_ConFirmaFallida_NoEnviaNadaPorHttp)

### Escenario: Herramienta de firma ausente
- **CUANDO** TQSL no esta instalado o no se puede iniciar
- **ENTONCES** no se envia nada y el mensaje explica como instalarla
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/FirmadorTqslTests.cs (FirmarAsync_ConTqslAusente_ElMensajeExplicaComoInstalarla)

### Escenario: Sin temporales ni inyeccion
- **CUANDO** la firma termina, bien o mal
- **ENTONCES** no quedan archivos temporales y cada argumento se pasa por separado (sin shell)
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/FirmadorTqslTests.cs (FirmarAsync_TrasUnFallo_NoQuedanTemporales, FirmarAsync_PasaCadaArgumentoPorSeparadoYSinInyeccion)

---

## Requisito: Interpretacion de la respuesta de subida

El sistema DEBE interpretar la respuesta textual de cada servicio y extraer exito, aceptados y rechazados.

### Escenario: Respuesta con conteos
- **CUANDO** la respuesta indica cuantos contactos fueron aceptados y rechazados
- **ENTONCES** el resultado incluye esos numeros

### Escenario: Respuesta de error
- **CUANDO** la respuesta contiene un error, credenciales incorrectas o un fallo
- **ENTONCES** el resultado es no exitoso y conserva el mensaje del servicio

### Escenario: Respuesta vacia
- **CUANDO** la respuesta esta vacia
- **ENTONCES** el resultado es no exitoso, salvo los casos en que el servicio responde vacio con codigo de exito

---

## Requisito: Descarga y cruce de confirmaciones

El sistema DEBE descargar las confirmaciones de LoTW y eQSL, cruzarlas con los contactos locales por indicativo, fecha y hora con tolerancia, banda y grupo de modo, y guardar el estado "confirmado". Club Log no descarga.

### Escenario: Confirmacion que coincide
- **CUANDO** una confirmacion coincide con un contacto local
- **ENTONCES** el contacto queda "confirmado" con la fecha de confirmacion
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/ServicioConfirmacionesDescargaTests.cs (DescargarYCruzarAsync_ConConfirmacionQueCoincide_MarcaElContactoComoConfirmadoConLaFecha)

### Escenario: Confirmacion sin contacto
- **CUANDO** una confirmacion no coincide con ningun contacto
- **ENTONCES** se ignora y se cuenta en el resumen
- **Test:** tests/RadioAficionado.Dominio.Tests/Confirmaciones/CruzadorConfirmacionesTests.cs (Cruzar_ConConfirmacionSinContacto_LaCuentaComoIgnorada)

### Escenario: Varias confirmaciones para un contacto
- **CUANDO** varias confirmaciones coinciden con un mismo contacto
- **ENTONCES** se registra una sola y las demas se cuentan como duplicadas
- **Test:** tests/RadioAficionado.Dominio.Tests/Confirmaciones/CruzadorConfirmacionesTests.cs (Cruzar_ConDosConfirmacionesDelMismoContacto_RegistraSoloUna)

### Escenario: Ambiguedad
- **CUANDO** varios contactos candidatos coinciden con una confirmacion
- **ENTONCES** se elige el mas cercano en el tiempo y se avisa de la ambiguedad
- **Test:** tests/RadioAficionado.Dominio.Tests/Confirmaciones/CruzadorConfirmacionesTests.cs (Cruzar_ConVariosCandidatos_EligeElMasCercanoYAvisaAmbiguedad)

### Escenario: Descarga repetida y Club Log
- **CUANDO** se repite la descarga, o se pide a Club Log
- **ENTONCES** no se duplica ni se reconfirma nada, y Club Log no descarga
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/ServicioConfirmacionesDescargaTests.cs (DescargarYCruzarAsync_RepetidaDosVeces_NoDuplicaNiReconfirma, DescargarYCruzarAsync_ConClubLog_NoDescargaNada)

---

## Requisito: Estado de configuracion de un servicio

El sistema DEBE informar si un servicio esta configurado.

### Escenario: LoTW configurado
- **CUANDO** LoTW tiene usuario y contrasena
- **ENTONCES** el estado es verdadero

### Escenario: LoTW sin configurar
- **CUANDO** LoTW no tiene credenciales
- **ENTONCES** el estado es falso

---

## Requisito: Estado de confirmacion por contacto y servicio

El sistema DEBE guardar para cada contacto y cada servicio (LoTW, eQSL, Club Log, QSL en papel) su estado (sin enviar, enviado, confirmado, rechazado), las fechas relevantes y el motivo de un rechazo, con un unico registro por pareja (contacto, servicio).

### Escenario: Transiciones validadas
- **CUANDO** un contacto se envia, se confirma o se rechaza
- **ENTONCES** queda con su estado, su fecha y, si procede, su motivo; las transiciones incoherentes se rechazan
- **Test:** tests/RadioAficionado.Dominio.Tests/Confirmaciones/RegistroConfirmacionTests.cs (MarcarEnviado_DesdeSinEnviar_GuardaLaFechaDeEnvio, MarcarRechazado_ConMotivoVacio_LanzaExcepcion)

### Escenario: Un registro por contacto y servicio
- **CUANDO** se intenta guardar dos registros del mismo contacto y servicio
- **ENTONCES** el indice unico lo impide; el mismo contacto en dos servicios si se permite
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/RepositorioConfirmacionesTests.cs (SaveChangesAsync_ConDosRegistrosDelMismoContactoYServicio_LanzaPorElIndiceUnico)

### Escenario: Restricciones en la base de datos
- **CUANDO** se inserta un servicio o estado no permitido, o un rechazo sin motivo
- **ENTONCES** la base de datos lo rechaza (CHECK)
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/RepositorioConfirmacionesTests.cs (InsertarConSql_ConRechazadoSinMotivo_LoRechazaElCheck)

---

## Requisito: Envio incremental, idempotente y resiliente

El sistema DEBE enviar a cada servicio solo los contactos aun no enviados a el, sin duplicar al repetir, reintentar con espera creciente y pausar tras fallos repetidos.

### Escenario: Envio repetido
- **CUANDO** se repite un envio
- **ENTONCES** solo se envian los contactos pendientes y no se duplica ningun registro
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/ServicioEnvioConfirmacionesTests.cs (EnviarPendientesAsync_RepetidoDosVeces_NoReenviaNiDuplicaRegistros)

### Escenario: Envio interrumpido
- **CUANDO** un envio se interrumpe a medias y se repite
- **ENTONCES** no se reenvia lo ya enviado y se libera el bloqueo de envio en curso
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/ServicioEnvioConfirmacionesTests.cs (EnviarPendientesAsync_InterrumpidoAMedias_AlRepetirNoReenviaLoYaEnviado)

### Escenario: Cinco fallos seguidos
- **CUANDO** el servicio externo falla cinco veces seguidas
- **ENTONCES** se pausan los reintentos (15 minutos) y se avisa
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/ServicioEnvioConfirmacionesTests.cs (EnviarPendientesAsync_ConCincoFalloSeguidos_PausaLosEnvios)

### Escenario: Rechazo del servicio
- **CUANDO** el servicio rechaza el contacto
- **ENTONCES** queda "rechazado" con el motivo
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/ServicioEnvioConfirmacionesTests.cs (EnviarPendientesAsync_ConRechazoDefinitivoDelServicio_MarcaRechazadoConElMotivo)

---

## Requisito: Validacion previa y vista previa del envio

El sistema DEBE revisar los contactos antes de enviarlos y mostrar una vista previa sin enviar ni guardar estado.

### Escenario: Vista previa
- **CUANDO** el usuario pide la vista previa
- **ENTONCES** ve cuantos contactos se enviaran y cuales tienen incidencias, sin enviar nada
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/ServicioEnvioConfirmacionesTests.cs (PrepararVistaPreviaAsync_ConContactosPendientes_NoEnviaNadaNiGuardaEstado)

### Escenario: Contacto con error de datos
- **CUANDO** un contacto tiene datos faltantes, fecha imposible, banda desconocida o es duplicado
- **ENTONCES** no se envia y se explica como corregirlo
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/ValidadorContactosEnvioTests.cs (Validar_ConFechaFutura_LoRechazaPorFechaImposible)

---

## Requisito: Varios indicativos y certificados

El sistema DEBE permitir configurar mas de un indicativo propio, cada uno con su ubicacion de TQSL.

### Escenario: Dos indicativos
- **CUANDO** hay dos indicativos configurados
- **ENTONCES** cada grupo de contactos se firma y envia con la ubicacion de su indicativo; el que no tiene ubicacion se rechaza y el resto se envia
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/ServicioEnvioConfirmacionesTests.cs (EnviarPendientesAsync_ConDosIndicativosEnLoTW_EnviaCadaGrupoConSuIndicativo)

---

## Requisito: Credenciales protegidas

El sistema DEBE guardar las credenciales cifradas en el equipo del usuario, no enviarlas a ningun servidor propio ni a la Web publica, y no escribirlas en registros ni en direcciones registradas.

### Escenario: Cifrado en reposo
- **CUANDO** el usuario guarda una credencial
- **ENTONCES** ningun fichero la contiene en claro y no aparece en la configuracion legible
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/AlmacenCredencialesProtegidoTests.cs (GuardarAsync_ConSecreto_NingunFicheroContieneElTextoEnClaro)

### Escenario: Sin credenciales en los registros
- **CUANDO** se registra una peticion a un servicio externo o falla la red
- **ENTONCES** ningun registro ni excepcion contiene contrasenas ni claves
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/RegistroHttpSinCredencialesTests.cs (DescargarConfirmacionesAsync_ConClientesRegistrados_NingunRegistroContieneLaContrasenaDeLoTW)

### Escenario: Nunca se devuelven
- **CUANDO** se consultan los ajustes
- **ENTONCES** solo se informa de si existe una contrasena, nunca su valor
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/ServicioPanelConfirmacionesTests.cs (ObtenerAjustesAsync_ConContrasenaGuardada_IndicaQueExistePeroNuncaLaDevuelve)

---

## Requisito: QSL en papel

El sistema DEBE permitir registrar manualmente QSL de papel enviadas y recibidas por contacto y listar las pendientes.

### Escenario: QSL recibida
- **CUANDO** el usuario marca una QSL de papel como recibida
- **ENTONCES** el contacto cuenta como confirmado por ese medio (QSL fisica) en los premios
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/ServicioQslPapelTests.cs (ConfirmacionesParaPremios_ConQslDePapelRecibida_LaCuentaComoQslFisica)

### Escenario: Pendientes
- **CUANDO** se piden las pendientes
- **ENTONCES** se devuelven las no enviadas y las enviadas sin recibir
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/ServicioQslPapelTests.cs (ObtenerPendientesDeRecepcionAsync_DevuelveSoloLasEnviadasSinRecibir)

---

## Requisito: Premios sobre confirmaciones reales

El sistema DEBE calcular los premios solo con contactos confirmados de verdad; "enviado" y Club Log no cuentan.

### Escenario: Solo enviado
- **CUANDO** un contacto solo esta enviado, rechazado o confirmado por Club Log
- **ENTONCES** no cuenta como confirmado para premios
- **Test:** tests/RadioAficionado.Dominio.Tests/Confirmaciones/ConfirmacionesParaPremiosTests.cs (Desde_ConContactoSoloEnviado_NoLoIncluye, Desde_ConConfirmacionDeClubLog_NoLaIncluye)

---

## Requisito: Panel de confirmaciones

El sistema DEBE ofrecer en la app de casa y en Escritorio un panel con ajustes sin secretos, credenciales, probar, vista previa, enviar, descargar, informe de pendientes en CSV, QSL en papel y avisos. Las operaciones que cambian estado exigen la cabecera `X-Panel-Confirmaciones: 1`.

### Escenario: Resumen y filtros
- **CUANDO** se pide el resumen o se filtra por servicio, estado y fecha del ultimo envio
- **ENTONCES** se devuelven contadores por estado y solo los contactos que cumplen el filtro
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/ServicioPanelConfirmacionesTests.cs (ListarContactosAsync_ConRangoDeUltimoEnvio_FiltraPorElServicio)

### Escenario: Exportar pendientes
- **CUANDO** el usuario exporta los pendientes
- **ENTONCES** obtiene un CSV por servicio con indicativo, fecha, banda y modo, y las formulas se neutralizan
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/ExportadorPendientesConfirmacionesTests.cs (Generar_EnviadoSinConfirmar_AparecePeroConfirmadoNo)

### Escenario: Cabecera del panel
- **CUANDO** se llama a una operacion que cambia estado sin la cabecera del panel
- **ENTONCES** la API responde 403
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/ConfirmacionesApiControllerTests.cs

---

## Requisito: Automatizacion opcional

El sistema DEBE ofrecer envio automatico (al guardar o periodico) y descarga periodica, siempre desactivados por defecto, y no hacer nada si estan desactivados.

### Escenario: Desactivada por defecto
- **CUANDO** la automatizacion esta desactivada
- **ENTONCES** el ciclo no envia ni descarga nada
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/AutomatizacionConfirmacionesTests.cs (EjecutarCicloAsync_ConAutomatizacionDesactivada_NoEnviaNiDescargaNada)

### Escenario: Envio periodico
- **CUANDO** el modo es periodico
- **ENTONCES** se envia la primera vez y de nuevo al pasar el intervalo
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/AutomatizacionConfirmacionesTests.cs (EjecutarCicloAsync_Periodico_EnviaLaPrimeraVezYNoHastaQuePaseElIntervalo)

---

## Requisito: Estado de confirmaciones en la Web (opcional)

El sistema DEBE poder reflejar el estado de confirmacion (solo estado, nunca credenciales) en el logbook privado de la Web, de forma opcional (desactivada por defecto), idempotente y sin bloquear la app de casa si la Web no responde.

### Escenario: Desactivada por defecto
- **CUANDO** la sincronizacion con la Web no esta activada, o falta la direccion o la clave de API
- **ENTONCES** no se envia nada
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/SincronizadorConfirmacionesTests.cs (SincronizarAsync_Desactivada_NoEnviaNadaYSeOmite)

### Escenario: Solo novedades
- **CUANDO** se sincroniza varias veces
- **ENTONCES** solo se envian los estados nuevos o cambiados, en lotes de 200, y los registros sin enviar no viajan
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/SincronizadorConfirmacionesTests.cs (SincronizarAsync_SegundoCicloSinCambios_NoVuelveAEnviar)

### Escenario: Contacto aun no en la Web
- **CUANDO** la Web no tiene el contacto o no es del usuario de la clave
- **ENTONCES** el estado queda pendiente y se reintenta en el siguiente ciclo, sin revelar cual de los dos casos es
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/SincronizadorConfirmacionesTests.cs (SincronizarAsync_ConContactoDesconocidoEnLaWeb_QuedaPendienteYSeReintenta)

### Escenario: Fallo de red
- **CUANDO** la Web no responde
- **ENTONCES** no se lanza ninguna excepcion, los pendientes se conservan y no se marca el ciclo como completo
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/SincronizadorConfirmacionesTests.cs (SincronizarAsync_ConFalloDeRed_NoLanzaConservaPendientesYReintenta)

### Escenario: Transporte seguro
- **CUANDO** se envia a la Web
- **ENTONCES** la direccion es HTTPS (salvo localhost), la clave del relay va en la cabecera `X-Api-Key` y no aparece en el cuerpo, la direccion ni los errores
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Confirmaciones/SincronizadorConfirmacionesTests.cs (EnviarAsync_ConConfiguracionValida_PostConClaveEnCabeceraYSinClaveEnCuerpoNiUrl)

### Escenario: Recepcion en la Web
- **CUANDO** la Web recibe un lote con la clave de API
- **ENTONCES** solo aplica estados de contactos cuyo indicativo propio es el de la clave, de forma idempotente por (contacto, servicio), y el detalle del contacto los muestra (se omite el bloque si la tabla aun no existe en PostgreSQL)
- **Test:** tests/RadioAficionado.Web.Tests/Api/ConfirmacionesWebApiControllerTests.cs (Sincronizar_ConContactoDeOtroUsuario_NoLoGuardaYLoMarcaSinContacto, ViewComponent_SiLaConsultaFalla_NoRompeElDetalleYDevuelveContenidoVacio)

### Escenario: Ajustes en la app de casa
- **CUANDO** se guardan los ajustes de la sincronizacion
- **ENTONCES** se rechaza una direccion no HTTPS al activarla o un intervalo menor de 5 minutos
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/SincronizacionWebConfirmacionesApiControllerTests.cs (GuardarAjustes_ActivandoConHttpNoLocal_Devuelve400YNoGuarda)

---

## Notas

- Cada **Requisito** agrupa un comportamiento de negocio. Cada **Escenario** mapea a tests existentes en `tests/RadioAficionado.Infraestructura.Tests/Confirmaciones` (22 tests de linea base, todos verdes el 2026-11-23).
- Antes (linea base, 2026-11-23): el ADIF se subia a LoTW sin firma; la descarga devolvia siempre una lista vacia; no existia estado por contacto ni interfaz. Esas tres carencias se sustituyeron por los requisitos "Envio firmado a LoTW", "Descarga y cruce de confirmaciones" y "Estado de confirmacion por contacto y servicio".
- Los escenarios de "Envio de contactos", "Interpretacion de la respuesta" y "Estado de configuracion" no cambiaron.
- Decision: ADR-030 (firma con TQSL externo, credenciales cifradas locales, estado en tabla propia y sincronizacion opcional del solo estado hacia la Web).
- Pendiente de comprobacion humana (en `PENDIENTES.md`): banderas reales de TQSL, subida y cruce con datos reales, y migracion de PostgreSQL de produccion.
