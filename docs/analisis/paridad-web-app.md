# Paridad Web / App: inventario de brechas

**Fecha:** 2026-11-26 · **Objetivo del usuario:** en la Web (https://ham.felcos.es) debe verse lo mismo que en la app. Si el visitante no ha iniciado sesion se ven datos de DEMOSTRACION; si ha iniciado sesion, sus propios datos.

## 1. Regla de datos (implementada)

| Visitante | Que ve | Origen | Banner |
|---|---|---|---|
| Sin sesion | Estacion y libro de demostracion (simulados) | `ProveedorDatosDemoWeb` (en memoria, determinista, sin BD) | Si: "Datos de demostracion" (etiqueta DEMO, texto y enlaces a iniciar sesion/crear cuenta) |
| Con sesion e indicativo valido | Sus contactos (`IndicativoPropio` = su indicativo) | `IRepositorioQso` (Postgres), filtrado a los propios | No |
| Con sesion sin indicativo en el perfil | Estado vacio con enlace al perfil | Nada (no se sustituye por demo) | No |
| Con sesion que pide `?demo=true` en Operacion | Demostracion marcada como explicita | Proveedor demo | Si, con texto "no son tuyos" |

Garantias: la demostracion nunca se escribe en BD, nunca se mezcla con datos reales y el visitante anonimo no provoca ninguna consulta a la base de datos (prueba de integracion con cadena de conexion a un puerto cerrado). El detalle de un QSO (`/Logbook/Detalle/{id}`) solo se abre si el contacto pertenece al visitante (demo o propio); antes cualquiera podia abrir cualquier QSO de la base de datos por su id.

Cambio de comportamiento a destacar: el "Logbook publico", las estadisticas y el mapa dejan de mostrar los contactos de todos los usuarios. Si se quiere mantener un logbook comunitario, ver "Decisiones abiertas".

## 2. Inventario por superficie

### Web (`src/RadioAficionado.Web`, Views/*)
Inicio (landing), Logbook (indice, detalle, mapa), Estadisticas, Operadores (indice, perfil), Foro, Utilidades (herramientas, calculadoras, espectro, propagacion solar, satelites), Cuenta (iniciar sesion, registrar, perfil, editar perfil), Logbook privado (CRUD), ApiKeys, Dispositivos movil, Estacion compartida (indice, mis, registro, operar, unirse, estadisticas), Control remoto (indice, radio). Nuevo: **Operacion** (vista de solo lectura).

### Servicio local (`src/RadioAficionado.Servicio`, Views/*)
Operacion (principal: barra del rig, waterfall, decodificaciones, panel TX y QSO), Logbook, DX Cluster, Propagacion, Satelites y Seguimiento de satelites, DXCC, Activaciones/POTA/SOTA, Contest, Confirmaciones (LoTW/eQSL), Roster, Mapa de QSOs, Mapa vivo, SDR, Espectro, Memorias (+ imprimir), Packet/APRS, Calidad, Calculadoras, Herramientas y herramientas externas, Interoperabilidad, Servicios en linea, Correo/Winlink, Emergencias, Estacion local, Plataforma, Apariencia/Accesibilidad, Demo.

### Escritorio (Avalonia)
VentanaPrincipal, ControlEstado, PanelWaterfall, PanelLogbook, PanelDxCluster, PanelDxcc, PanelPropagacion, PanelSatelites, PanelRoster, PanelContest, PanelActivaciones, PanelConfirmaciones, PanelSdr, PanelAprs, VentanaConfiguracion.

### Modo demo existente (app)
ADR-024: `EstadoModoDemo`/`ServicioModoDemo` (Real, Demo, Reproduccion), conmutadores de audio y libro (`RepositorioQsoDemo` en memoria), `MotorEscenarioDemo` + `CatalogoEscenariosDemo` (7 escenarios deterministas por semilla, periodos de 15 s, 64 estaciones virtuales por escenario), radio simulada `ControlRigSimulado`, `FiltroModoDemo` (409 a toda escritura con salida al exterior), grabacion/reproduccion `.rasesion`, kiosco. ADR-007: la Web publica no graba ni reproduce. La Web **reutiliza solo el motor de escenarios** (`Aplicacion/Demo`, ya referenciado por Web); no referencia nada del Servicio ni de Infraestructura/Demo.

## 3. Matriz de paridad

Leyenda: OK = existe y sigue la regla; NUEVO = construido en este trabajo; PARCIAL = existe pero sin la regla demo/propios; BRECHA = no existe en la Web.

| Funcion de la app | Web hoy | Estado | Notas |
|---|---|---|---|
| Operacion (frecuencia, modo, S-meter, waterfall, decodificaciones) | `/Operacion` | **NUEVO** | Solo lectura, estacion simulada con 7 escenarios; waterfall con la rampa del tema; la Web no controla radio ni transmite. Con sesion: estado del tunel, ultimos contactos y accesos a control remoto/estacion compartida |
| DX Cluster | Panel en `/Operacion` | **NUEVO (demo)** | Spots simulados (15, ventana movil). Con sesion y sin demo no hay spots reales todavia (ver brechas) |
| Logbook | `/Logbook` | **NUEVO (regla)** | Anonimo = demo paginada con filtros; con sesion = propios. Convive con `/LogbookPrivado` (CRUD) |
| Estadisticas | `/Estadisticas` | **NUEVO (regla)** | Mismos graficos (Chart.js local) con datos demo o propios |
| Mapa de QSOs | `/Logbook/Mapa` | **NUEVO (regla)** | Marcadores demo o propios |
| Propagacion / solar | `/Utilidades/Propagacion` | OK | Datos NOAA en tiempo real (no necesita demo) |
| Satelites | `/Satelites` + `/Utilidades/Satelites` | **NUEVO** | Pases de 24 h (SGP4 de la app) con el localizador del perfil o IN80 demo; seguimiento en vivo y rotor siguen en la app |
| DXCC / Awards | `/Dxcc` | **NUEVO (regla)** | Entidades por banda/modo/continente, WAC/WAZ/WAS/VUCC y pendientes; trabajadas (no confirmadas) |
| Contest | `/Contest` | **NUEVO (regla)** | Calendario orientativo + ritmo y sesiones sobre QSO demo o propios |
| Activaciones POTA/SOTA | `/Activaciones` | **NUEVO (regla)** | Solo lectura; demo o propias |
| Roster | `/Roster` | **NUEVO (demo)** | Demo con necesidades; con sesion estado vacio (la Web no oye radio) |
| Calculadoras, herramientas, espectro | `/Utilidades/*` | OK | |
| Control remoto | `/ControlRemoto`, `/EstacionCompartida` | OK | Solo con sesion; es la unica via de control (ADR-005/025) |
| Temas e i18n (es/en) | Layout | OK | Nuevas pantallas usan tokens `--tema-*` y `RecursoDemoWeb` |
| Contest, Activaciones, Confirmaciones, Roster, SDR, Packet/APRS, Memorias, Winlink, Emergencias | No | BRECHA | Dependen del hardware o del servicio local; candidatas a vistas demo de solo lectura |

## 4. Brechas pendientes y siguiente paso (van a DEUDA.md / ROADMAP)

1. **DXCC y premios en la Web** con demo y propios (pagina por entidad, banda, modo; estado confirmado/trabajado).
2. **Satelites demo**: pases simulados y huella (reutilizar `Dominio/Satelites`).
3. **DX Cluster real con sesion**: con sesion y sin demo el panel no muestra spots; hace falta relay del cluster del servicio local o cliente propio en la Web (decidir entre ADR-007 y ADR-027).
4. **Contest / Activaciones / Roster en demo** (lectura): tablas con datos del motor demo.
5. **Waterfall real del usuario** (solo lectura): ya hay relay SDR (`HubRelaySdr`); falta integrarlo en `/Operacion` para el propietario con tunel activo.
6. **Cache de la demo**: el libro demo se regenera una vez al dia por proceso (420 QSOs); si hiciera falta mas carga, precalcular al arrancar.
7. **Aviso en Escritorio/Servicio** de que la Web ofrece la misma vista (enlace "Ver en la web").

## 5. Decisiones abiertas (asumidas segun Regla 4; ver PENDIENTES.md)

- **Logbook comunitario.** Se asumio que "anonimo = demo" sustituye al logbook publico global (privacidad: los QSO de otros usuarios ya no se exponen). Si se desea una vista comunitaria opt-in, abrir PRP.
- **Usuarios con sesion sin QSO propios:** estado vacio con textos de ayuda; la demostracion solo con peticion explicita (`?demo=true` en Operacion).
- **Fechas de la demo** relativas al dia actual (ultimos ~13 meses) para que los graficos "ultimos 12 meses" no queden vacios.
