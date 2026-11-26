# PRP: Sistema de temas y diseno de interfaz (Escritorio, app de casa, Web publica y Movil)

**Fecha:** 2026-11-23
**Autor:** Claude (con Felipe Costales)
**Estado:** Borrador (decisiones tomadas con las opciones recomendadas, Regla 1 del proyecto)
**Construccion:** Fases 0 a 8 construidas (Fases 5 a 8 el 2026-11-26, ver ADR-031 y `CHANGELOG.md`); sin archivar (falta el sync final del bucle)
**Veredicto:** go
**Proyecto:** RadioAficionado

---

# PARTE A — QUE (sin tecnologia)

## Objetivo

Que todas las pantallas del producto (aplicacion de escritorio, aplicacion de casa en el navegador, web publica y movil) se vean coherentes, se puedan leer con comodidad en cualquier condicion de luz y de vision, y permitan elegir entre varios temas visuales con cambio inmediato, recordados para cada usuario, con "azul claro" como tema de partida. Que toda pantalla explique por si misma que hacer (ayuda, estados vacios, de carga y de error), que haya atajos de teclado descubribles y una primera ejecucion guiada.

## Por Que

| Problema | Solucion |
|----------|----------|
| Todas las interfaces son oscuras con colores verde neon y rojo fijos; no hay eleccion | Ocho temas mas un modo automatico, con azul claro por defecto |
| Los colores estan sueltos en las hojas de estilo y en las vistas de escritorio (centenares de valores fijos): cambiar de aspecto exige tocar todo | Un unico catalogo de valores con nombre por funcion (fondo, texto, estado, dato); las vistas solo usan nombres |
| Quien tiene baja vision, sensibilidad a la luz o daltonismo no puede operar con comodidad | Temas suaves para los ojos, de alto contraste (AAA) y para daltonismo; el estado nunca depende solo del color |
| El sistema operativo del usuario pide modo oscuro, mas contraste o menos movimiento y la app lo ignora | La app respeta esas preferencias del sistema y permite anularlas |
| Waterfall, graficos y mapas tienen colores propios que chocan con cualquier tema nuevo | Paletas de datos propias de cada tema (tambien aptas para daltonismo) |
| Las pantallas nuevas se disenan cada una a su manera | Biblioteca de componentes comunes con ayuda, estados vacio/carga/error y atajos |
| Un usuario nuevo no sabe por donde empezar | Recorrido inicial opcional y ayuda contextual en cada pantalla (Art. 12) |

## Criterios de Exito

- [ ] Hay 8 temas base seleccionables (azul claro, oscuro, suave oscuro, suave calido, contraste claro, contraste oscuro, daltonismo claro, daltonismo oscuro), 2 temas especiales (sala nocturna y proyector, Fase 7) y la opcion "automatico"; el tema de partida es azul claro.
- [ ] El 100 % de los pares texto/fondo de cada tema (base y especiales) cumple contraste 4,5:1 (7:1 en los dos temas de alto contraste) y el 100 % de los bordes y controles cumple 3:1; lo verifica un test automatico que falla si un tema los incumple. Los "pares declarados" son los de la lista de pares de cada `DefinicionTema` (texto/fondo, texto de estado/superficie de estado, borde/fondo, acento/fondo).
- [ ] Tras la migracion hay 0 colores fijos en vistas, hojas de estilo y codigo de controles fuera del catalogo (linea base verificada el 2026-11-23: 386 lineas con colores hexadecimales en las hojas de estilo web, 440 atributos de color hexadecimal en las vistas de escritorio de los que 347 son `Background`/`Foreground`, 73 en las vistas de movil, y colores en codigo en `ControlWaterfall.cs`); lo verifica un test de escaneo que cubre todos los atributos de color y no solo `Background`/`Foreground`.
- [ ] El cambio de tema se aplica en menos de 200 ms en la web y menos de 500 ms en escritorio, sin reiniciar ni recargar, incluido waterfall, graficos y mapas; la unica excepcion es una zona que no pueda recolorearse en caliente (se redibuja completa en menos de 1 s, ver Casos Limite) y se mide y anota en el informe.
- [ ] El tema elegido sobrevive al 100 % de los reinicios y, en la web, 0 parpadeos del tema equivocado antes del primer pintado.
- [ ] En los temas suaves ningun fondo ni texto es blanco o negro puro y la saturacion de las superficies no supera el 35 %.
- [ ] En los temas de daltonismo, los estados correcto y error (el par que el daltonismo confunde) se distinguen por una razon de luminosidad mayor o igual a 3:1 entre sus colores y los cuatro estados (correcto/aviso/error/info) llevan siempre icono o texto distinto (100 % de los estados de las pantallas existentes). Cuatro niveles de luminosidad a 3:1 entre todos a la vez no caben junto con el contraste 4,5:1 contra el fondo, por eso la exigencia de luminosidad se limita a ese par y el resto se distingue por icono o texto.
- [ ] El 100 % de las pantallas existentes y nuevas tiene texto de ayuda y estado vacio, de carga y de error.
- [ ] Un usuario nuevo completa el recorrido inicial en 90 s o menos y puede saltarlo en cualquier paso.
- [ ] Con "reducir movimiento" activo en el sistema, 0 animaciones no esenciales.

**Criterios como escenario:**

- [ ] **CUANDO** el usuario elige un tema **ENTONCES** toda la pantalla, incluidos waterfall, graficos y mapas, cambia al instante y la eleccion se recuerda.
- [ ] **CUANDO** el usuario no ha elegido nada **ENTONCES** ve azul claro.
- [ ] **CUANDO** el usuario elige "automatico" y su sistema pasa a modo oscuro **ENTONCES** la app cambia a oscuro sin recargar.
- [ ] **CUANDO** el sistema pide alto contraste o colores forzados y el usuario no ha elegido tema **ENTONCES** se aplica el tema de contraste que corresponde.
- [ ] **CUANDO** una pantalla no tiene datos **ENTONCES** muestra un mensaje que explica por que esta vacia y que hacer.
- [ ] **CUANDO** el usuario activa el tema sala nocturna o proyector **ENTONCES** se aplica con las mismas garantias de contraste (4,5:1) y cambio en caliente que los temas base.

## Restricciones

- Sin recursos descargados de internet en tiempo de ejecucion (Art. 4): fuentes, iconos y estilos son locales. Unica excepcion ya existente y no nueva: las teselas de los mapas (datos cartograficos de un proveedor externo, ver Hallazgos); este PRP no anade ninguna y se anota en `PENDIENTES.md` la decision de alojarlas en local o aceptar la excepcion.
- No se elimina ninguna funcionalidad existente ni los nombres de color actuales de las hojas de estilo (Art. 5); se mantienen como alias hasta una limpieza aprobada.
- Primer (licencia MIT) se usa como referencia de estructura de valores y de temas, con su aviso de licencia en el producto; OpenWebRX+ (AGPL) solo como inspiracion de ideas: no se copia ni una linea de su codigo ni sus tablas de colores.
- El estado nunca se comunica solo con color.
- Debe funcionar sin conexion y en Windows, Linux, macOS, Android e iOS (movil con las limitaciones propias).

## Dependencias

- Ninguna previa. Las fases de interfaz de las confirmaciones de QSO y del control de radio usan este sistema; hasta que exista usan los estilos actuales.
- Dependencia posterior: i18n de la web (textos de ayuda traducibles) y plataforma de accesibilidad (atajos configurables).

---

## Comportamiento Esperado

### Flujo Principal

1. El usuario abre la aplicacion por primera vez y ve azul claro; un recorrido breve le ofrece elegir tema (con vista previa), idioma y nivel de ayuda, y se puede saltar.
2. En Ajustes > Apariencia elige entre los temas o "automatico"; ve la vista previa en vivo y confirma o deshace.
3. Ajusta, si quiere, tamano de texto, densidad (comoda o compacta), reduccion de movimiento y contraste forzado.
4. Navega: cada pantalla muestra ayuda corta, y si no hay datos, carga o hay fallo, un estado explicativo con accion (reintentar, configurar).
5. Pulsa "?" para ver los atajos de teclado disponibles en la pantalla actual y una paleta de comandos para saltar a cualquier panel.
6. En la web, al iniciar sesion, el tema y los ajustes de apariencia le acompanan en cualquier dispositivo.

### Casos Limite

- Si el tema guardado ya no existe (version nueva o antigua): se vuelve a azul claro y se avisa.
- Si el sistema pide alto contraste y el usuario ha elegido explicitamente otro tema: manda la eleccion del usuario, con un aviso discreto para cambiar.
- Si falta el valor de un color en un tema: se usa el valor de azul claro y se registra el fallo; nunca queda un texto ilegible.
- Si el navegador no admite alguna preferencia del sistema: se usa el tema elegido o azul claro.
- Si el usuario carga un tema propio con valores que incumplen el contraste: se avisa de los pares que fallan y se permite guardarlo solo con confirmacion.
- Si la zona del waterfall o del mapa no puede recolorearse en caliente: se redibuja completa en menos de 1 s.

---

## Delta de Especificacion

> No existe `docs/specs/interfaz-temas.md`: todo es AÑADIDO. La Fase 0 documenta el aspecto y los colores actuales.

**Spec viva afectada:** `docs/specs/interfaz-temas.md`

### AÑADIDO

#### Requisito: Catalogo de temas
El sistema DEBE ofrecer los temas azul claro (por defecto), oscuro, suave oscuro, suave calido, contraste claro, contraste oscuro, daltonismo claro y daltonismo oscuro, y la opcion automatico.

- **CUANDO** el usuario abre la app sin haber elegido **ENTONCES** ve azul claro.
- **CUANDO** el usuario elige un tema **ENTONCES** se aplica a toda la interfaz y se recuerda.
- **CUANDO** el usuario elige automatico **ENTONCES** el tema sigue la preferencia clara u oscura del sistema.

#### Requisito: Valores con nombre por funcion
El sistema DEBE definir cada color por su funcion (fondo, texto, borde, acento, estados, datos) y NO DEBE usar colores fijos en vistas.

- **CUANDO** se anade una pantalla **ENTONCES** solo usa nombres de color del catalogo.
- **CUANDO** un test de escaneo encuentra un color fijo fuera del catalogo **ENTONCES** el test falla y senala el fichero y la linea.

#### Requisito: Cambio en caliente y persistencia por usuario
El sistema DEBE cambiar de tema sin reiniciar ni recargar y DEBE recordarlo por usuario.

- **CUANDO** el usuario cambia de tema **ENTONCES** el cambio es visible en menos de 200 ms (web) o 500 ms (escritorio).
- **CUANDO** el usuario reinicia la aplicacion **ENTONCES** conserva su tema.
- **CUANDO** el usuario inicia sesion en la web desde otro dispositivo **ENTONCES** recibe su tema guardado.
- **CUANDO** se carga una pagina web **ENTONCES** el tema correcto esta aplicado antes del primer pintado.

#### Requisito: Respeto de las preferencias del sistema
El sistema DEBE respetar modo claro u oscuro, mas contraste, colores forzados y reduccion de movimiento del sistema, y DEBE permitir anularlos.

- **CUANDO** el sistema activa reducir movimiento **ENTONCES** se desactivan animaciones no esenciales.
- **CUANDO** el sistema activa colores forzados **ENTONCES** la interfaz usa los colores del sistema y sigue siendo legible y operable.
- **CUANDO** el usuario fija un tema distinto al del sistema **ENTONCES** manda el del usuario.

#### Requisito: Contraste garantizado
El sistema DEBE garantizar contraste AA en todos los temas y AAA en los de alto contraste.

- **CUANDO** un tema incumple el contraste de algun par declarado **ENTONCES** la bateria de pruebas falla.
- **CUANDO** el usuario carga un tema propio que incumple **ENTONCES** se muestran los pares que fallan y se pide confirmacion.

#### Requisito: Estado no solo por color
El sistema DEBE acompanar siempre el color de un estado con icono o texto.

- **CUANDO** un contacto esta confirmado, pendiente o rechazado **ENTONCES** se distingue sin ver el color (icono o texto).

#### Requisito: Temas suaves para los ojos
El sistema DEBE ofrecer un tema oscuro atenuado y uno claro calido de bajo brillo, sin blancos ni negros puros.

- **CUANDO** el usuario activa un tema suave **ENTONCES** ninguna superficie ni texto es blanco o negro puro.

#### Requisito: Paletas de datos por tema
El sistema DEBE aplicar al waterfall, graficos y mapas una paleta de datos propia de cada tema.

- **CUANDO** cambia el tema **ENTONCES** waterfall, graficos y mapas cambian de paleta sin recargar.
- **CUANDO** el tema es de daltonismo **ENTONCES** las paletas no dependen de distinguir rojo y verde.

#### Requisito: Biblioteca de componentes con estados
El sistema DEBE ofrecer componentes comunes (botones, tarjetas, tablas, formularios, avisos, estados vacio, de carga y de error) usados por todas las pantallas.

- **CUANDO** una pantalla no tiene datos **ENTONCES** muestra el estado vacio con explicacion y accion.
- **CUANDO** una pantalla carga **ENTONCES** muestra el estado de carga sin saltos de diseno.
- **CUANDO** una pantalla falla **ENTONCES** muestra el estado de error con causa y boton de reintento.

#### Requisito: Atajos descubribles y paleta de comandos
El sistema DEBE mostrar los atajos de la pantalla actual y permitir saltar a cualquier panel desde un buscador de comandos.

- **CUANDO** el usuario pulsa "?" **ENTONCES** ve los atajos disponibles.
- **CUANDO** el usuario abre la paleta de comandos y escribe **ENTONCES** ve los paneles y acciones que coinciden y puede ejecutarlos con el teclado.

#### Requisito: Recorrido inicial y ayuda contextual
El sistema DEBE ofrecer un recorrido inicial saltable y ayuda contextual relanzable.

- **CUANDO** el usuario abre la app por primera vez **ENTONCES** se le ofrece el recorrido y puede saltarlo.
- **CUANDO** el usuario lo salta **ENTONCES** no vuelve a aparecer salvo que lo pida desde Ayuda.

#### Requisito: Tamano de texto y densidad
El sistema DEBE permitir ajustar el tamano del texto (hasta 200 %) y la densidad de la interfaz.

- **CUANDO** el usuario sube el texto al 200 % **ENTONCES** ninguna pantalla pierde contenido ni queda sin poder operarse.

#### Requisito: Temas propios importables
El sistema DEBE permitir exportar e importar un tema como fichero.

- **CUANDO** el usuario importa un tema valido **ENTONCES** aparece en la lista y puede activarlo.
- **CUANDO** el fichero es invalido o de origen dudoso **ENTONCES** no se aplica y se explica el motivo.

#### Requisito: Temas especiales
El sistema DEBE ofrecer un tema de sala nocturna (solo tonos rojos tenues) y un tema de proyector (texto grande, brillo alto), ambos con contraste AA.

- **CUANDO** el usuario activa la sala nocturna **ENTONCES** la interfaz no usa blancos ni azules intensos en ninguna pantalla.
- **CUANDO** el usuario activa el proyector **ENTONCES** el texto aumenta y se mantiene el contraste AA.

#### Requisito: Aviso de licencias de terceros
El sistema DEBE incluir los avisos de licencia de los recursos de terceros usados como base.

- **CUANDO** el usuario abre Acerca de **ENTONCES** ve los avisos de licencia de los recursos de terceros.

---

# PARTE B — COMO (tecnico)

## Contexto Tecnico

### Hallazgos de la investigacion

- **Servicio (app de casa):** `src/RadioAficionado.Servicio/wwwroot/css/` tiene `sitio.css` (72 lineas, define variables `--color-*` en `:root`: fondo `#1a1a2e`, acento `#00ff41`, peligro `#ff4444`, etc.), `operacion.css` (910 lineas, 98 hex) y `paneles.css` (1875 lineas, 235 hex). `_LayoutApp.cshtml` usa `body class="bg-dark text-light"` y Bootstrap local; no hay `prefers-*` ni `data-theme`.
- **Web publica:** `src/RadioAficionado.Web/wwwroot/css/sitio.css` (324 lineas, 34 hex) con su propio `:root`; `_Layout.cshtml` fija `<html data-bs-theme="dark">`. La version de Bootstrap del Servicio no esta verificada (la de la Web admite `data-bs-theme`, propio de 5.3).
- **Escritorio (Avalonia 11.2.7):** `App.axaml` fija `RequestedThemeVariant="Dark"` con `FluentTheme` y DataGrid Fluent; 440 atributos de color hexadecimal en `Vistas/*.axaml` (10 paneles y 2 ventanas), de ellos 347 `Background="#..."`/`Foreground="#..."`; 0 usos de `DynamicResource`/`StaticResource`. `Controles/ControlWaterfall.cs` genera su paleta de 256 entradas (negro, azul, verde, amarillo, rojo) y usa colores en codigo.
- **Movil:** `Mobile/App.axaml` tambien fija `Dark`; vistas `PanelLogbookMobile`, `PanelMapaMobile`, `PanelPropagacionMobile`, `VentanaPrincipalMobile` (73 atributos de color hexadecimal). Verificado: `RadioAficionado.Mobile.csproj` usa **Avalonia 12.0.0** (Escritorio usa 11.2.7) y **no referencia `RadioAficionado.Compartido`** (si Dominio, Aplicacion, Infraestructura e Infraestructura.Sqlite); Escritorio y Web si referencian Compartido.
- **Datos:** `wwwroot/js/waterfall.js` (`_generarPaleta`) repite la paleta; `propagacion.js` y otros fijan `rgba(34,197,94,...)` en Chart.js; `mapaQsos.js` y `dxcc.js` usan teselas oscuras de un proveedor externo (`basemaps.cartocdn.com/dark_all`) y `mapa-contactos.js` de la Web usa `tile.openstreetmap.org`: son recursos externos de datos de mapa, ya existentes (no verificado que haya cache sin conexion).
- **Atajos:** solo existen en `operacion.js` (`manejarAtajoTeclado`, fijos) y en el Lanzador; no hay ayuda de atajos. **Accesibilidad hoy:** 28 usos de `aria-` en todas las vistas web y 0 `AutomationProperties` en Avalonia (verificado).
- **Persistencia:** `ConfiguracionGeneral` (JSON local, `%APPDATA%/RadioAficionado/configuracion.json`) tiene `IdiomaInterfaz` pero ningun campo de tema. El perfil web vive en `usuarios` (Identity, Postgres).
- **Referencias:** Primer (MIT) separa valores base y funcionales, y publica claro, oscuro, oscuro atenuado, alto contraste claro/oscuro y daltonismo (`colorblind`, `tritanopia`); su guia exige "solo valores semanticos, nunca crudos" y pares fondo/texto con contraste. Se toma la estructura de nombres y la logica de pares; los valores se calculan y se validan por contraste propio. OpenWebRX+ (AGPL, `htdocs/css/themes.css`) solo cambia dos colores de fondo y degradado por tema: se toma la idea de "tema = pocas variables", sin copiar.

### Decisiones tomadas (opciones recomendadas)

| Decision | Eleccion |
|---|---|
| Fuente unica de los temas | Un catalogo en C# (valores por funcion) del que se generan, en tiempo de ejecucion, la hoja de estilo web y los diccionarios de recursos de Avalonia; sin npm ni generadores externos |
| Tema por defecto | Azul claro, aunque el sistema sea oscuro; "automatico" es una opcion explicita |
| Preferencias del sistema | Con tema sin elegir, `prefers-contrast: more` y `forced-colors` activan un tema de contraste; `prefers-reduced-motion` siempre se respeta |
| Persistencia | Escritorio y app de casa: JSON local por usuario del sistema operativo; en la app de casa el servidor escribe el tema en la etiqueta raiz al renderizar (sin parpadeo); Web: cookie (sin parpadeo) mas columna `preferencias_ui` en el usuario al iniciar sesion. El objeto `preferencias_ui` lo comparten este PRP (claves `tema`, `tamanoTexto`, `densidad`, `movimiento`) y `prp-i18n-web` (clave `idioma`) |
| Componentes web | Un unico origen de CSS y JS comunes enlazado en los dos proyectos web durante la compilacion (sin duplicar); si el empaquetado de un solo fichero lo impide, se copia en compilacion |
| Bootstrap | Se mantiene y se mapea a los valores del catalogo (variables de Bootstrap redefinidas); no se reescribe la interfaz |
| Teselas de mapa | Se mantiene el proveedor actual; el tema aplica un filtro sobre las teselas (y el Servicio alterna variante clara u oscura del mismo proveedor) |
| Tema propio | Importable como fichero de solo datos con suma de control de integridad (no es autenticacion de origen): cada valor se valida como color con formato estricto (hexadecimal) y el fichero no puede superar 64 KB, de modo que no se pueda inyectar CSS ni codigo. "Origen dudoso" significa suma de control invalida, valor que no es color o tamano excedido |
| Atajos | Este PRP define `CatalogoComandos` (comandos y atajos por defecto) y la ayuda de atajos; la reasignacion por el usuario es del PRP de plataforma y accesibilidad |
| Escritorio y Movil | La logica de temas (catalogo, contraste, exportadores) vive en Compartido sin dependencias de Avalonia; cada aplicacion tiene un adaptador fino `ServicioTemas` porque usan Avalonia 11.2.7 y 12.0.0. En la Fase 1 se anade a Movil la referencia a Compartido (es una libreria sin dependencias) |

### Arquitectura Afectada

- **Capa Compartido:** nuevo `CatalogoTemas` con `DefinicionTema` y `PaletaDatos` (valores por funcion, pares de contraste declarados, version del tema), `CalculadorContraste` (WCAG) y exportadores `ExportadorTemaCss` y `ExportadorTemaAvalonia`. Sin dependencias nuevas. Verificado: Escritorio y Web referencian Compartido y Movil no (se le anade la referencia en la Fase 1). Tambien nuevo `CatalogoComandos` (comandos y atajos por defecto).
- **Capa Dominio:** `ConfiguracionGeneral` gana `Tema`, `TamanoTexto`, `Densidad`, `ReducirMovimiento`, `OnboardingCompletado` (valores por defecto: azul-claro, 100, comoda, sistema, false).
- **Servicio:** endpoint de la hoja de estilo de temas, script de arranque (aplica tema antes del primer pintado), `ra-temas.js` (cambio en caliente, evento de cambio para graficos, waterfall y mapas), componentes comunes (estados, ayuda, paleta de comandos, atajos), `ConfiguracionApiController` ampliado con las preferencias de apariencia.
- **Web publica:** mismo `ra-temas.js` y componentes; columna `preferencias_ui` y endpoint autenticado de lectura y escritura de preferencias; sustituir `data-bs-theme="dark"` fijo.
- **Escritorio y Movil:** `ServicioTemas` (adaptador por aplicacion; cambia `RequestedThemeVariant` y diccionarios en caliente), migracion de los 440 atributos de color de Escritorio y 73 de Movil a `DynamicResource`, `ControlWaterfall` con paleta del tema, `ControlEstado` (vacio, carga, error), `AutomationProperties` solo en los controles que este PRP crea o toca (`ControlEstado`, ajustes de apariencia, paleta de comandos); el resto de vistas lo cubre `prp-plataforma-accesibilidad` (Fase 6).
- **Infraestructura:** ninguna salvo la migracion de Identity.

### Modelo de Datos

Verificado contra `SCHEMA.md` (2026-06-12): `usuarios` pertenece a `ContextoIdentidadRadioAficionado` (Postgres, snake_case, con migracion formal `Web/Migrations/20260517112250_Inicial`). La Web no ejecuta `Migrate()`: la aplicacion en produccion sera por SQL revisado y se anota en `PENDIENTES.md`.

| Tabla | Columna | Tipo | Descripcion |
|-------|---------|------|-------------|
| usuarios | preferencias_ui | jsonb, nulo | Tema, tamano de texto, densidad, movimiento; `CHECK (preferencias_ui IS NULL OR octet_length(preferencias_ui::text) <= 4096)` |

Escritorio y app de casa no usan tabla: JSON local de `ConfiguracionGeneral`. Sin cambios en `qsos` ni `activaciones`.

### Integraciones

- Ninguna externa. Recursos de terceros: aviso de licencia MIT de Primer en `NOTICES` y en Acerca de. Fuentes e iconos solo locales (Avalonia ya incluye `Avalonia.Fonts.Inter`).
- Teselas de mapa: se mantienen las existentes; no se anaden proveedores.

### Contrato de Errores

| Escenario | Codigo HTTP | Mensaje / cuerpo |
|-----------|-------------|------------------|
| Preferencias invalidas (tema desconocido, valor fuera de rango) | 400 | Campo y motivo |
| No autenticado al guardar preferencias de la Web | 401 | "No autorizado" |
| Cuerpo de preferencias mayor de 4 KB | 413 | "Preferencias demasiado grandes" |
| Tema propio invalido | 422 | Lista de pares sin contraste o campos ausentes |
| Error interno | 500 | Mensaje generico, detalle en log con CorrelationId |

### Delta de arquitectura

**Arquitectura vigente afectada:** `ARQUITECTURA.md` (verificado el 2026-11-23: no existe todavia; lo crea `prp-saneamiento-tecnico`. Si ya existe al archivar este PRP se actualiza; si no, se crea con la arquitectura vigente mas este delta).

- **AÑADIDO:** `CatalogoTemas`, `DefinicionTema`, `PaletaDatos`, `CalculadorContraste`, `CatalogoComandos`, `ExportadorTemaCss`, `ExportadorTemaAvalonia`, `ServicioTemas` (Escritorio y Movil), `ra-temas.js`, biblioteca de componentes comunes, `ControlEstado`, columna `preferencias_ui`, ADR de catalogo unico de temas con generacion en ejecucion (numero provisional ADR-012; varios PRP proponen el mismo numero, se asigna el siguiente libre al archivar), `NOTICES`.
- **MODIFICADO:** `ConfiguracionGeneral`, `ConfiguracionApiController`, `_LayoutApp.cshtml`, `_Layout.cshtml`, `sitio.css`, `operacion.css`, `paneles.css` (valores fijos pasan a nombres; alias de compatibilidad), `ControlWaterfall`, `waterfall.js`, `App.axaml` y vistas de escritorio y movil.
- **ELIMINADO:** nada (los nombres antiguos quedan como alias; borrado propuesto en `PENDIENTES.md`).

Invariantes: sin npm ni CDN; ningun codigo viaja en un tema (solo colores validados con formato estricto, Art. 6); Dominio sin dependencias de interfaz; no contradice ADR-001 a ADR-008 (no cambia capas ni contextos de datos; la columna nueva respeta ADR-004 porque va en el contexto de identidad).

---

## Blueprint (Fases)

### Fase 0: Linea base
**Objetivo:** Proteger y documentar el aspecto actual (Art. 5 y 7).
**Entregable:** `docs/specs/interfaz-temas.md` con pantallas y colores actuales, inventario de colores fijos (386 lineas web, 440 atributos de Escritorio, 73 de Movil, colores en codigo) y tests de caracterizacion de `ConfiguracionGeneral` y de los endpoints de configuracion.

### Fase 1: Catalogo y contraste
**Objetivo:** Fuente unica de valores y garantia de contraste.
**Entregable:** `CatalogoTemas` con los 8 temas base, `CalculadorContraste`, `CatalogoComandos`, referencia de Compartido en Movil, tests de contraste AA/AAA, de saturacion en suaves y de luminosidad del par correcto/error en daltonismo, y test de validacion de valores de color. Aviso de licencia de Primer.
**Depende de:** Fase 0

### Fase 2: Web (app de casa y Web publica)
**Objetivo:** Temas y cambio en caliente en navegador.
**Entregable:** exportador de hoja de estilo, script de arranque sin parpadeo, `ra-temas.js`, mapeo de Bootstrap, migracion de `sitio.css`, `operacion.css` y `paneles.css` a valores con nombre (con alias), respeto de `prefers-*` y `forced-colors`, columna `preferencias_ui` (migracion de Identity revisada, Art. 15) y endpoint con validacion de entrada y limite de 4 KB.
**Depende de:** Fase 1

### Fase 3: Datos (waterfall, graficos, mapas)
**Objetivo:** Paletas de datos por tema.
**Entregable:** `PaletaDatos` aplicada a `waterfall.js`, Chart.js y Leaflet; evento de cambio de tema; variantes aptas para daltonismo.
**Depende de:** Fase 2

### Fase 4: Escritorio y Movil
**Objetivo:** Mismos temas en Avalonia.
**Entregable:** `ServicioTemas` (adaptador en Escritorio y en Movil), `ExportadorTemaAvalonia`, migracion por paneles de los 440 atributos de color de Escritorio y 73 de Movil, `ControlWaterfall` con paleta, ajustes de apariencia, `AutomationProperties` basicas (las de los controles propios, ver Arquitectura), diseno de movil con zonas tactiles de 44 px minimo y modo una mano.
**Depende de:** Fase 1

### Fase 5: Biblioteca de componentes y estados
**Objetivo:** Componentes comunes y estados vacio/carga/error (Art. 12).
**Entregable:** componentes web y `ControlEstado`; aplicacion a todas las pantallas existentes; textos de ayuda.
**Depende de:** Fases 2 y 4

### Fase 6: Atajos, paleta de comandos y recorrido
**Objetivo:** Descubribilidad.
**Entregable:** catalogo de atajos, ayuda con "?", paleta de comandos, recorrido inicial saltable, tamano de texto y densidad.
**Depende de:** Fase 5

### Fase 7: Extras (ampliaciones incorporadas)
**Objetivo:** Temas propios, vista previa y tema por hora.
**Entregable:** temas especiales sala nocturna (solo tonos rojos tenues) y proyector (texto grande y brillo alto), exportar e importar tema con validacion, vista previa en vivo con deshacer, programacion de tema por hora local o puesta de sol, simulador de daltonismo (protanopia, deuteranopia, tritanopia) activable sobre la pantalla actual, pagina interna de muestrario de componentes.
**Depende de:** Fase 6

### Fase 8: Cierre
**Objetivo:** Documentar.
**Entregable:** ADR de catalogo unico de temas, `docs/specs/interfaz-temas.md`, `ARQUITECTURA.md`, CHANGELOG.md, ESTRUCTURA.md, SCHEMA.md, `NOTICES`, informe de accesibilidad generado por la bateria de pruebas (contrastes por tema).
**Depende de:** Fase 7

---

## Pre-Mortem

1. **Riesgo tecnico:** Avalonia no recolorea en caliente los controles con colores fijos o con estilos Fluent internos, y el cambio de tema deja zonas con el aspecto viejo.
2. **Riesgo funcional:** un tema nuevo deja texto ilegible en una pantalla poco usada (alto contraste, daltonismo) porque la migracion de colores fijos fue incompleta.
3. **Riesgo operativo:** el parpadeo del tema equivocado al cargar, o la columna nueva en Postgres sin migracion aplicada, rompe el inicio de sesion en produccion.

**Mitigaciones:**
- Riesgo 1: migrar panel a panel con una pantalla de muestrario por tema y una comprobacion manual anotada (aspecto asumido correcto y anotado en `PENDIENTES.md`, Regla 4); la logica vive en Compartido y solo el adaptador depende de la version de Avalonia; los controles personalizados leen la paleta del tema; si una zona no recolorea, se reconstruye el panel (coste medido).
- Riesgo 2: test de escaneo que prohibe colores fijos y test de contraste sobre todos los pares; captura de muestrario revisada por el usuario al final (`PENDIENTES.md`).
- Riesgo 3: script de arranque minimo en la cabecera y cookie; la lectura de `preferencias_ui` tolera columna inexistente (valor por defecto) y la migracion se documenta como paso de despliegue diferido.

---

## Ampliaciones propuestas (3 rondas)

### Ronda 1 — Lo que falta
1. Tamano de texto hasta 200 % y densidad comoda o compacta.
2. Vista previa en vivo del tema con boton "deshacer" antes de confirmar.
3. Exportar e importar temas como fichero (solo datos).
4. Paleta de comandos y ayuda de atajos con "?".
5. Pagina interna de muestrario de componentes para revisar todos los temas.

### Ronda 2 — Lo que se escapa a otros
1. Modo "sala de operacion nocturna": luz roja de bajo brillo para conservar la vision nocturna (habitual en estaciones y en campo).
2. Tema automatico por hora local o por puesta de sol segun el localizador de la estacion.
3. Simulador de daltonismo (protanopia, deuteranopia, tritanopia) sobre la pantalla actual para comprobar paletas.
4. Fuente de lectura facil (opcion para dislexia) y espaciado de linea ajustable.
5. Diseno de movil con zonas tactiles de 44 px minimo y modo una mano.

### Ronda 3 — Lo que nadie ha pensado
1. Informe de accesibilidad del producto generado automaticamente (contrastes por tema, cobertura de etiquetas) para anexar al diagnostico.
2. Tema de "proyector" para demostraciones en clubes (alto brillo y texto grande).
3. Limite de brillo para pantallas OLED en uso continuo (desplazamiento sutil contra quemado).
4. Temas publicados por la comunidad con revision de contraste automatica (futuro, requiere la plataforma de extensiones).
5. Modo de captura de pantalla de la estacion con datos sensibles difuminados para compartir (indicativo, ubicacion).

**Se incorporan al alcance:** R1 todas (Fases 5 a 7); R2 puntos 1, 2, 3 y 5 (Fase 7; el 5 en Fase 4); R3 punto 1 (Fase 8) y punto 2 (Fase 7).
**Pasan a PRP futuro (ROADMAP):** R2 punto 4 (fuente de lectura facil, se integra con el PRP de plataforma y accesibilidad); R3 puntos 3, 4 y 5 (temas de la comunidad, antiquemado OLED y captura con datos difuminados).

**Escenarios de las ideas incorporadas (completan el Delta):**

- **CUANDO** el usuario activa la sala nocturna **ENTONCES** la interfaz usa solo tonos rojos tenues, sin blancos, en todas las pantallas.
- **CUANDO** el usuario programa el tema por hora **ENTONCES** cambia solo a la hora indicada sin recargar.
- **CUANDO** el usuario abre el simulador de daltonismo **ENTONCES** ve la pantalla con la simulacion elegida y puede desactivarla.
- **CUANDO** el usuario activa el tema proyector **ENTONCES** el texto aumenta y el brillo sube sin perder contraste AA.
- **CUANDO** el usuario abre el muestrario **ENTONCES** ve todos los componentes en el tema activo.
- **CUANDO** se ejecuta la bateria de pruebas **ENTONCES** se genera un informe de contraste por tema.

---

## Verificacion de Implementacion

- **Calidad de codigo:** compila sin errores ni warnings nuevos; sin `var`; null safety; metodos publicos con `/// <summary>`; JS con `'use strict'`.
- **Funcionalidad:** cumple todos los Criterios de Exito de la Parte A.
- **Testing:** tests unitarios (contraste, catalogo, exportadores) e integracion (preferencias); todos pasan (`dotnet test`); el test flaky conocido de IA no cuenta como regresion.
- **Convergencia:** el bucle (Paso 4.5) cerro con 0 escenarios del delta sin cubrir y 0 tests rojos.
- **Spec y arquitectura vivas:** `docs/specs/interfaz-temas.md` y `ARQUITECTURA.md` sincronizados; `lint_specs.py` sin errores.
- **Integracion:** servicios en DI de Escritorio, Movil y Servicio; migracion de `usuarios` generada y revisada (Art. 15); `SCHEMA.md` actualizado.
- **Seguridad:** `/project:seguridad`; los temas importados no ejecutan codigo y se limitan en tamano; 0 recursos externos nuevos.
- **Accesibilidad:** informe de contraste por tema y revision de teclado en las pantallas principales.
- **Documentacion:** CHANGELOG.md, ESTRUCTURA.md, ADR de catalogo de temas, `NOTICES`.
- **Consistencia de nombrado** entre capas (Art. 23) e i18n aplicado (Art. 1).

---

## Aprendizajes

> Se llena DURANTE la implementacion. No borrar.

### Gotchas
- `_LayoutApp.cshtml` fija `bg-dark text-light` y `_Layout.cshtml` fija `data-bs-theme="dark"`: hay que retirarlos antes de que un tema claro funcione.
- Avalonia: 440 atributos de color fijos en las vistas de Escritorio (347 son `Background`/`Foreground`) impiden el cambio en caliente hasta migrarlos.
- Movil usa Avalonia 12.0.0 y Escritorio 11.2.7: el adaptador de temas se compila por separado.

### Anti-Patrones Descubiertos
- Paleta de waterfall duplicada en C# y en JS; colores de graficos fijos en el codigo de cada grafico.

### Soluciones Utiles
- (pendiente)
