# ADR-035: Nombres de radio como datos, textos de Escritorio embebidos y puerta de paridad sobre todos los recursos

**Fecha:** 2026-11-26
**Estado:** ACEPTADO
**Relacionado:** ADR-013 (localizacion con recursos), ADR-007 (Web publica y Servicio local). PRP `prp-i18n-web`, cierre de la Fase 6 (nombres) y de la Fase 7 (Escritorio y Movil).

## Contexto

Tras ADR-013 quedaban tres huecos: (1) modos, bandas, continentes y entidades DXCC salian siempre en espanol (el catalogo de `Dominio` guarda el nombre en espanol y `ObtenerNombre()` devuelve "40metros"); (2) las vistas Avalonia de Escritorio tenian 300 literales fijos (y nombres accesibles deducidos mal, como "Lo TW usuario") y tres paneles de Movil otros 30; (3) la puerta de paridad solo cubria `RecursoCompartido` y `RecursoWeb`, de modo que los recursos propios de los PRP nuevos (`RecursoCorreo`, `RecursoEmergencias`, `RecursoDemo`...) no tenian control: una prueba nueva encontro de inmediato dos claves que solo diferian en mayusculas (`Plat_Cod_Formato` y `Plat_Cod_formato`, el compilador de recursos descarta una) y una vista con regiones ITU fijas dentro de un `switch` de Razor.

## Decision

1. **Nombres de radio = datos, no codigo.** `NombresRadio` (`Compartido/Idiomas`) lee ficheros embebidos `nombres-radio-{es,en}.json` (modos, bandas en palabras, categorias de banda, continentes y entidades por su nombre canonico en espanol). Cadena de respaldo: idioma pedido, luego ingles, luego espanol, luego el codigo tecnico; nunca vacio. Los indicativos y los localizadores no pasan por aqui. Los ficheros se llaman con guion (`nombres-radio-en.json`) y no con punto: el SDK interpreta `*.en.json` como recurso de una cultura y lo saca a un ensamblado satelite en vez de incrustarlo.
2. **Textos de las vistas de Escritorio** en `Recursos/textos-escritorio-{es,en}.json` (embebidos) servidos por `TextosEscritorio` (singleton con indexador y `EstablecerIdioma` en caliente). Las vistas lo enlazan con `{Binding [Esc_Clave], Source={x:Static txt:TextosEscritorio.Instancia}}`, que no depende del `DataContext` y sirve dentro de plantillas. Idioma resuelto con el registro unico (`IdiomasDisponibles.Registro.CadenaRespaldo`). No sustituye a `TextosConfirmaciones`, `TextosRig`, `TextosSeguimiento` ni `TextosRoster` (se conservan; unificarlos es deuda).
3. **Movil**: se reutiliza `TextosMovil` (claves con puntos); los paneles de Logbook, Mapa y Propagacion reciben `Textos` de la ventana principal sin cambiar sus constructores.
4. **Puerta de paridad generalizada**: `ParidadRecursosPropiosTests` descubre por patron cada `Recurso*.es.resx` de Servicio y Web (excepto los dos ya cubiertos) y exige fichero en ingles, mismas claves, mismos marcadores, sin textos vacios, sin claves que solo difieran en mayusculas, sin frases largas iguales en es y en, y que toda clave usada en una vista con `@inject IStringLocalizer<RecursoX>` exista. `EscanerBloquesDeCodigoTests` cubre el hueco del escaner de vistas (cadenas dentro de `switch` de Razor). Para Avalonia, `TextosEscritorioTests` y `TextosPanelesMovilTests` escanean los AXAML.

## Consecuencias

- (+) Un recurso o una vista nuevos entran en la puerta sin tocar los tests; un idioma nuevo de nombres es un fichero.
- (+) Las etiquetas de estadisticas de la Web, el DXCC del Servicio y el roster y DXCC de Escritorio salen en el idioma del usuario.
- (-) Tres mecanismos de textos conviven en Escritorio (los de panel anteriores y `TextosEscritorio`): deuda de unificacion.
- (-) `NombresRadio` no traduce aun las bandas de Escritorio (`ObtenerNombre()` se usa como clave de diccionario) ni el resto de la Web y del Servicio (`Banda = banda?.ObtenerNombre()` en logbook y operadores alimenta filtros): se hace por pantalla para no romper filtros.
- (-) Las claves por texto y los mensajes de los ViewModels de Escritorio y Movil siguen en espanol (inventario en DEUDA.md).

## Alternativas descartadas

- `.resx` para Avalonia: el proyecto de Escritorio no usa recursos de ensamblado y el indexador enlazable por JSON da cambio en caliente sin reiniciar.
- Traducir en `Dominio` (`EntidadDxcc.NombreIngles`): mezcla presentacion con el modelo y no admite idiomas nuevos sin tocar codigo.
