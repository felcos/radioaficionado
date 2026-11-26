# PRP: Internacionalizacion de la Web publica y de los textos de JavaScript

**Fecha:** 2026-11-23
**Autor:** Claude (con Felipe Costales)
**Estado:** Borrador (decisiones tomadas con las opciones recomendadas, Regla 1 del proyecto)
**Veredicto:** go
**Proyecto:** RadioAficionado

---

# PARTE A — QUE (sin tecnologia)

## Objetivo

Que cualquier persona use la web publica y la aplicacion de casa en su idioma: espanol por defecto, ingles completo desde el primer dia, y la estructura lista para anadir portugues, catalan, gallego y euskera sin tocar el codigo. Que ningun texto visible quede fijado en un idioma dentro de las pantallas, mensajes, validaciones o scripts, y que fechas, numeros y frecuencias se muestren segun las costumbres del idioma elegido.

## Por Que

| Problema | Solucion |
|----------|----------|
| La web publica esta escrita solo en espanol, sin ningun mecanismo de traduccion (4014 lineas de vistas, verificado) | Todos los textos salen de recursos por idioma; hay selector de idioma |
| Los textos de los scripts estan fijados en espanol (mensajes, botones, estados) | Un diccionario de textos por idioma que los scripts consultan |
| La aplicacion de casa ya traduce a espanol e ingles pero inyecta los textos de forma fragil (escapado manual) | Se entrega el diccionario por un canal seguro y completo |
| Los mensajes de validacion y de error de la web salen en espanol | Se traducen y se eligen segun el idioma del usuario |
| La aplicacion de escritorio permite escribir un idioma a mano y no hace nada con el | Un selector real con la lista de idiomas disponibles |
| Anadir un idioma hoy exige modificar vistas y scripts | Anadir un idioma es anadir un fichero de textos y registrarlo |
| Una traduccion incompleta pasa desapercibida | Un control automatico de claves faltantes y de marcadores desajustados |

## Criterios de Exito

- [ ] El 100 % de los textos visibles de las vistas de la web publica y de la aplicacion de casa se obtiene de los recursos de idioma; un test de escaneo informa de 0 literales de texto visible fuera de las excepciones aprobadas.
- [ ] El 100 % de los textos de los scripts de las dos webs (hoy unas 700 lineas candidatas, estimacion no verificada; la Fase 0 la sustituye por el inventario real) se obtiene del diccionario; el test de escaneo informa de 0 literales fuera de la lista de excepciones.
- [ ] Espanol e ingles tienen las mismas claves (0 faltantes en cualquiera de los dos) y los mismos marcadores de formato en cada texto; un test lo exige.
- [ ] Anadir un idioma nuevo requiere crear 1 fichero de textos y 1 linea de registro, y las dos webs y las aplicaciones lo ofrecen sin cambios de codigo (incluidas la ruta con prefijo de cultura y la lista de culturas soportadas del Servicio, que se derivan del registro); se demuestra con portugues de prueba en un test.
- [ ] Una clave sin traduccion nunca muestra una clave tecnica al usuario: cae al espanol (0 apariciones de claves en pantalla).
- [ ] El cambio de idioma se aplica en la siguiente carga en menos de 1 s y se recuerda para el usuario.
- [ ] Fechas, numeros y frecuencias siguen el formato del idioma en el 100 % de las pantallas con datos.
- [ ] 0 textos de usuario inyectados en scripts sin escapar (verificado con textos que contienen comillas, barras y saltos de linea).

**Criterios como escenario:**

- [ ] **CUANDO** el usuario elige ingles **ENTONCES** todas las pantallas, mensajes de validacion y scripts salen en ingles.
- [ ] **CUANDO** falta una traduccion **ENTONCES** se muestra el texto en espanol y se anota en un registro de desarrollo.
- [ ] **CUANDO** el usuario no ha elegido idioma **ENTONCES** se usa el idioma de su navegador si esta disponible y, si no, espanol.
- [ ] **CUANDO** un texto contiene comillas o saltos de linea **ENTONCES** se muestra tal cual en los scripts, sin romper la pagina.
- **CUANDO** el usuario inicia sesion y su perfil tiene un idioma guardado **ENTONCES** se aplica ese idioma y se actualiza la cookie; si el perfil no tiene idioma, se guarda en el perfil el de la cookie.

## Restricciones

- Espanol es el idioma por defecto y de referencia; el ingles es obligatorio y completo; los demas idiomas pueden estar parciales y caen al espanol.
- No se eliminan textos ni vistas existentes (Art. 5).
- Sin servicios de traduccion automatica externos ni envio de textos a terceros (Art. 6); las traducciones nuevas se redactan en el proyecto.
- Recursos locales, sin conexion (Art. 4).
- Los nombres de codigo siguen en espanol; solo cambia lo que el usuario ve.

## Dependencias

- Sistema de temas (para los textos de ayuda, estados vacios y recorrido, que nacen traducibles).
- La aplicacion de casa ya tiene traduccion a espanol e ingles; esta se conserva y se endurece.

---

## Comportamiento Esperado

### Flujo Principal

1. El visitante llega a la web; se elige el idioma por su preferencia guardada, si no la tiene por el idioma del navegador y, si tampoco, espanol.
2. Un selector de idioma en la cabecera permite cambiarlo; la eleccion se guarda y, si ha iniciado sesion, viaja con su perfil.
3. Todas las paginas, formularios, mensajes de validacion y avisos salen en ese idioma; los scripts piden sus textos al diccionario del idioma.
4. Fechas, numeros, frecuencias y unidades se muestran con el formato del idioma.
5. Un desarrollador anade un idioma creando su fichero de textos; una herramienta de comprobacion le dice que claves faltan.

### Casos Limite

- Si un idioma esta incompleto: los textos que faltan salen en espanol, nunca en blanco ni con claves.
- Si el navegador pide un idioma no disponible (por ejemplo frances): se usa espanol.
- Si un texto lleva marcadores (nombre, cantidad) y la traduccion los desordena o pierde alguno: el control automatico falla antes de entregar.
- Si hay plurales distintos por idioma (uno, varios; en euskera y otros con reglas propias): el diccionario aplica la regla del idioma.
- Si el diccionario de scripts no llega (fallo de red): los scripts usan un conjunto minimo embebido en espanol y avisan en el registro.
- Si el usuario cambia de idioma con un formulario a medias: no pierde los datos escritos.
- Si un indicativo, un localizador o una frecuencia se muestra: nunca se traducen ni se alteran.
- Si un idioma esta registrado pero aun sin revision humana (pt, ca, gl, eu): no aparece en el selector hasta que se marque como visible; los idiomas de prueba de los tests si.
- Si el diccionario de scripts contuviera un texto con datos sensibles: no puede, porque solo se entregan claves con prefijo `js.` y los recursos no llevan secretos (Art. 6).

---

## Delta de Especificacion

> No existe `docs/specs/i18n.md`: todo es AÑADIDO. La Fase 0 documenta lo que traduce hoy la aplicacion de casa.

**Spec viva afectada:** `docs/specs/i18n.md`

### AÑADIDO

#### Requisito: Textos de pantalla desde recursos
El sistema DEBE obtener todo texto visible de las vistas de la web y de la aplicacion de casa de recursos por idioma y NO DEBE dejar textos fijos en las vistas.

- **CUANDO** el usuario elige un idioma **ENTONCES** todas las vistas salen en ese idioma.
- **CUANDO** el test de escaneo encuentra un literal visible fuera de las excepciones **ENTONCES** falla y senala fichero y linea.

#### Requisito: Textos de scripts desde diccionario
El sistema DEBE entregar a los scripts un diccionario de textos por idioma y NO DEBE dejar textos fijos en los scripts.

- **CUANDO** un script muestra un mensaje **ENTONCES** lo obtiene del diccionario del idioma activo.
- **CUANDO** el diccionario no esta disponible **ENTONCES** el script usa el conjunto minimo embebido.
- **CUANDO** un texto lleva comillas, barras o saltos de linea **ENTONCES** se muestra intacto sin romper la pagina.

#### Requisito: Idioma por defecto y deteccion
El sistema DEBE usar espanol por defecto y detectar el idioma por preferencia guardada, luego navegador, luego espanol.

- **CUANDO** el usuario no ha elegido y su navegador pide ingles **ENTONCES** ve ingles.
- **CUANDO** el navegador pide un idioma no disponible **ENTONCES** ve espanol.

#### Requisito: Selector y persistencia de idioma
El sistema DEBE ofrecer un selector de idioma y recordar la eleccion por usuario.

- **CUANDO** el usuario cambia de idioma **ENTONCES** la siguiente pagina sale en ese idioma y la eleccion se recuerda.
- **CUANDO** inicia sesion en otro dispositivo **ENTONCES** recibe su idioma guardado.

#### Requisito: Validacion y mensajes de error traducidos
El sistema DEBE traducir los mensajes de validacion de formularios y los mensajes de error de la web.

- **CUANDO** un formulario es invalido **ENTONCES** los mensajes salen en el idioma del usuario.
- **CUANDO** ocurre un error de servidor **ENTONCES** la pagina de error sale en el idioma del usuario.

#### Requisito: Formatos regionales
El sistema DEBE mostrar fechas, numeros y frecuencias con el formato del idioma y NO DEBE traducir indicativos, localizadores ni frecuencias.

- **CUANDO** el idioma es ingles **ENTONCES** los numeros usan el formato ingles.
- **CUANDO** se muestra un indicativo **ENTONCES** aparece sin cambios.

#### Requisito: Idiomas extensibles
El sistema DEBE permitir anadir un idioma con solo un fichero de textos y su registro.

- **CUANDO** se anade el fichero de un idioma nuevo y se registra **ENTONCES** aparece en el selector sin cambiar vistas ni scripts.
- **CUANDO** el idioma esta incompleto **ENTONCES** los textos faltantes salen en espanol.

#### Requisito: Control de calidad de traducciones
El sistema DEBE comprobar automaticamente que espanol e ingles tienen las mismas claves y marcadores.

- **CUANDO** falta una clave en ingles **ENTONCES** la bateria de pruebas falla e indica la clave.
- **CUANDO** una traduccion pierde un marcador **ENTONCES** la bateria de pruebas falla e indica la clave.

#### Requisito: Plurales por idioma
El sistema DEBE aplicar las reglas de plural del idioma activo.

- **CUANDO** se muestra "1 contacto" o "3 contactos" **ENTONCES** se usa la forma correcta del idioma.

#### Requisito: Idioma de la aplicacion de escritorio
El sistema DEBE ofrecer en escritorio y movil un selector real de idioma con los idiomas disponibles.

- **CUANDO** el usuario elige idioma en la configuracion de escritorio **ENTONCES** los textos de la interfaz se actualizan tras reiniciar o, si es posible, al instante.
- **CUANDO** el idioma guardado no existe **ENTONCES** se usa espanol.

---

# PARTE B — COMO (tecnico)

## Contexto Tecnico

### Hallazgos de la investigacion

- **Servicio (app de casa):** ya tiene `AddLocalization`, `AddViewLocalization`, `AddDataAnnotationsLocalization`, `UseRequestLocalization` con es (defecto) y en, ruta con prefijo `{cultura:regex(^(es|en)$)}` y recursos `Resources/RecursoCompartido.es.resx` y `.en.resx` (182 claves cada uno). `Views/_ViewImports.cshtml` inyecta `IViewLocalizer Localizer` y `IStringLocalizer<RecursoCompartido> L`; hay 261 apariciones de `L["` en las vistas (verificado). La ruta con prefijo y la lista de culturas soportadas (es, en) estan fijas en `Program.cs` del Servicio (`culturasSoportadas`, restriccion de ruta `^(es|en)$`), por lo que anadir un idioma exige tocar codigo hoy.
- **JS del Servicio:** `_LayoutApp.cshtml` construye `window.i18n` con unas 32 claves (32 llamadas a `.Replace` verificadas) escribiendo cada texto con `.Replace("'", "\\'")`: solo escapa la comilla simple, no barras invertidas ni saltos de linea (riesgo de rotura de script y de inyeccion si un texto contiene esos caracteres). El resto de textos de `wwwroot/js/*.js` (por ejemplo `operacion.js`, `logbook.js`, `dxcc.js`) siguen fijos en espanol: `textContent = 'Importando...'`, `'Creando backup...'`, `'Error: ' + err`.
- **Web publica:** `Program.cs` no registra localizacion; `_ViewImports.cshtml` no inyecta localizadores; `_Layout.cshtml` fija `<html lang="es">` y el menu en espanol (por ejemplo `Inicio`, `Logbook`, `Operadores`, `Mapa`). 12 carpetas de vistas (unas 4005 lineas), 96 usos de `ErrorMessage`/`Display` en modelos y viewmodels y 13 mensajes de `TempData`/`ModelState`/`BadRequest` en controladores. No hay ficheros `.resx` en la Web.
- **JS de la Web:** 9 scripts (`controlRemoto.js`, `satelites.js`, `solarDashboard.js`, `espectroRadio.js`, `herramientas.js`, `estadisticas.js`, mapas...) con textos fijos; `espectroRadio.js`, `herramientas.js`, `satelites.js` y `solarDashboard.js` existen duplicados en Servicio y Web con diferencias (en `herramientas.js` ya difieren).
- **Escritorio:** `ConfiguracionGeneral.IdiomaInterfaz` ("es") se edita en `VentanaConfiguracion.axaml` como cuadro de texto libre (`Text="{Binding IdiomaInterfaz}"`) y solo se lee y escribe en `ConfiguracionViewModel`: no hay ningun otro uso en Escritorio (verificado). Hay 17 ViewModels y 12 vistas `.axaml`. Movil: `IdiomaInterfaz` no aparece en el proyecto Movil (verificado).
- `DEUDA.md` registra "Textos hardcoded en espanol en wwwroot/js (Art. 1)" con solucion propuesta "diccionario i18n JS".

### Decisiones tomadas (opciones recomendadas)

| Decision | Eleccion |
|---|---|
| Mecanismo web | `IViewLocalizer` y `IStringLocalizer` con ficheros `.resx` por idioma (el estandar del stack, igual que el Servicio) |
| Recursos de la Web | Ficheros propios `Resources/RecursoWeb.*.resx`; no se mueven los del Servicio (Art. 5). El vocabulario comun se unifica despues (DEUDA) |
| Seleccion de idioma en la Web | Cookie de cultura estandar, mas cabecera del navegador, mas preferencia del perfil; sin prefijo en la ruta (a diferencia del Servicio) para no romper enlaces existentes |
| Diccionario de scripts | Un endpoint por idioma genera un JSON desde las claves de recursos con prefijo `js.`, con cache y ETag; el layout deja de escribir textos dentro de la pagina |
| Libreria de scripts | `RA.i18n.t(clave, valores)` y `RA.i18n.plural(clave, n)` en JS propio y vanilla (sin librerias); formatos con `Intl` del navegador |
| Idiomas | es (defecto), en (obligatorio) y registro preparado para pt, ca, gl y eu (ficheros vacios que caen al espanol, con bandera `Visible=false` hasta su revision humana). El registro `IdiomasDisponibles` es la unica fuente: de el salen el selector, las culturas soportadas de `UseRequestLocalization` y la restriccion de la ruta con prefijo del Servicio |
| Respaldo | Cadena: idioma pedido, luego espanol; nunca se muestra una clave |
| Persistencia | Cookie; con sesion iniciada se guarda en la preferencia de usuario (la columna `preferencias_ui` del PRP de temas; si aun no existe, solo cookie) |
| Escritorio | Selector real de idioma con la misma lista; textos de Avalonia por recursos del proyecto compartido (Fase 7) |
| Traducciones nuevas | Las redacta Claude en espanol e ingles; pt, ca, gl y eu quedan como estructura, y su redaccion pasa a revision humana (PENDIENTES) |

### Arquitectura Afectada

- **Capa Compartido:** nuevo `IdiomasDisponibles` (lista de culturas, idioma por defecto y cadena de respaldo) y utilidades de reglas de plural. Sin dependencias nuevas.
- **Capa Dominio:** sin cambios; `ConfiguracionGeneral.IdiomaInterfaz` ya existe.
- **Web publica:** registro de localizacion, `RecursoWeb` con sus `.resx`, `_ViewImports` con localizadores, migracion de las 12 carpetas de vistas, `DataAnnotationsLocalization`, selector de idioma, endpoint del diccionario y `ra-i18n.js`, migracion de los 9 scripts, `lang` dinamico.
- **Servicio:** endpoint del diccionario, sustitucion de `window.i18n` manual por el diccionario, migracion de los 13 scripts de `wwwroot/js`, y `Program.cs` con culturas soportadas y restriccion de ruta derivadas de `IdiomasDisponibles`.
- **Escritorio y Movil:** recursos y selector (Fase 7).
- **Infraestructura:** sin cambios.

### Modelo de Datos

Sin tablas nuevas. La preferencia de idioma se guarda en cookie y, con sesion, en `usuarios.preferencias_ui` (columna jsonb nulable definida en el PRP `prp-sistema-temas-ux`, verificada contra `SCHEMA.md`). Si ese PRP no esta aplicado, se usa solo cookie; no hay migracion propia. La clave `idioma` entra en el limite de 4 KB del objeto.

### Integraciones

- Ninguna externa. Sin servicios de traduccion en linea.
- Posibles paquetes: ninguno nuevo (la localizacion es parte de ASP.NET).

### Contrato de Errores

| Escenario | Codigo HTTP | Mensaje / cuerpo |
|-----------|-------------|------------------|
| Idioma pedido no soportado (parametro o cookie) | 200 | Se usa espanol y se corrige la cookie |
| Diccionario de un idioma inexistente | 404 | "Idioma no disponible" |
| Peticion de diccionario con cabecera de version vigente | 304 | Sin cuerpo |
| Error interno | 500 | Mensaje generico traducido, detalle en log con CorrelationId |

### Delta de arquitectura

**Arquitectura vigente afectada:** `ARQUITECTURA.md` (verificado el 2026-11-23: no existe todavia; lo crea `prp-saneamiento-tecnico`. Si ya existe al archivar este PRP se actualiza; si no, se crea con la arquitectura vigente mas este delta).

- **AÑADIDO:** `IdiomasDisponibles`, `RecursoWeb` y sus ficheros de recursos, `ra-i18n.js`, endpoint del diccionario de scripts (Servicio y Web), selector de idioma, test de escaneo de literales y test de paridad de claves, herramienta de cobertura, modo de claves visibles y prueba de pseudo-localizacion, ADR de localizacion con recursos y diccionario de scripts (numero provisional ADR-013; varios PRP proponen el mismo numero, se asigna el siguiente libre al archivar).
- **MODIFICADO:** `Program.cs` de la Web (localizacion), `_ViewImports.cshtml` y `_Layout.cshtml` de la Web, vistas y scripts de las dos webs, `_LayoutApp.cshtml` (diccionario seguro), `Program.cs` del Servicio (culturas y ruta desde el registro), `VentanaConfiguracion` (selector real).
- **ELIMINADO:** nada; el `window.i18n` manual se sustituye pero el codigo viejo se conserva hasta aprobacion (borrado propuesto en `PENDIENTES.md`).

Invariantes: sin servicios externos; sin claves visibles; textos de usuario siempre escapados al entregarse a scripts (el diccionario se serializa como JSON con el serializador del framework, nunca se concatena en la pagina); no contradice ADR-001 a ADR-008 (no cambia capas ni contextos; mantiene la separacion Web publica y Servicio local de ADR-007, cada una con sus recursos).

---

## Blueprint (Fases)

### Fase 0: Linea base
**Objetivo:** Proteger lo que ya funciona (Art. 5 y 7).
**Entregable:** `docs/specs/i18n.md` con el comportamiento actual de la app de casa; tests de caracterizacion de la seleccion de cultura del Servicio y de las vistas principales; inventario de literales (vistas y scripts) en un informe.

### Fase 1: Infraestructura de idiomas
**Objetivo:** Mecanismo comun y controles de calidad.
**Entregable:** `IdiomasDisponibles` (con bandera de visibilidad y autoglotonimo de cada idioma), test de paridad de claves y marcadores, test de escaneo de literales con lista de excepciones, reglas de plural, pt/ca/gl/eu registrados con ficheros que caen al espanol, herramienta de cobertura por idioma, modo de claves visibles para desarrollo y prueba de pseudo-localizacion (texto alargado con acentos).
**Depende de:** Fase 0

### Fase 2: Diccionario de scripts
**Objetivo:** Textos de scripts por canal seguro.
**Entregable:** endpoint de diccionario con ETag, `ra-i18n.js` con sustitucion de valores y plurales, conjunto minimo embebido, sustitucion del `window.i18n` del Servicio sin perder claves actuales, `Program.cs` del Servicio con culturas y ruta derivadas del registro; pruebas con comillas, barras y saltos de linea.
**Depende de:** Fase 1

### Fase 3: Web publica, vistas
**Objetivo:** Traducir la web publica.
**Entregable:** localizacion registrada, `RecursoWeb` es/en, vistas migradas por area (inicio y cabecera, logbook, operadores, foro, cuenta, estadisticas, utilidades, control remoto, claves), `lang` dinamico y `lang` por fragmento en otro idioma, direccion de texto preparada, selector visible en cabecera y pie con cada idioma en su propio idioma, y cookie.
**Depende de:** Fase 1

### Fase 4: Validacion, errores y mensajes
**Objetivo:** Que nada quede en espanol fijo en el servidor.
**Entregable:** mensajes de validacion (96 puntos), `TempData`/`ModelState` y respuestas de error traducidos, pagina de error traducida, mensajes de servidor con codigo de mensaje traducidos en cliente por su codigo y deteccion de textos que llegan ya en espanol desde `Dominio` o librerias; correos o avisos del sistema traducidos si existen (no verificado que la Web envie correos).
**Depende de:** Fase 3

### Fase 5: Scripts de las dos webs
**Objetivo:** Migrar los textos de los scripts al diccionario.
**Entregable:** scripts del Servicio (13 ficheros en `wwwroot/js`) y de la Web (9) sin literales fuera de excepciones; atajos e iconos que no dependan de una letra del idioma; scripts duplicados unificados donde sea seguro o con claves comunes.
**Depende de:** Fases 2 y 3

### Fase 6: Formatos y preferencia en perfil
**Objetivo:** Fechas, numeros, frecuencias y persistencia por usuario.
**Entregable:** helpers de formato por idioma, nombres de modos, bandas y entidades DXCC en el idioma del usuario con respaldo en ingles (datos es/en en fichero), preferencia de idioma en perfil (clave `idioma` de `preferencias_ui`, si existe la columna) con la regla de resolucion cookie/perfil, deteccion por navegador, revision de desbordes con la prueba de pseudo-localizacion.
**Depende de:** Fase 5

### Fase 7: Escritorio y Movil
**Objetivo:** Selector real y recursos de textos.
**Entregable:** lista de idiomas en la configuracion, recursos compartidos para las vistas de Avalonia (por paneles, los de mayor uso primero), el resto pasa a DEUDA con inventario.
**Depende de:** Fase 1

### Fase 8: Cierre
**Objetivo:** Documentar.
**Entregable:** ADR de localizacion, `docs/specs/i18n.md`, guia "como anadir un idioma" con informe de cobertura, `ARQUITECTURA.md`, CHANGELOG.md, ESTRUCTURA.md.
**Depende de:** Fases 6 y 7

---

## Pre-Mortem

1. **Riesgo tecnico:** el volumen (unas 4000 lineas de vistas y unos 700 literales de scripts) hace que se escapen textos o se rompa algun script al migrar, y la web publica queda a medias entre dos idiomas.
2. **Riesgo funcional:** una traduccion al ingles cambia el sentido o pierde un marcador y muestra datos incorrectos (por ejemplo una cantidad en el sitio equivocado).
3. **Riesgo operativo:** el diccionario de scripts cacheado por el navegador queda desfasado tras una actualizacion, o el cambio de cultura por cookie rompe enlaces compartidos y el posicionamiento de la web publica.

**Mitigaciones:**
- Riesgo 1: migrar por area con el test de escaneo como puerta (la lista de excepciones es explicita y revisada); tests de humo de cada vista en es y en; migracion de scripts de uno en uno con prueba de carga.
- Riesgo 2: test de marcadores identicos en es y en (la revision del ingles por el usuario es una comprobacion asumida correcta y anotada en `PENDIENTES.md`, Regla 4); revision del ingles por el usuario en `PENDIENTES.md`; los marcadores se nombran (por ejemplo `{cantidad}`), no por posicion.
- Riesgo 3: ETag que incluye la version de la aplicacion; sin prefijo de idioma en la ruta para no romper enlaces existentes; el idioma se negocia sin redirecciones; el prefijo con `hreflang` queda como idea futura.

---

## Ampliaciones propuestas (3 rondas)

### Ronda 1 — Lo que falta
1. Selector de idioma visible en cabecera y en el pie, con el nombre del idioma en su propio idioma.
2. Informe de cobertura de traduccion por idioma (porcentaje de claves traducidas) en la guia del desarrollador.
3. Plurales y concordancia por idioma, con una funcion unica para scripts y vistas.
4. Formatos regionales de fecha, hora, numero y frecuencia con las utilidades del navegador y del servidor.
5. Pagina de error y correos o avisos del sistema traducidos.

### Ronda 2 — Lo que se escapa a otros
1. Etiqueta `lang` correcta en cada fragmento (para lectores de pantalla) y atributo de direccion preparado por si llega un idioma de derecha a izquierda.
2. Alfabeto fonetico y abreviaturas de radioaficion (Q, 73, RST) con glosario traducible, porque no se traducen igual en cada pais.
3. Nombres de modos, bandas y entidades DXCC en el idioma del usuario (con el nombre ingles como respaldo).
4. Tamano de texto y longitud: las traducciones son un 30 % mas largas; revisar desbordes en botones y tablas.
5. Atajos de teclado e iconos que no dependan de una letra del idioma.

### Ronda 3 — Lo que nadie ha pensado
1. Modo "claves visibles" para desarrollo (muestra la clave en vez del texto) que permite ver que falta.
2. Importar traducciones aportadas por la comunidad como paquete de datos (sin codigo) con validacion de claves y marcadores; encaja con el PRP de plataforma.
3. Aviso legal y de licencia por pais en el idioma correspondiente (relacionado con compliance regulatorio).
4. Deteccion de textos dinamicos que llegan ya en espanol desde el servidor (mensajes de `Dominio` y de librerias) para traducirlos por codigo de mensaje.
5. Prueba de "pseudo-localizacion" (texto alargado con acentos) para detectar desbordes y literales fijos sin necesitar traductor.

**Se incorporan al alcance:** R1 puntos 1 a 5 (Fases 3, 4 y 6); R2 puntos 1, 3, 4 y 5 (Fases 3, 5 y 6); R3 puntos 1, 4 y 5 (Fases 1 y 5).
**Pasan a PRP futuro (ROADMAP):** R2 punto 2 (glosario de radioaficion, depende de contenido humano), R3 puntos 2 y 3 (paquetes de la comunidad, con el PRP de plataforma y accesibilidad; avisos legales por pais, con compliance).

**Escenarios de las ideas incorporadas (completan el Delta):**

- **CUANDO** el usuario abre el selector de idioma **ENTONCES** ve cada idioma escrito en su propio idioma.
- **CUANDO** se ejecuta la herramienta de cobertura **ENTONCES** informa del porcentaje traducido por idioma.
- **CUANDO** un fragmento esta en otro idioma que la pagina **ENTONCES** lleva marcada su lengua para los lectores de pantalla.
- **CUANDO** se muestra un modo, banda o entidad **ENTONCES** sale en el idioma del usuario con respaldo en ingles.
- **CUANDO** la traduccion alarga un boton o una tabla **ENTONCES** la prueba de pseudo-localizacion detecta cualquier desborde.
- **CUANDO** el desarrollador activa el modo de claves **ENTONCES** ve las claves en lugar de los textos.
- **CUANDO** el servidor devuelve un mensaje con codigo **ENTONCES** la interfaz lo muestra traducido por su codigo.

---

## Verificacion de Implementacion

- **Calidad de codigo:** compila sin errores ni warnings nuevos; sin `var`; null safety; metodos publicos con `/// <summary>`; JS con `'use strict'`.
- **Funcionalidad:** cumple todos los Criterios de Exito de la Parte A.
- **Testing:** unitarios (reglas de plural, cadena de respaldo), de paridad de claves y marcadores, de escaneo de literales, e integracion (cultura por cookie y cabecera, diccionario con ETag); todos pasan (`dotnet test`); el test flaky conocido de IA no cuenta como regresion.
- **Convergencia:** el bucle (Paso 4.5) cerro con 0 escenarios del delta sin cubrir y 0 tests rojos.
- **Spec y arquitectura vivas:** `docs/specs/i18n.md` y `ARQUITECTURA.md` sincronizados; `lint_specs.py` sin errores.
- **Integracion:** localizacion registrada en Web y Servicio; selector visible; `DEUDA.md` actualizada con lo que no cabe (vistas de escritorio restantes).
- **Seguridad:** `/project:seguridad`; textos de usuario escapados en scripts; sin servicios externos de traduccion.
- **Documentacion:** CHANGELOG.md, ESTRUCTURA.md, ADR de localizacion, guia de idiomas.
- **Consistencia de nombrado** entre capas (Art. 23) e i18n aplicado (Art. 1).

---

## Aprendizajes

> Se llena DURANTE la implementacion. No borrar.

### Gotchas
- `window.i18n` del Servicio solo escapa comillas simples: una barra invertida o un salto de linea en un texto rompe el script.
- Los scripts `espectroRadio.js`, `herramientas.js`, `satelites.js` y `solarDashboard.js` estan duplicados entre Servicio y Web.
- Un fichero embebido `algo.en.json` el SDK lo trata como recurso de la cultura `en` (ensamblado satelite) y no queda en el manifiesto: nombrarlo con guion (`algo-en.json`).
- El escaner de vistas ignoraba los bloques de codigo Razor: las regiones ITU de dos vistas estaban fijas en un `switch`. Lo cubre `EscanerBloquesDeCodigoTests`.
- Dos claves de `.resx` que solo difieren en mayusculas (`Plat_Cod_Formato`/`Plat_Cod_formato`) pierden una en silencio.

### Anti-Patrones Descubiertos
- Selector de idioma de escritorio como texto libre sin efecto.

### Soluciones Utiles
- Binding de textos en Avalonia independiente del `DataContext`: `{Binding [Clave], Source={x:Static txt:TextosEscritorio.Instancia}}` (funciona con enlaces compilados y dentro de plantillas).
- Descubrir los recursos por patron (`Recurso*.es.resx`) en la prueba de paridad evita que un recurso nuevo se quede sin control.
