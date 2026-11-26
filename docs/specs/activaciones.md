# Especificacion: Activaciones POTA/SOTA

> **Linea base (PRP `saneamiento-tecnico`).** Describe el comportamiento ACTUAL, incluidas sus carencias conocidas, ANTES de cualquier cambio. Se actualiza al archivar el PRP que modifique esta area.

**Area:** Activaciones (POTA, SOTA, WWFF, IOTA)
**Ultima actualizacion:** 2026-11-24 (PRP: saneamiento-tecnico, linea base)

---

## Requisito: Creacion y validacion de referencias

El sistema DEBE crear activaciones en estado Planificada, normalizando la referencia a mayusculas y validando su formato segun el tipo de programa.

### Escenario: Referencia POTA valida
- **CUANDO** se crea una activacion POTA con una referencia como "K-0059" (patron de 1-2 letras, guion y 4-5 digitos)
- **ENTONCES** se crea en estado Planificada, con la referencia en mayusculas y sin fecha de fin
- **Test:** tests/RadioAficionado.Dominio.Tests/Activaciones/ActivacionTests.cs (Crear_DatosValidosPota_CreaActivacionCorrectamente)

### Escenario: Referencia SOTA valida
- **CUANDO** se crea una activacion SOTA con una referencia como "W4C/WM-001" (1-3 alfanumericos, barra, 2 letras, guion y 3 digitos)
- **ENTONCES** se crea en estado Planificada con la referencia normalizada
- **Test:** tests/RadioAficionado.Dominio.Tests/Activaciones/ActivacionTests.cs (Crear_DatosValidosSota_CreaActivacionCorrectamente)

### Escenario: Referencia POTA con formato invalido
- **CUANDO** se crea una activacion POTA con una referencia que no cumple el patron
- **ENTONCES** se lanza ArgumentException y no se crea la activacion
- **Test:** tests/RadioAficionado.Dominio.Tests/Activaciones/ActivacionTests.cs (Crear_ReferenciaPotaInvalida_LanzaArgumentException)

### Escenario: Referencia SOTA con formato invalido
- **CUANDO** se crea una activacion SOTA con una referencia que no cumple el patron
- **ENTONCES** se lanza ArgumentException
- **Test:** tests/RadioAficionado.Dominio.Tests/Activaciones/ActivacionTests.cs (Crear_ReferenciaSotaInvalida_LanzaArgumentException)

### Escenario: Referencia vacia
- **CUANDO** se crea una activacion con referencia nula, vacia o en blanco
- **ENTONCES** se lanza ArgumentException
- **Test:** tests/RadioAficionado.Dominio.Tests/Activaciones/ActivacionTests.cs (Crear_ReferenciaVacia_LanzaArgumentException)

### Escenario: WWFF e IOTA sin validacion de formato (carencia conocida)
- **CUANDO** se crea una activacion de tipo WWFF o IOTA con cualquier referencia no vacia
- **ENTONCES** se acepta sin validar el formato, porque sus objetos de valor aun no existen
- **Test:** (sin test)

---

## Requisito: Ciclo de vida de la activacion

El sistema DEBE gobernar los estados Planificada, EnCurso, Completada y Cancelada con transiciones restringidas, lanzando InvalidOperationException ante transiciones no permitidas.

### Escenario: Iniciar una activacion planificada
- **CUANDO** se inicia una activacion en estado Planificada
- **ENTONCES** pasa a EnCurso y se actualiza la fecha de inicio
- **Test:** tests/RadioAficionado.Dominio.Tests/Activaciones/ActivacionTests.cs (IniciarActivacion_EstadoPlanificada_CambiaAEnCurso)

### Escenario: Iniciar una activacion ya en curso
- **CUANDO** se inicia una activacion que no esta en estado Planificada
- **ENTONCES** se lanza InvalidOperationException
- **Test:** tests/RadioAficionado.Dominio.Tests/Activaciones/ActivacionTests.cs (IniciarActivacion_EstadoEnCurso_LanzaInvalidOperationException)

### Escenario: Completar una activacion en curso
- **CUANDO** se completa una activacion en estado EnCurso
- **ENTONCES** pasa a Completada y se fija la fecha de fin
- **Test:** tests/RadioAficionado.Dominio.Tests/Activaciones/ActivacionTests.cs (CompletarActivacion_EstadoEnCurso_CambiaACompletada)

### Escenario: Completar una activacion planificada
- **CUANDO** se completa una activacion que no esta EnCurso
- **ENTONCES** se lanza InvalidOperationException
- **Test:** tests/RadioAficionado.Dominio.Tests/Activaciones/ActivacionTests.cs (CompletarActivacion_EstadoPlanificada_LanzaInvalidOperationException)

### Escenario: Cancelar una activacion en curso
- **CUANDO** se cancela una activacion en estado EnCurso (o Planificada)
- **ENTONCES** pasa a Cancelada y se fija la fecha de fin
- **Test:** tests/RadioAficionado.Dominio.Tests/Activaciones/ActivacionTests.cs (CancelarActivacion_EstadoEnCurso_CambiaACancelada)

### Escenario: Cancelar una activacion completada
- **CUANDO** se cancela una activacion ya Completada (o ya Cancelada)
- **ENTONCES** se lanza InvalidOperationException
- **Test:** tests/RadioAficionado.Dominio.Tests/Activaciones/ActivacionTests.cs (CancelarActivacion_EstadoCompletada_LanzaInvalidOperationException)

### Escenario: Solo una activacion en curso a la vez
- **CUANDO** el servicio inicia una activacion y el repositorio ya devuelve otra en estado EnCurso
- **ENTONCES** se lanza InvalidOperationException indicando la referencia en curso y no se modifica la activacion
- **Test:** (sin test)

### Escenario: Activacion inexistente
- **CUANDO** el servicio recibe un Id de activacion que no existe para iniciar, completar o cancelar
- **ENTONCES** se lanza InvalidOperationException con el Id solicitado
- **Test:** (sin test)

---

## Requisito: Registro de QSOs en la activacion

El sistema DEBE permitir anadir QSOs a una activacion solo mientras esta EnCurso.

### Escenario: QSO en activacion en curso
- **CUANDO** se anade un QSO a una activacion EnCurso
- **ENTONCES** el QSO queda en la lista de contactos de la activacion
- **Test:** tests/RadioAficionado.Dominio.Tests/Activaciones/ActivacionTests.cs (AgregarQso_ActivacionEnCurso_AgregaCorrectamente)

### Escenario: Varios QSOs
- **CUANDO** se anaden varios QSOs a una activacion EnCurso
- **ENTONCES** todos quedan registrados
- **Test:** tests/RadioAficionado.Dominio.Tests/Activaciones/ActivacionTests.cs (AgregarMultiplesQsos_ActivacionEnCurso_AgregaTodosCorrectamente)

### Escenario: QSO en activacion no iniciada
- **CUANDO** se anade un QSO a una activacion que no esta EnCurso
- **ENTONCES** se lanza InvalidOperationException
- **Test:** tests/RadioAficionado.Dominio.Tests/Activaciones/ActivacionTests.cs (AgregarQso_ActivacionPlanificada_LanzaInvalidOperationException)

### Escenario: QSO nulo
- **CUANDO** se anade un QSO nulo
- **ENTONCES** se lanza ArgumentNullException
- **Test:** tests/RadioAficionado.Dominio.Tests/Activaciones/ActivacionTests.cs (AgregarQso_QsoNulo_LanzaArgumentNullException)

---

## Requisito: Persistencia de activaciones

El sistema DEBE persistir las activaciones con EF Core, ordenadas de la mas reciente a la mas antigua por fecha de inicio, con enums guardados como texto e indices por tipo, estado, indicativo y referencia.

### Escenario: Nombre de tabla en Postgres
- **CUANDO** se usa el proveedor Postgres
- **ENTONCES** la tabla de activaciones se llama "activaciones" (convencion snake_case)
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Postgres/EsquemaPostgresTests.cs (Postgres_UsaNombresEnMinusculasConGuionesBajos)

### Escenario: Consulta por tipo y activa
- **CUANDO** se consultan las activaciones por tipo o todas
- **ENTONCES** se devuelven ordenadas por FechaInicio descendente, y la consulta de la activa devuelve la primera en estado EnCurso
- **Test:** (sin test)

---

## Requisito: API y panel de activaciones

El sistema DEBE exponer GET /api/activaciones, que lista solo las activaciones Planificadas o EnCurso, con filtro opcional por tipo y busqueda por referencia o indicativo.

### Escenario: Listado filtrado
- **CUANDO** se llama al endpoint con "tipo" valido y/o "busqueda"
- **ENTONCES** se devuelven las activaciones Planificadas o EnCurso de ese tipo cuya referencia o indicativo contiene el texto (sin distinguir mayusculas)
- **Test:** (sin test)

### Escenario: Sin activaciones registradas devuelve datos de ejemplo (carencia conocida)
- **CUANDO** no hay ninguna activacion que cumpla el filtro
- **ENTONCES** el endpoint devuelve una lista fija de activaciones de ejemplo POTA y SOTA (referencia, nombre, activador, frecuencia, modo, spots, hora UTC) en lugar de una lista vacia; no hay integracion con las APIs de spots reales
- **Test:** (sin test)

### Escenario: Alarma de tiempo en el panel de escritorio
- **CUANDO** hay una activacion en curso y el cronometro alcanza los minutos configurados (por defecto 10; opciones 0, 5, 10, 15, 20, 30, 45, 60; 0 la desactiva)
- **ENTONCES** el panel muestra una sola alarma visible hasta que se descarta
- **Test:** (sin test)

### Escenario: Indicativo provisional en el panel (carencia conocida)
- **CUANDO** el panel de escritorio crea una activacion
- **ENTONCES** usa el indicativo fijo "TEMP" en lugar del indicativo configurado del operador
- **Test:** (sin test)
