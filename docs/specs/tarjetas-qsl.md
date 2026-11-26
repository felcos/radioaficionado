# Especificacion: Tarjetas QSL (generacion con SkiaSharp)

> **Linea base (PRP `saneamiento-tecnico`).** Describe el comportamiento ACTUAL, incluidas sus carencias conocidas, ANTES de cualquier cambio. Se actualiza al archivar el PRP que modifique esta area.

**Area:** Tarjetas QSL
**Ultima actualizacion:** 2026-11-24 (PRP: saneamiento-tecnico, linea base)

---

## Requisito: Plantillas predefinidas

El sistema DEBE ofrecer tres plantillas predefinidas de tarjeta (Clasica, Moderna y Minimalista) de 800 por 500 pixeles, cada una con su color de fondo y de texto.

### Escenario: Lista de plantillas
- **CUANDO** se piden las plantillas disponibles
- **ENTONCES** se devuelven exactamente tres: Clasica (fondo azul oscuro, texto blanco), Moderna (azul con degradado, texto azul claro) y Minimalista (fondo blanco, texto oscuro)
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Qsl/GeneradorQslSkiaTests.cs (ObtenerPlantillas_ContieneClasicaModernaMinimalista)

### Escenario: Numero de plantillas
- **CUANDO** se piden las plantillas
- **ENTONCES** la lista tiene tres elementos
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Qsl/GeneradorQslSkiaTests.cs (ObtenerPlantillas_RetornaTresPlantillas)

### Escenario: Plantillas sin editor (carencia conocida)
- **CUANDO** el usuario quiere crear o editar una plantilla propia
- **ENTONCES** solo existen las tres predefinidas en el codigo; no hay almacen ni editor de plantillas
- **Test:** (sin test)

---

## Requisito: Generacion de la imagen de la tarjeta

El sistema DEBE generar la tarjeta como imagen PNG (calidad 100) o JPG (calidad 90) con SkiaSharp, dibujando fondo, borde, indicativo propio, texto de confirmacion, datos del QSO, datos del operador y pie de tarjeta.

### Escenario: Formato PNG
- **CUANDO** se genera una tarjeta en formato Png
- **ENTONCES** los bytes devueltos tienen cabecera PNG
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Qsl/GeneradorQslSkiaTests.cs (Generar_FormatoPng_TieneCabeceraPng)

### Escenario: Formato JPG
- **CUANDO** se genera una tarjeta en formato Jpg
- **ENTONCES** los bytes devueltos tienen cabecera JPEG
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Qsl/GeneradorQslSkiaTests.cs (Generar_FormatoJpg_TieneCabeceraJpg)

### Escenario: Cada plantilla genera imagen
- **CUANDO** se genera con la plantilla Clasica, Moderna o Minimalista
- **ENTONCES** se obtiene una imagen valida (la Clasica anade borde dorado doble y etiquetas doradas; la Moderna usa degradado de fondo)
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Qsl/GeneradorQslSkiaTests.cs (Generar_PlantillaModerna_FuncionaCorrectamente)

### Escenario: Dimensiones personalizadas
- **CUANDO** la plantilla indica otro ancho y alto en pixeles
- **ENTONCES** la imagen se genera con esas dimensiones
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Qsl/GeneradorQslSkiaTests.cs (Generar_DimensionesPersonalizadas_GeneraImagenCorrectamente)

### Escenario: Datos opcionales ausentes
- **CUANDO** faltan localizador, ciudad, pais, senal recibida o potencia
- **ENTONCES** esas lineas se omiten y la generacion no falla
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Qsl/GeneradorQslSkiaTests.cs (Generar_SinLocalizador_NoFalla)

### Escenario: Contenido de la tarjeta
- **CUANDO** se genera una tarjeta con datos completos
- **ENTONCES** muestra fecha, hora UTC, frecuencia con su banda, modo, senal TX (y RX si existe) y potencia en vatios, mas operador, localizador, ciudad y pais
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Qsl/GeneradorQslSkiaTests.cs (Generar_ConDatosValidos_RetornaBytes)

### Escenario: Mapa e imagen de fondo ignorados (carencia conocida)
- **CUANDO** la plantilla define RutaImagenFondo o MostrarMapa activado
- **ENTONCES** el generador no los usa: no dibuja imagen de fondo ni mapa
- **Test:** (sin test)

### Escenario: Textos fijos sin i18n (carencia conocida)
- **CUANDO** se genera la tarjeta
- **ENTONCES** las etiquetas ("FECHA", "HORA UTC", "Confirmando QSO con") y el pie estan escritos en espanol dentro del codigo, sin localizacion, y la fuente es Arial
- **Test:** (sin test)

---

## Requisito: Validacion y formatos no soportados

El sistema DEBE rechazar argumentos nulos y los formatos de exportacion que no sean PNG o JPG.

### Escenario: Formato no soportado
- **CUANDO** se pide formato Pdf o Svg (presentes en el enumerado)
- **ENTONCES** se lanza NotSupportedException indicando usar Png o Jpg
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Qsl/GeneradorQslSkiaTests.cs (Generar_FormatoNoSoportado_LanzaNotSupportedException)

### Escenario: Datos nulos
- **CUANDO** se pasan datos nulos
- **ENTONCES** se lanza ArgumentNullException
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Qsl/GeneradorQslSkiaTests.cs (Generar_DatosNulos_LanzaArgumentNullException)

### Escenario: Plantilla nula
- **CUANDO** se pasa una plantilla nula
- **ENTONCES** se lanza ArgumentNullException
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Qsl/GeneradorQslSkiaTests.cs (Generar_PlantillaNula_LanzaArgumentNullException)

---

## Requisito: Integracion del generador (carencia conocida)

El sistema DEBE registrar el generador de tarjetas en la inyeccion de dependencias, aunque hoy ninguna pantalla ni API lo consume.

### Escenario: Generador sin consumidores
- **CUANDO** el usuario busca generar o enviar una tarjeta QSL desde el escritorio, el servicio web o la web publica
- **ENTONCES** no existe flujo que invoque IGeneradorQsl; el generador solo se usa en sus tests, y la QSL en papel del area de confirmaciones es independiente
- **Test:** (sin test)
