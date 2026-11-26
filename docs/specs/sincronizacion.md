# Especificacion: Sincronizacion de contactos con la Web

> **Linea base (PRP `saneamiento-tecnico`).** Describe el comportamiento ACTUAL, incluidas sus carencias conocidas, ANTES de cualquier cambio. Se actualiza al archivar el PRP.

**Area:** Sincronizacion de contactos (cliente Escritorio/Servicio y API de QSOs de la Web)
**Ultima actualizacion:** 2026-11-24 (PRP: saneamiento-tecnico, linea base)

---

## Requisito: Configuracion del servicio de sincronizacion

El sistema DEBE exigir una configuracion valida (URL, token, indicativo e intervalo de al menos 1 minuto) antes de sincronizar, y DEBE programar un temporizador solo si la sincronizacion automatica esta activada.

### Escenario: Sincronizar sin configurar
- **CUANDO** se llama a sincronizar sin haber configurado el servicio
- **ENTONCES** se devuelve un resultado con cero contadores y el error "El servicio de sincronización no está configurado."
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Sincronizacion/ServicioSincronizacionTests.cs (SincronizarAsync_SinConfigurar_DebeRetornarErrorDeConfiguracion)

### Escenario: URL vacia
- **CUANDO** se configura con la URL del servidor vacia
- **ENTONCES** se lanza `ArgumentException`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Sincronizacion/ServicioSincronizacionTests.cs (ConfigurarAsync_ConUrlVacia_DebeLanzarExcepcion)

### Escenario: Token vacio
- **CUANDO** se configura con el token vacio
- **ENTONCES** se lanza `ArgumentException`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Sincronizacion/ServicioSincronizacionTests.cs (ConfigurarAsync_ConTokenVacio_DebeLanzarExcepcion)

### Escenario: Intervalo menor de un minuto
- **CUANDO** se configura con un intervalo inferior a 1 minuto
- **ENTONCES** se lanza `ArgumentException`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Sincronizacion/ServicioSincronizacionTests.cs (ConfigurarAsync_ConIntervaloMenorAUno_DebeLanzarExcepcion)

### Escenario: Sincronizacion automatica
- **CUANDO** se configura con la sincronizacion automatica activada
- **ENTONCES** se crea un temporizador con el intervalo indicado que ejecuta la sincronizacion en segundo plano y registra los errores sin propagarlos; al reconfigurar se descarta el temporizador anterior
- **Test:** (sin test)

---

## Requisito: Envio de contactos pendientes al servidor

El sistema DEBE enviar por POST a `{url}/api/qsos/sincronizar`, con cabecera `Authorization: Bearer <token>`, los contactos creados o modificados despues de la ultima sincronizacion (todos si nunca se sincronizo).

### Escenario: Endpoint y autorizacion
- **CUANDO** se sincroniza con el servicio configurado
- **ENTONCES** la peticion va al endpoint `/api/qsos/sincronizar` con el token en la cabecera Bearer
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Sincronizacion/ServicioSincronizacionTests.cs (SincronizarAsync_DebeEnviarAlEndpointCorrecto)

### Escenario: Token de autorizacion
- **CUANDO** se envia la peticion
- **ENTONCES** incluye el esquema Bearer con el token configurado
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Sincronizacion/ServicioSincronizacionTests.cs (SincronizarAsync_DebeEnviarTokenDeAutorizacion)

### Escenario: Seleccion de pendientes
- **CUANDO** hay contactos locales con fecha de modificacion (o de creacion si no se modificaron) posterior a la ultima sincronizacion
- **ENTONCES** solo esos contactos se incluyen en la solicitud
- **Test:** (sin test)

### Escenario: Formato de solicitud distinto al que acepta el servidor (carencia conocida)
- **CUANDO** el cliente envia el objeto `{ qsos, ultimaSincronizacion, indicativoPropio }`
- **ENTONCES** el endpoint de la Web espera una lista directa de `QsoDto`, por lo que los contratos no coinciden y la respuesta del servidor (`QsosRecibidos`, `QsosNuevos`, `QsosDuplicados`, `Errores`) no tiene los campos que el cliente lee (`idsAceptados`, `idsDuplicados`, `qsosParaCliente`); ademas el cliente autentica con Bearer mientras que `[Authorize]` en la API usa la cookie de Identity y el esquema de clave de API (`X-Api-Key`) solo lo exige el hub del tunel
- **Test:** (sin test)

---

## Requisito: Interpretacion de la respuesta y resultado en el cliente

El sistema DEBE contabilizar aceptados, duplicados y recibidos de la respuesta del servidor y DEBE convertir los fallos de red, de HTTP y de formato en errores del resultado, sin lanzar excepcion.

### Escenario: Conteos correctos
- **CUANDO** el servidor responde con identificadores aceptados, duplicados y contactos para el cliente
- **ENTONCES** el resultado refleja esos conteos y se actualiza la fecha de ultima sincronizacion
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Sincronizacion/ServicioSincronizacionTests.cs (SincronizarAsync_ConServidorExitoso_DebeRetornarConteosCorrrectos)

### Escenario: Duplicados
- **CUANDO** la respuesta incluye identificadores duplicados
- **ENTONCES** el resultado cuenta los duplicados
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Sincronizacion/ServicioSincronizacionTests.cs (SincronizarAsync_ConDuplicados_DebeContarDuplicados)

### Escenario: Error HTTP
- **CUANDO** el servidor responde con un codigo no exitoso
- **ENTONCES** el resultado tiene cero contadores y un error "Error HTTP <codigo>: <cuerpo>", y no se actualiza la ultima sincronizacion
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Sincronizacion/ServicioSincronizacionTests.cs (SincronizarAsync_ConErrorHttp_DebeRetornarError)

### Escenario: Error de conexion
- **CUANDO** la peticion lanza `HttpRequestException`
- **ENTONCES** el resultado incluye "Error de conexión con el servidor: ..."
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Sincronizacion/ServicioSincronizacionTests.cs (SincronizarAsync_ConErrorDeConexion_DebeRetornarError)

### Escenario: Respuesta no deserializable
- **CUANDO** el cuerpo de la respuesta no se puede deserializar
- **ENTONCES** el resultado incluye un error y cero contadores
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Sincronizacion/ServicioSincronizacionTests.cs (SincronizarAsync_ConRespuestaNoDeserializable_DebeRetornarError)

### Escenario: Errores parciales del servidor
- **CUANDO** la respuesta incluye mensajes de error
- **ENTONCES** se anaden a la lista de errores del resultado
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Sincronizacion/ServicioSincronizacionTests.cs (SincronizarAsync_ConErroresParciales_DebeIncluirErroresEnResultado)

### Escenario: Estado sin configurar
- **CUANDO** se consulta el estado sin configuracion
- **ENTONCES** devuelve conexion inactiva, cero pendientes y sin fecha de ultima sincronizacion
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Sincronizacion/ServicioSincronizacionTests.cs (ObtenerEstadoAsync_SinConfigurar_DebeRetornarEstadoVacio)

---

## Requisito: Contactos recibidos del servidor (carencia conocida)

El sistema DEBE contar como recibidos los contactos que devuelve el servidor, pero hoy NO los guarda en la base local: los contactos nuevos solo se registran en el log y, ante un conflicto, gana la fecha mas reciente pero la actualizacion reescribe la entidad local sin aplicar los datos remotos.

### Escenario: Contactos recibidos contados
- **CUANDO** el servidor devuelve contactos para el cliente
- **ENTONCES** el resultado cuenta cada uno como recibido, aunque no se persista ninguno nuevo
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Sincronizacion/ServicioSincronizacionTests.cs (SincronizarAsync_ConQsosRecibidosDelServidor_DebeContarRecibidos)

### Escenario: Conflicto por fecha
- **CUANDO** existe el mismo identificador local y remoto
- **ENTONCES** si la fecha remota es mayor se llama a actualizar el contacto local (sin copiar los campos remotos) y si no se mantiene el local
- **Test:** (sin test)

---

## Requisito: API de contactos en la Web

El sistema DEBE ofrecer en `api/qsos` listado paginado y consulta publicos y, con autenticacion, alta, sincronizacion por lote y baja de contactos.

### Escenario: Paginacion con limite
- **CUANDO** se lista con un tamano superior a 200
- **ENTONCES** se limita a 200 y la pagina minima es 1
- **Test:** tests/RadioAficionado.Web.Tests/Api/QsoApiControllerTests.cs (ObtenerTodos_ConTamanoExcesivo_LimitaA200)

### Escenario: Consulta por identificador
- **CUANDO** se consulta un identificador existente o inexistente
- **ENTONCES** devuelve 200 con el DTO o 404 con mensaje
- **Test:** tests/RadioAficionado.Web.Tests/Api/QsoApiControllerTests.cs (ObtenerPorId_QsoNoExiste_Retorna404)

### Escenario: Alta valida
- **CUANDO** se crea un contacto con datos validos
- **ENTONCES** se guarda y devuelve 201 con la ubicacion del recurso
- **Test:** tests/RadioAficionado.Web.Tests/Api/QsoApiControllerTests.cs (Crear_DtoValido_RetornaCreatedConQso)

### Escenario: Alta con indicativo invalido
- **CUANDO** el DTO tiene un indicativo invalido
- **ENTONCES** devuelve 400 con el mensaje de la excepcion
- **Test:** tests/RadioAficionado.Web.Tests/Api/QsoApiControllerTests.cs (Crear_DtoConIndicativoInvalido_Retorna400)

### Escenario: Sincronizacion por lote
- **CUANDO** se envia una lista de contactos a `sincronizar`
- **ENTONCES** se insertan los no duplicados (duplicado = mismo indicativo de contacto, fecha de inicio, frecuencia y modo), se cuentan nuevos y duplicados y los invalidos se anotan en errores sin detener el lote
- **Test:** tests/RadioAficionado.Web.Tests/Api/QsoApiControllerTests.cs (Sincronizar_ConDuplicados_DetectaYReportaDuplicados)

### Escenario: Lista vacia en sincronizacion
- **CUANDO** la lista enviada esta vacia
- **ENTONCES** devuelve 400
- **Test:** tests/RadioAficionado.Web.Tests/Api/QsoApiControllerTests.cs (Sincronizar_ListaVacia_Retorna400)

### Escenario: Baja
- **CUANDO** se elimina un contacto existente o inexistente
- **ENTONCES** devuelve 204 o 404 respectivamente
- **Test:** tests/RadioAficionado.Web.Tests/Api/QsoApiControllerTests.cs (Eliminar_QsoExiste_RetornaNoContent)

---

## Requisito: Importacion y exportacion ADIF en la API web

El sistema DEBE importar archivos ADIF (hasta 5 MB, extension .adi o .adif) omitiendo duplicados, y DEBE exportar todos los contactos como archivo .adi.

### Escenario: Archivo invalido
- **CUANDO** se importa un archivo vacio, de mas de 5 MB o con extension distinta de .adi y .adif
- **ENTONCES** devuelve 400 con un mensaje explicativo
- **Test:** (sin test)

### Escenario: Importacion con duplicados
- **CUANDO** se importa un ADIF valido
- **ENTONCES** se insertan los contactos nuevos, se cuentan los duplicados y las advertencias del parser y los registros descartados se devuelven como errores informativos
- **Test:** (sin test)

### Escenario: Exportacion
- **CUANDO** se pide exportar
- **ENTONCES** se devuelve un archivo `radioaficionado-export-<fecha>.adi` en UTF-8 con todos los contactos
- **Test:** (sin test)
