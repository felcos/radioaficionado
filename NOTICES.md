# Avisos de licencia de terceros — RadioAficionado

> Recursos de terceros usados como base o referencia. El producto muestra estos avisos en la pantalla "Acerca de" (Fase 8 del PRP de temas; el fichero ya existe desde la Fase 1).

## Primer Primitives (GitHub) — licencia MIT

Se usa como **referencia de estructura** del sistema de temas: separacion de valores base y funcionales, nombres de tokens por funcion (fondo, texto, borde, acento, estados), pares fondo/texto con contraste y la lista de variantes (claro, oscuro, atenuado, alto contraste claro y oscuro, daltonismo). Los **valores de color de RadioAficionado son propios** (calculados y validados con `CalculadorContraste`); no se copian tablas de colores.

```
The MIT License (MIT)

Copyright (c) 2018 GitHub Inc.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

> Texto y copyright tomados del fichero `LICENSE` del repositorio de Primer (clonado como referencia el 2026-11-24).

## OpenWebRX+ — AGPL-3.0

**Solo inspiracion de ideas** ("tema = pocas variables"). No se ha copiado codigo, ni tablas de colores, ni hojas de estilo de OpenWebRX+.

## Bootstrap 5.3.3 — licencia MIT

Incluido en `wwwroot/lib/bootstrap` (app de casa y Web publica). Su aviso de licencia esta junto a los ficheros (`LICENSE`).

## Simulador de daltonismo y calculo solar (algoritmos publicados, codigo propio)

- Las matrices del simulador (protanopia, deuteranopia y tritanopia, severidad maxima) son las publicadas por Machado, Oliveira y Fernandes, "A Physiologically-based Model for Simulation of Color Vision Deficiency" (IEEE TVCG, 2009). Son coeficientes numericos de un articulo; el codigo es propio.
- La salida y la puesta de sol usan el algoritmo del *Almanac for Computers* (US Naval Observatory), de dominio publico; implementacion propia (`CalculadorSolar`).

## Paletas de datos

- La paleta categorica de las series de graficos esta basada en la paleta de Okabe e Ito (2008), pensada para daltonismo y de uso libre; los tonos se ajustan por tema para cumplir contraste 3:1.
- La rampa del waterfall de los temas de daltonismo sigue la forma de la escala "cividis" (Nunez, Anderton y Renslow, 2018, dominio publico) con paradas propias.

## Hamlib (rigctld, rigctl, rotctld y libhamlib) — LGPL-2.1 (biblioteca) y GPL-2.0 (utilidades)

RadioAficionado usa el **motor de control de radio de [Hamlib](https://github.com/Hamlib/Hamlib)** para hablar con mas de 300 modelos de radio.

**Como se usa (y por que no obliga a publicar RadioAficionado):**

- Las utilidades (`rigctld`, `rigctl`, `rotctld`; licencia **GPL-2.0**) se ejecutan como un **proceso aparte**, sin modificar y sin enlazarlas con RadioAficionado. La comunicacion es por TCP en 127.0.0.1 (el protocolo de texto de `rigctld`), es decir, comunicacion entre programas independientes.
- La biblioteca `libhamlib` (licencia **LGPL-2.1**) viaja junto a ellas, sin modificar, y solo la cargan esas utilidades. RadioAficionado no la enlaza.
- Los binarios se distribuyen **tal cual salen de la release oficial** de Hamlib. Antes de distribuirlos, el publish verifica su version y su huella SHA-256 contra `empaquetado/hamlib/hamlib-manifiesto.json` (ADR-009). No se usan builds de terceros ni snapshots.

**Textos de licencia:** el paquete incluye, en `hamlib/licencias/`, los textos `COPYING` (GPL) y `COPYING.LIB` (LGPL) tal como vienen en la release oficial de Hamlib. Tambien estan en <https://www.gnu.org/licenses/old-licenses/gpl-2.0.html> y <https://www.gnu.org/licenses/old-licenses/lgpl-2.1.html>.

**Codigo fuente y oferta (GPL-2.0, seccion 3; LGPL-2.1, seccion 6):** el codigo fuente completo y correspondiente de la version de Hamlib incluida esta disponible, sin coste, en el repositorio oficial: <https://github.com/Hamlib/Hamlib> (etiqueta de la version indicada en `empaquetado/hamlib/hamlib-manifiesto.json`, campo `versionHamlib`). Ademas, quien reciba una copia de RadioAficionado con estos binarios puede pedir el codigo fuente por escrito a: **[CONTACTO DEL DISTRIBUIDOR: A RELLENAR ANTES DE DISTRIBUIR]**; la oferta es valida durante al menos tres anos desde la distribucion.

**Garantia:** Hamlib se ofrece "tal cual", sin garantia alguna (ver los textos de licencia). Los derechos de autor son de sus autores y colaboradores (ver el repositorio de Hamlib).

**Version fijada:** la que figure en `empaquetado/hamlib/hamlib-manifiesto.json`. Si no hay binarios de Hamlib en el publish, la aplicacion usa el Hamlib que el usuario tenga instalado (variable `RADIOAFICIONADO_HAMLIB_DIR`, PATH o instalaciones habituales; en Linux y macOS, ver `docs/referencia/hamlib-plataformas-y-empaquetado.md`) y ese Hamlib se rige por sus propios avisos.

## Natural Earth (contornos de paises del mapa en vivo) — dominio publico

`src/RadioAficionado.Servicio/wwwroot/lib/mapa-base/paises-110m.geojson` deriva de *Natural Earth* `ne_110m_admin_0_countries` (escala 1:110 millones). Se redujo a un nombre por pais y a 2 decimales de precision para ocupar 171 KB. Natural Earth esta en el **dominio publico**: se puede usar, modificar y redistribuir sin condiciones, incluso con fines comerciales (https://www.naturalearthdata.com/about/terms-of-use/). Se incluye este aviso por cortesia (Art. 22). Verificado el 2026-11-24.

## Referencias de formato consultadas para la interoperabilidad (no se copia codigo)

- `NetworkMessage.hpp` de WSJT-X (GPL-3.0): solo como especificacion del protocolo UDP (cabecera, esquemas 2 y 3, 17 tipos de mensaje). La aplicacion no incluye codigo de WSJT-X.
- Codigo fuente de la API de Wavelog (`Api.php`, MIT): solo para fijar rutas y respuestas de `/api/qso`.
- Documentacion publica de mensajes UDP de N1MM Logger+ y especificacion ADIF 3.1.6 (adif.org).

## HidSharp (PTT por tarjetas de sonido con chip CM108) — Apache-2.0

El PTT por la salida digital de tarjetas USB con chip CM108/CM119 usa la biblioteca **HidSharp 2.6.4** (James F. Bellinger, licencia Apache-2.0; <http://software.seekye.com/hidsharp>) para abrir el dispositivo HID y enviarle el informe de salida. Se enlaza como paquete NuGet normal (sin modificar). Verificado el 2026-11-25: sin avisos de seguridad, sin marca de obsoleto y con version publicada en 2025.

## System.Device.Gpio (PTT por pin de la placa) — MIT

El PTT por pin de una Raspberry Pi o placa similar usa **System.Device.Gpio 4.2.0** (Microsoft, MIT) con libgpiod; si falta libgpiod se usa `/sys/class/gpio` como ultimo recurso. Solo se carga en Linux.

## Referencias de formato consultadas para el PTT por CM108 (no se copia codigo)

- `src/cm108.c` de Hamlib (LGPL-2.1) y `src/cm108.c` de Direwolf (GPL-2.0): solo para contrastar el formato del informe HID de salida (5 bytes: identificador, escritura de GPIO, valores, direccion, SPDIF) y los identificadores USB de las tarjetas compatibles. La aplicacion no incluye codigo de ninguno de los dos.


## Primer primitives: escalas de diseno de la Web (ADR-036) — licencia MIT

Para el rediseno de marca de la Web se toman de Primer primitives (Copyright (c) 2018 GitHub Inc., MIT; texto completo en la seccion anterior) los **valores numericos de escala** de `functional/size`: radios 3, 6 y 12 px, anchos de borde 1, 2 y 4 px, espaciado con base de 4 px y alturas de control 28, 32 y 40 px (ampliadas). No se copian colores.

## Oswald e Inter (fuentes) — SIL Open Font License 1.1

Fuentes variables servidas en local desde `src/RadioAficionado.Web/wwwroot/lib/fonts/` (obtenidas de Fontsource, subconjuntos latin y latin-ext). Oswald: Copyright 2016 The Oswald Project Authors. Inter: Copyright 2020 The Inter Project Authors. Textos de licencia: `OFL-Oswald.txt` y `OFL-Inter.txt` en esa carpeta. Se pueden usar, incrustar y redistribuir libremente sin vender las fuentes por separado.
