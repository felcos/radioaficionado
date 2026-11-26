# ADR-029 — Accesibilidad: auditor estatico con escaneos, motor de atajos con reglas en el servidor y anuncios limitados

**Fecha:** 2026-11-26
**Estado:** Aceptada (la revision manual con lector de pantalla real y el aspecto visual estan en `PENDIENTES.md`; lo que no se construyo, en `DEUDA.md`)
**PRP:** `prp-plataforma-accesibilidad` (Fase 5 parcial: atajos reasignables y esquemas; Fase 6: accesibilidad transversal)
**Relacionadas:** ADR-013 (i18n con recursos y respaldo), el PRP de temas (tokens y catalogo de comandos), ADR-007 (el Servicio local sigue sin cuenta de usuario)

> Numero: el siguiente libre de `docs/adr` justo antes de crear el fichero (el 028 era el ultimo). El PRP preveia ADR de credenciales, actualizador y extensiones: siguen pendientes porque esas fases no se construyeron en esta pasada.

## Contexto

El PRP exige operar todo con teclado y lector de pantalla, atajos reasignables, anuncios de cambios de estado, perfil de bajo consumo y avisos por voz. La accesibilidad se rompe en silencio: un `<select>` sin etiqueta o un `outline: none` nuevo no falla ninguna prueba funcional. Hacia falta algo repetible que no dependa de una revision manual, y un motor de atajos cuyas reglas (formato, reservas, conflictos) no se escriban dos veces.

## Decision

1. **Auditor estatico puro en `Compartido` (`AuditorAccesibilidad` y `AuditorAccesibilidadAxaml`).** Texto entra, hallazgos salen (regla, gravedad, fichero, linea). Reglas de vistas Razor (AX01 a AX19), de CSS (CSS01 a CSS03) y de AXAML (AXA00 a AXA07). Errores rompen el test; avisos tienen una **linea base que solo puede bajar** (un aviso nuevo se corrige o se justifica subiendo la cifra).
2. **Tres capas de escaneo, como el escaneo de colores fijos:** (a) ficheros `.cshtml`, `.css` y `.axaml` reales; (b) el **HTML renderizado** de varias pantallas con `WebApplicationFactory`, que si ve lo que generan parciales y tag helpers; (c) pruebas de la estructura del diseno comun (salto al contenido, region principal, regiones vivas). Una regresion nueva rompe un test, no espera a una revision.
3. **Contraste por tokens.** El foco, los textos de estado y el texto principal se comprueban sobre cada tema del catalogo (3:1 componentes, 4,5:1 AA y 7:1 AAA en alto contraste). Las vistas no llevan colores: el escaneo de colores fijos ya lo impide.
4. **Las reglas de atajos viven solo en C# (`NormalizadorAtajo`, `GestorAtajos`).** El navegador no las reimplementa: pide `POST /api/accesibilidad/atajos/asignar` y pinta el resultado. Un conflicto (mismo atajo o prefijo de secuencia) devuelve 409 y **no guarda nada** hasta que el usuario confirma la sustitucion. El esquema de fabrica es inmutable; los propios se crean como copia. Atajos reservados del navegador o del sistema se rechazan. Solo el motor de entrada del navegador (`accesibilidad.js`) sabe leer teclas, y construye la misma forma normal que el normalizador.
5. **Persistencia en `accesibilidad.json`** (carpeta de datos, escritura atomica con fichero temporal, lectura tolerante: un fichero corrupto o de una version posterior da los valores por defecto). No se amplian `ConfiguracionGeneral` ni `ConfiguracionCompleta` (los comparten otros PRP en paralelo); si luego conviene, se migra el contenido. Apariencia (tema, tamano de texto, densidad y movimiento) sigue en `ConfiguracionGeneral` por la API de preferencias que ya existia.
6. **Anuncios para lector de pantalla con limitador (`LimitadorAnuncios`).** Intervalo minimo por clave, maximo de 3 anuncios por ventana de 10 s, urgentes siempre y resumen ("N novedades mas") cuando hay hueco. La logica esta en C# (probada con reloj inyectado) y el script copia las mismas constantes (un test comprueba que coinciden). Dos regiones vivas en el diseno comun: educada (`role="status"`) y asertiva (`role="alert"`).
7. **Voz opcional con la sintesis del navegador**, desactivada por defecto, sin servicios en linea, con aviso visual siempre (si la voz no existe o esta apagada, el aviso visual sale igual).
8. **Perfil de bajo consumo** con un solo origen de valores (`PerfilConsumo`): tasa maxima de dibujo, multiplicador de intervalos, sin animaciones ni desenfoques. Se escribe en `<html data-consumo="bajo">` desde el servidor (sin parpadeo).
9. **Estado nunca solo por color.** `DescriptorEstado` (icono y prefijo hablado por estado) y su copia en el script; el boton PTT expone `aria-pressed`; los indicadores de color del Escritorio se marcan decorativos y su texto se anuncia con `LiveSetting`.
10. **Los atajos pasan a `accesibilidad.js`** y `operacion.js` solo conserva los suyos como respaldo si el motor no esta (`window.RaAtajos`). Cambio de comportamiento: **en un campo de texto actuan ahora Escape, las teclas de funcion y las combinaciones con Ctrl, Alt o Meta** (antes se ignoraba todo): parar la transmision con Escape no debe depender de donde este el foco.

## Alternativas descartadas

- **Axe-core u otra biblioteca de auditoria en el navegador:** exige npm o un paquete descargado, un navegador en las pruebas y no ve las vistas de Avalonia.
- **Atajos reimplementados en JavaScript con una lista propia de reservas:** dos copias que se desincronizan; el servidor es la fuente.
- **Anadir los campos al fichero principal de configuracion:** choca con los PRP que lo estan modificando a la vez.
- **Un `aria-live` por componente:** multiplica los anuncios sin limite y los lectores los solapan; una region comun con limitador es predecible.

## Consecuencias

- Una vista o hoja de estilo nueva con un control sin etiqueta, un lienzo sin equivalente de texto o un foco eliminado rompe la bateria.
- Los scripts de la app de casa llaman a `RaAccesibilidad` solo si existe (degradacion elegante, Art. 19).
- Las pantallas de Avalonia llevan sus etiquetas escritas en el codigo (como el resto de ese proyecto): la localizacion del Escritorio queda en `DEUDA.md`.
- La Web publica recibe salto al contenido y etiquetas minimas; su revision completa y la pantalla de accesibilidad propia quedan como deuda.
- No hay cambio de esquema de base de datos.
