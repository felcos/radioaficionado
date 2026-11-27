# Especificacion: Plataforma (paquetes de configuracion, copias, acceso local, CLI, diagnostico, extensiones, actualizador, telemetria y webhooks)

> **Spec viva del PRP `prp-plataforma-accesibilidad` (Fases 0 a 4 y 7 a 9 y webhooks de la Fase 5).** Describe el comportamiento ACTUAL. La linea base de copias y configuracion esta en `docs/specs/configuracion-copias.md`; la accesibilidad y los atajos, en ADR-029. Lo que exige red, servidor, clave de firma, lector de pantalla o hardware reales queda en `PENDIENTES.md`.

**Area:** Plataforma local (`plataforma.json`, `credenciales-locales.json`, `auditoria-config.jsonl`, `extensiones/`, `telemetria/`, `webhooks.json`, `actual.json`)
**Ultima actualizacion:** 2026-11-27 (puesta al dia: ficheros de secretos con permisos, clave publica del actualizador, lista cerrada de ejecutables, cabeceras del Servicio; antes 2026-11-26, PRP plataforma-accesibilidad)

---

## Requisito: Exportar e importar la configuracion

El sistema DEBE exportar la configuracion, los perfiles, los atajos y las extensiones a un solo fichero y DEBE importarlos en otro equipo con vista previa y reversion.

### Escenario: Ida y vuelta en un equipo limpio
- **CUANDO** se importa en un equipo limpio un paquete exportado sin secretos
- **ENTONCES** la configuracion queda igual salvo los secretos no incluidos
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ServicioPaquetesTests.cs (ImportarEnEquipoLimpio_SinSecretos_LaConfiguracionQuedaIgualSalvoLosSecretos)

### Escenario: La importacion falla a medias
- **CUANDO** la importacion falla despues de escribir algun fichero
- **ENTONCES** se vuelve al estado previo (ficheros antiguos restaurados y nuevos retirados)
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ServicioPaquetesTests.cs (Importar_QueFallaAMedias_VuelveAlEstadoPrevioSinCambios)

### Escenario: Paquete de una version posterior
- **CUANDO** el paquete es de un esquema mas nuevo
- **ENTONCES** se importa solo lo reconocible y se avisa
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ServicioPaquetesTests.cs (Importar_ConEsquemaPosterior_ImportaLoReconocibleYAvisa)

### Escenario: Vista previa sin cambios
- **CUANDO** se previsualiza un paquete
- **ENTONCES** se ve que ficheros son nuevos, modificados o iguales y no se cambia nada
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ServicioPaquetesTests.cs (Previsualizar_IndicaNuevoModificadoYSinCambios_SinTocarNada)

### Escenario: Paquete danado o malicioso
- **CUANDO** un fichero del paquete no coincide con su suma, lleva una ruta que sale de la carpeta o el paquete supera 200 MB
- **ENTONCES** se rechaza o se ignora el fichero y no se escribe fuera de la carpeta de datos
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ServicioPaquetesTests.cs (Previsualizar_ConFicheroAlteradoDentroDelPaquete_RechazaPorIntegridad)

### Escenario: Interfaz de exportar e importar
- **CUANDO** se exporta e importa por la interfaz local
- **ENTONCES** el paquete no contiene secretos, el cambio queda en el registro y un fichero que no es un paquete da 400
- **Test:** tests/RadioAficionado.Servicio.Tests/Plataforma/PlataformaIntegracionTests.cs (ExportarEImportar_IdaYVueltaPorLaInterfaz_YQuedaEnElRegistroDeCambios)

---

## Requisito: Secretos fuera de la exportacion

El sistema NO DEBE incluir contrasenas, claves ni certificados en una exportacion salvo peticion expresa con frase de paso.

### Escenario: Sin marcar secretos
- **CUANDO** el usuario exporta sin marcar secretos
- **ENTONCES** el fichero no contiene ninguno y al importar se conservan los secretos locales del destino
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ServicioPaquetesTests.cs (Exportar_SinSecretos_ElPaqueteNoContieneNingunSecreto, Importar_PaqueteSinSecretos_ConservaLosSecretosLocalesDelEquipoDestino)

### Escenario: Con secretos y frase de paso
- **CUANDO** incluye secretos
- **ENTONCES** van cifrados (PBKDF2 y AES-GCM) y no se importan con una frase incorrecta
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ServicioPaquetesTests.cs (Exportar_ConSecretos_VanCifradosYNoSeImportanConFraseIncorrecta); tests/RadioAficionado.Infraestructura.Tests/Plataforma/PlataformaCompartidoTests.cs (CifradorFrasePasoTests)

---

## Requisito: Copia automatica periodica, integridad y restauracion

El sistema DEBE crear copias periodicas con retencion, comprobar su integridad y permitir restaurarlas total o parcialmente.

### Escenario: Llega la hora programada
- **CUANDO** ha pasado la frecuencia configurada
- **ENTONCES** se crea una copia, se verifica y se aplica la retencion por antiguedad (diarias, semanales, mensuales)
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/CopiasYCredencialesTests.cs (Ejecutar_CuandoToca_CreaYVerificaLaCopia, DebeCrear_SegunLaFrecuencia); tests/RadioAficionado.Infraestructura.Tests/Plataforma/PlataformaCompartidoTests.cs (PoliticaRetencionCopiasTests)

### Escenario: La copia nueva falla
- **CUANDO** la copia no se puede crear o no verifica
- **ENTONCES** se anota, no se aplica la retencion y la anterior se conserva
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/CopiasYCredencialesTests.cs (Ejecutar_SiLaCopiaNuevaFalla_ConservaLasAnterioresYNoAplicaRetencion)

### Escenario: Dos procesos a la vez
- **CUANDO** el Servicio y el Escritorio intentan copiar a la vez
- **ENTONCES** un bloqueo de fichero evita la copia duplicada
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/CopiasYCredencialesTests.cs (Ejecutar_ConOtroProcesoCopiando_NoDuplicaLaCopia)

### Escenario: Restaurar crea antes una copia del estado actual
- **CUANDO** el usuario restaura una copia
- **ENTONCES** se crea antes una copia del estado actual (sin pisar la que se restaura) y solo se restaura lo pedido
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/CopiasYCredencialesTests.cs (Restaurar_Total_CreaAntesUnaCopiaDelEstadoActual, Restaurar_Parcial_NoCambiaElResto)

### Escenario: Copia danada o ruta ajena
- **CUANDO** la copia no coincide con su manifiesto o la ruta no es de una copia propia
- **ENTONCES** no se restaura nada
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/CopiasYCredencialesTests.cs (Restaurar_CopiaDanada_NoRestauraNada, Verificar_ConRutaFueraDeLaCarpetaDeCopias_NoLaAcepta)

### Escenario: Bases de datos
- **CUANDO** se pide restaurar una base de datos sin confirmarlo
- **ENTONCES** se rechaza (la aplicacion debe estar cerrada)
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/CopiasYCredencialesTests.cs (Restaurar_BaseDeDatosSinConfirmar_SeRechaza)

---

## Requisito: Carpeta de datos configurable

El sistema DEBE poder usar una carpeta de datos portable, externa o compartida y avisar si no esta disponible.

### Escenario: Resolucion y disponibilidad
- **CUANDO** hay variable de entorno, puntero o marca portable
- **ENTONCES** gana el entorno, luego el puntero, luego la carpeta junto al ejecutable, luego la predeterminada, y se avisa si la unidad no esta
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/CopiasYCredencialesTests.cs (CarpetaDatosTests)

### Escenario: Carpeta compartida entre equipos
- **CUANDO** dos equipos intentan usar la carpeta a la vez
- **ENTONCES** el segundo ve el aviso de bloqueo y no escribe
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/CopiasYCredencialesTests.cs (Bloqueo_ElSegundoEquipoVeElAvisoYNoEscribe)

---

## Requisito: Acceso local protegido

El sistema DEBE exigir una credencial con permisos acotados a todo programa externo que use la interfaz local y proteger las escrituras frente a paginas web ajenas.

### Escenario: Sin credencial y paginas ajenas
- **CUANDO** un programa llama sin credencial o una pagina ajena intenta leer o escribir
- **ENTONCES** se rechaza (401 y 403) y el cuerpo no revela el motivo exacto
- **Test:** tests/RadioAficionado.Servicio.Tests/Plataforma/CredencialLocalMiddlewareTests.cs (Invoke_ProgramaExternoSinCredencial_Es401, Invoke_PaginaAjenaSinCredencial_Es403, Invoke_ElCuerpoDelRechazoNoRevelaElMotivoExacto)

### Escenario: Permisos
- **CUANDO** una credencial tiene solo lectura
- **ENTONCES** no puede escribir ni ver lo sensible
- **Test:** tests/RadioAficionado.Servicio.Tests/Plataforma/CredencialLocalMiddlewareTests.cs (Invoke_CredencialSoloDeLectura_NoPuedeEscribirNiVerLoSensible)

### Escenario: Revocacion
- **CUANDO** el usuario revoca una credencial
- **ENTONCES** deja de funcionar al instante y en menos de 5 s desde otro proceso
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/CopiasYCredencialesTests.cs (Revocar_DejaDeFuncionarAlInstante, Revocar_DesdeOtroProcesoSeVeEnMenosDe5Segundos)

### Escenario: El valor no se guarda
- **CUANDO** se crea una credencial
- **ENTONCES** solo se guardan su prefijo y su suma con sal; el valor se muestra una vez
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/CopiasYCredencialesTests.cs (Crear_NoGuardaElValorEnElFichero)

### Escenario: Credencial de sesion local
- **CUANDO** arranca el Servicio
- **ENTONCES** crea una credencial de sesion con todos los permisos, anula la anterior y la deja para el Escritorio y la CLI
- **Test:** tests/RadioAficionado.Servicio.Tests/Plataforma/CredencialLocalMiddlewareTests.cs (SesionLocal_AlArrancarDejaUnaCredencialConTodosLosPermisos_YLaSiguienteAnulaLaAnterior)

---

## Requisito: Interfaz documentada

El sistema DEBE ofrecer una descripcion formal de la interfaz local y un visor local sin recursos externos.

### Escenario: Documento y visor sin conexion
- **CUANDO** el usuario abre la documentacion
- **ENTONCES** ve todos los puntos de acceso con su descripcion, permiso y ejemplo, sin recursos externos
- **Test:** tests/RadioAficionado.Servicio.Tests/Plataforma/PlataformaIntegracionTests.cs (Documentacion_ElDocumentoOpenApiIncluyeLosPuntosDeAccesoDeLaPlataforma, Visor_FuncionaSinRecursosExternos)

### Escenario: Punto de acceso sin documentar
- **CUANDO** se anade un punto de acceso sin documentar
- **ENTONCES** la bateria de pruebas falla
- **Test:** tests/RadioAficionado.Servicio.Tests/Plataforma/DocumentacionApiTests.cs (TodoPuntoDeAccesoApiEstaDocumentado_SalvoLaLineaBase, LaLineaBaseSoloPuedeBajar_NoDebeTenerEntradasYaDocumentadasOInexistentes)

---

## Requisito: Herramienta de linea de comandos

El sistema DEBE ofrecer una herramienta de linea de comandos con salida legible por personas y por programas y codigos de salida distintos.

### Escenario: Ayuda con ejemplos
- **CUANDO** el usuario ejecuta la ayuda
- **ENTONCES** ve los comandos con ejemplos y los codigos de salida, en espanol o ingles
- **Test:** tests/RadioAficionado.Cli.Tests/AplicacionCliTests.cs (Ayuda_ListaLosComandosConEjemplosYLosCodigosDeSalida, Ayuda_EnIngles_SeMuestraEnIngles)

### Escenario: Servicio no esta en marcha
- **CUANDO** el servicio no responde
- **ENTONCES** la herramienta devuelve el codigo 3 y un mensaje claro
- **Test:** tests/RadioAficionado.Cli.Tests/AplicacionCliTests.cs (ServicioNoEnMarcha_DevuelveCodigoDeServicioYMensajeClaro)

### Escenario: Salida para programas y codigos distintos
- **CUANDO** se pide `--json` o falla una operacion
- **ENTONCES** se obtiene JSON y cada fallo HTTP tiene su propio codigo de salida
- **Test:** tests/RadioAficionado.Cli.Tests/AplicacionCliTests.cs (UnaRespuestaDeError_SeTraduceAUnCodigoDeSalidaDistinto, ContactosListar_ConJson_ImprimeElCuerpoTalCual)

---

## Requisito: Paquete de diagnostico sin datos sensibles

El sistema DEBE crear un paquete de diagnostico con registros, versiones, estado y configuracion saneada, con vista previa, y NO DEBE incluir secretos ni datos privados.

### Escenario: Secretos sembrados
- **CUANDO** hay secretos en la configuracion, los registros, las credenciales o los webhooks
- **ENTONCES** el paquete no los contiene y las rutas con el nombre de usuario llevan un marcador
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ExtensionesDiagnosticoTests.cs (Crear_ConSecretosSembradosEnConfiguracionYRegistros_NoLosContiene); tests/RadioAficionado.Infraestructura.Tests/Plataforma/PlataformaCompartidoTests.cs (SaneadorDiagnosticoTests)

### Escenario: Vista previa
- **CUANDO** el usuario lo previsualiza
- **ENTONCES** ve la lista de contenidos, lo ocultado en cada uno y lo excluido
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ExtensionesDiagnosticoTests.cs (Previsualizar_ListaContenidosYCuentaLoOcultado)

### Escenario: Salud del sistema
- **CUANDO** el usuario abre la pagina de salud
- **ENTONCES** ve las herramientas externas detectadas, la escritura en la carpeta de datos, el espacio en disco y la version
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ExtensionesDiagnosticoTests.cs (ComprobarSalud_DetectaHerramientasYEscritura)

---

## Requisito: Extensiones con permisos

El sistema DEBE permitir instalar extensiones de datos y de proceso externo con permisos declarados, concedidos por el usuario y revocables, y NO DEBE ejecutar codigo de extensiones dentro de la aplicacion.

### Escenario: Instalar y decidir
- **CUANDO** el usuario instala una extension
- **ENTONCES** ve los permisos que pide, concede los que quiere y una extension de proceso recibe una credencial con solo esos permisos
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ExtensionesDiagnosticoTests.cs (Instalar_ExtensionDeProceso_CreaUnaCredencialConSoloLosPermisosConcedidos, Examinar_MuestraLosPermisosQuePideSinInstalar)

### Escenario: Sin permiso
- **CUANDO** una extension intenta algo sin permiso
- **ENTONCES** se rechaza y se registra
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ExtensionesDiagnosticoTests.cs (Comprobar_SinPermiso_RechazaYLoRegistra)

### Escenario: Desinstalar
- **CUANDO** el usuario desinstala una extension
- **ENTONCES** se retiran sus ficheros, sus datos y sus credenciales
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ExtensionesDiagnosticoTests.cs (Desinstalar_RetiraDatosCredencialesYPermisos)

### Escenario: Manifiesto invalido
- **CUANDO** el manifiesto es invalido o pide un permiso desconocido
- **ENTONCES** no se instala y se explica cada motivo
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ExtensionesDiagnosticoTests.cs (Instalar_ConManifiestoInvalido_NoInstalaYExplicaElMotivo); tests/RadioAficionado.Servicio.Tests/Plataforma/PlataformaIntegracionTests.cs (Extensiones_ConManifiestoInvalido_Es400ConElMotivo)

---

## Requisito: Actualizacion segura con reversion

El sistema DEBE comprobar actualizaciones, verificar firma y suma de control antes de instalar, instalar solo con consentimiento y volver a la version anterior si la nueva no arranca.

### Escenario: Version nueva
- **CUANDO** hay una version nueva y autentica
- **ENTONCES** se avisa con las novedades y no se instala sin consentimiento
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ActualizacionesTelemetriaWebhooksTests.cs (Comprobar_ConVersionNuevaAutentica_AvisaConLasNovedades, Preparar_SinConsentimiento_NoDescargaNada)

### Escenario: Firma o suma que no coinciden
- **CUANDO** la firma o la suma de control no coinciden
- **ENTONCES** no se instala y se avisa
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ActualizacionesTelemetriaWebhooksTests.cs (Comprobar_ConManifiestoFirmadoPorOtraClave_LoRechaza, Preparar_ConSumaIncorrecta_NoInstalaYLimpia)

### Escenario: La version nueva no arranca
- **CUANDO** la version nueva no confirma el arranque tras varios intentos
- **ENTONCES** se vuelve a la anterior automaticamente
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ActualizacionesTelemetriaWebhooksTests.cs (ResolverVersionAArrancar_SiLaNuevaNoConfirmaTrasVariosIntentos_VuelveALaAnterior)

### Escenario: Sin conexion o desactivado
- **CUANDO** no hay conexion, esta desactivado o falta servidor o clave
- **ENTONCES** se omite la comprobacion sin molestar y no se contacta con nadie
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ActualizacionesTelemetriaWebhooksTests.cs (Comprobar_SinConexion_SeOmiteSinMolestar, Comprobar_Desactivado_NoContactaNiOfreceNada)

---

## Requisito: Telemetria de fallos opcional y anonima

El sistema DEBE ofrecer informes de fallos anonimos, desactivados por defecto, con vista previa y sin datos personales.

### Escenario: Desactivada
- **CUANDO** la telemetria esta desactivada
- **ENTONCES** no se guarda ni se envia nada (0 bytes)
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ActualizacionesTelemetriaWebhooksTests.cs (RegistrarFallo_ConLaTelemetriaApagada_NoEscribeNiGuardaNada, EnviarAprobados_ConLaTelemetriaApagada_EnviaCeroBytes)

### Escenario: Vista previa y aprobacion
- **CUANDO** el usuario la activa y ocurre un fallo
- **ENTONCES** ve el contenido exacto sin rutas ni mensajes y solo se envia lo aprobado
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ActualizacionesTelemetriaWebhooksTests.cs (RegistrarFallo_ElInformeNoLlevaMensajesNiRutasNiArgumentos, EnviarAprobados_SoloEnviaLosAprobadosYLosBorra)

### Escenario: Desactivar y borrar
- **CUANDO** el usuario la desactiva o pide borrar todo
- **ENTONCES** se borran los informes pendientes y el identificador de instalacion
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ActualizacionesTelemetriaWebhooksTests.cs (Desactivar_BorraLosPendientesYElIdentificadorDeInstalacion, BorrarTodo_DejaActivadaPeroSinInformesNiIdentificador)

---

## Requisito: Registro de cambios de configuracion

El sistema DEBE registrar los cambios de configuracion importantes con fecha y origen.

### Escenario: Importar, restaurar, permisos y credenciales
- **CUANDO** se importa una configuracion, se restaura una copia o se concede un permiso
- **ENTONCES** queda anotado y visible para el usuario
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ServicioPaquetesTests.cs (Importar_AnotaElCambioEnElRegistroDeAuditoria); tests/RadioAficionado.Infraestructura.Tests/Plataforma/CopiasYCredencialesTests.cs (Restaurar_AnotaElCambioEnElRegistro)

---

## Requisito: Webhooks de eventos

El sistema DEBE poder avisar a una direccion local elegida por el usuario cuando ocurra un evento con firma del mensaje.

### Escenario: Evento firmado
- **CUANDO** se guarda un contacto y hay un aviso configurado
- **ENTONCES** se envia el evento firmado (HMAC-SHA256) a la direccion elegida
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ActualizacionesTelemetriaWebhooksTests.cs (Emitir_EnviaElEventoFirmadoQueElReceptorPuedeVerificar)

### Escenario: Reintentos y pausa
- **CUANDO** la direccion no responde
- **ENTONCES** se reintenta con espera creciente y se pausa tras fallos repetidos
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ActualizacionesTelemetriaWebhooksTests.cs (Emitir_SiElDestinoNoResponde_ReintentaConEsperaCreciente, Emitir_TrasFallosRepetidos_PausaElDestino)

### Escenario: Destinos validos
- **CUANDO** la direccion es publica, lleva credenciales o resuelve a una IP publica
- **ENTONCES** se rechaza y no se siguen redirecciones
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ActualizacionesTelemetriaWebhooksTests.cs (Anadir_ValidaElDestino, Emitir_UnaRedireccionCuentaComoFalloYNoSeSigue, Emitir_SiElNombreAhoraResuelveAUnaIpPublica_NoEnvia)

## Requisito: Ficheros de secretos con permisos desde el primer byte

El sistema DEBE escribir los ficheros con claves, tokens y credenciales con permisos solo para el usuario actual desde que existen, de forma atomica.

### Escenario: Escritura
- **CUANDO** se guarda una clave de invitaciones SDR o de estacion compartida, `sesion-local.token`, la clave del protector local o el almacen de credenciales
- **ENTONCES** el fichero se crea con 0600 (Linux y macOS) o con una ACL solo del usuario actual (Windows) antes de escribir el contenido, mediante un temporal y un movimiento
- **Test:** tests/RadioAficionado.Compartido.Tests/Seguridad/ArchivoSecretoTests.cs

## Requisito: Ancla de confianza del actualizador

El sistema DEBE verificar las actualizaciones con una clave publica incrustada en el programa y NO DEBE permitir cambiarla por la API ni por un paquete de configuracion.

### Escenario: Clave incrustada y adicional
- **CUANDO** se verifica un manifiesto de actualizacion
- **ENTONCES** se aceptan las claves de `ClavesPublicasActualizacion.Incrustadas` (hoy vacia: hay que pegar la clave real al publicar) y la clave adicional puesta a mano en `plataforma.json`; sin ninguna, el actualizador queda desactivado
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ServicioPaquetesSeguridadTests.cs

### Escenario: Intentos de cambiarla
- **CUANDO** `PUT /api/plataforma/ajustes` recibe una `ClavePublica` o se importa un paquete con la seccion `Actualizaciones`
- **ENTONCES** se ignora; `Actualizaciones` (Url, ClavePublica, Canal, Modo) no se exporta ni se importa
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ServicioPaquetesSeguridadTests.cs

## Requisito: Herramientas externas y extensiones de lista cerrada

El sistema DEBE ejecutar solo herramientas externas con nombre de fichero de una lista cerrada y rechazar extensiones con ficheros ejecutables.

### Escenario: Rutas de herramientas
- **CUANDO** se configura o ejecuta SatDump o un simulador NEC
- **ENTONCES** el nombre del fichero debe estar en la lista cerrada (`satdump`, `satdump-ui`, `nec2c`, `nec2++`, `nec2dxs`, `nec2`, `xnec2c`, con o sin `.exe`); `RutaSatDump`, `RutaNec` y `Licencia*Aceptada` no viajan en los paquetes (aviso `campo_local_ignorado`)
- **Test:** tests/RadioAficionado.Infraestructura.Tests/HerramientasExtra/HerramientasExternasTests.cs

### Escenario: Extensiones importadas
- **CUANDO** se importa una extension con ficheros `.exe`, `.dll`, `.bat`, `.cmd`, `.ps1`, `.sh`, `.so`, `.msi`, `.com`, `.scr`, `.vbs`, `.lnk` o `.dylib` (tambien con puntos o espacios finales o flujos `:`)
- **ENTONCES** se rechaza
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Plataforma/ServicioPaquetesSeguridadTests.cs

## Requisito: Cabeceras de seguridad del Servicio

El sistema DEBE enviar en cada respuesta del Servicio local una CSP con nonce y las cabeceras de seguridad fijas, igual que la Web.

### Escenario: Respuesta del Servicio
- **CUANDO** el Servicio atiende cualquier peticion
- **ENTONCES** la respuesta lleva la CSP con nonce (scripts sin `unsafe-inline`; teselas de CARTO admitidas en `img-src`), `frame-ancestors 'none'` y las demas cabeceras; las vistas llevan el nonce y no hay manejadores `on*=`
- **Test:** tests/RadioAficionado.Servicio.Tests/Seguridad/CabecerasSeguridadMiddlewareTests.cs

### Escenario: CLI contra otra URL
- **CUANDO** la CLI usa una URL que no es loopback
- **ENTONCES** no envia `sesion-local.token` salvo `--enviar-sesion-local` explicito
- **Test:** tests/RadioAficionado.Cli.Tests/AplicacionCliTests.cs
