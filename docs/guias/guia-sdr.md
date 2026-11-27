# Guia del SDR: receptores, panadapter e invitados

> Para operadores que usan un receptor SDR con la aplicacion de escritorio (Servicio local) y quieren compartirlo por la web en modo **solo escucha**. Referencia: `docs/specs/sdr.md`. Probar con hardware real: `sdr-real.md`.

## 1. Fuentes y receptores

- **Fuentes de señal intercambiables**: dispositivos SDR soportados, ficheros IQ grabados y una fuente sintetica de demostracion (no necesita hardware).
- Puedes tener **varios receptores virtuales a la vez** (hasta tres en la configuracion por defecto), cada uno con su frecuencia, modo (AM, FM estrecha y ancha, USB, LSB, CW) y ancho de banda.
- Por receptor: silenciador, reductor de ruido, supresor de impulsos y notch.
- El audio de cada receptor puede ir al altavoz, a un decodificador, a una grabacion o a un invitado sin duplicar calculo.
- Correcciones de frecuencia (ppm) y grabacion y reproduccion de la señal con historial circular.

## 2. Panadapter y waterfall

- El **panadapter** muestra el espectro y el **waterfall** el historial. Clic para sintonizar el receptor, rueda para ajustar el ancho, arrastre para mover.
- Si la frecuencia del receptor se sale de la banda visible, la fuente se **recentra**.
- Los colores siguen el **tema** elegido (hay paletas de datos por tema, tambien para alto contraste y daltonismo).
- Todo el panel trae ayuda y estados de vacio, carga y error.

## 3. Compartir el receptor con invitados

1. En el panel SDR, activa **Compartir** y acepta el aviso legal de la estacion la primera vez.
2. Crea una **invitacion**: rol solo escucha, **bandas permitidas**, caducidad y numero de usos.
3. Envia el enlace al invitado (`/Sdr/Invitado?propietario=...&token=...`). Debe tener una cuenta de la web con sesion iniciada.
4. Puedes ver quien esta conectado, **expulsarlo** o **revocar** la invitacion; el corte es inmediato y la revocacion sobrevive a un reinicio.

Garantias:

- No se abre ningun puerto de entrada en tu casa: el invitado llega a traves de la web (relay).
- El invitado ve el espectro **filtrado a sus bandas** (el resto, a -120 dB) y tiene un **receptor virtual propio** limitado a ellas.
- Hasta 3 oyentes por defecto (menos si tu subida no da para 64 kbit/s por oyente).
- Un invitado **no puede** cambiar la fuente, la ganancia, grabar ni cerrar: cualquier orden fuera de la lista cerrada se rechaza con 403 y se audita.
- Si se desconecta la fuente o activas el modo demo, los invitados ven "Estacion no disponible".

## 4. Pagina de invitado (solo escucha)

El invitado abre el enlace, pulsa **Unirse** y ve:

- panadapter y waterfall de **solo escucha**, filtrados a sus bandas;
- audio con un colchon de 120 ms;
- controles de **su** receptor virtual: frecuencia, modo y ancho, dentro de sus bandas (si se pasa, se recorta al borde con un aviso).

El token se guarda solo en la sesion del navegador y se **retira de la direccion** tras unirse (tambien se acepta `#token=`). No lo compartas ni lo pegues en foros.

## 5. Buenas practicas

- Invitaciones **cortas** (horas) y de **pocos usos**; revoca al terminar.
- Limita las bandas a lo que quieres mostrar.
- Comprueba la normativa de tu pais sobre retransmitir señales que recibes: tu eres responsable.
- Para ver el consumo y las perdidas de muestras, revisa el panel durante una sesion larga.

## 6. Problemas frecuentes

| Sintoma | Que hacer |
|---|---|
| El invitado ve "Estacion no disponible" | Fuente desconectada o modo demo activo. |
| El invitado no oye audio | Navegador sin permiso de audio; pulsar en la pagina para activarlo. |
| 410 al unirse | Invitacion caducada, agotada o revocada. |
| 404 al unirse | Codigo incorrecto. |
| Waterfall entrecortado | Poca subida o demasiados receptores; reduce receptores u oyentes. |
