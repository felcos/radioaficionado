# Guia de emergencias (EmComm)

> Flujo completo del modulo de comunicaciones de emergencia de la aplicacion de escritorio (Servicio local) y de la app movil. Referencia tecnica: `docs/specs/emergencias.md`. Formato pensado para lector de pantalla.

**Aviso.** Esta herramienta **no sustituye** a los servicios oficiales de emergencia ni a los procedimientos de tu organizacion. En una emergencia real con riesgo para la vida llama primero al 112 (o al numero de tu pais).

## 1. Aviso legal

La primera vez que activas el modo emergencia, el modo ejercicio o un canal que transmite, debes **leer y aceptar el aviso legal**. Queda registrada la version aceptada y la fecha. Todo lo que transmite esta **desactivado por defecto**. Tu eres responsable de transmitir solo dentro de tu licencia y de la normativa de tu pais.

## 2. Formularios

- Hay **9 formularios de fabrica** (por ejemplo ICS-213) en español e ingles. Los de fabrica **no se pueden borrar ni sustituir**; se adaptan como **copia propia** (por ejemplo `ICS-213-P`).
- Puedes cargar formularios propios definidos por datos (JSON); se rechazan los invalidos (propiedades desconocidas, ids duplicados, mas de 200 campos o 256 KB) y una etiqueta con HTML se trata siempre como texto.
- Cada mensaje recibe un **numero correlativo** por incidente y sentido.
- Mientras escribes, un **borrador se guarda solo** (cada 5 s por defecto, de 1 a 60) y al ocultar la pagina. Si la aplicacion se cierra de golpe, al reabrir se recupera todo.
- Un mensaje con campos obligatorios vacios se guarda como borrador pero **no puede marcarse listo para enviar**.

## 3. Cola y reenvio

1. El mensaje listo queda **pendiente**; nunca se pierde.
2. La cola revisa cada 5 s si hay un **canal automatico** disponible. Al enviarlo pasa a **enviando** y solo a **entregado** cuando el canal lo confirma.
3. Si un canal falla, el mensaje sigue pendiente y se reintenta con espera creciente. Tras 5 fallos seguidos el canal se **pausa** hasta que lo reanudes; tras 10 fallos del mensaje pasa a **fallido** y puedes reintentarlo.
4. Puedes **cancelar** un mensaje pendiente.
5. Tras un cierre brusco, los "enviando" sin confirmacion vuelven a pendiente.

## 4. Canales de salida

| Canal | Como funciona |
|---|---|
| **Manual** (fichero, hoja impresa o texto) | Se prepara la salida; el mensaje sigue pendiente hasta que **tu confirmas** la entrega. |
| **Lectura por voz** | Texto para dictar con alfabeto fonetico, recuento de palabras y hora UTC. |
| **Winlink** | Deja el mensaje en la cola del buzon de Winlink con su identificador y refleja su estado; la entrada del buzon se revisa para recibir mensajes de emergencias. |
| **APRS** | Resumen de hasta 67 caracteres; exige TNC conectado, packet activado y aviso legal aceptado. |
| **Movil / web** | La app movil envia al buzon de la web, que lo entrega a la estacion de casa. |

Un canal no disponible aparece con su causa y la accion recomendada y no bloquea a los demas. Un mensaje con un identificador ya guardado **no se duplica**, llegue por el canal que llegue.

## 5. Modo emergencia

Al activarlo (tras el aviso legal): se aplica el tema de **alto contraste**, se oculta la navegacion y se **suspenden** servicios no esenciales (cliente de DX cluster, relay con la web, automatizacion de confirmaciones en linea). La cola, el autoguardado y los canales siguen funcionando. Puedes mantener la pantalla encendida.

## 6. Modo ejercicio

- Todo mensaje y sesion lleva la marca **EJERCICIO** en pantalla, texto, exportaciones e impresion.
- Un mensaje de ejercicio **no sale por un canal real** hasta que confirmas de forma expresa ese mensaje y ese canal.
- **Purgar el ejercicio** borra solo los datos de ejercicio.
- Hay una sesion real y otra de ejercicio abiertas como maximo a la vez.

## 7. Registro de red, exportacion e importacion

- Abre una **sesion de red** para registrar estaciones y mensajes del incidente.
- Exportar muestra primero una advertencia: el fichero lleva datos personales y **no va cifrado**. Las celdas CSV que empiezan por `=`, `+`, `-` o `@` se neutralizan.
- Importar un paquete valido anade datos sin duplicar; los pendientes en origen entran como **borrador** (importar nunca dispara un envio). Se rechaza lo danado o de mas de 5 MB sin alterar nada.
- Opcion de **cifrado** de los mensajes en el disco local; si no se puede descifrar uno se marca ilegible y no se envia ni se sobreescribe.
- Un incidente cerrado hace mas de 90 dias (configurable) avisa para exportar y purgar; **nada se borra solo**.

## 8. Dispositivos con PIN (acceso desde otros equipos de la red)

Por defecto las rutas de emergencias solo las acepta el propio equipo. Para usar una tableta o un segundo portatil:

1. Activa el **acceso desde la red** y crea un **dispositivo**. La app genera un **PIN de 6 a 12 digitos**, que se muestra **una sola vez**; solo se guarda su huella PBKDF2 (no se puede recuperar).
2. En el otro dispositivo abre la pagina de emergencias e introduce el PIN. Recibes una sesion (cookie HttpOnly, SameSite estricta) hasta que caduque o se revoque.
3. Tras 5 fallos seguidos se bloquea ese origen 5 minutos (respuesta 429).
4. Un dispositivo con PIN solo ve emergencias de **solo lectura**: no puede tocar radio, PTT, configuracion, Winlink ni purgas. **Revoca** el dispositivo desde la app local cuando termine.

## 9. Buzon de emergencias de la web

La web guarda un buzon **minimo de transito** para los mensajes de la app movil. No controla la radio, no interpreta el mensaje y no es la fuente de verdad: la estacion de casa del propietario recoge los mensajes y los incorpora a su cola. Hay limites (tamano, ritmo y buzon lleno) con respuestas 413, 400 y 429, y si la tabla no existe responde 503 y la app conserva el mensaje. Requiere aplicar la migracion `docs/migraciones/postgres-buzon-emergencias-movil.sql` (ver `DESPLIEGUE.md`).

## 10. Lista de comprobacion antes de una emergencia

1. Aviso legal aceptado y canales probados **en modo ejercicio**.
2. Formularios de tu organizacion cargados como copias propias.
3. PIN y dispositivos creados y probados; PIN guardado fuera del equipo.
4. Radio, TNC y Winlink configurados; baterias y alimentacion de reserva.
5. Telefono con la app movil, sesion iniciada y espacio libre.
6. Exportacion de prueba y copia de seguridad hechas.
