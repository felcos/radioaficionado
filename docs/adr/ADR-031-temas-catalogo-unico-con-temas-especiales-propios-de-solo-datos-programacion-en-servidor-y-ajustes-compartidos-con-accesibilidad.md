# ADR-031 — Temas: catalogo unico con temas especiales, temas propios de solo datos, programacion decidida en el servidor y ajustes compartidos con accesibilidad

**Fecha:** 2026-11-26
**Estado:** Aceptada (el aspecto visual y la revision humana estan en `PENDIENTES.md`; lo que no se construyo, en `DEUDA.md`)
**PRP:** `prp-sistema-temas-ux` (Fases 5 a 8; las Fases 0 a 4 ya estaban construidas)
**Relacionadas:** ADR-029 (accesibilidad: auditor, motor de atajos, anuncios), ADR-013 (i18n con recursos y respaldo), ADR-006/ADR-008 (contextos de datos)

> Numero: el siguiente libre de `docs/adr` justo antes de crear el fichero (el 030 era el ultimo). El PRP preveia un ADR de "catalogo unico de temas con generacion en ejecucion" con numero provisional 012; las Fases 0 a 4 no lo crearon y se recoge aqui con las decisiones de las Fases 5 a 8.

## Contexto

Tras las Fases 0 a 4 (catalogo de 8 temas, hoja CSS y recursos de Avalonia generados desde C#, cambio en caliente, paletas de datos y migracion de colores) faltaban los componentes comunes con estados, la descubribilidad (atajos, paleta, recorrido), el tamano de texto y la densidad, y las ampliaciones: temas especiales, temas propios, vista previa con deshacer, programacion por hora, simulador de daltonismo, muestrario e informe de contraste. El PRP de accesibilidad (ADR-029) ya habia construido el motor de atajos con ayuda "?" y paleta (Ctrl+K), las preferencias de texto, densidad y movimiento en pantalla y en `ConfiguracionGeneral`, y `accesibilidad.css`: este ADR **reutiliza** todo eso y no lo duplica.

## Decision

1. **Dos temas especiales dentro del mismo catalogo.** `sala-nocturna` (solo tonos rojos tenues, rojo >= verde >= azul en todos los tokens y paletas; los estados se distinguen por icono y texto, no por tono) y `proyector` (claro de brillo alto con `EscalaTexto` 1,25). `DefinicionTema` gana `EscalaTexto` y `Propio` como parametros opcionales al final (compatibles). El CSS emite `font-size: 125 %` solo para los temas con escala; el tamano que el usuario elige (estilo en la raiz) manda sobre el del tema y **nunca se multiplican** (`EscalaInterfaz.Factor`: el mayor de los dos, tope 200 %). Ambos pasan los mismos tests de contraste AA que el resto del catalogo.
2. **Temas propios como fichero de solo datos (`ArchivoTemaPropio`).** JSON con formato `ra-tema` version 1: nombre, esquema, filtro de teselas **elegido por nombre** entre constantes del codigo, 28 tokens y paletas como colores `#rrggbb` de formato estricto. Suma de control SHA-256 de integridad (detecta alteracion o corrupcion; **no** es autenticacion de origen), maximo 64 KB, y debe cumplir los pares de contraste AA del catalogo. Un tema no puede aportar CSS, URLs ni codigo: cada valor se valida antes de llegar a la hoja (Art. 6). El identificador siempre lleva el prefijo `propio-` y nunca puede pisar a un tema base; maximo 12.
3. **Registro en memoria, hoja aparte y persistencia revalidada.** `RegistroTemasPropios` (estatico, seguro entre hilos) lo consulta `CatalogoTemas.ObtenerPorId` solo si el id no es de un tema base, de modo que layouts, `ResolutorTemaInicial`, preferencias y selectores funcionan sin cambios. `ExportadorTemaCss.HojaConPropios()` anade los propios **al final** de la hoja del catalogo (misma URL `/temas/temas.css`, con ETag que cambia al importar o quitar) y el script de arranque incluye sus ids. El Servicio los guarda en `temas-propios/<id>.json` (escritura atomica) y los **vuelve a validar al leer**: un fichero editado a mano o corrupto se ignora.
4. **La programacion la decide el servidor.** `ProgramacionTema` (modos desactivada, hora y sol) y `CalculadorSolar` (salida y puesta con el algoritmo del Almanaque, sin red) responden "que tema toca ahora"; el navegador solo pregunta cada minuto (`/api/apariencia/programacion/ahora`) y cambia sin recargar. El layout escribe el tema programado en la etiqueta raiz (sin parpadeo) y la programacion **manda sobre la preferencia guardada** mientras este activa. Posicion de la estacion: coordenadas exactas, o el localizador Maidenhead (`ConversorLocalizador`), o la franja horaria si faltan ambas. Se guarda en `apariencia.json`.
5. **No se amplia `ConfiguracionGeneral` ni `ConfiguracionCompleta`** (los comparten otros PRP en paralelo), por la misma razon que el ADR-029: la programacion y los temas propios van en ficheros propios de la carpeta de datos.
6. **Ajustes compartidos con accesibilidad, un solo origen.** Tamano de texto, densidad y movimiento siguen en `ConfiguracionGeneral` por la API de preferencias existente y se **editan en la pantalla de Accesibilidad**; la de Apariencia solo enlaza. La ayuda de atajos "?", la paleta de comandos y `CatalogoComandos` son los de ADR-029. El recorrido inicial guarda `OnboardingCompletado` con esa misma API (`POST /api/configuracion/preferencias`).
7. **Componentes comunes sin tocar los layouts.** `ra-componentes.css` y `ra-componentes.js` se embeben en `Compartido`: el CSS se sirve dentro de `/temas/temas.css` y el JS dentro de `/temas/ra-temas.js` (los dos layouts ya los cargan). `RaEstados` (vacio, carga y error), `RaVistaPrevia`, `RaSimulador` y `RaProgramacion` insertan todo con `textContent` (la unica asignacion a `innerHTML` es el SVG generado por el servidor). Los textos por defecto llegan localizados en `<script id="ra-textos-componentes">`.
8. **Estados tambien en Avalonia.** `EstadoPantalla` y `DescriptorEstadoPantalla` (clase de estilo, icono, urgencia) son una tabla unica en `Compartido`; `ControlEstado` (Escritorio) solo usa recursos del tema y activa los colores con una clase de estilo. El estado nunca depende solo del color.
9. **Simulador de daltonismo con una sola copia de las matrices.** `SimuladorDaltonismo` guarda las de Machado, Oliveira y Fernandes (2009) y genera el SVG de filtros que `ra-temas.js` inyecta; el navegador no lleva matrices. Se aplica a la raiz con `data-simulador` y se recuerda solo en `sessionStorage` (se quita al cerrar la pestana).
10. **Escala del Escritorio por `LayoutTransformControl`.** `ZoomInterfaz` envuelve el contenido de cada ventana: la escala afecta al diseno (el contenido se redistribuye) y alcanza tambien a los textos con tamano fijo, que son la mayoria. La regla del factor es `EscalaInterfaz` (Compartido).
11. **Informe de contraste generado, no escrito a mano.** `InformeContraste` mide todos los pares de todos los temas; la bateria de pruebas lo genera y falla si algun par no cumple. Se sirve en `/api/apariencia/temas/informe-contraste`.

## Alternativas descartadas

- **Un tema propio con CSS libre o con variables sueltas:** abre la puerta a inyeccion de CSS y a ocultar contenido; solo datos validados.
- **Firma criptografica del fichero de tema:** exige claves y distribucion; la suma de control cubre la integridad y el PRP la define asi.
- **Programar el tema en el navegador con sus propias horas:** duplica el calculo solar y las reglas; el servidor es la fuente.
- **Duplicar en la pantalla de Apariencia los controles de texto, densidad y movimiento:** dos sitios que se desincronizan; se enlaza a Accesibilidad.
- **Un fichero CSS/JS de componentes enlazado en cada layout:** obliga a tocar los layouts compartidos; viajar dentro de los recursos de temas ya enlazados es equivalente y no los toca.
- **Escalar solo `FontSize` en Avalonia:** muchas vistas fijan `FontSize` (VentanaPrincipal tiene 100 usos); no escalaria casi nada.

## Consecuencias

- Una hoja de estilo, vista o script nuevo con colores fijos rompe la bateria (escaneo existente); un tema nuevo con un par de contraste insuficiente tambien.
- Importar un tema es una operacion local de la app de casa: la Web publica y el Escritorio **no** importan temas propios (el catalogo base y los especiales si estan en los tres). Queda en `DEUDA.md`.
- La Web publica recibe componentes, vista previa, simulador y programacion como API de script y el aviso de licencias, pero no pantalla propia de Apariencia (deuda).
- El tamano de texto al 200 % en Avalonia redistribuye el contenido en el espacio disponible: una ventana con tamanos minimos grandes puede recortar; esta en `PENDIENTES.md` como comprobacion manual.
- Sin cambios de esquema de base de datos en estas fases (la columna `preferencias_ui` se hizo en la Fase 2).
