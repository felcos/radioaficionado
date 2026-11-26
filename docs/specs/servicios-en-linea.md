# Especificacion: Servicios en linea (indicativos, concursos, spots POTA y SOTA, premios adicionales y alertas)

> **Spec viva (PRP `prp-servicios-en-linea`).** Describe el comportamiento CONSTRUIDO. La linea base del DX cluster, las alertas, los premios y las activaciones sigue en `docs/specs/dx-cluster.md`, `docs/specs/alertas.md`, `docs/specs/dxcc-diplomas.md` y `docs/specs/activaciones.md`: este PRP no cambia su comportamiento (tests de caracterizacion existentes siguen verdes). Lo que NO se ha construido esta en la seccion "Fuera de esta construccion".

**Area:** Servicios en linea
**Ultima actualizacion:** 2026-11-26 (PRP: servicios-en-linea, fases 0 a 5, 6 sin proveedores reales, 7 en el Servicio y 8 sin comprobacion humana)

---

## Requisito: Consulta de indicativos con cadena de servicios

El sistema DEBE consultar los datos de un indicativo en los servicios activados por orden de preferencia (QRZ y luego HamQTH), pasar al siguiente si uno falla y, como ultimo recurso, mostrar los datos que se deducen del prefijo marcados como aproximados.

### Escenario: Primer servicio correcto
- **CUANDO** el primer servicio responde
- **ENTONCES** se muestran sus datos y la fuente

### Escenario: Servicio caido o lento
- **CUANDO** el primer servicio falla o no responde en 5 s
- **ENTONCES** se consulta el siguiente y se indica la fuente usada

### Escenario: Ningun servicio disponible
- **CUANDO** ningun servicio esta activado, esta en modo sin conexion o responde
- **ENTONCES** se muestran entidad, continente y zonas del prefijo, marcados como aproximados, con el motivo

### Escenario: Indicativo con sufijo
- **CUANDO** el indicativo lleva sufijo de portatil, movil o prefijo de visita
- **ENTONCES** se consulta el indicativo base y se avisa de que los datos pueden no coincidir con la ubicacion actual

### Escenario: Indicativo invalido
- **CUANDO** el texto no es un indicativo
- **ENTONCES** la API responde 400 y no se hace ninguna peticion externa

---

## Requisito: Cache con caducidad y modo estricto

El sistema DEBE guardar las respuestas con caducidad (7 dias para datos y 1 dia para "no encontrado") y DEBE ofrecer un modo estricto que no guarda nada.

### Escenario: Consulta repetida
- **CUANDO** se repite una consulta dentro de su caducidad
- **ENTONCES** se responde desde cache sin peticion externa

### Escenario: Modo estricto
- **CUANDO** el modo estricto esta activo
- **ENTONCES** no se guarda ninguna respuesta de indicativos

### Escenario: Borrar credenciales
- **CUANDO** el usuario borra las credenciales de un servicio
- **ENTONCES** se borran los datos en cache procedentes de ese servicio y se cierra su sesion

### Escenario: Vaciar cache
- **CUANDO** el usuario pulsa "Vaciar cache"
- **ENTONCES** se eliminan todos los datos cacheados de indicativos

---

## Requisito: Limites de uso y respeto de terminos

El sistema DEBE limitar el ritmo (1 peticion por segundo) y el volumen diario de cada fuente, respetar sus avisos de limite, mostrar la fuente de los datos y reducir su uso ante errores repetidos.

### Escenario: Ritmo superado
- **CUANDO** se supera el ritmo permitido a una fuente
- **ENTONCES** la peticion espera o se rechaza localmente sin salir al servicio

### Escenario: Aviso de limite del servicio
- **CUANDO** el servicio responde con aviso de limite o saturacion
- **ENTONCES** ninguna peticion sale antes del tiempo indicado

### Escenario: Tope diario
- **CUANDO** se alcanza el tope diario
- **ENTONCES** se usa solo cache y datos de prefijo y se avisa de la hora de reinicio (UTC)

### Escenario: Fallos repetidos
- **CUANDO** una fuente falla 5 veces seguidas
- **ENTONCES** se pausa, se avisa y se reintenta con espera creciente (1 minuto, 2, 4... hasta 1 hora)

### Escenario: Formato no reconocido
- **CUANDO** la respuesta no tiene el formato esperado
- **ENTONCES** la fuente se marca "formato no reconocido" y no se reintenta hasta una prueba manual o un nuevo arranque

### Escenario: Credenciales rechazadas
- **CUANDO** el servicio rechaza las credenciales
- **ENTONCES** no se reintenta en bucle hasta que el usuario guarda credenciales nuevas o pulsa Probar

---

## Requisito: Cero peticiones sin activar

El sistema NO DEBE hacer ninguna peticion externa de este bloque a una fuente que el usuario no haya activado, ni en modo sin conexion, ni en modo demo.

### Escenario: Todo desactivado
- **CUANDO** el usuario no ha activado ninguna fuente
- **ENTONCES** la aplicacion no hace ninguna peticion externa de este bloque

### Escenario: Modo sin conexion
- **CUANDO** el modo sin conexion esta activo
- **ENTONCES** solo se sirven datos de cache y copias locales

---

## Requisito: Credenciales de servicios protegidas

El sistema DEBE guardar las credenciales cifradas en el equipo del usuario, no enviarlas a ningun servidor propio ni a otro servicio, y no escribirlas en registros, direcciones registradas ni ficheros legibles.

### Escenario: Guardado
- **CUANDO** el usuario guarda credenciales
- **ENTONCES** se almacenan cifradas, la configuracion JSON no las contiene y ninguna respuesta de la API las devuelve

### Escenario: Registros
- **CUANDO** la aplicacion hace una peticion a un servicio
- **ENTONCES** ningun registro contiene contrasenas, claves de sesion ni direcciones con credenciales

### Escenario: Destino
- **CUANDO** se envia una credencial
- **ENTONCES** solo viaja a la direccion fija de su propio servicio

---

## Requisito: Autocompletado al anotar un contacto

El sistema DEBE ofrecer los datos consultados y DEBE rellenar solo campos vacios, con aceptacion del usuario campo a campo.

### Escenario: Aceptar
- **CUANDO** el usuario acepta los datos
- **ENTONCES** se rellenan solo los campos vacios aceptados

### Escenario: Campo escrito
- **CUANDO** un campo ya tiene valor
- **ENTONCES** no se modifica y se muestra la diferencia

### Escenario: Rechazar
- **CUANDO** el usuario rechaza los datos
- **ENTONCES** el contacto queda sin cambios

---

## Requisito: Enriquecimiento masivo opcional

El sistema DEBE permitir enriquecer el logbook en segundo plano, desactivado por defecto, respetando ritmo y tope diario y con pausa y cancelacion.

### Escenario: Aviso de terminos
- **CUANDO** el usuario inicia el enriquecimiento sin aceptar el aviso
- **ENTONCES** no arranca y la API responde 400

### Escenario: Proceso en curso
- **CUANDO** ya hay un proceso en curso
- **ENTONCES** la API responde 409

### Escenario: Tope diario
- **CUANDO** se alcanza el tope durante el proceso
- **ENTONCES** se pausa por tope y continua al dia siguiente solo si el usuario lo ha permitido

### Escenario: Cancelar
- **CUANDO** el usuario cancela
- **ENTONCES** los contactos ya enriquecidos conservan sus datos y el resto queda intacto

---

## Requisito: Privacidad de datos de terceros

El sistema DEBE guardar de los corresponsales solo lo necesario y NO DEBE guardar direccion postal ni correo salvo activacion expresa.

### Escenario: Descarte por defecto
- **CUANDO** el servicio devuelve direccion y correo
- **ENTONCES** se descartan salvo que el usuario haya activado guardarlos

### Escenario: Borrado de un corresponsal
- **CUANDO** el usuario pide eliminar los datos de un corresponsal
- **ENTONCES** se borran de la cache y de las referencias obtenidas por consulta

### Escenario: Historial
- **CUANDO** el usuario abre el historial
- **ENTONCES** ve las ultimas 100 consultas con indicativo, fuente y fecha y puede borrarlo

---

## Requisito: Calendario de concursos

El sistema DEBE mostrar el calendario con inicio y fin en UTC y en hora local, filtros, favoritos, recordatorios y exportacion.

### Escenario: Lista
- **CUANDO** el usuario abre el calendario
- **ENTONCES** ve los concursos de los proximos 60 dias ordenados por inicio

### Escenario: Filtros
- **CUANDO** el usuario filtra por modo o banda
- **ENTONCES** solo ve los que coinciden

### Escenario: Recordatorio
- **CUANDO** un concurso favorito empieza dentro del plazo (24 h y 1 h por defecto)
- **ENTONCES** se lanza una alerta una sola vez por plazo

### Escenario: Exportar
- **CUANDO** el usuario exporta
- **ENTONCES** obtiene un fichero iCalendar con horas en UTC

### Escenario: Modo concurso
- **CUANDO** el concurso coincide con un tipo soportado
- **ENTONCES** se indica que esta disponible en el modo concurso

### Escenario: Fuente caida
- **CUANDO** la fuente no responde
- **ENTONCES** se muestra la ultima copia con su fecha

---

## Requisito: Spots de POTA y SOTA unificados con el DX cluster

El sistema DEBE mostrar en una sola lista los spots del cluster, de POTA y de SOTA, sin duplicados, con el origen visible, hasta 500 entradas, y marcar lo que al usuario le falta.

### Escenario: Duplicados
- **CUANDO** el mismo indicativo aparece por dos fuentes en menos de 10 minutos y dentro de 1 kHz
- **ENTONCES** se muestra una sola entrada con ambas fuentes

### Escenario: Necesidades
- **CUANDO** la entidad, banda, parque, cumbre, isla o prefijo no estan trabajados
- **ENTONCES** se destacan con simbolo y texto, no solo color

### Escenario: Distancia y rumbo
- **CUANDO** hay cuadricula propia
- **ENTONCES** cada spot muestra distancia y rumbo sin mover ningun rotor

### Escenario: Exportar y guardar filtros
- **CUANDO** el usuario exporta o guarda un filtro con nombre
- **ENTONCES** obtiene un CSV protegido frente a formulas o puede reaplicar el filtro tras reiniciar

### Escenario: Sin red
- **CUANDO** la fuente no responde
- **ENTONCES** se muestra la ultima copia con su hora

---

## Requisito: Referencias de premio por contacto

El sistema DEBE permitir asociar a cada contacto una referencia de isla, zona CQ, parque y cumbre, por importacion, por consulta o a mano, con una por tipo y contacto.

### Escenario: Importar y exportar
- **CUANDO** se importa o exporta un ADIF con IOTA, CQZ, POTA_REF o SOTA_REF
- **ENTONCES** las referencias se guardan en el contacto y salen en el fichero

### Escenario: Manual
- **CUANDO** el usuario edita una referencia
- **ENTONCES** queda marcada como manual y no se sobrescribe por consultas ni importaciones

### Escenario: Formato
- **CUANDO** una referencia no cumple el formato
- **ENTONCES** se rechaza con el motivo

---

## Requisito: Premios adicionales con reglas como datos

El sistema DEBE calcular IOTA, CQ WPX, CQ DX Marathon y cazador de parques y cumbres desde definiciones versionadas, distinguiendo trabajado de confirmado.

### Escenario: Detalle
- **CUANDO** el usuario abre un premio
- **ENTONCES** ve trabajados, confirmados, faltantes (si hay catalogo), umbrales y desglose por banda y modo

### Escenario: No verificada
- **CUANDO** la definicion no esta verificada
- **ENTONCES** la pantalla lo indica con texto y simbolo junto al enlace a las reglas oficiales

### Escenario: Solo enviado
- **CUANDO** un contacto solo esta enviado
- **ENTONCES** no cuenta como confirmado

### Escenario: Ano natural
- **CUANDO** el premio es anual
- **ENTONCES** solo cuentan los contactos del ano elegido

### Escenario: Reglas nuevas
- **CUANDO** se sustituye el fichero de definiciones
- **ENTONCES** el calculo usa las reglas nuevas sin cambiar el programa

---

## Requisito: Prefijos de CQ WPX

El sistema DEBE extraer el prefijo segun el premio, incluidos sufijos y prefijos de visita, y contar prefijos distintos.

### Escenario: Indicativo base
- **CUANDO** el indicativo es un indicativo base
- **ENTONCES** se obtiene letras y primer digito (por ejemplo EA4XYZ da EA4)

### Escenario: Visita o sufijo numerico
- **CUANDO** lleva prefijo de visita o sufijo numerico
- **ENTONCES** se aplica la regla (W1AW/4 da W4, EA/W1AW da EA0)

### Escenario: Movil maritimo
- **CUANDO** el indicativo es movil maritimo o aeronautico
- **ENTONCES** no cuenta

---

## Requisito: Alertas ampliadas

El sistema DEBE permitir reglas por entidad nueva, banda, modo, indicativo, parque, cumbre, isla, prefijo y concurso proximo, con canales, horario de silencio y limite por hora, sin perder las reglas actuales.

### Escenario: Regla cumplida
- **CUANDO** llega un spot que cumple una regla
- **ENTONCES** se notifica por los canales de esa regla, una vez cada 30 minutos por spot

### Escenario: Silencio
- **CUANDO** rige el horario de silencio
- **ENTONCES** no se envian sonido, push ni webhook y se acumulan en un resumen

### Escenario: Limite por hora
- **CUANDO** se supera el limite por hora (10 por defecto)
- **ENTONCES** las siguientes se agrupan en un resumen

### Escenario: Reglas antiguas
- **CUANDO** el usuario actualiza el programa
- **ENTONCES** las reglas del DX cluster siguen funcionando igual en `ServicioAlertas`

---

## Requisito: Alertas al movil y webhook

El sistema DEBE entregar alertas al movil (por la Web) y por webhook, con contenido minimo configurable.

### Escenario: Contenido minimo
- **CUANDO** el modo de contenido minimo esta activo
- **ENTONCES** la alerta no incluye indicativos ni frecuencias

### Escenario: Sin dispositivos
- **CUANDO** no hay dispositivo registrado o la estacion no esta conectada a la Web
- **ENTONCES** la regla se entrega por los demas canales sin error

### Escenario: Limite por usuario
- **CUANDO** un usuario supera el limite de envios por hora en la Web
- **ENTONCES** se deja de enviar hasta que pase la hora

---

## Requisito: Degradacion elegante, estado y transparencia

El sistema DEBE seguir funcionando sin conexion y mostrar por servicio el estado, el uso del dia, el ultimo exito y error sin datos sensibles y las categorias de datos que salen del equipo.

### Escenario: Servicio caido
- **CUANDO** un servicio esta caido
- **ENTONCES** la pantalla indica la ultima copia y que hacer

### Escenario: Reloj desfasado
- **CUANDO** la hora del equipo difiere mas de 2 minutos de la cabecera de respuesta de un servicio
- **ENTONCES** el panel de estado avisa y recomienda sincronizarla

---

## Requisito: Paquete sin conexion

El sistema DEBE permitir preparar un paquete con calendario, indicativos recientes, parques y cumbres, sin hacer peticiones externas al prepararlo.

### Escenario: Preparar
- **CUANDO** el usuario prepara el paquete
- **ENTONCES** los datos quedan disponibles sin red con su fecha y caducan a los 7 dias

---

## Fuera de esta construccion (ver `DEUDA.md` y `PENDIENTES.md`)

- Envio real a Google y Apple (solo proveedor simulado y abstracciones), paneles de Escritorio y vistas de Mobile, tuneles de alertas Servicio a Web (el emisor por defecto no esta conectado), migracion EF de `ReferenciasPremioQso` y de la cache (hoy ficheros JSON), listas completas de parques y cumbres en el paquete, y la verificacion contra las fuentes oficiales.
