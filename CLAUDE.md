# CLAUDE.md — RadioAficionado

> Reglas propias de este proyecto. Se suman a `C:\Users\felipe.costales\.claude\CLAUDE.md` y a `CONSTITUCION.md`. Si chocan con las del usuario global, **estas mandan para este proyecto**, salvo lo indicado en "Limites".

---

## REGLA 1 — Ambicion total (prioridad maxima)

Al **disenar, analizar, proponer, planificar y construir**, la meta es un producto **grande, completo y pulido**. "Suficiente" no existe.

- **Siempre mas.** En cada diseno, analisis o propuesta, incluir mas opciones, mas funciones, mas ajustes, mas modos y mas casos de uso de los que se pidieron. Si hay un minimo y un maximo razonable, se elige el maximo.
- **Todo configurable.** Lo que se pueda ofrecer como opcion (ajuste, preset, tema, atajo, modo) se ofrece, con un valor por defecto sensato.
- **Se acepta lo recomendado enseguida.** Ante varias opciones, elegir la recomendada y seguir sin esperar respuesta. Dejar constancia de la decision en el PRP o en el resumen, no preguntar. Esto aplica tambien a las dos aprobaciones del PRP (QUE y COMO): se considera adoptada la opcion recomendada y se continua con `/project:analizar` y `/project:bucle`.
- **Trabajo autonomo y continuo.** Encadenar PRP, analisis, bucle, tests y cierre de cada fase sin parar entre fases. Parar solo ante lo indicado en "Limites".
- **Cada ampliacion con calidad.** Mas funcionalidad no significa menos rigor: cada cosa nueva lleva tests, i18n, documentacion y deuda registrada si queda algo fuera.
- **Lo que no cabe, se apunta.** Si algo ambicioso no cabe en el alcance actual, va a `DEUDA.md` o a `docs/prp/ROADMAP.md` como futuro PRP; nunca se descarta en silencio.

## REGLA 2 — Temas y diseno de interfaz

Toda interfaz (Escritorio Avalonia, Servicio web local, Web publica, Movil) ofrece **varios temas**, seleccionables por el usuario, persistentes por usuario y con cambio en caliente:

| Tema | Notas |
|---|---|
| **Azul claro** | **Por defecto.** |
| **Oscuro** | Oscuro neutro. |
| **Suaves para los ojos** | Al menos dos: oscuro atenuado y claro calido de bajo brillo. Sin blancos puros ni negros puros; saturacion contenida. |
| **Alto contraste** | Variantes clara y oscura. Contraste AAA (7:1 en texto normal). |
| **Daltonismo** | Variante sin depender del color rojo/verde (recomendado). |

- **Tokens semanticos** (fondo, texto, borde, acento, estados, datos/graficos), nunca colores sueltos en vistas. Un tema = un conjunto de valores de tokens.
- Respetar `prefers-color-scheme`, `prefers-contrast`, `prefers-reduced-motion` y `forced-colors` en web; el equivalente en Avalonia y movil.
- Contraste minimo **WCAG AA** en todos los temas; **AAA** en alto contraste. Estado nunca solo por color (icono o texto tambien).
- Waterfall, graficos y mapas tambien siguen el tema (paletas de datos por tema).
- Assets locales, sin CDN (Art. 4). Textos de ayuda y estados vacios/carga/error en cada pantalla (Art. 12).
- Referencias de estudio: [Primer](https://github.com/primer/primitives) (MIT: temas claro, oscuro, atenuado, alto contraste y daltonismo, con tokens) y [OpenWebRX+](https://github.com/luarvique/openwebrx) (AGPL-3.0: **solo inspiracion, no copiar codigo**). SDR++ y SDR# traen oscuro y claro pero no alto contraste.

## REGLA 3 — Orden de trabajo

El orden de los PRP esta en `docs/prp/ROADMAP.md`; el plan de todo el proyecto, en `docs/prp/prp-maestro-plataforma.md`. Cada fase del bucle termina con tests verdes, `DEUDA.md` al dia y `CHANGELOG.md` actualizado.

## REGLA 4 — No frenar: asumir y anotar en PENDIENTES.md

Nada se detiene por esperar una comprobacion humana.

- Si algo necesita que el usuario lo compruebe o lo decida (prueba con hardware real, certificado, cuenta externa, aspecto visual, preferencia, aprobacion), **se asume que esta bien**, se sigue adelante y se anota en `PENDIENTES.md` con: que se asumio, donde, como comprobarlo y que hacer si no es cierto.
- El usuario revisa `PENDIENTES.md` **al final** y confirma o corrige. Lo corregido se reabre como tarea.
- Un `CRITICAL` de `/project:analizar` no frena: se corrige el PRP y se vuelve a analizar (hasta 3 iteraciones). Si tras 3 sigue, se anota en `PENDIENTES.md` y se continua con el resto.
- Si un test existente falla por un cambio propio: se arregla o se revierte desde la copia de seguridad de la fase; no se avanza con tests rojos.
- Antes de cada PRP se hace una copia de seguridad de `src/`, `tests/` y `docs/` (sin `bin/` ni `obj/`) en `.snapshots/` (ignorada por git), porque no habra commits intermedios.
- **Sin `git commit`, `git push`, PR ni despliegue hasta el final.** El usuario los ordena despues de revisar `PENDIENTES.md`.

## REGLA 5 — Ampliacion triple (proponer lo que se escapa, tres veces)

En **cada** diseno, analisis, PRP o fase se hacen **tres rondas de ampliacion** antes de darlo por cerrado, y se escribe el resultado en una seccion `## Ampliaciones propuestas (3 rondas)` del PRP:

1. **Ronda 1 — Lo que falta:** que mas debe tener esto para estar completo (opciones, ajustes, modos, importar/exportar, atajos, diagnostico).
2. **Ronda 2 — Lo que se escapa a otros:** que hacen otros programas o usuarios que aqui nadie ha pedido (accesibilidad, movil, otros idiomas, servicios en linea, formatos, flujos de concurso, emergencias).
3. **Ronda 3 — Lo que nadie ha pensado:** que cambiaria el producto (modo demo sin hardware, grabar y reproducir, roles y cuotas, actualizacion segura, avisos legales por pais, telemetria opcional, rendimiento, seguridad, uso sin conexion).

Cada ronda debe aportar **ideas nuevas**, no repetir la anterior. Las ideas recomendadas **se incorporan al alcance** (con su escenario CUANDO/ENTONCES y su fase) y las que no caben van a `docs/prp/ROADMAP.md` como PRP nuevo. Nunca se descartan en silencio.

---

## Limites (siguen valiendo con la Regla 1)

La ambicion no suspende la Constitucion ni la prudencia con lo irreversible. Con la Regla 4, estas acciones **no se ejecutan hasta el final** y, en lugar de parar, **se anotan en `PENDIENTES.md`** y se sigue con el resto:

- Desplegar a produccion (`ham.felcos.es`) o tocar el servidor; nunca sobreescribir `appsettings.Production.json`.
- `git commit`, `git push`, force push o abrir PR (todo queda para el final, por orden del usuario).
- Borrar codigo, tests, datos o archivos existentes (Art. 5): se deja el codigo viejo y se anota la propuesta de borrado.
- Enviar datos o credenciales a servicios externos que no sean los propios de la funcion (Art. 6).
- Dejar tests rojos: se arregla o se revierte desde la copia de seguridad.

`CONSTITUCION.md` prevalece: tests con cada cambio (Art. 7), seguridad (Art. 6), sin `var` (Art. 2), assets locales (Art. 4), degradacion elegante (Art. 19).
