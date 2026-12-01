# Especificacion: Logbook de QSO e importacion/exportacion ADIF

> **Linea base (PRP `saneamiento-tecnico`).** Describe el comportamiento ACTUAL, incluidas sus carencias conocidas, ANTES de cualquier cambio. Se actualiza al archivar el PRP que modifique esta area.

**Area:** Logbook de QSO e ADIF
**Ultima actualizacion:** 2026-11-24 (PRP: saneamiento-tecnico, linea base)

---

## Requisito: Registro de un QSO desde el servicio web local

El sistema DEBE validar y guardar un QSO enviado a `POST /api/logbook/registrar`, rechazando los datos incompletos o invalidos y los duplicados.

### Escenario: Registro correcto
- **CUANDO** se envia un QSO con indicativo, RST enviado y recibido, modo valido y frecuencia valida
- **ENTONCES** se guarda con fecha y hora UTC actuales, se completa con el RST recibido y se responde 200 con el identificador
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/LogbookApiControllerTests.cs (RegistrarQso_DatosValidos_RetornaOkConId)

### Escenario: Campos obligatorios ausentes
- **CUANDO** falta el indicativo, el RST enviado, el RST recibido o el modo, o el cuerpo es nulo
- **ENTONCES** se responde 400 con un mensaje que indica el campo
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/LogbookApiControllerTests.cs (RegistrarQso_IndicativoVacio_RetornaBadRequest)

### Escenario: Modo o frecuencia invalidos
- **CUANDO** el modo no es un valor de `ModoOperacion` o la frecuencia es cero o no valida
- **ENTONCES** se responde 400 y no se guarda nada
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/LogbookApiControllerTests.cs (RegistrarQso_ModoInvalido_RetornaBadRequest)

### Escenario: Contacto duplicado
- **CUANDO** ya existe un QSO con el mismo indicativo, fecha y hora, frecuencia y modo
- **ENTONCES** se responde 409 y no se guarda ni se avisa a las integraciones
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/LogbookApiControllerTests.cs (RegistrarQso_Duplicado_RetornaConflict)

### Escenario: Indicativo propio de la configuracion
- **CUANDO** hay un indicativo propio configurado se usa como indicativo de la estacion; si no, se usa el marcador de reserva `MI0AAA`
- **ENTONCES** el QSO queda guardado con ese indicativo propio
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/LogbookApiControllerSaneamientoTests.cs (RegistrarQso_SinIndicativoPropioConfigurado_UsaElMarcadorDeCompatibilidad)

### Escenario: Aviso a las integraciones
- **CUANDO** se guarda un QSO nuevo
- **ENTONCES** se notifica a los suscriptores (UDP de WSJT-X, N1MM+, Wavelog y roster) con origen `local`
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/LogbookApiControllerAvisoDeContactosTests.cs (RegistrarQso_Correcto_AvisaDelContactoGuardadoConOrigenLocal)

---

## Requisito: Listado paginado y busqueda del logbook

El sistema DEBE devolver los QSO ordenados del mas reciente al mas antiguo, paginados, y permitir buscar por indicativo.

### Escenario: Paginacion con limites
- **CUANDO** la pagina es menor que 1 o el tamano de pagina es menor que 1 o mayor que 200
- **ENTONCES** la pagina se corrige a 1 y el tamano a 50
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/LogbookApiControllerTests.cs (ObtenerQsos_PorPaginaMayorQue200_SeCorrigeA50)

### Escenario: Busqueda por indicativo
- **CUANDO** se pasa un texto de busqueda
- **ENTONCES** se recorta, se pasa a mayusculas y se filtra por indicativo del contacto o propio (coincidencia parcial)
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/LogbookApiControllerTests.cs (ObtenerQsos_ConBusquedaConEspacios_RecortaYConvierteAMayusculas)

### Escenario: Respuesta con total y lista
- **CUANDO** se consulta el listado
- **ENTONCES** la respuesta contiene el total de elementos y la lista de QSO con fecha, indicativo, banda, modo, RST y localizador
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/LogbookApiControllerTests.cs (ObtenerQsos_ConResultados_RespuestaContieneTotalYQsos)

### Escenario: Estado de confirmacion por servicio
- **CUANDO** hay servicio de confirmaciones disponible, el listado se obtiene de el y admite filtros de servicio, estado y fechas de envio
- **ENTONCES** cada QSO indica si esta confirmado y el estado por servicio; un estado invalido produce 400
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/LogbookApiControllerConfirmacionesTests.cs (ObtenerQsos_ConEstadoInvalido_Devuelve400)

### Escenario: Filtros de banda, modo y fechas del repositorio (carencia conocida)
- **CUANDO** se usa `FiltroQso` con banda, modo o rango de fechas en el repositorio
- **ENTONCES** el repositorio filtra por esos criterios, pero el endpoint HTTP solo expone la busqueda por indicativo y no hay test del filtro del repositorio contra base de datos
- **Test:** (sin test)

---

## Requisito: Importacion de ficheros ADIF

El sistema DEBE importar ficheros `.adi` o `.adif` de hasta 5 MB, convirtiendo cada registro en un QSO e informando de importados, errores y duplicados.

### Escenario: Fichero rechazado
- **CUANDO** el fichero es nulo, esta vacio o su extension no es `.adi` ni `.adif`
- **ENTONCES** se responde 400 con un mensaje explicativo
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/LogbookApiControllerTests.cs (ImportarAdif_ExtensionInvalida_RetornaBadRequest)

### Escenario: Fichero valido
- **CUANDO** el fichero contiene registros ADIF correctos
- **ENTONCES** se guardan los QSO nuevos y se responde con el numero de importados
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/LogbookApiControllerTests.cs (ImportarAdif_ArchivoAdifValido_ImportaQsosYRetornaOk)

### Escenario: Registro invalido
- **CUANDO** un registro no tiene indicativo o no se puede convertir
- **ENTONCES** se cuenta como error con su detalle y la importacion continua con el resto
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/LogbookApiControllerTests.cs (ImportarAdif_ConRegistroInvalido_CuentaComoErrorYContinua)

### Escenario: Duplicados en la importacion
- **CUANDO** un registro coincide en indicativo, fecha y hora, frecuencia y modo con un QSO existente
- **ENTONCES** no se inserta y se suma al contador `errores` junto con los registros invalidos
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/LogbookApiControllerTests.cs (ImportarAdif_ConDuplicados_NoInsertaDuplicadosYReportaContadores)

### Escenario: Campos ADIF desconocidos
- **CUANDO** el registro trae campos que la aplicacion no interpreta (por ejemplo `STATE`)
- **ENTONCES** se guardan aparte por QSO y se avisa a los suscriptores con origen `adif`
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/LogbookApiControllerAvisoDeContactosTests.cs (ImportarAdif_AvisaDeCadaContactoNuevoYConservaLosCamposDesconocidos)

### Escenario: Valores por defecto de la conversion
- **CUANDO** el registro no trae modo, indicativo propio o RST enviado
- **ENTONCES** se usa SSB, `N0CALL` y el RST por defecto del modo (59 en fonia)
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Adif/ConvertidorAdifQsoTests.cs (ConvertirAQso_SinIndicativoPropio_UsaN0Call)

### Escenario: Deteccion de duplicado por coincidencia exacta (carencia conocida)
- **CUANDO** dos contactos son el mismo pero difieren en segundos o en la frecuencia
- **ENTONCES** no se detectan como duplicados, porque la comparacion es exacta y sin tolerancia
- **Test:** (sin test)

---

## Requisito: Analisis sintactico de ADIF

El sistema DEBE interpretar el formato ADIF (etiquetas con longitud, encabezado y fin de registro) de forma tolerante.

### Escenario: Registros y encabezado
- **CUANDO** el contenido tiene encabezado terminado en `<eoh>` y varios registros terminados en `<eor>`
- **ENTONCES** el encabezado se separa y se devuelve un registro por cada `<eor>`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Adif/ParserAdifTests.cs (Parsear_ConEncabezado_SaltaEncabezadoYParseaRegistros)

### Escenario: Etiquetas sin distincion de mayusculas
- **CUANDO** las etiquetas estan en minusculas o mezcladas
- **ENTONCES** se interpretan igual y los nombres de campo se normalizan a mayusculas
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Adif/ParserAdifTests.cs (Parsear_TagsCaseInsensitive_ParseaCorrectamente)

### Escenario: Contenido nulo o vacio
- **CUANDO** el contenido es nulo o una cadena vacia
- **ENTONCES** el nulo lanza `ArgumentNullException` y la cadena vacia devuelve un resultado sin registros
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Adif/ParserAdifTests.cs (Parsear_ContenidoNulo_LanzaArgumentNullException)

### Escenario: Fichero truncado o longitud incorrecta
- **CUANDO** hay campos despues del ultimo `<eor>` o la longitud declarada no coincide con el texto
- **ENTONCES** se descartan los campos sueltos y se anade una advertencia al resultado, sin lanzar excepcion
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Adif/ParserAdifTests.cs (Parsear_CamposSueltosTrasElUltimoEor_SeDescartanConAdvertenciaYSinExcepcion, Parsear_LongitudDeclaradaMayorQueElTexto_NoLanzaYAnadeAdvertencia)

---

## Requisito: Exportacion a ADIF

El sistema DEBE exportar el logbook como fichero ADIF 3.1.6 descargable.

### Escenario: Exportacion con contactos
- **CUANDO** se llama a `GET /api/logbook/exportar-adif` con contactos guardados
- **ENTONCES** se devuelve un fichero `.adi` en UTF-8 con una sola cabecera `<EOH>` y un registro por QSO
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/LogbookApiControllerSaneamientoTests.cs (ExportarAdif_ConContactos_DevuelveFicheroAdifDescargable)

### Escenario: Exportacion sin contactos
- **CUANDO** no hay QSO
- **ENTONCES** el fichero solo contiene la cabecera
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/LogbookApiControllerSaneamientoTests.cs (ExportarAdif_SinContactos_DevuelveFicheroConSoloCabecera)

### Escenario: Ida y vuelta sin perdida
- **CUANDO** se genera ADIF y se vuelve a interpretar
- **ENTONCES** se mantienen los datos esenciales del contacto
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Adif/GeneradorAdifTests.cs (Generar_YParsear_RoundTrip_MantieneDatos)

### Escenario: Campos desconocidos en el endpoint de exportacion (carencia conocida)
- **CUANDO** se exporta por `GET /api/logbook/exportar-adif`
- **ENTONCES** los campos ADIF desconocidos guardados en la importacion NO se reincorporan (solo los reincorpora la ruta de perfiles de interoperabilidad)
- **Test:** (sin test)
