# Especificacion: Web publica, identidad y preferencias de interfaz

> **Linea base (PRP `saneamiento-tecnico`) puesta al dia el 2026-11-27.** Describe el comportamiento ACTUAL, incluidas sus carencias conocidas. Los requisitos del final (datos de la Web, seguridad de cuenta, cabeceras, proxies y API de contactos) recogen lo construido el 2026-11-26 y 2026-11-27 y cuyo origen es la auditoria de seguridad y la paridad Web/app (ADR-037, ADR-039, ADR-041).

**Area:** Web publica (cuentas con ASP.NET Identity, perfil de operador, claves de API, limite de peticiones y cookie de tema)
**Ultima actualizacion:** 2026-11-27 (puesta al dia: datos de la Web con demostracion o propios, seguridad de cuenta, cabeceras de seguridad, proxies reenviados, API de contactos del sitio; antes 2026-11-24, linea base)

---

## Requisito: Registro e inicio de sesion

El sistema DEBE registrar operadores con ASP.NET Identity usando el indicativo en mayusculas como nombre de usuario, y DEBE iniciar sesion por correo y contrasena con bloqueo tras intentos fallidos.

### Escenario: Registro correcto
- **CUANDO** se envia un registro valido
- **ENTONCES** se crea el usuario con indicativo y localizador en mayusculas, se inicia sesion sin persistencia y se redirige al inicio
- **Test:** (sin test)

### Escenario: Registro con error de Identity
- **CUANDO** Identity rechaza el registro (correo o indicativo duplicado, contrasena debil)
- **ENTONCES** se vuelve a mostrar el formulario con los errores traducidos al espanol
- **Test:** (sin test)

### Escenario: Politica de contrasena y bloqueo
- **CUANDO** se configura Identity
- **ENTONCES** la contrasena exige 8 caracteres, digito, minuscula, mayuscula y 4 caracteres distintos (sin exigir simbolo), el correo es unico, no se exige confirmar el correo y la cuenta se bloquea 5 minutos tras 5 intentos fallidos
- **Test:** (sin test)

### Escenario: Inicio de sesion correcto
- **CUANDO** el correo y la contrasena son correctos
- **ENTONCES** se inicia sesion y se redirige a la URL de retorno solo si es local (`Url.IsLocalUrl`), o al inicio en caso contrario
- **Test:** (sin test)

### Escenario: Credenciales incorrectas o cuenta bloqueada
- **CUANDO** el usuario no existe, la contrasena es erronea o la cuenta esta bloqueada
- **ENTONCES** se muestra un mensaje generico "Correo electrónico o contraseña incorrectos." (o el aviso de bloqueo temporal) sin revelar si el correo existe
- **Test:** (sin test)

### Escenario: Cookie de sesion
- **CUANDO** se inicia sesion
- **ENTONCES** la cookie de autenticacion es HttpOnly, solo segura (HTTPS), dura 14 dias con expiracion deslizante y las rutas de inicio de sesion y cierre son `/Cuenta/IniciarSesion` y `/Cuenta/CerrarSesion`
- **Test:** (sin test)

---

## Requisito: Perfil del operador

El sistema DEBE permitir al operador autenticado ver y editar su perfil, y DEBE publicar un directorio de operadores y un perfil publico por indicativo.

### Escenario: Perfil propio
- **CUANDO** un usuario autenticado abre su perfil o su edicion
- **ENTONCES** se muestran indicativo, nombre, correo, localizador, biografia, region ITU y fecha de registro; si el usuario ya no existe se redirige al inicio de sesion
- **Test:** (sin test)

### Escenario: Edicion de perfil
- **CUANDO** se guarda la edicion del perfil
- **ENTONCES** indicativo y nombre de usuario se actualizan en mayusculas junto con el resto de campos y se muestra "Perfil actualizado correctamente."
- **Test:** (sin test)

### Escenario: Directorio de operadores
- **CUANDO** se abre el directorio con pagina invalida, con busqueda o sin resultados
- **ENTONCES** la pagina minima es 1, la busqueda filtra por indicativo o nombre (sin distinguir mayusculas), se ordena por indicativo con 20 operadores por pagina y se devuelve una vista con lista vacia si no hay resultados
- **Test:** tests/RadioAficionado.Web.Tests/Controllers/OperadoresControllerIndexTests.cs (Index_ConBusqueda_FiltraResultados)

### Escenario: Perfil publico inexistente
- **CUANDO** se pide el perfil publico con indicativo vacio o nulo
- **ENTONCES** se devuelve 404 (tambien si el operador no existe)
- **Test:** tests/RadioAficionado.Web.Tests/Controllers/OperadoresControllerTests.cs (Perfil_IndicativoVacio_RetornaNotFound)

### Escenario: Mapa del operador
- **CUANDO** se piden los datos del mapa de un operador con contactos que tienen localizador
- **ENTONCES** se devuelven marcadores; con indicativo vacio o nulo se devuelve JSON vacio
- **Test:** tests/RadioAficionado.Web.Tests/Controllers/OperadoresControllerTests.cs (MapaDatosOperador_ConQsosConLocalizador_RetornaMarcadores)

---

## Requisito: Claves de API

El sistema DEBE generar claves de API aleatorias que solo se muestran una vez en texto plano, guardar unicamente su hash con sal, y validarlas por prefijo y comparacion de tiempo constante.

### Escenario: Generacion
- **CUANDO** el usuario genera una clave con un nombre no vacio
- **ENTONCES** se crea una clave de 48 bytes aleatorios en Base64 seguro para URL, con prefijo de 8 caracteres, hash SHA-256 con sal de 32 bytes, activa y sin expiracion, y el texto plano se muestra una sola vez via TempData
- **Test:** (sin test)

### Escenario: Nombre vacio
- **CUANDO** se genera una clave con nombre vacio
- **ENTONCES** se redirige al listado con el error "El nombre de la clave no puede estar vacio."
- **Test:** (sin test)

### Escenario: Validacion
- **CUANDO** se valida una clave
- **ENTONCES** se buscan candidatas activas y no expiradas con ese prefijo, se compara el hash en tiempo constante y se actualiza la fecha de ultimo uso; una clave vacia, corta o desconocida devuelve nulo
- **Test:** (sin test)

### Escenario: Desactivacion
- **CUANDO** el usuario desactiva una clave
- **ENTONCES** solo se desactiva si pertenece a ese usuario; si no existe se registra un aviso y no se hace nada
- **Test:** (sin test)

### Escenario: Autenticacion por cabecera
- **CUANDO** una peticion trae la cabecera `X-Api-Key`
- **ENTONCES** el esquema "ApiKey" devuelve sin resultado si falta o esta vacia, falla si la clave no es valida, y si es valida crea una identidad con usuario, indicativo, id y prefijo de la clave
- **Test:** (sin test)

### Escenario: Alcance del esquema de clave de API (carencia conocida)
- **CUANDO** se usa una clave de API
- **ENTONCES** solo el hub del tunel del servicio local exige el esquema "ApiKey"; los controladores REST con `[Authorize]` usan el esquema por defecto (cookie), de modo que la clave no autentica la API de contactos
- **Test:** (sin test)

---

## Requisito: Limite de peticiones

El sistema DEBE limitar a 20 peticiones por segundo y por usuario (o por IP si es anonimo) las rutas `/hubs/` y `/api/`, y DEBE dejar pasar el resto.

### Escenario: Ruta no limitada
- **CUANDO** la ruta no empieza por `/hubs/` ni `/api/`
- **ENTONCES** la peticion pasa directamente
- **Test:** tests/RadioAficionado.Web.Tests/Middleware/RateLimitingMiddlewareTests.cs (InvokeAsync_RutaNoHubs_PasaDirecto)

### Escenario: Dentro del limite
- **CUANDO** una ruta limitada recibe peticiones dentro del limite
- **ENTONCES** la peticion pasa
- **Test:** tests/RadioAficionado.Web.Tests/Middleware/RateLimitingMiddlewareTests.cs (InvokeAsync_RutaHubs_DentroDelLimite_PasaDirecto)

### Escenario: Limite excedido
- **CUANDO** se supera el limite en la ventana de un segundo
- **ENTONCES** se responde 429 con la cabecera `Retry-After: 1`
- **Test:** tests/RadioAficionado.Web.Tests/Middleware/RateLimitingMiddlewareTests.cs (InvokeAsync_RutaHubs_ExcedeLimite_Retorna429)

### Escenario: Cabecera Retry-After
- **CUANDO** se responde 429
- **ENTONCES** incluye la cabecera `Retry-After`
- **Test:** tests/RadioAficionado.Web.Tests/Middleware/RateLimitingMiddlewareTests.cs (InvokeAsync_RutaHubs_ExcedeLimite_TieneHeaderRetryAfter)

### Escenario: Limpieza de registros
- **CUANDO** pasa un minuto
- **ENTONCES** un temporizador elimina los registros cuya ventana tiene mas de 60 segundos (el contador es en memoria y por instancia)
- **Test:** (sin test)

---

## Requisito: Preferencias de interfaz y cookie de tema

El sistema DEBE guardar las preferencias de apariencia del usuario autenticado (JSON de hasta 4 KB, validado y fusionado con las claves ajenas) y DEBE mantener el tema en una cookie legible por el navegador.

### Escenario: Sin autenticar
- **CUANDO** se consulta o guarda sin usuario autenticado
- **ENTONCES** se devuelve 401
- **Test:** tests/RadioAficionado.Web.Tests/Api/PreferenciasUiApiControllerTests.cs (Obtener_SinAutenticar_Devuelve401)

### Escenario: Sin preferencias guardadas
- **CUANDO** el usuario no tiene preferencias
- **ENTONCES** se devuelve el objeto vacio `{}`
- **Test:** tests/RadioAficionado.Web.Tests/Api/PreferenciasUiApiControllerTests.cs (Obtener_SinPreferenciasGuardadas_DevuelveObjetoVacio)

### Escenario: Guardar tema valido
- **CUANDO** se guarda un tema valido
- **ENTONCES** se fusiona con las claves existentes, se guarda y se escribe la cookie de tema
- **Test:** tests/RadioAficionado.Web.Tests/Api/PreferenciasUiApiControllerTests.cs (Guardar_TemaValido_FusionaConClavesAjenasYEscribeLaCookie)

### Escenario: Valor invalido
- **CUANDO** el cuerpo contiene un valor no valido
- **ENTONCES** se devuelve 400 con el campo erroneo y no se guarda
- **Test:** tests/RadioAficionado.Web.Tests/Api/PreferenciasUiApiControllerTests.cs (Guardar_ValorInvalido_Devuelve400ConCampoYNoGuarda)

### Escenario: Cuerpo demasiado grande
- **CUANDO** el cuerpo o el Content-Length superan 4 KB
- **ENTONCES** se devuelve 413
- **Test:** tests/RadioAficionado.Web.Tests/Api/PreferenciasUiApiControllerTests.cs (Guardar_CuerpoMayorDe4Kb_Devuelve413)

### Escenario: Fallo del repositorio
- **CUANDO** la columna no existe o el repositorio falla
- **ENTONCES** se devuelve 500 generico sin detalle
- **Test:** tests/RadioAficionado.Web.Tests/Api/PreferenciasUiApiControllerTests.cs (Guardar_ErrorDelRepositorio_Devuelve500SinDetalle)

### Escenario: Lectura de la cookie
- **CUANDO** se lee la cookie de tema
- **ENTONCES** un valor valido se devuelve normalizado (recortado y en minusculas) y uno ausente o invalido devuelve cadena vacia
- **Test:** tests/RadioAficionado.Web.Tests/Servicios/CookieTemaTests.cs (Leer_ValorAusenteOInvalido_DevuelveVacio)

### Escenario: Escritura de la cookie
- **CUANDO** se escribe una preferencia
- **ENTONCES** la cookie es de 365 dias, SameSite Lax, no HttpOnly y segura solo bajo HTTPS; una preferencia vacia borra la cookie
- **Test:** tests/RadioAficionado.Web.Tests/Servicios/CookieTemaTests.cs (Escribir_ConPreferencia_CreaCookieLaxNoHttpOnly)

### Escenario: Tema guardado al iniciar sesion
- **CUANDO** el usuario inicia sesion y tiene un tema guardado
- **ENTONCES** se escribe la cookie de tema; si falla la lectura se registra un aviso y se usa el tema del navegador
- **Test:** (sin test)

---

## Requisito: Datos de la Web segun la sesion (demostracion o propios)

El sistema DEBE mostrar datos de demostracion generados en memoria a quien no ha iniciado sesion y solo los contactos propios a quien la ha iniciado, y NO DEBE mezclarlos ni exponer los contactos de otros usuarios.

### Escenario: Visitante sin sesion
- **CUANDO** un visitante anonimo abre Operacion, Logbook, Estadisticas, el mapa, DXCC, Satelites, Contest, Activaciones o Roster
- **ENTONCES** ve datos simulados deterministas (`ProveedorDatosDemoWeb`) con el banner "Datos de demostracion" y enlaces a iniciar sesion o crear cuenta, y no se hace ninguna consulta a la base de datos
- **Test:** tests/RadioAficionado.Web.Tests/Demo/DemostracionWebIntegracionTests.cs

### Escenario: Usuario con sesion e indicativo
- **CUANDO** un usuario con sesion e indicativo en su perfil abre esas paginas
- **ENTONCES** ve solo los contactos cuyo indicativo propio es el suyo, sin banner de demostracion
- **Test:** tests/RadioAficionado.Web.Tests/Demo/ServicioDatosWebTests.cs

### Escenario: Usuario con sesion sin indicativo
- **CUANDO** un usuario con sesion no tiene indicativo en su perfil
- **ENTONCES** ve un estado vacio con enlace al perfil y nunca datos de demostracion; solo con `?demo=true` en Operacion ve la demostracion marcada como explicita ("no son tuyos")
- **Test:** tests/RadioAficionado.Web.Tests/Demo/ControladoresDemoWebTests.cs

### Escenario: Detalle de un contacto ajeno
- **CUANDO** se abre `/Logbook/Detalle/{id}` de un contacto que no pertenece al visitante (ni demo ni propio)
- **ENTONCES** no se muestra (antes cualquiera podia abrir cualquier contacto por su identificador)
- **Test:** tests/RadioAficionado.Web.Tests/Demo/ControladoresDemoWebTests.cs

### Escenario: Solo lectura
- **CUANDO** se usa Operacion en la Web
- **ENTONCES** la vista es de solo lectura (frecuencia, modo, S-meter, waterfall, decodificaciones y DX Cluster simulados con 7 escenarios); la Web no controla la radio ni transmite desde ella
- **Test:** tests/RadioAficionado.Web.Tests/Demo/ControladoresDemoWebTests.cs

## Requisito: Seguridad de la cuenta

El sistema DEBE permitir cambiar la contrasena, verificar el correo y restablecer la contrasena con tokens de un solo uso y caducidad, sin revelar si un correo existe y con limites de envio y de altas.

### Escenario: Cambiar contrasena y verificar correo
- **CUANDO** el usuario con sesion cambia la contrasena o pide verificar el correo
- **ENTONCES** se usan los tokens de Identity (Base64 URL-safe, caducidad `Email:CaducidadEnlaceHoras`, 24 horas por defecto, un solo uso); abrir el enlace de verificacion (GET) solo muestra un boton y la confirmacion se hace por POST; no se exige verificar el correo para iniciar sesion
- **Test:** tests/RadioAficionado.Web.Tests/Cuenta/CuentaSeguridadIntegracionTests.cs

### Escenario: Restablecer contrasena sin enumeracion
- **CUANDO** se pide restablecer la contrasena de un correo (exista o no)
- **ENTONCES** la respuesta es la misma, el correo se genera y se envia en segundo plano (tope de 32 envios simultaneos) y el inicio de sesion de un correo inexistente calcula un hash ficticio para igualar el tiempo
- **Test:** tests/RadioAficionado.Web.Tests/Cuenta/CuentaMediumsAuditoriaTests.cs

### Escenario: Limite de envios
- **CUANDO** se superan los envios por hora por IP o por usuario o correo
- **ENTONCES** se rechaza el envio; la purga del limitador conserva las colas con envios recientes y al llegar a 50 000 claves el limitador falla cerrado
- **Test:** tests/RadioAficionado.Web.Tests/Cuenta/CorreoCuentaUnitariosTests.cs

### Escenario: Envio de correo
- **CUANDO** hay `Email:Smtp` configurado
- **ENTONCES** el correo sale por SMTP (contrasena por entorno `Email__Smtp__Contrasena`, enlaces con `Email:UrlBase`); sin SMTP el enlace se escribe solo en el registro del servidor
- **Test:** tests/RadioAficionado.Web.Tests/Cuenta/CorreoCuentaUnitariosTests.cs

### Escenario: Altas por IP
- **CUANDO** una IP intenta mas de 5 altas por hora en `Cuenta/Registrar`
- **ENTONCES** se responde 429, y las cuentas nuevas llevan el claim `ra:indicativo_verificado=no`
- **Test:** tests/RadioAficionado.Web.Tests/Cuenta/SeguridadMediumAuditoriaTests.cs

## Requisito: Cabeceras de seguridad y proxies reenviados

El sistema DEBE enviar en cada respuesta una politica CSP con nonce y las cabeceras de seguridad fijas, y DEBE confiar en `X-Forwarded-For` solo si viene de un proxy conocido.

### Escenario: CSP con nonce
- **CUANDO** se atiende cualquier peticion
- **ENTONCES** la respuesta lleva `Content-Security-Policy` con un nonce nuevo por peticion (scripts sin `unsafe-inline`), `frame-ancestors 'none'`, `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy` y `Cross-Origin-Opener-Policy`, y los scripts en linea de las vistas llevan ese nonce
- **Test:** tests/RadioAficionado.Web.Tests/Cuenta/SeguridadMediumAuditoriaTests.cs

### Escenario: Estilos y mapas
- **CUANDO** una vista usa atributos `style` o carga teselas de OpenStreetMap
- **ENTONCES** `style-src` conserva `unsafe-inline` (deuda conocida) e `img-src` admite las teselas de OpenStreetMap
- **Test:** (sin test)

### Escenario: IP real detras de nginx
- **CUANDO** la peticion llega desde loopback o desde una IP de `Proxy:Confiables` con `X-Forwarded-For`
- **ENTONCES** se toma la IP del cliente (un solo salto, solo esa cabecera); una peticion directa de un tercero no puede falsear su IP, y el limitador de peticiones va tras la autenticacion y limita por usuario (`u:`) o por IP (`ip:`)
- **Test:** tests/RadioAficionado.Web.Tests/Cuenta/SeguridadMediumAuditoriaTests.cs

### Escenario: Origen del hub de radio
- **CUANDO** un cliente se conecta a `HubRelayRig` con un `Origin` distinto del propio sitio
- **ENTONCES** la conexion se rechaza (`ComprobadorOrigenHub`)
- **Test:** tests/RadioAficionado.Web.Tests/Cuenta/SeguridadMediumAuditoriaTests.cs

## Requisito: API de contactos del sitio solo para el propietario

El sistema DEBE permitir crear, sincronizar y eliminar contactos de la API global solo a las cuentas listadas en `Sitio:Propietarios`, y NO DEBE devolver las notas a un lector anonimo.

### Escenario: Lista vacia
- **CUANDO** `Sitio:Propietarios` esta vacia o ausente (valor por defecto)
- **ENTONCES** ningun usuario, ni con cookie ni con clave de API, puede crear, sincronizar ni eliminar contactos (403)
- **Test:** tests/RadioAficionado.Web.Tests/Api/QsoApiAutorizacionTests.cs

### Escenario: Propietario
- **CUANDO** el usuario autenticado figura en `Sitio:Propietarios` (nombre de usuario, indicativo o Id, sin distinguir mayusculas)
- **ENTONCES** puede escribir, con un maximo de 500 contactos por lote
- **Test:** tests/RadioAficionado.Web.Tests/Api/QsoApiAutorizacionTests.cs

### Escenario: Lectura anonima
- **CUANDO** un visitante anonimo lee `GET /api/qsos`
- **ENTONCES** recibe los contactos sin el campo `Notas`
- **Test:** tests/RadioAficionado.Web.Tests/Api/QsoApiAutorizacionTests.cs
