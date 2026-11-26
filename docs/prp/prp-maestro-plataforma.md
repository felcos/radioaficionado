# PRP MAESTRO: Plataforma RadioAficionado completa (planificar todo, construir todo, sin frenar)

**Fecha:** 2026-11-23
**Autor:** Claude (con Felipe Costales)
**Estado:** Aprobado (Regla 1 y Regla 4 de `CLAUDE.md`: se adopta lo recomendado)
**Veredicto:** go
**Proyecto:** RadioAficionado

---

# PARTE A — QUE (sin tecnologia)

## Objetivo

Que, a partir de este plan, el producto completo quede planificado y construido de principio a fin (todos los PRP redactados y analizados, todo el codigo escrito con sus pruebas, todo documentado) sin detenerse a esperar comprobaciones del usuario, dejando una unica lista de pendientes para que las confirme al final y sin ningun commit ni push hasta entonces.

## Por Que

| Problema | Solucion |
|----------|----------|
| El trabajo se frena cada vez que hace falta una confirmacion humana | Se asume que esta bien, se anota en una lista de pendientes y se continua |
| Hay 20 bloques de trabajo sin un plan unico que los ordene | Un plan maestro con orden, dependencias y criterios de cierre por bloque |
| Las ideas buenas se escapan al planificar con prisa | Tres rondas obligatorias de ampliacion en cada diseno, analisis y PRP |
| Sin commits intermedios, un fallo puede perder trabajo | Copia de seguridad antes de cada bloque y puerta de pruebas verdes |
| El usuario no puede revisar 20 bloques uno a uno | Una sola lista final de pendientes, con como comprobar cada cosa |

## Criterios de Exito

- [ ] Existen los 20 PRP del mapa, cada uno con las tres rondas de ampliacion escritas y 0 errores de validacion de formato.
- [ ] Cada PRP tiene su analisis de consistencia con 0 hallazgos criticos al ejecutarse (los criticos se corrigen automaticamente en hasta 3 iteraciones).
- [ ] Cada bloque construido termina con el 100 % de las pruebas en verde y 0 advertencias nuevas de compilacion.
- [ ] Ningun commit, push, PR ni despliegue ocurre antes de la confirmacion final del usuario (0 en el historial hasta entonces).
- [ ] Toda comprobacion que requiere al usuario aparece en la lista de pendientes con que se asumio, como comprobarlo y que hacer si no es cierto (100 % de los casos).
- [ ] Al terminar cada bloque, el mapa de PRP, la lista de pendientes, el registro de cambios y la lista de deuda estan al dia.
- [ ] Todas las pantallas nuevas ofrecen los temas definidos en las reglas del proyecto.

**Criterios como escenario:**

- [ ] **CUANDO** una fase necesita una comprobacion del usuario **ENTONCES** se asume correcta, se anota en la lista de pendientes y se continua con la siguiente fase.
- [ ] **CUANDO** el analisis de un PRP da un hallazgo critico **ENTONCES** se corrige el PRP y se vuelve a analizar, hasta 3 veces, sin esperar al usuario.
- [ ] **CUANDO** tras 3 iteraciones queda un hallazgo critico **ENTONCES** se anota en la lista de pendientes y se continua con el resto de bloques.
- [ ] **CUANDO** se disena, analiza o planifica un bloque **ENTONCES** se hacen tres rondas de ampliacion y las ideas recomendadas se incorporan al alcance.
- [ ] **CUANDO** una prueba existente falla por un cambio propio **ENTONCES** se arregla o se restaura la copia de seguridad antes de continuar.
- [ ] **CUANDO** una accion es irreversible o externa (commit, push, despliegue, borrado de codigo, envio a terceros) **ENTONCES** no se ejecuta, se anota como diferida y se continua.

## Restricciones

- Sin `git commit`, `git push`, PR ni despliegue hasta el final.
- No se borra codigo existente: se propone el borrado en la lista de pendientes.
- La Constitucion sigue en vigor: pruebas con cada cambio, seguridad, tipos explicitos, recursos locales.
- Un bloque no se da por construido con pruebas en rojo.

## Dependencias

- El mapa de PRP y su orden (`docs/prp/ROADMAP.md`).
- Las reglas del proyecto (`CLAUDE.md`, Reglas 1 a 5).
- Los PRP ya redactados: control de radio y confirmaciones.

---

## Comportamiento Esperado

### Flujo Principal

1. Se redactan los PRP que faltan, en paralelo, cada uno con sus tres rondas de ampliacion.
2. Se valida el formato de todos y se analiza la consistencia de cada uno; los criticos se corrigen solos.
3. Se ejecutan los bloques por el orden del mapa. Antes de cada uno se hace una copia de seguridad.
4. En cada bloque se construye fase a fase, con pruebas; al cerrar, se archiva (especificacion viva y arquitectura vigente) y se actualizan pendientes, deuda y registro de cambios.
5. Al terminar todos los bloques se hace una revision global (calidad, seguridad, compilacion y pruebas completas) y se prepara el resumen.
6. El usuario revisa la lista de pendientes, confirma o corrige, y solo entonces se hacen commits y push.

### Casos Limite

- Si un bloque depende de otro que no se completo: se construye lo independiente, se anota la dependencia y se continua.
- Si una herramienta externa necesaria no esta instalada (por ejemplo la herramienta de firma de LoTW): se prueba con un sustituto falso, se anota la prueba real como pendiente.
- Si una fase excede lo razonable de una sola pasada: se parte en subfases, se anota el resto en el mapa y se continua.
- Si dos bloques tocan los mismos ficheros: se ejecutan en serie, nunca en paralelo, para no pisarse.
- Si se agota el contexto de trabajo: el estado vive en ficheros (mapa, pendientes, sesion, registro de cambios), no en la conversacion, y se retoma desde ellos.

---

## Delta de Especificacion

> Area de proceso, sin comportamiento previo: todo es AÑADIDO.

**Spec viva afectada:** `docs/specs/proceso-desarrollo.md`

### AÑADIDO

#### Requisito: Continuidad sin comprobaciones humanas
El sistema de trabajo DEBE asumir correcta toda comprobacion humana pendiente, anotarla y continuar.

- **CUANDO** una fase requiere una comprobacion del usuario **ENTONCES** se anota en la lista de pendientes con lo asumido, como comprobarlo y que hacer si falla, y se continua.
- **CUANDO** el usuario revisa la lista al final **ENTONCES** cada entrada permite confirmarla o corregirla sin leer el codigo.

#### Requisito: Ampliacion triple
El sistema de trabajo DEBE realizar tres rondas de ampliacion en cada diseno, analisis y PRP.

- **CUANDO** se cierra un PRP **ENTONCES** contiene una seccion con tres rondas de ideas y cada ronda aporta ideas que las anteriores no tenian.
- **CUANDO** una idea recomendada no cabe en el alcance **ENTONCES** se anota como PRP nuevo en el mapa.

#### Requisito: Cero acciones irreversibles hasta el final
El sistema de trabajo NO DEBE ejecutar commits, push, PR, despliegues ni borrados de codigo antes de la confirmacion final.

- **CUANDO** una accion irreversible seria el siguiente paso **ENTONCES** se anota como diferida y no se ejecuta.

#### Requisito: Copia de seguridad por bloque
El sistema de trabajo DEBE guardar una copia restaurable antes de cada bloque.

- **CUANDO** un bloque falla de forma no recuperable **ENTONCES** se restaura la copia y se anota el motivo.

#### Requisito: Puerta de calidad por fase
El sistema de trabajo DEBE exigir pruebas en verde y compilacion limpia para cerrar una fase.

- **CUANDO** una fase termina con alguna prueba en rojo **ENTONCES** no se da por cerrada y se corrige antes de pasar a la siguiente.

#### Requisito: Estado en ficheros
El sistema de trabajo DEBE mantener el estado de avance en ficheros del repositorio.

- **CUANDO** se retoma el trabajo tras una interrupcion **ENTONCES** el mapa, la lista de pendientes y el registro de sesion indican exactamente por donde seguir.

---

# PARTE B — COMO (tecnico)

## Contexto Tecnico

### Arquitectura Afectada

Sin cambios de codigo propios: este PRP es de orquestacion. Usa los skills `/project:prp`, `/project:analizar` y `/project:bucle`, las reglas de `CLAUDE.md` y los ficheros `docs/prp/ROADMAP.md`, `PENDIENTES.md`, `SESION.md`, `CHANGELOG.md` y `DEUDA.md` como estado.

### Modelo de Datos

Sin cambios en base de datos.

### Integraciones

- `python C:\EDF\ClaudeConfig\scripts\lint_specs.py` como puerta de formato de cada PRP.
- `dotnet build` y `dotnet test` como puerta de calidad de cada fase.
- Agentes en paralelo solo para **redactar** PRP independientes (ficheros distintos). La construccion de codigo es en serie.
- Copia de seguridad: archivo comprimido de `src/`, `tests/` y `docs/` sin `bin/` ni `obj/` en `.snapshots/` (se anade a `.gitignore` al final, cuando haya commit).

### Contrato de Errores

| Escenario | Codigo HTTP | Mensaje / cuerpo |
|-----------|-------------|------------------|
| No aplica: no hay API | n/a | n/a |

### Delta de arquitectura

**Arquitectura vigente afectada:** `ARQUITECTURA.md` (no existe; cada bloque aporta su parte y el cierre del ultimo bloque la deja completa).

Sin cambios de arquitectura propios de este PRP.

---

## Blueprint (Fases)

### Fase M0: Reglas y estado
**Objetivo:** Dejar las reglas y el estado de avance.
**Entregable:** `CLAUDE.md` con las Reglas 1 a 5, `PENDIENTES.md`, `docs/prp/ROADMAP.md`, este PRP. (Hecho.)

### Fase M1: Redactar todos los PRP
**Objetivo:** Que los 20 PRP existan.
**Entregable:** los 18 PRP restantes redactados en paralelo, cada uno con sus tres rondas de ampliacion, validados en formato.
**Depende de:** Fase M0

### Fase M2: Analisis global
**Objetivo:** Detectar incoherencias entre PRP antes de construir.
**Entregable:** analisis de cada PRP con correccion automatica de criticos (hasta 3 iteraciones) y un analisis cruzado de solapes entre bloques que tocan los mismos ficheros.
**Depende de:** Fase M1

### Fase M3: Construccion por bloques
**Objetivo:** Construir todos los bloques por el orden del mapa.
**Entregable:** para cada bloque: copia de seguridad, analisis, bucle fase a fase con pruebas, archivado (especificacion viva y arquitectura), pendientes y deuda al dia. Orden: confirmaciones, temas, control de radio, interoperabilidad, saneamiento, i18n, plataforma y accesibilidad, packet, decodificadores, doppler y rotor, SDR avanzado, movil, PTT GPIO, modo demo y grabacion, multioperador y roles, servicios en linea, emergencias, Winlink, extras, pruebas con hardware real.
**Depende de:** Fase M2

### Fase M4: Cierre global
**Objetivo:** Dejar el producto listo para la confirmacion del usuario.
**Entregable:** revision global de calidad y seguridad, compilacion y pruebas completas, `CHANGELOG.md`, `ESTRUCTURA.md`, `ARQUITECTURA.md`, `SESION.md`, resumen de pendientes ordenado por importancia, borrador de mensajes de commit por bloque.
**Depende de:** Fase M3

### Fase M5: Confirmacion y publicacion (solo con orden del usuario)
**Objetivo:** Confirmar pendientes y publicar.
**Entregable:** el usuario confirma o corrige `PENDIENTES.md`; entonces, y solo entonces, commits por bloque y push.
**Depende de:** Fase M4

---

## Pre-Mortem

1. **Riesgo tecnico:** el alcance (20 bloques) no cabe en una sola pasada y el trabajo queda a medias, o se acumulan errores entre bloques que tocan los mismos ficheros.
2. **Riesgo funcional:** lo que se asume correcto sin comprobar resulta falso y el error se arrastra a los bloques siguientes.
3. **Riesgo operativo:** sin commits, un error de edicion masiva o un fallo del equipo pierde horas de trabajo; o el contexto de la conversacion se agota y se pierde el hilo.

**Mitigaciones:**
- Riesgo 1: orden del mapa por dependencias; construccion en serie; cada fase cierra con pruebas en verde antes de seguir; lo que no cabe se parte en subfases y se anota en el mapa.
- Riesgo 2: cada suposicion se anota con como comprobarla y que depende de ella; las suposiciones que bloquean a otros bloques se prueban primero con sustitutos falsos y pruebas de integracion.
- Riesgo 3: copia de seguridad antes de cada bloque; estado de avance en ficheros; `SESION.md` actualizado al cerrar cada fase.

---

## Ampliaciones propuestas (3 rondas)

### Ronda 1 — Lo que falta
- Exportar e importar toda la configuracion y los perfiles como un solo archivo, con copia automatica periodica.
- Interfaz de programacion documentada (OpenAPI) y herramienta de linea de comandos para automatizar el logbook y el radio.
- Paquete de diagnostico exportable con registros sin datos sensibles, para pedir ayuda.
- Atajos de teclado configurables en todas las pantallas.
- Sistema de extensiones para anadir modos, paneles y servicios sin tocar el nucleo.

### Ronda 2 — Lo que se escapa a otros
- Accesibilidad completa: navegacion por teclado, lectores de pantalla, tamanos de texto y movimiento reducido.
- Modo tactil y de una mano en el movil, y modo de bajo consumo de datos para el control remoto.
- Mas idiomas (ingles, portugues, catalan, gallego, euskera) con preparacion para anadir otros.
- Servicios en linea habituales: consulta de indicativos (QRZ, HamQTH), calendario de concursos, spots de POTA y SOTA, premios adicionales (IOTA, CQ WPX).
- Alertas push en el movil para DX nuevo, aperturas de banda y confirmaciones.

### Ronda 3 — Lo que nadie ha pensado
- Modo demo con radio simulada para aprender, probar y hacer demostraciones sin hardware.
- Grabar y reproducir sesiones completas (audio, decodificaciones, estado del radio).
- Estacion compartida con roles y cuotas: invitado, solo escucha, operador.
- Actualizador seguro con verificacion de firma y reversion.
- Avisos de cumplimiento por pais y clase de licencia (potencia, banda, modo).
- Modo emergencia: formularios de comunicaciones de emergencia, mensajes sin conexion y plantillas.
- Telemetria de fallos opcional y anonima.

**Incorporado al alcance como PRP nuevos** (ver mapa): 16 Plataforma y accesibilidad, 17 Estacion compartida y roles, 18 Emergencias, 19 Modo demo y grabacion, 20 Servicios en linea.

---

## Verificacion de Implementacion

- **Calidad de codigo:** cada bloque compila sin errores ni advertencias nuevas; sin `var`; metodos publicos documentados.
- **Funcionalidad:** cada bloque cumple los criterios de su propio PRP.
- **Testing:** `dotnet test` en verde al cerrar cada fase; el test inestable conocido de IA no cuenta como regresion.
- **Convergencia:** cada bloque cerro con 0 escenarios sin cubrir.
- **Estado:** `ROADMAP.md`, `PENDIENTES.md`, `CHANGELOG.md`, `DEUDA.md` y `SESION.md` al dia al cerrar cada bloque.
- **Sin acciones diferidas ejecutadas:** 0 commits, 0 push, 0 despliegues antes de la confirmacion.
- **Seguridad:** `/project:seguridad` en el cierre global.
- **Consistencia de nombrado** entre capas (Art. 23) e i18n aplicado (Art. 1).

---

## Aprendizajes

> Se llena DURANTE la ejecucion. No borrar.

### Gotchas
- (pendiente)

### Anti-Patrones Descubiertos
- (pendiente)

### Soluciones Utiles
- (pendiente)
