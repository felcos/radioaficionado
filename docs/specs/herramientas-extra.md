# Especificacion: Herramientas extra (memorias de radio tipo CHIRP, calculadoras de antena y linea, SatDump y simulador NEC opcionales)

> **Spec viva del PRP `prp-herramientas-extra`.** Describe el comportamiento ACTUAL: la parte 1 es la linea base anterior (que se conserva) y la parte 2 lo construido. Se actualiza al archivar un PRP con delta de herramientas. Todo lo que exige una radio, un SDR, SatDump, un simulador NEC o un fichero real de CHIRP queda en `PENDIENTES.md`.

**Area:** Herramientas (conversor de potencia y distancia entre localizadores, calculadoras de antena y linea de transmision, libreta de memorias de radio, herramientas externas opcionales)
**Ultima actualizacion:** 2026-11-25 (PRP `prp-herramientas-extra`: fases 0 a 5 y 7 construidas; fase 6 construida y opcional)

---

# PARTE 1 — LINEA BASE (antes de este PRP)

## Requisito: Herramientas existentes conservadas

El sistema DEBE conservar el conversor de potencia (dBm, W, mW) y la distancia y azimut entre localizadores (Haversine) de `herramientas.js` y de las vistas `Herramientas` del Servicio y de la Web. No se ha borrado ni modificado ninguno (Art. 5).

### Escenario: Conversor de potencia
- **CUANDO** el usuario escribe dBm, W o mW **ENTONCES** los otros dos campos se recalculan (comportamiento de `herramientas.js`, sin cambios)

### Escenario: Distancia entre localizadores
- **CUANDO** el usuario escribe dos localizadores **ENTONCES** ve la distancia y el azimut (Haversine, sin cambios)

> Nota: `herramientas.js` sigue duplicado en Servicio y Web y los dos ficheros difieren (DEUDA.md). Las formulas nuevas NO se repiten en scripts: viven en el motor de Dominio.

---

# PARTE 2 — LO CONSTRUIDO

## Requisito: Motor de calculo unico

El sistema DEBE calcular dipolo, vertical, yagi, balun, perdidas de linea, ROE, acopladores, bobina de carga, radiales, horizonte, trazador de ROE y comparador de cables con un unico motor en C# puro (`Dominio/HerramientasExtra`), expuesto por API; los scripts solo dibujan entrada y resultado.

### Escenario: Dipolo de 7,1 MHz
- **CUANDO** el usuario calcula un dipolo para 7,1 MHz **ENTONCES** ve la longitud total (20,06 m con factor 0,95), la de cada brazo y las hipotesis usadas (verificado: error menor del 0,2 % contra 468/f pies en 6 frecuencias)

### Escenario: Entrada imposible
- **CUANDO** la frecuencia es menor o igual a 0, la ROE menor de 1, una impedancia no positiva o la longitud resultante menor de 1 cm **ENTONCES** se rechaza con el campo y un codigo traducible (HTTP 400)

### Escenario: Formula, unidades e hipotesis
- **CUANDO** una calculadora devuelve un resultado **ENTONCES** incluye formulas, unidades, hipotesis y avisos (`Calc_Aviso_*`); los resultados de tabla orientativa o extrapolados se marcan como estimacion

## Requisito: Calculadora de yagi

El sistema DEBE proponer longitud y posicion de cada elemento de un yagi de 2 a 6 elementos a partir de una tabla de diseno orientativa.

### Escenario: Yagi de 5 elementos
- **CUANDO** el usuario elige 144,3 MHz y 5 elementos **ENTONCES** ve longitud y posicion de cada elemento, la longitud del boom y la ganancia orientativa, con el aviso de tabla orientativa (longitud ±5 %, ganancia ±1,5 dB)

### Escenario: Mas elementos de los soportados
- **CUANDO** se piden menos de 2 o mas de 6 elementos **ENTONCES** se usa el numero mas cercano y se avisa

## Requisito: Perdidas de linea y ROE

El sistema DEBE calcular la perdida de un cable por tipo, longitud y frecuencia (tabla de catalogo interpolada log-log), la perdida extra por ROE y la potencia en antena, y convertir entre ROE, coeficiente de reflexion y perdida de retorno.

### Escenario: Perdida total con ROE
- **CUANDO** el usuario da cable, longitud, frecuencia, ROE y potencia **ENTONCES** ve perdida adaptada, extra por ROE, total y potencia en antena (formula de perdida total con ROE; coincide con el balance de ondas directa y reflejada con menos de 0,05 dB)

### Escenario: Frecuencia fuera de la tabla del cable
- **CUANDO** la frecuencia sale del rango de la tabla **ENTONCES** se extrapola con la ley de raiz de la frecuencia y se marca como estimacion

### Escenario: ROE desde potencias
- **CUANDO** el usuario da potencia directa y reflejada **ENTONCES** ve la ROE, el coeficiente y la perdida de retorno; una reflejada mayor o igual que la directa se rechaza

## Requisito: Catalogo de cables editable

El sistema DEBE traer cables de serie (RG-58, RG-8X, RG-213, LMR-400 y linea abierta de 450 ohm) con su fuente anotada y permitir anadir o sustituir cables con un fichero JSON del usuario (`cables-usuario.json` en la carpeta de datos), que se recarga al cambiar.

### Escenario: Cable del usuario invalido
- **CUANDO** un cable del fichero no es valido **ENTONCES** se descarta solo ese cable y se avisa; un JSON ilegible se ignora entero

## Requisito: Calculadoras complementarias

El sistema DEBE ofrecer acoplador en L (paso bajo y paso alto), bobina de carga, radiales para verticales (elevados o sobre el suelo), horizonte geometrico y radioelectrico (k = 4/3), trazador de ROE frente a frecuencia a partir de puntos pegados y comparador de dos cables.

### Escenario: Trazador de ROE
- **CUANDO** el usuario pega puntos de ROE medidos **ENTONCES** ve la curva, la frecuencia de mejor adaptacion, la ROE minima y el ancho de banda con ROE menor o igual al limite; las lineas ilegibles se numeran y se ignoran

### Escenario: Comparador de cables
- **CUANDO** el usuario compara dos cables **ENTONCES** ve la diferencia de perdida en dB y la potencia relativa

## Requisito: Calculos guardados

El sistema DEBE guardar un calculo con nombre y notas en un fichero JSON local (no en la BD), reabrirlo con los mismos valores y exportarlo como texto.

### Escenario: Guardar y reabrir
- **CUANDO** el usuario guarda un calculo **ENTONCES** queda en la lista y al abrirlo se restauran tipo y entradas
- **CUANDO** el usuario exporta **ENTONCES** obtiene un texto con entradas, resultados, formulas, hipotesis, avisos y notas

## Requisito: Libreta de memorias

El sistema DEBE crear, editar, agrupar, buscar, ordenar y borrar memorias (frecuencia, modo, duplex, separacion, tonos, DTCS, potencia, notas) en la tabla `MemoriasRadio` de SQLite (Servicio, Escritorio y Movil; excluida de Postgres).

### Escenario: Crear y buscar
- **CUANDO** el usuario crea una memoria valida **ENTONCES** aparece al final de su grupo; **CUANDO** busca por nombre, grupo, notas, modo o frecuencia (coma o punto) **ENTONCES** ve solo las coincidentes

### Escenario: Borrar con deshacer
- **CUANDO** el usuario borra una memoria **ENTONCES** se pide confirmacion y se puede deshacer durante la sesion (hasta 50 borrados)

### Escenario: Validacion
- **CUANDO** una memoria tiene frecuencia no positiva, nombre de mas de 32 caracteres, split sin frecuencia de transmision, tono fuera de 50 a 300 Hz, DTCS no octal o potencia no valida **ENTONCES** se rechaza con campo y codigo (HTTP 400); la BD lo refuerza con CHECK en frecuencia, duplex y tipo de tono

## Requisito: Importacion de memorias

El sistema DEBE importar CSV de CHIRP (lector tolerante por nombre de columna) y su formato propio, validando cada fila, con limite de 5 MB y una importacion a la vez.

### Escenario: Fila invalida
- **CUANDO** una fila es invalida **ENTONCES** se rechaza con numero de linea y motivo y las demas se importan

### Escenario: Columnas desconocidas y huecos
- **CUANDO** hay columnas sin equivalente **ENTONCES** se ignoran y se informan; los huecos de canal vacio de CHIRP no son error

### Escenario: Fuera de las bandas de radioaficion
- **CUANDO** la frecuencia no es de radioaficion **ENTONCES** se importa con aviso y queda marcada

### Escenario: Duplicados
- **CUANDO** hay memorias con la misma frecuencia, modo, separacion y tonos **ENTONCES** el usuario elige omitir, fusionar o importar todo

### Escenario: Limites
- **CUANDO** el fichero supera 5 MB **ENTONCES** HTTP 413; **CUANDO** hay otra importacion en curso **ENTONCES** HTTP 409; **CUANDO** esta vacio o la cabecera es desconocida **ENTONCES** HTTP 400 y el fichero original no se toca

## Requisito: Exportacion de memorias

El sistema DEBE exportar en CSV de CHIRP y en formato propio completo, sin perdida en la ida y vuelta del propio y avisando antes de los campos sin equivalente en CHIRP (grupo, identificador, fecha de creacion, modos desconocidos).

### Escenario: Ida y vuelta
- **CUANDO** el usuario exporta en formato propio y reimporta **ENTONCES** obtiene exactamente las mismas memorias (verificado con 30 memorias con comillas, comas, saltos de linea, split, DTCS, potencia con decimales y nombre vacio)

### Escenario: Rendimiento
- **CUANDO** se exportan o importan 500 memorias **ENTONCES** cada operacion tarda menos de 5 s (medido: menos de 100 ms)

## Requisito: Aplicar una memoria a la radio

El sistema DEBE poner frecuencia y modo de una memoria en la radio activa, verificando antes los limites de la licencia con el modulo de cumplimiento.

### Escenario: Sin radio
- **CUANDO** no hay radio conectada **ENTONCES** la accion esta desactivada con su razon (API: 503)

### Escenario: Fuera de la licencia
- **CUANDO** la frecuencia queda fuera de los limites de la licencia **ENTONCES** se avisa y se pide confirmacion ANTES de cambiar la radio (API: 409); aplicar es sintonizar, no transmitir

## Requisito: Hoja imprimible

El sistema DEBE ofrecer una tabla de memorias agrupadas, legible en una pagina, con los controles ocultos al imprimir.

### Escenario: Imprimir
- **CUANDO** el usuario abre la hoja imprimible y pulsa Imprimir **ENTONCES** obtiene una tabla por grupos con nombre, frecuencia, duplex, modo, tono y notas, sin menus ni botones y con colores del sistema de impresion

## Requisito: Ejecutor de herramientas externas

El sistema DEBE ejecutar las herramientas externas sin shell, con lista de argumentos, ruta absoluta existente, tiempo maximo, salida acotada a 64 KB e interruptor de circuito por herramienta.

### Escenario: Fallos seguidos
- **CUANDO** una herramienta falla 3 veces seguidas (error, tiempo agotado o no arranca) **ENTONCES** se desactiva con mensaje hasta que el usuario la reactive; un exito reinicia la cuenta y una cancelacion no cuenta

### Escenario: Argumentos con caracteres especiales
- **CUANDO** un argumento lleva `&`, `;`, comillas o `$(...)` **ENTONCES** llega tal cual al proceso, sin interpretarse (prueba con el ejecutable real del sistema)

## Requisito: Integracion opcional con SatDump

El sistema DEBE permitir indicar la ruta de SatDump, aceptar su licencia, preparar los parametros de recepcion de un paso (perfiles APT, LRPT y HRPT), lanzarlo en segundo plano y mostrar las imagenes que genere. No se incluye ni se enlaza.

### Escenario: No configurado
- **CUANDO** SatDump no esta configurado, la licencia no esta aceptada o la ruta no existe **ENTONCES** no se lanza nada y se explica como activarlo (HTTP 503)

### Escenario: Preparar y lanzar
- **CUANDO** el usuario pulsa "Preparar recepcion" **ENTONCES** ve satelite, perfil, frecuencia, duracion (paso mas 30 s, entre 60 y 1800 s), cadena de proceso y argumentos exactos; **CUANDO** lanza **ENTONCES** se ejecuta en segundo plano y solo puede haber una recepcion a la vez (HTTP 409)

### Escenario: Resultado
- **CUANDO** termina bien **ENTONCES** las imagenes aparecen en la galeria; **CUANDO** termina con error **ENTONCES** se muestran el motivo y la salida

### Escenario: Galeria segura
- **CUANDO** se pide una imagen **ENTONCES** solo se sirve si esta dentro de la carpeta de su recepcion y tiene extension de imagen (los intentos de salir de la carpeta dan 404)

### Escenario: Limpieza
- **CUANDO** el usuario limpia salidas **ENTONCES** se borran solo las carpetas creadas por esta funcion mas antiguas que los dias configurados (14 por defecto)

## Requisito: Simulador NEC externo opcional

El sistema DEBE generar tarjetas NEC-2 para dipolo, vertical y yagi, enviarlas a un simulador instalado por el usuario con tiempo maximo y mostrar impedancia, ganancia y ROE respecto a 50 ohm.

### Escenario: Desactivado o sin licencia
- **CUANDO** el simulador no esta configurado o no se acepto la licencia **ENTONCES** la funcion esta desactivada y explica como activarla

### Escenario: Tiempo agotado
- **CUANDO** el simulador tarda mas del tiempo maximo **ENTONCES** se cancela, se informa (HTTP 504) y la carpeta temporal se borra siempre

## Requisito: Funcionamiento sin herramientas externas

El sistema DEBE funcionar completo sin SatDump ni simulador: memorias y calculadoras no dependen de ellas y las funciones externas explican como activarse.

### Escenario: Sin herramientas externas
- **CUANDO** no hay ninguna herramienta externa instalada **ENTONCES** memorias y calculadoras funcionan igual y las funciones externas muestran como activarse en lugar de fallar

## Requisito: Descarte de EchoLink

El sistema NO DEBE ofrecer integracion con EchoLink: la pantalla de herramientas externas explica por que (protocolo propietario con validacion de indicativo) y da alternativas abiertas.

### Escenario: Buscar EchoLink
- **CUANDO** el usuario busca EchoLink en la ayuda **ENTONCES** encuentra la seccion que explica por que no esta incluido y las alternativas abiertas (AllStarLink, IRLP y reflectores de voz digital)

## Requisito: Interfaz

El sistema DEBE ofrecer las tres pantallas (Calculadoras, Memorias, Herramientas externas) mas la hoja imprimible, con ayuda corta, ejemplo precargado, estados de vacio, carga y error, textos en es y en (recurso propio `RecursoHerramientasExtra`) y colores solo de los tokens del tema.

### Escenario: Idioma y temas
- **CUANDO** el usuario cambia de idioma o de tema **ENTONCES** las pantallas salen en ese idioma sin claves tecnicas y con los colores del tema activo (sin colores fijos en estilos ni scripts)

### Escenario: Calculadoras publicas
- **CUANDO** un visitante abre las calculadoras de la Web publica **ENTONCES** usa el mismo motor por `/api/calculadoras` sin sesion y con el limite de peticiones de `/api/`; la Web no ofrece memorias ni herramientas externas

## API local (`/api/herramientas`, cabecera `X-Panel-Rig: 1`)

| Grupo | Rutas |
|---|---|
| Calculadoras | `GET calc/tipos`, `POST calc/{tipo}`, `POST calc/exportar`, `GET/POST calc/guardados`, `DELETE calc/guardados/{id}` |
| Memorias | `GET/POST memorias`, `PUT/DELETE memorias/{id}`, `POST memorias/deshacer`, `POST memorias/ordenar`, `POST memorias/{id}/mover`, `POST memorias/previsualizar`, `POST memorias/importar`, `GET memorias/exportar`, `GET memorias/exportar/avisos`, `POST memorias/{id}/aplicar` |
| Externas | `GET externas/estado`, `PUT externas/satdump`, `POST externas/satdump/{preparar,lanzar,reactivar,limpiar}`, `GET externas/satdump/sesiones[/{id}[/imagen]]`, `POST externas/satdump/sesiones/{id}/cancelar`, `PUT externas/nec`, `POST externas/nec/{simular,reactivar}` |

Codigos: 400 entrada invalida (campo y motivo), 403 sin cabecera o no local, 404 no encontrado, 409 importacion o recepcion en curso o confirmacion de licencia, 413 fichero mayor de 5 MB, 503 herramienta o radio no disponible, 504 la herramienta no respondio a tiempo, 500 error interno generico.

## Pendiente (ver `PENDIENTES.md`, `DEUDA.md` y `docs/prp/ROADMAP.md`)

Formato real de CHIRP, linea de comandos de SatDump y de nec2c, tablas de cable y de yagi contra fuente original, aspecto en los temas, panel de memorias y calculadoras en Escritorio, boton "Preparar recepcion" dentro de la lista de pasos, y los PRP futuros `prp-utilidades-enlace` y `prp-herramientas-extra-fase-2`.
