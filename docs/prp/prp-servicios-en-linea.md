# PRP: Servicios en linea (indicativos, concursos, spots POTA y SOTA, premios adicionales y alertas al movil)

**Fecha:** 2026-11-23
**Autor:** Claude (con Felipe Costales)
**Estado:** Borrador (decisiones tomadas con las opciones recomendadas, Regla 1)
**Veredicto:** go
**Proyecto:** RadioAficionado

---

# PARTE A — QUE (sin tecnologia)

## Objetivo

Que el radioaficionado tenga en la app los servicios en linea que usa a diario: datos del corresponsal al anotar un contacto, calendario de concursos, spots de activaciones de parques y cumbres junto a los del cluster, premios adicionales con su progreso real, y alertas que le lleguen al movil, todo respetando los terminos de cada servicio, guardando sus credenciales de forma segura y funcionando (con datos antiguos marcados) cuando no hay conexion.

## Por Que

| Problema | Solucion |
|----------|----------|
| Al anotar un contacto hay que teclear a mano nombre, localidad, cuadricula y zonas del corresponsal | Consulta de indicativos en QRZ.com y HamQTH con autocompletado que nunca pisa lo que el usuario ya escribio |
| Cada consulta a un servicio externo tarda y consume cupo, y los servicios tienen terminos de uso | Cache con caducidad, limites de ritmo y tope diario por servicio, y un modo estricto sin cache |
| No hay forma de saber que concursos vienen, a que hora y en que modos | Calendario de concursos de fuentes publicas, en hora UTC y local, con recordatorios y exportacion a calendario |
| Los spots de POTA y SOTA estan en otras webs y no en el panel de spots | Spots de POTA y SOTA en la misma lista que el DX cluster, sin duplicados y con indicacion de lo que le falta al usuario |
| Solo existen DXCC, WAZ, WAS, WAC y VUCC calculados; IOTA solo existe como nombre, sin calculo ni datos | Premios adicionales (IOTA, CQ WPX, CQ DX Marathon y cazador de parques y cumbres) con reglas como datos actualizables |
| Las alertas del DX cluster solo se ven en el equipo de casa | Alertas por varios canales, incluido el movil, con horario de silencio y limites |
| Las contrasenas de QRZ y HamQTH no tienen un sitio seguro | Se guardan cifradas en el equipo del usuario y no salen de el |
| Si un servicio cae o no hay internet, la funcion falla | Degradacion elegante: se muestra la ultima copia con su fecha y la app sigue funcionando |

## Criterios de Exito

- [ ] Una consulta de indicativo ya cacheada se responde en menos de 50 ms (percentil 95); una no cacheada devuelve resultado o un mensaje explicado en menos de 6 s, incluso si el servicio no responde.
- [ ] 0 peticiones a un servicio externo que el usuario no haya configurado y activado.
- [ ] Ninguna fuente recibe mas de 1 peticion por segundo ni mas del tope diario configurado, comprobado con un reloj simulado en pruebas.
- [ ] 0 apariciones de contrasenas, claves o tokens en los registros y en cualquier fichero legible.
- [ ] El autocompletado rellena solo campos vacios: 0 campos escritos por el usuario sobrescritos en las pruebas.
- [ ] Con red correcta y el intervalo de consulta por defecto (60 s), la lista de spots de POTA y SOTA tiene como maximo 90 s de antiguedad; sin red muestra la ultima copia con su hora.
- [ ] Una alerta llega al movil en menos de 10 s (percentil 95) desde que se recibe el spot, con un maximo configurable por hora (10 por defecto).
- [ ] El calculo de cada premio nuevo acierta el 100 % de un conjunto de al menos 30 casos de prueba por premio (prefijos, referencias, zonas, confirmaciones y anos).
- [ ] Con todos los servicios sin conexion, 0 excepciones sin controlar en la app y el 100 % de las pantallas muestran estado "sin conexion" con ayuda.
- [ ] Todo texto, estado vacio, error y confirmacion nuevo existe en espanol e ingles y respeta los temas del producto.

**Criterios como escenario:**

- [ ] **CUANDO** el usuario escribe un indicativo al anotar un contacto y hay un servicio configurado **ENTONCES** ve los datos del corresponsal y puede aceptarlos campo a campo.
- [ ] **CUANDO** el servicio rechaza las credenciales **ENTONCES** el usuario ve que paso y que hacer, y no se reintenta en bucle.
- [ ] **CUANDO** el servicio principal no responde **ENTONCES** se usa el siguiente de la cadena o los datos locales de prefijo, y se indica la fuente usada.
- [ ] **CUANDO** el usuario consulta el calendario **ENTONCES** ve los proximos concursos en hora UTC y local con enlace a sus reglas.
- [ ] **CUANDO** aparece un spot de un parque o cumbre que el usuario aun no ha trabajado **ENTONCES** se destaca como nuevo.
- [ ] **CUANDO** llega una confirmacion nueva **ENTONCES** el progreso de los premios afectados se actualiza.
- [ ] **CUANDO** el usuario borra las credenciales de un servicio **ENTONCES** se borran tambien los datos en cache de ese servicio.

## Restricciones

- Las credenciales de cada servicio permanecen cifradas en el equipo del usuario; no se envian a la web publica ni a ningun servidor propio ni a otro servicio distinto del suyo.
- Cada servicio se usa solo si el usuario lo ha configurado y activado, y solo para su funcion; se respeta su cupo, su ritmo y sus terminos (atribucion visible, sin redistribuir, sin extraccion masiva por defecto).
- Los datos de terceros (corresponsales) se guardan al minimo: sin direccion postal ni correo salvo que el usuario lo active expresamente.
- El producto no afirma que los terminos de ningun servicio permitan un uso concreto: lo no verificado se marca y el usuario puede desactivar la cache.
- No se elimina funcionalidad existente sin aprobacion explicita (Art. 5): el DX cluster, las alertas y los premios actuales siguen funcionando igual.
- Las reglas de premios son datos versionados y marcados como no verificados frente a la fuente oficial hasta que se contrasten.
- Las migraciones de produccion no se ejecutan en la construccion: se preparan y se anotan como diferidas.
- Debe funcionar en Windows como plataforma principal; Linux y macOS secundarias; el movil accede a traves de la estacion de casa.

## Dependencias

- PRP de confirmaciones (`prp-confirmaciones-qso`): almacen de credenciales cifrado y estados de confirmacion usados por los premios.
- PRP de movil (`prp-movil-control-remoto`): sesion del movil y canal con la web; las alertas push se coordinan con el.
- PRP de control de radio (`prp-control-rig-hamlib`): sintonizar el radio desde un spot, con la estacion de casa como unica duena del hardware.
- Cuentas del usuario en QRZ.com (con la suscripcion que exija el servicio para datos completos: no verificado) y HamQTH (gratuita: no verificado).
- Para push al movil: cuentas de desarrollador de las plataformas (Google y Apple): se asume resuelto y se anota en `PENDIENTES.md`. El registro de dispositivos y el contrato de envio push son los de `prp-movil-control-remoto` (no se duplican); este PRP aporta el envio real y las reglas de alerta.
- Motor de premios, DX cluster, alertas y activaciones ya existentes.

---

## Comportamiento Esperado

### Flujo Principal

1. El usuario abre "Servicios en linea", activa los servicios que usa (QRZ, HamQTH, calendario, POTA, SOTA, push) e introduce credenciales donde hagan falta. Cada servicio muestra si requiere cuenta, el estado de la ultima conexion y el uso del dia.
2. Pulsa "Probar" y ve si la configuracion es correcta o que corregir.
3. Al anotar un contacto escribe el indicativo; el sistema consulta (primero cache, luego la cadena de servicios) y ofrece nombre, localidad, pais, cuadricula, zonas, isla y estado; el usuario acepta todo o campos sueltos.
4. En "Concursos" ve el calendario, filtra por modo y banda, marca favoritos, activa recordatorios y exporta a su calendario.
5. En "Spots" ve juntos los spots del cluster, de POTA y de SOTA, con el origen visible, filtros, distancia y rumbo, y colores para entidades, parques, cumbres e islas que le faltan. Pulsa un spot y la radio sintoniza la frecuencia (si hay radio y permiso).
6. En "Premios" ve el progreso de DXCC, WAS, WAZ, WAC, VUCC y los nuevos (IOTA, WPX, DX Marathon, parques y cumbres cazados), con faltantes, y distingue contactos trabajados de confirmados.
7. En "Alertas" crea reglas (por entidad nueva, banda, modo, indicativo, parque, cumbre, isla, prefijo, concurso proximo), elige canales (pantalla, sonido, escritorio, movil, webhook), horario de silencio y limite por hora.
8. Cuando el usuario sale de casa, puede preparar un paquete sin conexion con listas de parques y cumbres, calendario y datos de indicativos recientes.

### Casos Limite

- Si el indicativo no existe en ningun servicio: se informa y se ofrecen los datos que salen del prefijo (entidad, continente, zonas).
- Si el indicativo tiene sufijos (portatil, movil, prefijo de visita): se consulta el indicativo base y se avisa de que los datos pueden no coincidir con la ubicacion actual.
- Si el servicio devuelve datos contradictorios con lo escrito: se muestra la diferencia y no se cambia nada sin aceptacion.
- Si se alcanza el tope diario: se usa solo cache y datos de prefijo, y se avisa de cuando se reinicia.
- Si la sesion con el servicio caduca: se renueva sola una vez; si falla, se pide revisar credenciales.
- Si el servicio cambia su formato de respuesta: el cliente falla de forma controlada, lo marca "formato no reconocido" y deja de insistir hasta nuevo arranque o prueba manual.
- Si la fecha del calendario cae en un cambio de hora local: se muestra siempre la hora UTC como referencia.
- Si un mismo spot llega por cluster y por POTA: se muestra uno solo, con ambas fuentes indicadas.
- Si el reloj del equipo esta desfasado: se avisa en el panel de estado, porque afecta a horas de concursos y caducidades.
- Si el usuario desactiva todos los servicios: la app no hace ninguna peticion externa de este bloque.
- Si el PC de casa (donde se evaluan las alertas) esta apagado o sin conexion a la web: no se generan alertas push; el movil muestra la fecha de la ultima alerta recibida y avisa de que la estacion no esta conectada.

---

## Delta de Especificacion

> Spec viva `docs/specs/servicios-en-linea.md` no existe todavia: todo es AÑADIDO. La Fase 0 documenta antes el comportamiento actual (DX cluster, alertas, premios y activaciones) sin cambiarlo.

**Spec viva afectada:** `docs/specs/servicios-en-linea.md`

### AÑADIDO

#### Requisito: Consulta de indicativos con cadena de servicios
El sistema DEBE consultar los datos de un indicativo en los servicios configurados por orden de preferencia, caer al siguiente si uno falla y, como ultimo recurso, mostrar los datos que se deducen del prefijo.

- **CUANDO** el primer servicio responde **ENTONCES** se muestran sus datos y la fuente.
- **CUANDO** el primer servicio falla o no responde en 5 s **ENTONCES** se consulta el siguiente y se indica la fuente usada.
- **CUANDO** ningun servicio esta disponible **ENTONCES** se muestran entidad, continente y zonas deducidos del prefijo, marcados como aproximados.
- **CUANDO** el indicativo lleva sufijo de portatil o movil **ENTONCES** se consulta el indicativo base y se avisa.

#### Requisito: Cache con caducidad y modo estricto
El sistema DEBE guardar las respuestas con caducidad configurable (7 dias por defecto para datos y 1 dia para "no encontrado") y DEBE ofrecer un modo estricto que no guarda nada en cache.

- **CUANDO** se repite una consulta dentro de su caducidad **ENTONCES** se responde desde cache sin peticion externa.
- **CUANDO** el modo estricto esta activo **ENTONCES** no se guarda ninguna respuesta de indicativos.
- **CUANDO** el usuario borra las credenciales de un servicio **ENTONCES** se borran los datos en cache procedentes de ese servicio.
- **CUANDO** el usuario pulsa "Vaciar cache" **ENTONCES** se eliminan todos los datos cacheados de indicativos.

#### Requisito: Limites de uso y respeto de terminos
El sistema DEBE limitar el ritmo y el volumen de peticiones a cada servicio, respetar sus avisos de limite, mostrar la atribucion de la fuente y reducir su uso ante errores repetidos.

- **CUANDO** se supera el ritmo permitido a una fuente **ENTONCES** las peticiones esperan o se rechazan localmente sin salir al servicio.
- **CUANDO** el servicio responde con aviso de limite o saturacion **ENTONCES** se respeta el tiempo de espera indicado y se registra.
- **CUANDO** se alcanza el tope diario **ENTONCES** se usa solo cache y se avisa de la hora de reinicio.
- **CUANDO** se muestran datos de un servicio **ENTONCES** aparece su nombre como fuente.
- **CUANDO** una fuente falla 5 veces seguidas **ENTONCES** se pausa su uso, se avisa y se reintenta con espera creciente.

#### Requisito: Credenciales de servicios protegidas
El sistema DEBE guardar las credenciales de cada servicio cifradas en el equipo del usuario, no enviarlas a ningun servidor propio y no escribirlas en registros ni en direcciones registradas.

- **CUANDO** el usuario guarda credenciales **ENTONCES** se almacenan cifradas y no aparecen en ningun fichero legible.
- **CUANDO** la aplicacion registra una peticion a un servicio **ENTONCES** el registro no contiene contrasenas, claves de sesion ni tokens.
- **CUANDO** el usuario cambia de equipo **ENTONCES** las credenciales no se trasladan y debe configurarlas de nuevo.

#### Requisito: Autocompletado al anotar un contacto
El sistema DEBE ofrecer los datos consultados al anotar un contacto y DEBE rellenar solo campos vacios, con aceptacion del usuario.

- **CUANDO** el usuario acepta los datos **ENTONCES** se rellenan solo los campos vacios del contacto.
- **CUANDO** un campo ya tiene valor escrito por el usuario **ENTONCES** no se modifica y se muestra la diferencia.
- **CUANDO** el usuario rechaza los datos **ENTONCES** el contacto queda sin cambios.

#### Requisito: Enriquecimiento masivo opcional
El sistema DEBE permitir enriquecer el logbook propio en segundo plano, desactivado por defecto, respetando el ritmo y el tope diario y con opcion de pausar y cancelar.

- **CUANDO** el usuario inicia el enriquecimiento **ENTONCES** se le muestra un aviso sobre los terminos del servicio y se pide confirmacion.
- **CUANDO** se alcanza el tope diario durante el proceso **ENTONCES** se pausa y continua al dia siguiente solo si el usuario lo ha permitido.
- **CUANDO** el usuario cancela **ENTONCES** los contactos ya enriquecidos conservan sus datos y el resto queda intacto.

#### Requisito: Privacidad de datos de terceros
El sistema DEBE guardar de los corresponsales solo los datos necesarios y NO DEBE guardar direccion postal ni correo salvo activacion expresa del usuario.

- **CUANDO** el servicio devuelve direccion postal y correo **ENTONCES** se descartan salvo que el usuario haya activado guardarlos para QSL directa.
- **CUANDO** el usuario pide eliminar los datos de un corresponsal **ENTONCES** se borran de la cache y de los contactos enriquecidos.
- **CUANDO** el usuario abre el historial de consultas **ENTONCES** ve las ultimas 100 consultas con indicativo, fuente y fecha, y puede borrarlo.

#### Requisito: Calendario de concursos
El sistema DEBE mostrar el calendario de concursos de fuentes publicas con inicio y fin en UTC y en hora local, modos, bandas, enlace a las reglas, filtros, favoritos, recordatorios y exportacion a calendario.

- **CUANDO** el usuario abre el calendario **ENTONCES** ve los concursos de los proximos 60 dias, ordenados por inicio.
- **CUANDO** el usuario filtra por modo o banda **ENTONCES** solo ve los concursos que coinciden.
- **CUANDO** un concurso favorito empieza dentro del plazo de recordatorio (por defecto 24 h y 1 h) **ENTONCES** se lanza una alerta.
- **CUANDO** el usuario exporta **ENTONCES** obtiene un fichero de calendario con los concursos seleccionados en UTC.
- **CUANDO** el concurso coincide con un tipo soportado por el modo concurso **ENTONCES** se ofrece abrirlo con su configuracion.
- **CUANDO** la fuente no responde **ENTONCES** se muestra la ultima copia con su fecha.

#### Requisito: Spots de POTA y SOTA
El sistema DEBE mostrar los spots de POTA y SOTA en tiempo casi real, con filtros por programa, banda, modo y distancia, y marcar lo que al usuario le falta.

- **CUANDO** el usuario abre los spots **ENTONCES** ve los de POTA y SOTA con su programa, referencia, activador, frecuencia, modo y hora.
- **CUANDO** el parque, cumbre o entidad del spot no esta trabajado por el usuario **ENTONCES** se destaca como nuevo, con icono y texto, no solo color.
- **CUANDO** el usuario pulsa un spot con radio conectada y permiso **ENTONCES** la radio sintoniza la frecuencia y el modo del spot.
- **CUANDO** no hay radio conectada **ENTONCES** se muestra la frecuencia para copiar y se indica que no hay radio.
- **CUANDO** la fuente no responde **ENTONCES** se muestra la ultima copia con su hora.
- **CUANDO** el usuario tiene cuadricula propia configurada **ENTONCES** cada spot muestra distancia y rumbo desde ella, sin mover ningun rotor.
- **CUANDO** el usuario exporta los spots filtrados **ENTONCES** obtiene un fichero CSV con las columnas visibles.
- **CUANDO** el usuario guarda un filtro de spots o de alertas con nombre **ENTONCES** puede reaplicarlo despues y sigue disponible tras reiniciar.

#### Requisito: Spots unificados con el DX cluster
El sistema DEBE mostrar en una sola lista los spots del cluster, de POTA y de SOTA, sin duplicados y con el origen visible.

- **CUANDO** el mismo indicativo aparece por dos fuentes en menos de 10 minutos y dentro de 1 kHz **ENTONCES** se muestra una sola entrada con ambas fuentes.
- **CUANDO** el usuario filtra por origen **ENTONCES** solo ve las fuentes elegidas.
- **CUANDO** la lista tiene mas de 500 entradas **ENTONCES** se descartan las mas antiguas.

#### Requisito: Referencias de premio por contacto
El sistema DEBE permitir asociar a cada contacto una referencia de isla, de zona CQ, de parque y de cumbre, por importacion, por consulta o a mano.

- **CUANDO** se importa un fichero que trae isla o zona **ENTONCES** se guardan en el contacto.
- **CUANDO** se exporta **ENTONCES** las referencias salen en el fichero.
- **CUANDO** el usuario edita una referencia **ENTONCES** queda marcada como manual y no se sobrescribe por consultas posteriores.
- **CUANDO** una referencia no cumple el formato **ENTONCES** se rechaza con el motivo.

#### Requisito: Premios adicionales con reglas como datos
El sistema DEBE calcular el progreso de IOTA, CQ WPX, CQ DX Marathon y de parques y cumbres cazados a partir de definiciones de premio versionadas, distinguiendo trabajado de confirmado.

- **CUANDO** el usuario abre un premio **ENTONCES** ve trabajados, confirmados, faltantes, umbrales y el desglose por banda y modo.
- **CUANDO** se registra una confirmacion nueva **ENTONCES** el progreso de los premios afectados se actualiza.
- **CUANDO** la definicion de un premio esta marcada como no verificada **ENTONCES** la pantalla lo indica junto al enlace a las reglas oficiales.
- **CUANDO** se actualiza el fichero de definiciones **ENTONCES** el calculo usa las reglas nuevas sin cambiar el programa.
- **CUANDO** un contacto solo esta "enviado" **ENTONCES** no cuenta como confirmado.
- **CUANDO** el premio usa ano natural, como CQ DX Marathon **ENTONCES** solo cuentan los contactos del ano elegido.

#### Requisito: Prefijos de CQ WPX
El sistema DEBE extraer el prefijo de cada indicativo siguiendo la definicion publicada del premio, incluidos sufijos y prefijos de visita, y contar prefijos distintos.

- **CUANDO** el indicativo es un indicativo base **ENTONCES** se obtiene su prefijo (letras y primer digito).
- **CUANDO** el indicativo lleva un prefijo de visita o un sufijo numerico **ENTONCES** se aplica la regla del premio y se cuenta el prefijo resultante.
- **CUANDO** el indicativo es movil maritimo **ENTONCES** no cuenta para el premio.

#### Requisito: Alertas ampliadas
El sistema DEBE permitir reglas de alerta por entidad nueva, banda, modo, indicativo, parque, cumbre, isla, prefijo y concurso proximo, con canales, horario de silencio y limite por hora, sin perder las reglas actuales.

- **CUANDO** llega un spot que cumple una regla **ENTONCES** se notifica por los canales de esa regla.
- **CUANDO** esta activo el horario de silencio **ENTONCES** no se envian notificaciones sonoras ni push y se acumulan en un resumen.
- **CUANDO** se supera el limite por hora **ENTONCES** las siguientes se agrupan en un resumen.
- **CUANDO** el usuario actualiza el programa **ENTONCES** sus reglas anteriores siguen funcionando igual.

#### Requisito: Alertas push al movil
El sistema DEBE enviar alertas al movil del usuario, con contenido minimo configurable, y permitir registrar y quitar dispositivos.

- **CUANDO** el usuario registra su movil **ENTONCES** puede recibir alertas hasta que lo quite.
- **CUANDO** el modo de contenido minimo esta activo **ENTONCES** la alerta no incluye indicativos ni frecuencias, solo un aviso generico.
- **CUANDO** el usuario quita un dispositivo **ENTONCES** deja de recibir alertas de inmediato.
- **CUANDO** no hay ningun dispositivo registrado **ENTONCES** la regla se entrega por los demas canales sin error.

#### Requisito: Degradacion elegante y estado de servicios
El sistema DEBE seguir funcionando sin conexion o con servicios caidos y mostrar el estado de cada servicio, su ultimo exito, su ultimo error y su uso del dia.

- **CUANDO** un servicio esta caido **ENTONCES** la pantalla indica "sin conexion", la hora de la ultima copia y que hacer.
- **CUANDO** el usuario activa el modo sin conexion **ENTONCES** no se realiza ninguna peticion externa de este bloque.
- **CUANDO** el usuario abre el panel de estado **ENTONCES** ve por servicio el estado, el uso del dia y el ultimo error sin datos sensibles.
- **CUANDO** la hora del equipo difiere en mas de 2 minutos de la hora que indica la cabecera de respuesta de un servicio **ENTONCES** el panel de estado avisa de reloj desfasado y recomienda sincronizarlo.

#### Requisito: Panel de transparencia de datos
El sistema DEBE mostrar al usuario que tipos de datos salen del equipo, hacia que servicio y con que frecuencia.

- **CUANDO** el usuario abre el panel de transparencia **ENTONCES** ve por servicio las categorias de datos enviadas y el numero de peticiones del dia.

#### Requisito: Paquete sin conexion para salidas de campo
El sistema DEBE permitir preparar un paquete con listas de parques y cumbres, calendario y datos recientes de indicativos para usarlos sin conexion.

- **CUANDO** el usuario prepara el paquete **ENTONCES** los datos quedan disponibles sin red y marcados con su fecha.
- **CUANDO** el paquete esta caducado **ENTONCES** se avisa y se ofrece actualizarlo al recuperar la conexion.

---

# PARTE B — COMO (tecnico)

## Contexto Tecnico

### Hallazgos de la investigacion (verificados por lectura del codigo)

- **DX cluster:** `ClienteDxClusterTelnet` (servicio en segundo plano en `Servicio`) lee spots por telnet, los evalua con `IServicioAlertas` y los emite por `HubEstado`. `SpotDx` (Dominio) tiene spotter, DX, frecuencia, comentario y hora. `ReglaAlerta` y `TipoAlerta` (Dominio) cubren solo DxccNueva, Banda, Modo, Indicativo y BandaYModo; `ServicioAlertas` esta en Infraestructura.
- **Premios:** `TipoDiploma` incluye `Iota`, pero `EstadisticasAwards` solo calcula WAZ, WAS, VUCC y WAC: **no hay calculo de IOTA** (verificado: ninguna aparicion de IOTA en la clase). `CalcularWaz` deriva la zona de la entidad DXCC (una zona por entidad), lo que es una limitacion estructural para entidades con varias zonas. `EstadisticasDxcc.EntidadesConfirmadas(qsos, confirmaciones)` ya recibe confirmaciones (record `ConfirmacionQso` + `TipoConfirmacion`).
- **Confirmaciones:** existe en `Dominio/Dxcc` un record `ConfirmacionQso` (para premios). El PRP de confirmaciones resolvio el choque de nombres: la entidad persistente se llama `RegistroConfirmacion` y los premios la consumen con `ConfirmacionesParaPremios` y `EstadisticasAwards.CalcularTodosConfirmados` (codigo ya presente en el repositorio, sin commit). Este PRP solo usa esa abstraccion de "contacto confirmado".
- **Referencias por contacto:** `Qso` no tiene campos de isla, zona CQ, parque ni cumbre. `Activacion` y `TipoActivacion` (Pota, Sota, Iota) modelan el lado del activador, no el del cazador. La importacion ADIF no lee IOTA (busqueda por Grep sin resultados en `Infraestructura/Adif`); si lee `STATION_CALLSIGN` y `OPERATOR`.
- **Cumplimiento y calendario:** `Dominio/Contests` tiene `TipoContest` (CqWw, CqWpx, ArrlDx, ArrlFieldDay, IaruHf, WaeEurope, etc.), `MotorContest` y `GeneradorCabrillo`; sirve para enlazar el calendario con el modo concurso. No existe ningun cliente de calendario ni de QRZ/HamQTH/POTA/SOTA en el codigo (busqueda por Grep sin resultados).
- **Patron de clientes HTTP:** `ClienteDatosSolares` usa `HttpClient` tipado, cache en memoria con TTL y Serilog. `ConfiguracionServicios.AddHttpClient` registra los clientes de confirmaciones; el registro por defecto de `IHttpClientFactory` incluye la URL completa, lo que filtraria credenciales que viajan en la URL (el PRP de confirmaciones ya lo trata).
- **Movil:** el proyecto `Mobile` no tiene SignalR, notificaciones ni push (busqueda por Grep sin resultados relevantes). Las alertas push dependen del PRP de movil y de la web como relay.
- **Web:** `HubTunelServicio` permite al Servicio enviar mensajes a la web autenticado por clave de API; la web es el unico componente con acceso a Internet publico estable y a la base de datos de usuarios.
- **Configuracion:** `ConfiguracionCompleta` (JSON, `ServicioConfiguracionJson`) ya agrupa `DxCluster`, `Rig`, `Audio`, etc.; no debe contener secretos.

### Fuentes externas (cuenta y clave; todo "no verificado" salvo lo indicado)

> Nada de esta tabla se ha comprobado en esta sesion contra la documentacion actual de cada servicio: es conocimiento previo. La Fase 0 incluye una tarea de verificacion de cada fila (terminos, formato, limites) y su resultado se anota en el ADR de servicios externos (numero: siguiente libre). Los clientes se prueban con respuestas simuladas.

| Servicio | Uso | Cuenta / clave | Estado |
|---|---|---|---|
| QRZ.com datos XML | Datos de indicativo | Cuenta QRZ; datos completos con suscripcion; inicio de sesion que da una clave de sesion con caducidad; terminos de uso estrictos | no verificado |
| HamQTH | Datos de indicativo | Cuenta gratuita (usuario y contrasena); sesion con identificador | no verificado |
| Calendario de concursos de WA7BNM | Calendario | Sin cuenta ni clave; publica fuente de tipo RSS o calendario; atribucion exigida probable | no verificado |
| Otras fuentes publicas de calendario (alternativa si la principal falla) | Calendario | Sin cuenta | no verificado |
| POTA (spots y listado de parques) | Spots | API publica de lectura sin clave; no se sabe si esta documentada oficialmente como soportada | no verificado |
| SOTA (spots, alertas y lista de cumbres) | Spots | Lectura publica sin clave; publicar spots exige cuenta (fuera de alcance) | no verificado |
| Programa IOTA (lista de grupos e islas) | Catalogo de islas | Disponibilidad y licencia de los datos desconocidas; se prevee fichero de datos local actualizable | no verificado |
| Reglas de CQ WPX y CQ DX Marathon | Definiciones de premio | Sin API; reglas publicadas por el organizador; se transcriben a datos y se marcan no verificadas | no verificado |
| Google (mensajeria a Android) y Apple (notificaciones a iOS) | Push | Proyecto y credencial de servidor, y cuenta de desarrollador de Apple de pago; se anota en `PENDIENTES.md` | no verificado |
| Webhook generico (por ejemplo un servidor de notificaciones autoalojado) | Alternativa de push sin proveedores | URL elegida por el usuario | no aplica |
| DX cluster por telnet | Spots | Indicativo para iniciar sesion; ya existente | verificado (existe en el codigo) |

### Decisiones tomadas (opciones recomendadas)

| Decision | Eleccion |
|---|---|
| Donde se consulta | En la estacion de casa (Servicio); Escritorio y Movil usan sus API. La web publica no usa credenciales de usuario |
| Credenciales | Se reutiliza `IAlmacenCredenciales` del PRP de confirmaciones (Data Protection; interfaz ya en `Dominio/Interfaces`); se anaden al final de la enumeracion `ServicioExterno` los valores `Qrz`, `HamQth` y `Webhook`, sin tocar los existentes |
| Cadena de indicativos | Orden configurable; por defecto QRZ, luego HamQTH, luego datos locales de prefijo (`CatalogoDxcc`) |
| Cache de indicativos | Contexto de datos propio, desechable, en SQLite aparte; caducidad 7 dias y 1 dia para "no encontrado"; modo estricto sin cache |
| Ritmo | 1 peticion por segundo y tope diario por fuente configurable; consulta a calendario cada 12 h minimo; spots cada 60 s por defecto con minimo de 30 s |
| Spots | En memoria (maximo 500 entradas) mas una ultima copia en disco para uso sin conexion |
| Premios | Motor generico con definiciones de premio en JSON incrustado y actualizable; reglas marcadas "no verificadas" |
| Referencias por contacto | Tabla nueva `ReferenciasPremioQso` en el contexto compartido (no se anaden columnas a `Qso`) |
| Fecha de premios con ano natural | Por ano natural elegido por el usuario (por defecto el actual) |
| Push | `IProveedorPush` (contrato definido por `prp-movil-control-remoto`; el primero de los dos PRP que se construya lo crea y el otro lo reutiliza) con implementacion real de Google y Apple en este PRP, y un canal webhook que sale directamente del Servicio hacia la URL del usuario (guardada cifrada en el almacen de credenciales, nunca en la web); contenido minimo configurable; limite por hora |
| Donde se envia el push | El Servicio evalua la alerta y la pasa a la web por el tunel; la web la entrega al proveedor (la clave del proveedor vive solo en la web, fuera del repositorio) |
| Dispositivos push | Se reutiliza `dispositivos_movil` (columna `token_push`) y `ServicioDispositivosMovil` del PRP de movil; este PRP no crea tabla de dispositivos |
| Spots propios (autospot) y publicacion | Fuera de alcance |
| Cache publica compartida en la web | Fuera de alcance (carga y terminos de uso inciertos) |

### Arquitectura Afectada

- **Capa Dominio:** `DatosIndicativo` (nombre, localidad, pais, cuadricula, zonas CQ e ITU, isla, estado, gestor de QSL, fuente, fecha), `EntradaCalendarioConcurso`, `SpotActivacion` (programa, referencia, activador, frecuencia, modo, hora, fuente), `OrigenSpot`, `DefinicionPremio`, `ProgresoPremio`, `ReferenciaPremioQso`, `TipoReferenciaPremio` (Iota, ZonaCq, Pota, Sota), `ExtractorPrefijoWpx`, nuevos valores de `TipoAlerta` (ActivacionPota, ActivacionSota, IslaNueva, PrefijoNuevo, ConcursoProximo) anadidos al final del enum para no romper la serializacion, `CanalAlerta`, interfaces `IConsultaIndicativos`, `IFuenteIndicativos`, `IClienteCalendarioConcursos`, `IFuenteSpotsActivaciones`, `IMotorPremios`, `INotificador` e `IProveedorPush` (compartida con el PRP de movil). Sin dependencias nuevas en Dominio.
- **Capa Aplicacion:** `ServicioConsultaIndicativos` (cadena, cache, limites, sesion), `ServicioEnriquecimientoLogbook`, `ServicioCalendarioConcursos` (filtros, favoritos, recordatorios, exportacion), `ServicioSpotsUnificados` (union con el cluster, deduplicacion, necesidades, rumbo y distancia), `MotorPremios`, `ServicioNotificaciones` (reglas, silencio, limite por hora, resumen).
- **Capa Infraestructura:** `ClienteQrz`, `ClienteHamQth`, `ClienteCalendarioWa7bnm` y fuente alternativa, `ClientePotaSpots`, `ClienteSotaSpots`, `LimitadorDeRitmo` e `InterruptorDeCircuito` (se reutilizan los que construya el PRP de confirmaciones en su Fase 3 como componentes comunes; si aun no existen se crean aqui con esos nombres y confirmaciones los reutiliza; no se duplican), `ContextoCacheServicios` con migracion EF propia, `CatalogoIota` (fichero de datos), definiciones de premio en JSON, `GeneradorIcalendario`, lector y escritor ADIF ampliados con IOTA, zona CQ, parque y cumbre, `ProveedorPushWebhook` (salida directa desde el Servicio) y proveedores FCM y APNs (sus bibliotecas, si se usa alguna, se verifican con el Art. 22: mantenimiento y CVE; si no, HTTP directo). Registro de peticiones HTTP sin URL con credenciales.
- **Infraestructura.Sqlite:** migracion EF para `ReferenciasPremioQso` en el contexto compartido (Art. 15, SQL revisado) y migracion del contexto de cache.
- **Servicio:** controlador API y paneles Razor locales (Servicios en linea, Concursos, Spots, Premios, Alertas), servicios en segundo plano de spots y calendario, envio de alertas a la web por el tunel; vanilla JS, sin CDN, i18n, temas.
- **Escritorio:** paneles Avalonia equivalentes como cliente del Servicio; columna de datos del corresponsal al anotar contactos.
- **Mobile:** vistas de spots, calendario, alertas y premios a traves del Servicio y la web (segun el PRP de movil); registro del dispositivo para push.
- **Web:** `HubTunelServicio` recibe alertas del Servicio; `ServicioPush` entrega a FCM y APNs usando `ServicioDispositivosMovil` del PRP de movil para los dispositivos; todo endpoint nuevo con `[Authorize]` y antiforgery; limitacion de tasa por usuario (patron de `RateLimitingMiddleware`).

### Modelo de Datos

Verificado contra `SCHEMA.md`: no existe ninguna tabla de referencias de premio, cache ni dispositivos moviles. `ReferenciasPremioQso` entra en el contexto compartido `ContextoRadioAficionado` **sin `ToTable(...)`** para respetar ADR-008 (SQLite deriva el nombre del `DbSet`; Postgres lo mapea a snake_case); la Web no ejecuta `Migrate()` y no usa la tabla en las fases obligatorias, asi que **no se aplica ninguna migracion a produccion** (diferido, anotado en `PENDIENTES.md`). No se crea tabla de dispositivos: se usa `dispositivos_movil` del PRP de movil (contexto de identidad, snake_case); si ese PRP aun no se ha construido, se crea con su definicion exacta (sin duplicar) y su migracion se prepara, se revisa y se aplica solo por orden del usuario (diferida).

| Tabla | Columna | Tipo | Descripcion |
|-------|---------|------|-------------|
| ReferenciasPremioQso | Id | guid, PK | Identificador |
| ReferenciasPremioQso | QsoId | guid, FK a Qsos, ON DELETE CASCADE | Contacto |
| ReferenciasPremioQso | Tipo | texto, CHECK (Iota, ZonaCq, Pota, Sota) | Tipo de referencia |
| ReferenciasPremioQso | Valor | texto | Referencia validada por formato |
| ReferenciasPremioQso | Origen | texto, CHECK (Adif, Manual, Consulta) | Quien la puso; Manual no se sobrescribe |
| ReferenciasPremioQso | (QsoId, Tipo) | indice unico | Una referencia por tipo y contacto |
| CacheIndicativos (cache propia) | Indicativo, Fuente | texto, texto CHECK (Qrz, HamQth); PK compuesta | Clave |
| CacheIndicativos | DatosJson | texto | Datos minimos, sin direccion ni correo por defecto |
| CacheIndicativos | EsNegativo | booleano | Indicativo no encontrado |
| CacheIndicativos | ObtenidoEn / CaducaEn | texto ISO "O" | Coherente con el resto del modelo (deuda de fechas) |
| CalendarioConcursos (cache propia) | Id, Nombre, InicioUtc, FinUtc, Bandas, Modos, UrlReglas, Fuente, ObtenidoEn | texto, texto, texto ISO, texto ISO, texto, texto, texto, texto, texto ISO | Ultima copia del calendario |
| EstadoFuentes (cache propia) | Fuente, UltimoExito, UltimoError, MensajeError, PeticionesHoy, FechaContador | texto PK, texto ISO, texto ISO, texto, entero, texto ISO | Panel de estado y topes diarios (mensaje sin datos sensibles) |
| dispositivos_movil (Web, Postgres; definida por el PRP de movil) | token_push | text, nulo | Se reutiliza tal cual; este PRP no anade columnas ni tabla de dispositivos |

Configuracion (JSON, sin secretos): activacion por servicio, orden de la cadena, caducidades, topes, modo estricto de cache, modo sin conexion, direccion QSL, horario de silencio, limite por hora, contenido minimo. Las definiciones de premio son recursos JSON versionados con enlace a las reglas y bandera `verificada`.

### Integraciones

- Las de la tabla de fuentes externas. Los clientes envian un `User-Agent` con el nombre y la version de la app, sin datos personales.
- ADIF: lectura y escritura de IOTA, zona CQ, parque y cumbre (campos estandar del formato; verificar nombres en la Fase 5).
- `IControlRig` (via Servicio) para sintonizar desde un spot; respeta permisos y el modelo de radio del PRP de control de radio.
- Canal de alertas a la web por `HubTunelServicio`; la web entrega al proveedor de push.
- Almacen de credenciales del PRP de confirmaciones.

### Contrato de Errores

| Escenario | Codigo HTTP | Mensaje / cuerpo |
|-----------|-------------|------------------|
| Indicativo o parametros invalidos | 400 | Campo y motivo |
| No autorizado (token de sesion local ausente, o usuario ajeno en la web) | 401 / 403 | "No autorizado" |
| Indicativo no encontrado en ninguna fuente ni prefijo | 404 | "No encontrado" |
| Enriquecimiento masivo ya en curso | 409 | "Proceso en curso" |
| Tope diario o ritmo superado | 429 | Fuente, motivo y hora de reinicio |
| Credenciales rechazadas por el servicio | 502 | "El servicio rechazo las credenciales" |
| Servicio caido, sin conexion o formato no reconocido | 503 | Causa, ultima copia disponible y accion recomendada |
| Error interno | 500 | Mensaje generico, detalle en log con CorrelationId, sin credenciales |

### Delta de arquitectura

**Arquitectura vigente afectada:** `ARQUITECTURA.md` (no existe: se crea al archivar con la arquitectura vigente mas este delta) — secciones Modulos, Integraciones e Invariantes.

- **AÑADIDO:** clientes de QRZ, HamQTH, calendario, POTA y SOTA; `LimitadorDeRitmo` e `InterruptorDeCircuito` compartidos; cache propia de servicios; motor de premios declarativo con definiciones JSON; `ReferenciasPremioQso`; `ServicioNotificaciones` con canales y `IProveedorPush`; `ServicioPush` en la web; ADR de servicios externos (consulta con cache, ritmo y terminos; credenciales cifradas locales; sin credenciales en la web) y ADR del motor de premios (reglas como datos y estado "no verificado"); los numeros de ADR son los siguientes libres de `docs/adr` en el momento de crearlos, porque varios PRP piden los mismos numeros.
- **MODIFICADO:** `TipoAlerta` y `ReglaAlerta` (valores nuevos al final, reglas antiguas intactas); `ServicioAlertas` (canales y silencio); lector y escritor ADIF (campos nuevos); `EstadisticasAwards` y `TipoDiploma.Iota` (de nombre sin calculo a premio calculable por el motor; no se borra el codigo existente); `ClienteDxClusterTelnet` (sus spots alimentan la lista unificada sin cambiar su comportamiento); `HubTunelServicio` (mensaje de alerta nuevo).
- **ELIMINADO:** nada.

Invariantes comprobadas: credenciales fuera de la web publica (ADR-007) y la clave del proveedor de push solo en la web y fuera del repositorio; Dominio sin dependencias de infraestructura; sin SQL concatenado; la cache de terceros nunca viaja a la web. Riesgos de arquitectura: la web asume una salida a Internet hacia el proveedor de push (revisar en el servidor compartido) y un servicio nuevo en un equipo con otras 11 aplicaciones.

---

## Blueprint (Fases)

### Fase 0: Linea base y verificacion de fuentes
**Objetivo:** Proteger lo que ya funciona (Art. 5 y 7) y comprobar los hechos externos.
**Entregable:** `docs/specs/servicios-en-linea.md` con el comportamiento actual de DX cluster, alertas, premios y activaciones; tests de caracterizacion de `ClienteDxClusterTelnet` (analisis de spots), `ServicioAlertas` y `EstadisticasAwards` que pasan antes de cambiar nada; verificacion documentada de cada fila de la tabla de fuentes (terminos, limites, formato) en borrador del ADR de servicios externos; lo no comprobable queda "no verificado" y en `PENDIENTES.md`.

### Fase 1: Base comun de servicios externos
**Objetivo:** Que todo cliente nuevo nazca seguro y respetuoso.
**Entregable:** `LimitadorDeRitmo`, `InterruptorDeCircuito` (reutilizados del PRP de confirmaciones si ya existen), registro HTTP sin credenciales con test que falla si aparece una, `EstadoFuentes`, modo sin conexion, panel de transparencia, valores nuevos de `ServicioExterno` sobre el `IAlmacenCredenciales` existente, contexto de cache con migracion EF revisada, tests con reloj simulado.
**Depende de:** Fase 0

### Fase 2: Consulta de indicativos
**Objetivo:** Datos del corresponsal al anotar un contacto.
**Entregable:** `ClienteQrz`, `ClienteHamQth`, cadena con caida al prefijo, cache con caducidad y modo estricto, borrado de cache al borrar credenciales, autocompletado que solo rellena vacios, enriquecimiento masivo opcional con pausa y cancelacion, privacidad de datos de terceros, tests con respuestas simuladas.
**Depende de:** Fase 1

### Fase 3: Calendario de concursos
**Objetivo:** Saber que concursos vienen.
**Entregable:** cliente de calendario con fuente alternativa y ultima copia, filtros, favoritos, recordatorios, exportacion a calendario, enlace con `TipoContest` y el modo concurso.
**Depende de:** Fase 1

### Fase 4: Spots POTA y SOTA unificados
**Objetivo:** Una sola lista de spots.
**Entregable:** `ClientePotaSpots`, `ClienteSotaSpots`, `ServicioSpotsUnificados` con deduplicacion, origen visible, necesidades (entidad, parque, cumbre, isla), rumbo y distancia, sintonia del radio, exportacion a CSV, ultima copia sin conexion.
**Depende de:** Fase 1

### Fase 5: Premios adicionales
**Objetivo:** Progreso real de IOTA, WPX, DX Marathon y cazador de parques y cumbres.
**Entregable:** `ReferenciasPremioQso` con migracion EF revisada (aplicable en SQLite; Postgres diferido), ADIF con campos nuevos, `CatalogoIota`, `ExtractorPrefijoWpx`, motor declarativo y definiciones, 30 o mas casos de prueba por premio, integracion con las confirmaciones del PRP de confirmaciones, aviso "reglas no verificadas".
**Depende de:** Fase 2 y del PRP de confirmaciones

### Fase 6: Alertas y push
**Objetivo:** Que las alertas lleguen donde esta el usuario.
**Entregable:** nuevos tipos de regla, canales, horario de silencio, limite por hora, resumen, implementacion real de `IProveedorPush` con Google y Apple (entrega por la web) y canal webhook (salida directa del Servicio), contenido minimo; reutiliza el registro de dispositivos y `dispositivos_movil` del PRP de movil, sin tabla nueva.
**Depende de:** Fases 3, 4 y 5

### Fase 7: Interfaces
**Objetivo:** Que el usuario lo vea y lo use.
**Entregable:** paneles en el Servicio y el Escritorio, vistas para el Movil, panel de estado, textos de ayuda, estados vacios, carga y error (Art. 12), i18n espanol e ingles (Art. 1), temas (Regla 2).
**Depende de:** Fase 6

### Fase 8: Paquete sin conexion, seguridad y cierre
**Objetivo:** Uso en campo y cierre.
**Entregable:** paquete sin conexion, `/project:seguridad` ejecutado, los dos ADR de este PRP (numeros libres), `docs/specs/servicios-en-linea.md`, `ARQUITECTURA.md`, CHANGELOG.md, ESTRUCTURA.md, `SCHEMA.md`, `DEUDA.md`, anotacion de lo diferido en `PENDIENTES.md`.
**Depende de:** Fase 7

---

## Pre-Mortem

1. **Riesgo tecnico:** un servicio cambia su formato, retira su API o la hace de pago, o se filtra una contrasena a los registros por la direccion de la peticion.
2. **Riesgo funcional:** el usuario se fia de reglas de premio mal transcritas o de datos de un corresponsal desactualizados, y se rechaza un diploma o se anota mal un contacto.
3. **Riesgo operativo:** se incumplen los terminos de un servicio (cuota, extraccion masiva, redistribucion) y se bloquea la cuenta del usuario, o el push inunda de alertas y se desactiva, o el servidor compartido se satura.

**Mitigaciones:**
- Riesgo 1: cada cliente detras de una interfaz y probado con respuestas simuladas; fallo controlado "formato no reconocido" sin insistir; cadena con caida a datos de prefijo; registro HTTP sin URL con credenciales y test que falla si aparece una; credenciales cifradas y borradas con su cache.
- Riesgo 2: reglas como datos versionados con bandera "no verificada" y enlace a las reglas oficiales; autocompletado que nunca sobrescribe y con aceptacion; fecha y fuente visibles en cada dato; 30 o mas casos de prueba por premio.
- Riesgo 3: ritmo y tope diario por fuente, modo estricto sin cache, enriquecimiento masivo desactivado por defecto con aviso de terminos, atribucion visible, panel de transparencia; limite por hora, horario de silencio y resumen en alertas; push con tasa limitada por usuario en la web y sin sondeos desde la web hacia terceros.

---

## Ampliaciones propuestas (3 rondas)

### Ronda 1 — Lo que falta
- Exportacion del calendario de concursos a un fichero de calendario universal.
- Exportacion de spots filtrados a CSV.
- Rumbo y distancia de cada spot desde la cuadricula propia (sin mover el rotor).
- Colores y texto por necesidad en cada spot: entidad nueva, banda nueva, parque nuevo, cumbre nueva, isla nueva.
- Filtros de spots y de alertas guardados con nombre.
- Historial de consultas y fecha de la ultima actualizacion visible en cada dato.

### Ronda 2 — Lo que se escapa a otros
- Calendario de expediciones DX (fuente publica a verificar) con alertas de salida al aire.
- Publicar spots propios de activador en POTA y SOTA (requiere cuenta y verificar terminos).
- Alertas accesibles: voz sintetizada y vibracion en el movil, ademas de sonido.
- Nombres y descripciones de concursos en el idioma del usuario.
- Subida de registros de concurso en formato Cabrillo a los organizadores y subida del logbook a QRZ.
- Webhook generico como canal de alerta (servidores de notificaciones autoalojados, mensajeria, domotica).

### Ronda 3 — Lo que nadie ha pensado
- Panel de transparencia: que datos salen del equipo, a que servicio y cuantos, con interruptor de modo sin conexion total.
- Paquete sin conexion para salidas de campo (parques y cumbres sin cobertura).
- Cache en modo estricto y borrado al quitar credenciales, para respetar terminos incluso sin haberlos verificado.
- Contenido minimo en las alertas push, porque el mensaje pasa por terceros.
- Reglas de premio como datos con bandera "no verificada" y enlace a la fuente oficial.
- Aviso de reloj desfasado, porque afecta a horas de concursos y caducidades de sesion.
- Reduccion de consultas en conexiones medidas (movil con datos limitados).

**Se incorporan al alcance** (con escenario en el Delta y fase): exportacion de calendario (Fase 3), exportacion de spots a CSV (Fase 4), rumbo y distancia (Fase 4), necesidades por spot (Fase 4), filtros guardados (Fase 7), historial y fecha de actualizacion (Fases 2 y 7), webhook como canal (Fase 6), panel de transparencia y modo sin conexion (Fase 1), paquete sin conexion (Fase 8), cache estricta y borrado con credenciales (Fase 2), contenido minimo de push (Fase 6), reglas de premio como datos (Fase 5), aviso de reloj desfasado (Fase 1, con escenario en "Degradacion elegante y estado de servicios").

**Pasan a PRP futuro** (anotar en `docs/prp/ROADMAP.md`): calendario de expediciones DX, publicar spots de activador, voz y vibracion en alertas (con el PRP de accesibilidad), nombres de concursos traducidos, subida de Cabrillo y de logbook a QRZ (futuro PRP de confirmaciones fase 2, anotar en el ROADMAP), reduccion de consultas en conexiones medidas (con el PRP de movil), cache publica compartida en la web.

---

## Verificacion de Implementacion

- **Calidad de codigo:** compila sin errores ni warnings nuevos; sin `var`; null safety; metodos publicos con `/// <summary>`.
- **Funcionalidad:** cumple todos los Criterios de Exito de la Parte A; flujo principal y casos limite cubiertos.
- **Testing:** tests unitarios e integracion por categorias; todos pasan (`dotnet test`); el test flaky conocido `SfiAlto_BandaAlta_ProbabilidadAlta` no cuenta como regresion. Incluye reloj simulado para ritmo y topes, respuestas simuladas de cada servicio, 30 casos por premio y test de ausencia de credenciales en registros.
- **Convergencia:** el bucle (Paso 4.5) cerro con 0 escenarios del delta sin cubrir y 0 tests rojos.
- **Spec y arquitectura vivas:** `docs/specs/servicios-en-linea.md` y `ARQUITECTURA.md` sincronizados en el Paso 5; `lint_specs.py` sin errores.
- **Integracion:** servicios registrados en DI de Servicio, Escritorio y Web; migraciones preparadas y revisadas (SQLite aplicadas; Postgres diferida en `PENDIENTES.md`); `SCHEMA.md` actualizado.
- **Seguridad:** `/project:seguridad` ejecutado; 0 credenciales o tokens en registros y ficheros legibles; antiforgery y `[Authorize]` en endpoints nuevos de la web (Art. 6).
- **Documentacion:** CHANGELOG.md, ESTRUCTURA.md, los dos ADR de este PRP, `DEUDA.md`.
- **Pendientes del usuario anotados:** cuentas de QRZ y HamQTH, credenciales de push de Google y Apple, verificacion de terminos y reglas de premios.
- **Consistencia de nombrado** entre capas (Art. 23) e i18n aplicado (Art. 1); temas de la Regla 2 aplicados.

---

## Aprendizajes

> Se llena DURANTE la implementacion. No borrar.

### Gotchas
- IOTA existe como valor de `TipoDiploma` pero no tiene calculo ni datos; la importacion ADIF no lee ese campo.
- Ya existe un record `ConfirmacionQso` en `Dominio/Dxcc`; el PRP de confirmaciones lo evita llamando `RegistroConfirmacion` a su entidad persistente.
- El registro HTTP por defecto incluye la URL completa: los servicios que piden credenciales en la URL las filtrarian.

### Anti-Patrones Descubiertos
- Cliente HTTP de terceros sin limite de ritmo ni tope diario.
- Datos de corresponsales guardados sin necesidad (direcciones y correos).

### Soluciones Utiles
- `ClienteDatosSolares` ya muestra el patron de cliente tipado con cache y TTL.
- `CatalogoDxcc.ObtenerPorIndicativo` sirve de ultimo recurso sin conexion.

### Aprendizajes de la construccion (2026-11-26)
- Anadir valores a `ServicioExterno` obliga a poner `Conf_Servicio_*` en `RecursoCompartido` (es y en) y en `ClavesConfirmaciones`: una prueba existente recorre el enum.
- Un cliente con nombre `Cliente*`, `Servidor*`, `Emisor*` o `Receptor*` debe entrar en `InventarioSalidasMundoReal` (prueba automatica de la demo).
- `BandaRadio.ObtenerNombre()` devuelve "20 metros": los filtros y las reglas usan `NombresBanda.Corto` ("20m").
- El reloj simulado no basta si el limitador espera: las pruebas que encadenan consultas a la misma fuente avanzan el reloj o usan intervalo cero.
- Sin conversor global de enumeraciones a texto en el Servicio, el controlador proyecta las enumeraciones a `string` para el JavaScript.
- Tipo ambiguo: `ConfirmacionQso` existe en `Dominio.Dxcc` y en `Dominio.Interfaces`; el controlador fija un alias.
- Decision: cache y referencias en JSON en vez de EF (migraciones compartidas con otros PRP en paralelo); las interfaces permiten cambiarlo (`DEUDA.md`).
- Seguridad (Art. 6), revision manual (no se ejecuto el comando `/project:seguridad`): credenciales solo en `IAlmacenCredenciales`, clientes sin registradores de peticiones, mensajes saneados, direcciones fijas, XML sin DTD ni resolutor externo (probado), CSV protegido frente a formulas, enlaces de terceros solo https y `textContent` en la pantalla, API local con cabecera de panel en todo lo que cambia estado (probado por reflexion). Pendiente: ejecutar el skill de seguridad completo.
