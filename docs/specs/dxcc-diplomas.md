# Especificacion: DXCC y diplomas (WAC, WAZ, WAS, VUCC)

> **Linea base (PRP `saneamiento-tecnico`).** Describe el comportamiento ACTUAL, incluidas sus carencias conocidas, ANTES de cualquier cambio. Se actualiza al archivar el PRP que modifique esta area.

**Area:** DXCC, catalogo de entidades y diplomas
**Ultima actualizacion:** 2026-11-27 (puesta al dia: numeros oficiales de ADIF 3.1.4 y pagina DXCC de la Web; antes 2026-11-24, PRP: saneamiento-tecnico, linea base)

---

## Requisito: Catalogo de entidades DXCC

El sistema DEBE ofrecer un catalogo estatico de entidades DXCC (numero, nombre, prefijo, continente, zonas CQ e ITU, coordenadas, marca de eliminada) y resolver el prefijo de un indicativo a su entidad.

### Escenario: Prefijo principal y alternativo
- **CUANDO** se busca una entidad por un prefijo principal (por ejemplo "LU", "XE", "VK") o alternativo (por ejemplo "W", "N", "RA", "EB")
- **ENTONCES** se devuelve la entidad correspondiente
- **Test:** tests/RadioAficionado.Dominio.Tests/Dxcc/CatalogoDxccTests.cs (ObtenerPorPrefijo_PrefijoAlternativo_DevuelveEntidadCorrecta)

### Escenario: Busqueda por prefijo progresivamente mas corto
- **CUANDO** el prefijo exacto no existe en el catalogo
- **ENTONCES** se prueban prefijos cada vez mas cortos hasta encontrar uno; si ninguno coincide se devuelve null
- **Test:** tests/RadioAficionado.Dominio.Tests/Dxcc/CatalogoDxccTests.cs (ObtenerPorPrefijo_PrefijoInexistente_DevuelveNull)

### Escenario: Prefijo nulo o vacio
- **CUANDO** el prefijo es nulo, vacio o en blanco
- **ENTONCES** se devuelve null
- **Test:** tests/RadioAficionado.Dominio.Tests/Dxcc/CatalogoDxccTests.cs (ObtenerPorPrefijo_PrefijoVacio_DevuelveNull)

### Escenario: Insensible a mayusculas
- **CUANDO** el prefijo se escribe en minusculas
- **ENTONCES** se resuelve igual que en mayusculas
- **Test:** tests/RadioAficionado.Dominio.Tests/Dxcc/CatalogoDxccTests.cs (ObtenerPorPrefijo_BusquedaInsensibleAMayusculas)

### Escenario: Entidades eliminadas
- **CUANDO** se piden las entidades activas
- **ENTONCES** se excluyen las eliminadas (por ejemplo URSS, Yugoslavia, Checoslovaquia), que si aparecen en la lista completa
- **Test:** tests/RadioAficionado.Dominio.Tests/Dxcc/CatalogoDxccTests.cs (ObtenerActivas_DevuelveSoloEntidadesNoEliminadas)

### Escenario: Resolucion por indicativo con prefijo ambiguo (carencia conocida)
- **CUANDO** un indicativo cuyo prefijo comparten varias entidades (por ejemplo "AH" o "AL") se resuelve por prefijo
- **ENTONCES** se asigna a Estados Unidos aunque corresponda a Hawaii o Alaska, porque no hay resolucion por excepciones ni por indicativo completo
- **Test:** (sin test)

---

## Requisito: Estadisticas DXCC sobre el libro de contactos

El sistema DEBE calcular, a partir de una lista de contactos, las entidades trabajadas, confirmadas, por banda, por modo, por continente y las faltantes, ignorando las entidades eliminadas.

### Escenario: Entidades trabajadas unicas
- **CUANDO** hay varios contactos con la misma entidad
- **ENTONCES** la entidad cuenta una sola vez
- **Test:** tests/RadioAficionado.Dominio.Tests/Dxcc/EstadisticasDxccTests.cs (EntidadesTrabajadas_QsosDuplicadosMismoPais_DevuelveSoloUnNumero)

### Escenario: Lista vacia
- **CUANDO** no hay contactos
- **ENTONCES** el conjunto de entidades trabajadas esta vacio
- **Test:** tests/RadioAficionado.Dominio.Tests/Dxcc/EstadisticasDxccTests.cs (EntidadesTrabajadas_ListaVacia_DevuelveConjuntoVacio)

### Escenario: Lista nula
- **CUANDO** se pasa una lista nula
- **ENTONCES** se lanza ArgumentNullException
- **Test:** tests/RadioAficionado.Dominio.Tests/Dxcc/EstadisticasDxccTests.cs (EntidadesTrabajadas_ListaNula_LanzaArgumentNullException)

### Escenario: Entidades confirmadas
- **CUANDO** se cruzan los contactos con una lista de confirmaciones por identificador de contacto
- **ENTONCES** solo cuentan las entidades de los contactos que tienen confirmacion
- **Test:** tests/RadioAficionado.Dominio.Tests/Dxcc/EstadisticasDxccTests.cs (EntidadesConfirmadas_SoloDevuelveConfirmadas)

### Escenario: Agrupacion por banda y por modo
- **CUANDO** se agrupan los contactos por banda (derivada de la frecuencia) o por modo
- **ENTONCES** cada banda o modo recibe el conjunto de entidades trabajadas en ella; los contactos con frecuencia sin banda conocida se omiten en la agrupacion por banda
- **Test:** tests/RadioAficionado.Dominio.Tests/Dxcc/EstadisticasDxccTests.cs (PorBanda_AgrupaPorBandaCorrectamente)

### Escenario: Entidades faltantes
- **CUANDO** se piden las entidades faltantes
- **ENTONCES** se devuelven las entidades activas no trabajadas; sin contactos son todas las activas
- **Test:** tests/RadioAficionado.Dominio.Tests/Dxcc/EstadisticasDxccTests.cs (EntidadesFaltantes_SinQsos_DevuelveTodasLasActivas)

### Escenario: Resumen completo
- **CUANDO** se genera el resumen
- **ENTONCES** incluye totales de trabajadas y confirmadas, y los desgloses por banda, modo y continente
- **Test:** tests/RadioAficionado.Dominio.Tests/Dxcc/EstadisticasDxccTests.cs (GenerarResumen_DevuelveResumenCompleto)

---

## Requisito: Solo cuentan las confirmaciones reales para premios

El sistema DEBE considerar para DXCC y diplomas solo los contactos con confirmacion en estado Confirmado en LoTW, eQSL o QSL en papel; un contacto solo enviado, rechazado o confirmado solo en Club Log no cuenta.

### Escenario: Contacto solo enviado
- **CUANDO** el registro de confirmacion de un contacto esta solo en estado Enviado
- **ENTONCES** no se incluye como confirmacion
- **Test:** tests/RadioAficionado.Dominio.Tests/Confirmaciones/ConfirmacionesParaPremiosTests.cs (Desde_ConContactoSoloEnviado_NoLoIncluye)

### Escenario: Confirmado en LoTW
- **CUANDO** el contacto esta confirmado en LoTW
- **ENTONCES** se incluye con tipo LoTW
- **Test:** tests/RadioAficionado.Dominio.Tests/Confirmaciones/ConfirmacionesParaPremiosTests.cs (Desde_ConContactoConfirmadoEnLoTW_LoIncluyeComoLoTW)

### Escenario: QSL en papel recibida
- **CUANDO** el contacto tiene QSL de papel recibida (confirmada)
- **ENTONCES** se incluye como QSL fisica
- **Test:** tests/RadioAficionado.Dominio.Tests/Confirmaciones/ConfirmacionesParaPremiosTests.cs (Desde_ConQslDePapelRecibida_LaIncluyeComoQslFisica)

### Escenario: Club Log no cuenta
- **CUANDO** la confirmacion proviene de Club Log
- **ENTONCES** no se incluye
- **Test:** tests/RadioAficionado.Dominio.Tests/Confirmaciones/ConfirmacionesParaPremiosTests.cs (Desde_ConConfirmacionDeClubLog_NoLaIncluye)

### Escenario: Diplomas confirmados
- **CUANDO** se calculan los diplomas solo con contactos confirmados y no hay confirmaciones
- **ENTONCES** ningun continente cuenta
- **Test:** tests/RadioAficionado.Dominio.Tests/Confirmaciones/ConfirmacionesParaPremiosTests.cs (CalcularTodosConfirmados_SinConfirmaciones_NoCuentaNingunContinente)

---

## Requisito: Diplomas WAC, WAZ, WAS y VUCC

El sistema DEBE calcular el progreso de cada diploma como un resumen con trabajados, total, porcentaje (redondeado a un decimal), elementos trabajados y faltantes.

### Escenario: WAC por continentes
- **CUANDO** hay contactos en tres continentes
- **ENTONCES** el progreso es 3 de 6 (50 por ciento) y los faltantes incluyen su nombre; sin contactos el porcentaje es 0
- **Test:** tests/RadioAficionado.Dominio.Tests/Awards/EstadisticasAwardsTests.cs (CalcularWac_ContactosEnTresContinentes_MuestraProgresoParcial)

### Escenario: WAZ por zonas CQ
- **CUANDO** hay contactos con entidades en zonas CQ del 1 al 40
- **ENTONCES** cada zona cuenta una sola vez sobre un total de 40
- **Test:** tests/RadioAficionado.Dominio.Tests/Awards/EstadisticasAwardsTests.cs (CalcularWaz_DuplicadosMismaZona_NoCuentaDoble)

### Escenario: WAS desde el campo Notas (carencia conocida)
- **CUANDO** hay un contacto con Estados Unidos y las Notas contienen un codigo de estado de dos letras
- **ENTONCES** el estado cuenta (total 50); si las Notas no lo contienen o el contacto no es de EEUU no cuenta, porque el contacto no tiene campo propio de estado
- **Test:** tests/RadioAficionado.Dominio.Tests/Awards/EstadisticasAwardsTests.cs (CalcularWas_QsoConEstadoEnNotas_CuentaEstado)

### Escenario: WAS sin estado o fuera de EEUU
- **CUANDO** el contacto es de EEUU sin estado en las Notas, o no es de EEUU
- **ENTONCES** no cuenta para WAS
- **Test:** tests/RadioAficionado.Dominio.Tests/Awards/EstadisticasAwardsTests.cs (CalcularWas_QsoSinEstado_NoCuenta)

### Escenario: VUCC en VHF y superiores
- **CUANDO** hay contactos con localizador en 6 m o superior
- **ENTONCES** cuentan los cuatro primeros caracteres del locator sin repetir, con minimo de 100 grids (porcentaje limitado a 100) y sin lista de faltantes
- **Test:** tests/RadioAficionado.Dominio.Tests/Awards/EstadisticasAwardsTests.cs (CalcularVucc_QsoVhfConGrid_CuentaGrid)

### Escenario: VUCC ignora HF y contactos sin locator
- **CUANDO** el contacto es de HF o no tiene localizador
- **ENTONCES** no cuenta
- **Test:** tests/RadioAficionado.Dominio.Tests/Awards/EstadisticasAwardsTests.cs (CalcularVucc_QsoHfConGrid_NoCuenta)

### Escenario: Calculo conjunto
- **CUANDO** se calculan todos los diplomas
- **ENTONCES** se devuelven cuatro resumenes (WAC, WAZ, WAS, VUCC)
- **Test:** tests/RadioAficionado.Dominio.Tests/Awards/EstadisticasAwardsTests.cs (CalcularTodos_DevuelveCuatroResumenes)

### Escenario: Diplomas sin interfaz (carencia conocida)
- **CUANDO** el usuario busca el progreso de WAC, WAZ, WAS o VUCC en los paneles o en la API
- **ENTONCES** no existe pantalla ni endpoint que los muestre: el calculo solo existe en el dominio; los tipos Dxcc e Iota del enumerado de diplomas no tienen calculo propio
- **Test:** (sin test)

---

## Requisito: API y panel de seguimiento DXCC

El sistema DEBE exponer GET /api/dxcc con el estado de cada entidad activa en las bandas 160m, 80m, 40m, 20m, 15m y 10m (confirmado, trabajado o necesitado), los totales y filtros por banda y estado.

### Escenario: Estructura de la respuesta
- **CUANDO** se llama al endpoint sin filtros
- **ENTONCES** devuelve trabajados, confirmados, total de entidades activas y la lista de entidades con numero, nombre, prefijo, continente y estado por banda
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/DxccApiControllerTests.cs (ObtenerEntidadesDxcc_SinFiltro_RetornaOkConEstructura)

### Escenario: Filtro por estado y por banda
- **CUANDO** se pasa el parametro "estado" (y opcionalmente "banda")
- **ENTONCES** solo se devuelven las entidades cuyo estado (en esa banda, o global si no hay banda) coincide
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/DxccApiControllerTests.cs (ObtenerEntidadesDxcc_ConFiltroEstado_RetornaEntidadesFiltradas)

### Escenario: Calculo con contactos reales
- **CUANDO** hay contactos en el libro
- **ENTONCES** los totales trabajados y confirmados reflejan las entidades de esos contactos
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/DxccApiControllerTests.cs (ObtenerEntidadesDxcc_ConQsosReales_CalculaTrabajadosYConfirmados)

### Escenario: Contacto solo enviado o solo sincronizado
- **CUANDO** un contacto esta solo enviado o marcado como sincronizado con la web, sin confirmacion real
- **ENTONCES** no cuenta como confirmado
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/DxccApiControllerConfirmacionesTests.cs (ObtenerEntidadesDxcc_ConContactoSoloEnviado_NoLoCuentaComoConfirmado)

### Escenario: Contacto confirmado en LoTW
- **CUANDO** un contacto esta confirmado en LoTW
- **ENTONCES** la entidad y banda aparecen como confirmadas
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/DxccApiControllerConfirmacionesTests.cs (ObtenerEntidadesDxcc_ConContactoConfirmadoEnLoTW_LoCuentaComoConfirmado)

### Escenario: Sin servicio de confirmaciones
- **CUANDO** el controlador se crea sin repositorio de confirmaciones
- **ENTONCES** ningun contacto cuenta como confirmado
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/DxccApiControllerConfirmacionesTests.cs (ObtenerEntidadesDxcc_SinServicioDeConfirmacionesYContactoSincronizado_NoLoCuentaComoConfirmado)

### Escenario: Bandas WARC y VHF fuera de la API (carencia conocida)
- **CUANDO** un contacto se hizo en 30m, 17m, 12m, 6m o superiores
- **ENTONCES** no se refleja en el estado por banda de la API, aunque su entidad si pueda contar en las estadisticas del dominio
- **Test:** (sin test)

### Escenario: Repositorio nulo
- **CUANDO** se construye el controlador con repositorio de contactos nulo
- **ENTONCES** se lanza ArgumentNullException
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/DxccApiControllerTests.cs (Constructor_ConRepositorioNulo_LanzaArgumentNullException)

## Requisito: Numeros de entidad oficiales y unicos

El sistema DEBE identificar cada entidad DXCC con el numero de la enumeracion "DXCC Entity Code" de ADIF 3.1.4 y NO DEBE repetir numeros.

### Escenario: Numeros unicos
- **CUANDO** se recorre el catalogo
- **ENTONCES** ningun numero de entidad se repite (antes se repetian 088, 230, 284, 354, 404 y 514)
- **Test:** tests/RadioAficionado.Dominio.Tests/Dxcc/CatalogoDxccTests.cs (ObtenerTodas_NumerosDeEntidad_SonUnicos)

### Escenario: Numeros oficiales
- **CUANDO** se consulta una muestra de entidades (por ejemplo Suiza 287, Suecia 284)
- **ENTONCES** el numero coincide con la lista oficial, y Suiza y Suecia cuentan como dos entidades
- **Test:** tests/RadioAficionado.Dominio.Tests/Dxcc/CatalogoDxccTests.cs (ObtenerTodas_NumerosOficialesArrl_Coinciden, EntidadesTrabajadas_SuizaYSuecia_CuentanComoDos)

### Escenario: Entidades sin codigo vigente
- **CUANDO** una entidad historica no tiene codigo en la lista (Yugoslavia, Alemania Federal, URSS)
- **ENTONCES** lleva un numero interno de 901 a 903 y `Turquia Europea` se elimina del catalogo
- **Test:** tests/RadioAficionado.Dominio.Tests/Dxcc/CatalogoDxccTests.cs

## Requisito: Pagina DXCC en la Web

El sistema DEBERIA mostrar en la Web el progreso DXCC y de diplomas con datos de demostracion para el anonimo y los contactos propios con sesion.

### Escenario: Progreso
- **CUANDO** se abre `/Dxcc`
- **ENTONCES** se ven las entidades por banda, modo y continente, WAC, WAZ, WAS y VUCC, los pendientes y graficos de Chart.js locales, contando trabajadas (no confirmadas), con la regla anonimo = demostracion y sesion = propios
- **Test:** tests/RadioAficionado.Web.Tests/Paridad/ParidadWebTests.cs
