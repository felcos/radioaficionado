# ADR-013: Localizacion con recursos, respaldo al espanol y diccionario de scripts

**Fecha:** 2026-11-25
**Estado:** ACEPTADO
**Relacionado:** ADR-007 (separacion Web publica y Servicio local). PRP `prp-i18n-web`. (El PRP proponia el numero provisional ADR-013: es el siguiente libre.)

## Contexto

La Web publica no tenia ningun mecanismo de traduccion; el Servicio traducia vistas pero entregaba los textos a los scripts escribiendolos dentro de la pagina con `.Replace("'", "\\'")` (una barra invertida o un salto de linea rompia el script), y anadir un idioma exigia tocar `Program.cs`, la ruta y las vistas. Ademas, `AddLocalization` con `ResourcesPath` hacia que las vistas del Servicio mostraran las claves (`Nav_Logbook`) en vez de los textos.

## Decision

1. **Un registro unico de idiomas** (`IdiomasDisponibles.Registro`, `Compartido`): de el salen el selector, las culturas soportadas y la restriccion de la ruta con prefijo del Servicio. Anadir un idioma = una linea + su fichero `.resx`.
2. **Recursos `.resx` por aplicacion** (`RecursoWeb` y `RecursoCompartido`), sin `ResourcesPath` (el marcador vive en `Resources` y su nombre coincide con el recurso incrustado). No se unifican los vocabularios (ADR-007: cada aplicacion con sus recursos); queda como deuda.
3. **Respaldo al espanol** con un decorador de `IStringLocalizerFactory` (`LocalizadorConRespaldo`): si falta la clave o el idioma no tiene fichero, sale el espanol, nunca la clave; el registro de depuracion anota la falta. Modos de desarrollo: claves visibles y pseudo-localizacion. Esta duplicado en Web y Servicio (Compartido no depende de ASP.NET); queda como deuda.
4. **Web sin prefijo en la ruta**: cookie estandar `.AspNetCore.Culture`, luego `Accept-Language` (solo idiomas visibles), luego espanol; con sesion el idioma viaja en `usuarios.preferencias_ui` (clave `idioma`) y, si la columna no existe, solo cookie. **Servicio con prefijo** (`/en/...`, ya existia) y recuerdo en `ConfiguracionGeneral.IdiomaInterfaz`.
5. **Validaciones y mensajes con el texto en espanol como clave** (`DataAnnotations`, controladores, errores de Identity): no se tocan los atributos existentes y el respaldo natural es el espanol. El resto de textos usa claves con nombre (`Area_Vista_Texto`).
6. **Diccionario de scripts**: las claves `js.*` se serializan con `System.Text.Json` (nunca se concatenan en la pagina) en `/i18n/{cultura}.js|.json` con ETag (hash del contenido y version de la aplicacion). `ra-i18n.js` (un unico origen embebido en `Compartido`) ofrece `RA.i18n.t/plural/numero/fecha/frecuencia` y un conjunto minimo embebido si el diccionario no llega. El Servicio conserva `window.i18n` (nombres antiguos) desde el diccionario.
7. **Plurales** con claves `.one`/`.other` y la regla del idioma (`ReglasPlural`).
8. **Puertas automaticas**: paridad de claves y marcadores es/en, claves usadas existentes, escaner de literales (0 en vistas; linea base solo descendente en scripts).

## Consecuencias

- (+) Un idioma nuevo no toca codigo; ninguna traduccion incompleta muestra claves; un texto con comillas o barras ya no rompe la pagina.
- (+) Las faltas se detectan al compilar los tests, no en produccion.
- (-) `LocalizadorConRespaldo` esta duplicado en Web y Servicio.
- (-) Las claves-texto de validacion obligan a cambiar el texto en espanol y la clave a la vez (el test de claves usadas lo detecta).
- (-) Los datos de referencia (espectro, satelites) y las vistas de escritorio siguen en espanol: deuda registrada.

## Alternativas descartadas

- **Prefijo de cultura en la Web:** rompe enlaces y posicionamiento existentes.
- **Servicio de traduccion automatica:** prohibido por Art. 6; las traducciones las redacta el proyecto.
- **Librerias JS de i18n:** Art. 4 y 9 (sin npm ni CDN); bastan `Intl` y 90 lineas de vanilla JS.
