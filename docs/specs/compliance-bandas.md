# Especificacion: Cumplimiento regulatorio de bandas, modos y potencia

> **Linea base (PRP `saneamiento-tecnico`).** Describe el comportamiento ACTUAL, incluidas sus carencias conocidas, ANTES de cualquier cambio. Se actualiza al archivar el PRP que modifique esta area. Decision de origen: ADR-003.

**Area:** Compliance regulatorio (planes de banda ITU)
**Ultima actualizacion:** 2026-11-24 (PRP: saneamiento-tecnico, linea base)

---

## Requisito: Verificacion de una operacion

El sistema DEBE verificar frecuencia, modo, nivel de licencia y potencia, y devolver un resultado con el tipo de violacion si la hay.

### Escenario: Operacion permitida
- **CUANDO** la frecuencia esta en un segmento del plan de la region del operador, el modo es admitido y el nivel de licencia basta
- **ENTONCES** el resultado es permitido
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Compliance/ServicioComplianceTests.cs (Verificar_FrecuenciaEnBanda20mCw_Permitido)

### Escenario: Frecuencia fuera de banda
- **CUANDO** la frecuencia no pertenece a ninguna banda de aficionado
- **ENTONCES** el resultado es no permitido con violacion `FueraDeBanda`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Compliance/ServicioComplianceTests.cs (Verificar_FrecuenciaFueraDeBandas_NoPermitido)

### Escenario: Modo no permitido en el segmento
- **CUANDO** el modo no esta admitido por el tipo de segmento (por ejemplo SSB en un segmento solo CW)
- **ENTONCES** el resultado es no permitido con violacion `ModoNoPermitido`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Compliance/ServicioComplianceTests.cs (Verificar_SsbEnSegmentoCw_NoPermitido)

### Escenario: Licencia insuficiente
- **CUANDO** el nivel del operador es menor que el nivel minimo del segmento
- **ENTONCES** el resultado es no permitido con violacion `LicenciaInsuficiente`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Compliance/ServicioComplianceTests.cs (Verificar_LicenciaBasica_SegmentoAvanzado20mRegion2_NoPermitido)

### Escenario: Potencia excedida
- **CUANDO** la potencia indicada supera el maximo de la licencia (se comprueba antes que el plan de banda) o el maximo del segmento
- **ENTONCES** el resultado es no permitido con violacion `PotenciaExcedida`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Compliance/ServicioComplianceTests.cs (Verificar_PotenciaExcedeLimiteLicencia_NoPermitido)

### Escenario: Combinaciones por region
- **CUANDO** se verifican varias combinaciones de frecuencia, modo, region y nivel
- **ENTONCES** el resultado coincide con el esperado en cada region ITU
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Compliance/ServicioComplianceTests.cs (Verificar_MultiplesCombinaciones_ResultadoEsperado)

### Escenario: Licencia nula
- **CUANDO** se verifica con una licencia nula
- **ENTONCES** se lanza `ArgumentNullException`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Compliance/ServicioComplianceTests.cs (Verificar_LicenciaNula_LanzaArgumentNullException)

---

## Requisito: Planes de banda por region ITU

El sistema DEBE ofrecer planes de banda para las regiones ITU 1, 2 y 3, con segmentos que indican tipo, nivel minimo y potencia maxima.

### Escenario: Planes disponibles
- **CUANDO** se pide el plan de 160, 80, 40, 20, 15 o 10 metros para la region 1, 2 o 3
- **ENTONCES** se devuelve un plan con segmentos
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Compliance/ServicioComplianceTests.cs (ObtenerPlanDeBanda_Region2_40m_TieneSegmentos)

### Escenario: Banda sin plan
- **CUANDO** se pide el plan de una banda sin datos (por ejemplo 6 m)
- **ENTONCES** se devuelve nulo
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Compliance/ServicioComplianceTests.cs (ObtenerPlanDeBanda_BandaSinPlan_RetornaNull)

### Escenario: Operar en bandas sin plan (carencia conocida)
- **CUANDO** se verifica una frecuencia de una banda reconocida sin plan (30, 17, 12, 6 m, VHF y superiores)
- **ENTONCES** el resultado es `FueraDeBanda` con el mensaje de que no hay plan definido, aunque la banda sea legal para el aficionado
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Compliance/ServicioComplianceTests.cs (Verificar_BandaReconocidaSinPlan_EsFueraDeBandaAunqueSeaLegal)

### Escenario: Segmentos permitidos por licencia
- **CUANDO** se piden los segmentos permitidos de una licencia
- **ENTONCES** se devuelven los de todas las bandas de su region con nivel minimo menor o igual al suyo (el avanzado ve todos y el basico menos)
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Compliance/ServicioComplianceTests.cs (ObtenerSegmentosPermitidos_LicenciaBasica_MenosSegmentosQueAvanzada)

### Escenario: Reglas por pais (carencia conocida)
- **CUANDO** se verifica una operacion
- **ENTONCES** solo se aplica el plan ITU de la region; no hay reglas propias por pais, aunque la licencia lleve el pais, y los datos regulatorios requieren mantenimiento manual (ADR-003)
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Compliance/ServicioComplianceTests.cs (Verificar_LicenciaDeOtroPais_AplicaElPlanDeLaRegionNoReglasPropias)

---

## Requisito: Aviso de cercania al borde de banda

El sistema DEBE indicar si la frecuencia esta cerca del borde de un segmento accesible para el nivel de licencia del operador.

### Escenario: Cerca del borde
- **CUANDO** la frecuencia esta a menos de 1000 Hz (margen configurable) de un borde de segmento, sin coincidir exactamente con el
- **ENTONCES** devuelve verdadero
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Compliance/ServicioComplianceTests.cs (EstaCercaDelBordeDeBanda_FrecuenciaCercaDelBorde_RetornaTrue)

### Escenario: Lejos del borde
- **CUANDO** la frecuencia esta en el centro de un segmento
- **ENTONCES** devuelve falso
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Compliance/ServicioComplianceTests.cs (EstaCercaDelBordeDeBanda_FrecuenciaCentral_RetornaFalse)

### Escenario: Fuera de banda o sin plan
- **CUANDO** la frecuencia no pertenece a una banda o la banda no tiene plan
- **ENTONCES** devuelve falso
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Compliance/ServicioComplianceTests.cs (EstaCercaDelBordeDeBanda_FrecuenciaFueraDeBanda_RetornaFalse)

---

## Requisito: Uso del servicio de compliance (carencia conocida)

El sistema DEBE registrar `IServicioCompliance` como singleton en la inyeccion de dependencias; hoy ninguna pantalla ni servicio lo consume, de modo que el compliance no afecta aun a ninguna operacion real.

### Escenario: Registro sin consumidores
- **CUANDO** se busca quien llama a `IServicioCompliance` fuera de su registro
- **ENTONCES** no hay ningun consumidor en el codigo fuente, y `ObtenerSegmentosPermitidos` solo existe en la clase concreta, no en la interfaz
- **Test:** (sin test)
