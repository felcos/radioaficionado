# Especificacion: Alertas sobre spots DX

> **Linea base (PRP `saneamiento-tecnico`).** Describe el comportamiento ACTUAL, incluidas sus carencias conocidas, ANTES de cualquier cambio. Se actualiza al archivar el PRP que modifique esta area.

**Area:** Alertas sobre spots del DX Cluster
**Ultima actualizacion:** 2026-11-24 (PRP: saneamiento-tecnico, linea base)

---

## Requisito: Gestion de reglas de alerta

El sistema DEBE permitir agregar, eliminar, activar y desactivar reglas de alerta y listarlas, de forma segura entre hilos.

### Escenario: Agregar una regla
- **CUANDO** se agrega una regla valida
- **ENTONCES** queda registrada y aparece en `ObtenerReglas`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Alertas/ServicioAlertasTests.cs (AgregarRegla_ReglaValida_SeAgregaCorrectamente)

### Escenario: Regla nula
- **CUANDO** se agrega una regla nula
- **ENTONCES** se lanza `ArgumentNullException`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Alertas/ServicioAlertasTests.cs (AgregarRegla_ReglaNula_LanzaExcepcion)

### Escenario: Eliminar una regla
- **CUANDO** se elimina una regla por su identificador
- **ENTONCES** devuelve verdadero si existia y falso si no
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Alertas/ServicioAlertasTests.cs (EliminarRegla_ReglaInexistente_DevuelveFalse)

### Escenario: Activar o desactivar una regla
- **CUANDO** se cambia el estado de una regla
- **ENTONCES** una regla desactivada no se evalua; si el identificador no existe devuelve falso
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Alertas/ServicioAlertasTests.cs (CambiarEstadoRegla_DesactivarRegla_NoEvalua)

### Escenario: Persistencia de reglas (carencia conocida)
- **CUANDO** se reinicia la aplicacion
- **ENTONCES** las reglas se pierden, porque viven solo en memoria y no hay almacenamiento
- **Test:** (sin test)

---

## Requisito: Evaluacion de un spot contra las reglas

El sistema DEBE evaluar cada spot contra todas las reglas activas y devolver un resultado por cada regla que se cumple.

### Escenario: Alerta por banda
- **CUANDO** la frecuencia del spot cae en la banda de una regla de tipo Banda
- **ENTONCES** se dispara con el mensaje `Spot en banda <banda>`; en otra banda no
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Alertas/ServicioAlertasTests.cs (EvaluarSpot_AlertaBanda_NoDisparaEnOtraBanda)

### Escenario: Alerta por modo inferido
- **CUANDO** el comentario del spot contiene un modo conocido (FT8, FT4, CW, SSB, RTTY, PSK, JT65, JT9, WSPR, JS8, FM, AM, y LSB o USB como SSB)
- **ENTONCES** una regla de tipo Modo con ese modo se dispara; el modo se infiere del comentario, no viene del spot
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Alertas/ServicioAlertasTests.cs (EvaluarSpot_InferirModoSsb_NormalizaLsbUsb)

### Escenario: Alerta por indicativo
- **CUANDO** el indicativo DX contiene el texto de la regla sin distinguir mayusculas
- **ENTONCES** se dispara con el mensaje `Indicativo coincide`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Alertas/ServicioAlertasTests.cs (EvaluarSpot_AlertaIndicativo_DisparaCuandoCoincide)

### Escenario: Alerta por banda y modo
- **CUANDO** coinciden banda y modo a la vez
- **ENTONCES** se dispara; si solo coincide la banda no
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Alertas/ServicioAlertasTests.cs (EvaluarSpot_AlertaBandaYModo_NoDisparaCuandoSoloBandaCoincide)

### Escenario: Varias reglas a la vez
- **CUANDO** un spot cumple varias reglas
- **ENTONCES** se devuelve un resultado por cada una
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Alertas/ServicioAlertasTests.cs (EvaluarSpot_MultiplesReglas_DisparaTodasLasQueCoinciden)

### Escenario: Spot sin indicativo DX
- **CUANDO** el indicativo DX esta vacio
- **ENTONCES** no se dispara ninguna alerta
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Alertas/ServicioAlertasTests.cs (EvaluarSpot_DxVacio_NoDispara)

### Escenario: Evento al dispararse
- **CUANDO** se dispara una alerta
- **ENTONCES** se emite el evento `AlertaDisparada` y el servicio web la envia a los clientes por SignalR con el nombre de la regla, el mensaje, el DX, la frecuencia y si lleva sonido
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Alertas/ServicioAlertasTests.cs (EvaluarSpot_AlertaDisparada_EventoSeEmite)

---

## Requisito: Alertas de DXCC nueva

El sistema DEBE avisar cuando un spot corresponde a una entidad DXCC aun no trabajada, opcionalmente en una banda concreta.

### Escenario: Entidad no trabajada
- **CUANDO** la entidad del DX (resuelta por prefijo del catalogo DXCC) no esta en la lista de trabajadas
- **ENTONCES** se dispara con el mensaje `DXCC nueva: <entidad> (<prefijo>) - <dx>`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Alertas/ServicioAlertasTests.cs (EvaluarSpot_DxccNueva_DisparaCuandoEntidadNoTrabajada)

### Escenario: Entidad ya trabajada
- **CUANDO** la entidad ya esta trabajada
- **ENTONCES** no se dispara
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Alertas/ServicioAlertasTests.cs (EvaluarSpot_DxccNueva_NoDisparaCuandoEntidadYaTrabajada)

### Escenario: Filtro de banda
- **CUANDO** la regla indica una banda
- **ENTONCES** solo se dispara si el spot esta en esa banda
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Alertas/ServicioAlertasTests.cs (EvaluarSpot_DxccNuevaConFiltroBanda_SoloDisparaEnBandaCorrecta)

### Escenario: Actualizacion de entidades trabajadas
- **CUANDO** se llama a `ActualizarEntidadesTrabajadas` con un conjunto nulo
- **ENTONCES** se lanza `ArgumentNullException`; con un conjunto valido se sustituye la cache interna
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Alertas/ServicioAlertasTests.cs (ActualizarEntidadesTrabajadas_Nulo_LanzaExcepcion)

### Escenario: Entidad trabajada por banda (carencia conocida)
- **CUANDO** se evalua una regla de DXCC nueva con filtro de banda
- **ENTONCES** la lista de trabajadas es global y no distingue banda, de modo que una entidad trabajada en otra banda no se alerta como nueva en esta
- **Test:** (sin test)
