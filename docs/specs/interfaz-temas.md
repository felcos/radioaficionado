# Especificacion: Temas y colores de la interfaz

> **Linea base (Fase 0 del PRP `prp-sistema-temas-ux`).** Describe el comportamiento ACTUAL de los temas y los colores, incluidas sus carencias conocidas, ANTES de cualquier cambio. Se actualiza al archivar el PRP (bucle Paso 5) con el delta de la Parte A.

**Area:** Interfaz: temas y colores
**Ultima actualizacion:** 2026-11-24 (PRP: prp-sistema-temas-ux, linea base)

---

## Requisito: Un unico aspecto oscuro (carencia conocida)

El sistema DEBE ofrecer hoy un unico aspecto, oscuro, en la app de casa (Servicio) y en la Web publica; no existe seleccion de tema.

### Escenario: App de casa
- **CUANDO** se abre cualquier pantalla de la app de casa
- **ENTONCES** se ve fondo oscuro con acento verde neon, con la etiqueta de cuerpo fijada a `bg-dark text-light` y sin atributo de tema

### Escenario: Web publica
- **CUANDO** se abre cualquier pagina de la Web publica
- **ENTONCES** se ve fondo oscuro azulado con acento azul, con la etiqueta raiz fijada a `data-bs-theme="dark"`

### Escenario: Preferencia de color del sistema
- **CUANDO** el sistema operativo pide modo claro, mas contraste, colores forzados o menos movimiento
- **ENTONCES** la interfaz lo ignora (no hay reglas `prefers-color-scheme`, `prefers-contrast`, `prefers-reduced-motion` ni `forced-colors` en las hojas de estilo)

---

## Requisito: Valores de color de la app de casa

El sistema DEBE definir los colores base de la app de casa como variables `--color-*` en `sitio.css`, mientras el resto de las hojas de estilo mezcla esas variables con valores fijos.

### Escenario: Variables del Servicio
- **CUANDO** se carga `sitio.css` del Servicio
- **ENTONCES** `:root` define fondo `#1a1a2e`, panel `#16213e`, campo `#0f3460`, borde `#333`, texto `#e0e0e0`, texto tenue `#888`, acento `#00ff41`, peligro `#ff4444`, advertencia `#ffd700`, informacion `#00bcd4`, TX `#ff4444` y RX `#00ff41`

### Escenario: Valores fijos fuera de las variables
- **CUANDO** se leen `operacion.css` y `paneles.css`
- **ENTONCES** contienen cientos de colores fijos (hexadecimales y rgba) que no pasan por ninguna variable

---

## Requisito: Valores de color de la Web publica

El sistema DEBE definir los colores base de la Web publica como variables `--ra-*` en su `sitio.css`.

### Escenario: Variables de la Web
- **CUANDO** se carga `sitio.css` de la Web
- **ENTONCES** `:root` define fondo `#0d1117`, secundario `#161b22`, tarjeta `#1c2128`, borde `#30363d`, acento `#58a6ff`, texto `#c9d1d9`, texto suave `#8b949e`, campo `#21262d`, exito `#3fb950` y advertencia `#d29922`

### Escenario: Landing con verde neon
- **CUANDO** se abre la pagina de inicio
- **ENTONCES** los botones y bordes de la portada usan el verde `#00ff41` fijo, fuera de las variables

---

## Requisito: Bootstrap local sin tema propio

El sistema DEBE usar Bootstrap 5.3.3 local en la app de casa y en la Web publica, sin reasignar sus variables a una paleta propia.

### Escenario: Version de Bootstrap
- **CUANDO** se inspeccionan `wwwroot/lib/bootstrap` de ambos proyectos
- **ENTONCES** la version es 5.3.3 (admite `data-bs-theme`), aunque la app de casa nunca lo usaba

### Escenario: Utilidades de color de Bootstrap
- **CUANDO** una vista usa `bg-dark`, `text-light`, `table-dark`, `btn-outline-light` o `border-secondary`
- **ENTONCES** obtiene los colores oscuros por defecto de Bootstrap

---

## Requisito: Colores de graficos, waterfall y mapas

El sistema DEBE pintar graficos, waterfall y mapas con colores escritos en cada fichero de codigo.

### Escenario: Waterfall
- **CUANDO** se crea un waterfall
- **ENTONCES** genera su paleta de 256 colores en el propio `waterfall.js` (negro, azul, cian, amarillo, rojo) y dibuja los cursores TX y RX con `#ff4444` y `#00ff41` fijos

### Escenario: Graficos
- **CUANDO** se crea un grafico de Chart.js (propagacion, indice solar, estadisticas)
- **ENTONCES** sus series, ejes y rejillas llevan colores fijos en el codigo de cada grafico

### Escenario: Mapas
- **CUANDO** se abre un mapa
- **ENTONCES** la app de casa usa teselas oscuras del proveedor CARTO, la Web publica usa teselas de OpenStreetMap, y los colores de bandas y marcadores van fijos en el codigo

---

## Requisito: Preferencias generales sin apariencia (carencia conocida)

El sistema DEBE guardar las preferencias generales en `ConfiguracionGeneral` (JSON local) y exponerlas por `GET` y `POST` en `/api/configuracion/preferencias`, pero hoy NO guarda ningun campo de tema ni de apariencia.

### Escenario: Lectura de preferencias
- **CUANDO** se pide `GET /api/configuracion/preferencias`
- **ENTONCES** devuelve formato de fecha, notas de la estacion, copia de seguridad automatica y maximo de copias

### Escenario: Formato de fecha valido
- **CUANDO** se envia un formato de fecha entre `dd/MM/yyyy`, `MM/dd/yyyy` y `yyyy-MM-dd`
- **ENTONCES** se guarda y la respuesta es correcta

### Escenario: Formato de fecha no valido
- **CUANDO** se envia otro formato de fecha
- **ENTONCES** la respuesta es 400 y no se guarda nada

### Escenario: Campos ausentes
- **CUANDO** se envia un cuerpo con todos los campos nulos
- **ENTONCES** la respuesta es correcta y no cambia ningun valor

### Escenario: Valores por defecto
- **CUANDO** se crea una configuracion nueva
- **ENTONCES** el idioma es `es`, la fecha `dd/MM/yyyy`, las copias automaticas estan activas con maximo 10 y no hay ninguna preferencia de tema

### Escenario: Fichero de una version anterior
- **CUANDO** se carga un JSON de configuracion sin campos de apariencia
- **ENTONCES** se deserializa con los valores por defecto, sin error

---

## Requisito: Sin persistencia de tema por usuario (carencia conocida)

El sistema NO DEBE recordar hoy ninguna eleccion de aspecto, ni en el escritorio, ni en la app de casa, ni en la Web publica (la tabla `usuarios` no tiene columna de preferencias de interfaz).

### Escenario: Reinicio
- **CUANDO** el usuario reabre la aplicacion
- **ENTONCES** ve el mismo aspecto oscuro de siempre, porque no hay nada que recordar

---

## Requisito: Escritorio y movil con tema fijo (carencia conocida)

El sistema DEBE usar hoy un tema oscuro fijo en las aplicaciones Avalonia de escritorio y movil, con colores escritos en cada vista (cifras tomadas del PRP, no verificadas en esta fase).

### Escenario: Escritorio
- **CUANDO** se abre la aplicacion de escritorio
- **ENTONCES** `App.axaml` fija la variante `Dark` y las vistas llevan 440 atributos de color hexadecimal, de ellos 347 `Background` o `Foreground`, sin usar recursos dinamicos

### Escenario: Movil
- **CUANDO** se abre la aplicacion movil
- **ENTONCES** tambien fija `Dark` y sus vistas llevan 73 atributos de color hexadecimal

---

## Requisito: Accesibilidad visual limitada

El sistema DEBE ofrecer hoy muy pocas ayudas de accesibilidad visual en las vistas web.

### Escenario: Etiquetas de accesibilidad
- **CUANDO** se cuentan los usos de `aria-` en las vistas web
- **ENTONCES** son 28 en total (cifra del PRP) y no hay indicador de foco propio ni icono acompanando a los colores de estado

---

## Requisito: Biblioteca de componentes con estados (Fase 5, construida)

El sistema DEBE ofrecer en la app de casa y en la Web publica componentes comunes (tarjetas, avisos, tablas y estados vacio, de carga y de error) que solo usan tokens del tema, y en el Escritorio un `ControlEstado` equivalente.

### Escenario: Estado vacio
- **CUANDO** una zona no tiene datos y llama a `RaEstados.vacio`
- **ENTONCES** muestra titulo, explicacion y, si se pide, un boton de accion (todo insertado como texto)

### Escenario: Estado de carga
- **CUANDO** una zona carga y llama a `RaEstados.cargando`
- **ENTONCES** muestra una caja de altura minima fija con `aria-busy`, sin saltos de diseno, y sin animacion si el movimiento esta reducido

### Escenario: Estado de error
- **CUANDO** una zona falla y llama a `RaEstados.error`
- **ENTONCES** muestra la causa con `role="alert"` y un boton de reintento

---

## Requisito: Recorrido inicial y ajustes compartidos con accesibilidad (Fase 6, construida)

El sistema DEBE ofrecer un recorrido inicial saltable y relanzable en la app de casa, y reutilizar para atajos, ayuda "?", paleta de comandos, tamano de texto, densidad y movimiento los de la accesibilidad (un solo origen).

### Escenario: Primera apertura
- **CUANDO** `OnboardingCompletado` es falso y se abre cualquier pantalla de la app de casa
- **ENTONCES** se ofrece el recorrido de 4 pasos en un dialogo nativo; al terminarlo o saltarlo se guarda `onboardingCompletado` por la API de preferencias y no vuelve a salir

### Escenario: Repetir el recorrido
- **CUANDO** el usuario pulsa "Repetir el recorrido inicial" en Apariencia
- **ENTONCES** se abre desde el primer paso aunque ya estuviera completado

### Escenario: Tamano de texto en el Escritorio
- **CUANDO** el usuario mueve el deslizador de tamano de texto (100 a 200 %) en Configuracion
- **ENTONCES** todas las ventanas se escalan al instante (`ZoomInterfaz`) y el valor se guarda con el resto de la configuracion

---

## Requisito: Temas especiales (Fase 7, construida)

El sistema DEBE incluir en el catalogo los temas `sala-nocturna` (solo tonos rojos tenues) y `proyector` (texto un 25 % mayor y brillo alto), ambos con contraste AA en todos sus pares.

### Escenario: Sala nocturna
- **CUANDO** el usuario activa la sala nocturna
- **ENTONCES** ningun token ni paleta usa blancos ni azules (rojo >= verde >= azul) y los estados siguen distinguiendose por icono y texto

### Escenario: Proyector
- **CUANDO** el usuario activa el proyector
- **ENTONCES** el texto crece un 25 % salvo que el usuario haya elegido un tamano mayor (nunca se multiplican)

---

## Requisito: Temas propios, vista previa y programacion (Fase 7, construida)

El sistema DEBE permitir, en la app de casa, exportar e importar un tema como fichero de solo datos, previsualizarlo con deshacer y programar el cambio por hora local o por puesta de sol.

### Escenario: Importar un tema valido
- **CUANDO** el usuario importa un fichero `ra-tema` con suma de control correcta, colores `#rrggbb`, menos de 64 KB y contraste AA
- **ENTONCES** aparece como `propio-{nombre}` en la lista, se sirve al final de `/temas/temas.css` y puede activarse

### Escenario: Importar un fichero invalido o de origen dudoso
- **CUANDO** la suma no coincide, un valor no es color, el filtro de teselas no esta permitido, falta contraste o el fichero supera 64 KB
- **ENTONCES** no se aplica y la API responde 422 con la lista de motivos (413 si supera el tamano)

### Escenario: Vista previa con deshacer
- **CUANDO** el usuario previsualiza un tema
- **ENTONCES** se aplica sin guardar y una franja ofrece Confirmar (guarda) o Deshacer (vuelve al anterior)

### Escenario: Programacion por hora o por sol
- **CUANDO** la programacion esta activa
- **ENTONCES** el servidor decide el tema que toca (franja local o salida y puesta de sol segun coordenadas o localizador de la estacion), el navegador lo consulta cada minuto y cambia sin recargar

### Escenario: Simulador de daltonismo
- **CUANDO** el usuario elige protanopia, deuteranopia o tritanopia
- **ENTONCES** la pantalla actual se ve con el filtro correspondiente hasta que lo desactiva o cierra la pestana

---

## Requisito: Informe de contraste y avisos de licencia (Fase 8, construida)

El sistema DEBE generar el informe de contraste por tema y mostrar los avisos de licencia de terceros.

### Escenario: Informe
- **CUANDO** se ejecuta la bateria de pruebas o se abre `/api/apariencia/temas/informe-contraste`
- **ENTONCES** se obtiene la razon medida de cada par de cada tema y la bateria falla si alguno incumple

### Escenario: Avisos de licencia
- **CUANDO** el usuario abre `/temas/avisos-licencias` (enlace en Apariencia y en el pie de la Web)
- **ENTONCES** ve el contenido de `NOTICES.md`, con el aviso MIT de Primer

## Notas

- **Inventario de colores fijos medido el 2026-11-24 (antes de migrar):** hojas de estilo del Servicio, 360 colores hexadecimales en 352 lineas (`sitio.css` 19, `operacion.css` 98 lineas y `paneles.css` 235 lineas) y 59 usos de `rgba` (11 y 48); hoja de la Web, `sitio.css` 34 lineas con 35 colores y 5 `rgba`; el PRP citaba 386 lineas web (98 + 235 + 19 + 34), cifra confirmada. El CSS aislado `Views/Shared/_Layout.cshtml.css` de la Web (9 lineas hexadecimales) existe pero ninguna vista lo enlaza.
- **Colores en codigo JavaScript (antes de migrar):** Servicio 58 colores hexadecimales (espectro 24, mapa de QSOs 15, propagacion 5, indice solar 7, operacion 3, DXCC 2, waterfall 2) mas 6 `rgba`; Web 91 colores hexadecimales (estadisticas 51, espectro 24, indice solar 12, mapa de contactos 4) mas 7 `rgba`.
- **Colores en vistas Razor (antes de migrar):** Servicio 25 colores en atributos `style` (espectro, mapa, DXCC, propagacion); Web 65 (control remoto 43, espectro 16, claves de API 4, mapa 2).
- **No verificado por esta fase:** las cifras de Escritorio (440 y 347) y Movil (73) son las del PRP; las mide la Fase 4.
- Cada **Requisito** agrupa un comportamiento de la interfaz. Cada **Escenario** mapea a tests de caracterizacion: `tests/RadioAficionado.Servicio.Tests/Controllers/ConfiguracionApiControllerCaracterizacionTests.cs` (7 tests de los endpoints de preferencias) y `tests/RadioAficionado.Dominio.Tests/Configuracion/ConfiguracionGeneralCaracterizacionTests.cs` (3 tests de valores por defecto y JSON antiguo); los escenarios de aspecto visual no son automatizables y los revisa el usuario (ver `PENDIENTES.md`).
- Las carencias se anotan aqui para que el PRP las convierta en MODIFICADO o ELIMINADO con su "Antes" correcto al archivar.
