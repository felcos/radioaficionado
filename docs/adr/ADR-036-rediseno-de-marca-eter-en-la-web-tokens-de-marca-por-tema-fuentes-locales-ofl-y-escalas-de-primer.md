# ADR-036: Rediseno de marca ETER en la Web (variables de marca por tema, fuentes locales OFL y escalas de Primer)

- Estado: Aceptada
- Fecha: 2026-11-26
- Relacionada con: ADR-031 (sistema de temas), Regla 2 del CLAUDE.md del proyecto

## Contexto
La Web publica se veia igual que antes: Bootstrap con colores del catalogo pero sin identidad. Se aporta la marca "ETER - Toda la estacion, un programa" (`docs/logo.png`: marino, dorado, crema, tipografia condensada) y la insignia EA4IPV (`docs/insignia.png`). Hay que hacer un rediseno visible sin romper el catalogo de temas, el escaner de colores fijos ni los contrastes WCAG.

## Referencia de diseno
- **Primer primitives** (github.com/primer/primitives, MIT): se toma la ESTRUCTURA y las escalas numericas, no sus colores. Tomado: escala de espaciado base 4 px, radios (small 3, medium 6, large 12, full), anchos de borde (1, 2, 4), alturas de control (28/32/40, ampliadas por tactilidad), separacion entre valores base y funcionales y sombras de dos niveles (reposo y flotante). Atribucion en `NOTICES.md`.
- **OpenWebRX+** (AGPL-3.0): solo inspiracion visual de paneles de radio (jerarquia de paneles oscuros con acento). No se copio codigo ni CSS.

## Decision
1. **Variables de marca por tema** (`--marca-*`), emitidas por `ExportadorTemaCss` a partir de `ColoresMarca`. No son tokens semanticos nuevos del catalogo (no cambian `NombresToken` ni la exportacion de Avalonia). En temas normales y de daltonismo la marca es marino, crema y dorado; en **alto contraste** y **sala nocturna** se derivan de los tokens del propio tema para mantener AAA y la vision nocturna. Un test valida >= 4,5:1 en todos los temas y >= 7:1 en alto contraste.
2. **Tema "Eter"** anadido al final del catalogo como tema de solo datos (marino y dorado, oscuro). El defecto sigue siendo azul claro.
3. **Capas CSS**: `marca.css` (fuentes y escalas), `sitio.css` (existente, intacto), `diseno.css` (componentes y layout, se carga la ultima). Sin colores fijos: solo `--tema-*` y `--marca-*` (lo comprueba el escaner existente y un test propio).
4. **Fuentes locales** en `wwwroot/lib/fonts`: Oswald (titulos) e Inter (cuerpo), variables, subconjuntos latin y latin-ext, licencia SIL OFL 1.1 (textos incluidos). Respaldo: pila del sistema. Sin CDN.
5. **Isotipo en linea** (`_Isotipo.cshtml`) con clases que leen `--marca-*`, de modo que se adapta a cada tema; version fija en `img/isotipo-eter.svg`.
6. **Layout**: cabecera de marca, hero (`_HeroMarca.cshtml`) en la portada, pie con insignia EA4IPV y selectores de idioma y tema. Punto de extension de navegacion documentado en `_Layout.cshtml` (`ra-nav-secciones`); `marca.js` marca `aria-current` en la seccion activa.
7. **PWA basica**: `manifest.webmanifest`, iconos 192/512/maskable y apple-touch-icon generados desde la insignia. Los favicon anteriores se conservan.

## Consecuencias
- Positivas: identidad coherente en todos los temas, accesibilidad intacta, cero dependencias externas.
- Negativas: la marca marino/dorado de cabecera y hero queda fija en temas claros (decision de identidad); en alto contraste y sala nocturna se sacrifica la marca por accesibilidad.
- Pendiente: logo completo en SVG vectorial (el texto se sirve como PNG), revision visual humana (ver `PENDIENTES.md`).
