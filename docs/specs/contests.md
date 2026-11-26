# Especificacion: Concursos, puntuacion y exportacion Cabrillo

> **Linea base (PRP `saneamiento-tecnico`).** Describe el comportamiento ACTUAL, incluidas sus carencias conocidas, ANTES de cualquier cambio. Se actualiza al archivar el PRP que modifique esta area.

**Area:** Concursos (reglas, puntuacion, estadisticas y Cabrillo)
**Ultima actualizacion:** 2026-11-24 (PRP: saneamiento-tecnico, linea base)

---

## Requisito: Registro de reglas de concurso

El sistema DEBE ofrecer un registro estatico de reglas de concurso con bandas, modos, tipo de intercambio y metodo de multiplicador.

### Escenario: Concursos registrados
- **CUANDO** se consulta `RegistroDeReglas`
- **ENTONCES** contiene 8 concursos: CQ WW, CQ WPX, ARRL DX, IARU HF, ARRL Field Day, CQ WW RTTY, All Asian y WAE
- **Test:** tests/RadioAficionado.Dominio.Tests/Contests/MotorContestTests.cs (RegistroDeReglas_ContieneAlMenos5Contests)

### Escenario: Reglas de CQ WW
- **CUANDO** se consulta la regla de CQ WW
- **ENTONCES** tiene las 6 bandas HF clasicas, modos SSB y CW, intercambio RST y zona, y multiplicador por zona CQ
- **Test:** tests/RadioAficionado.Dominio.Tests/Contests/MotorContestTests.cs (RegistroDeReglas_CqWw_TieneReglasCorrectas)

### Escenario: Tipos sin regla (carencia conocida)
- **CUANDO** se usa un valor de `TipoContest` como Jidx, Sweepstakes, ARRL 10 m, ARRL 160 m, Oceania DX, SAC o CQMM
- **ENTONCES** no existe regla en el registro; el enum declara 15 tipos y solo 8 tienen reglas
- **Test:** (sin test)

---

## Requisito: Calculo de puntuacion

El sistema DEBE calcular QSO validos, puntos, multiplicadores y puntuacion final, descartando invalidos y duplicados.

### Escenario: Sin QSO
- **CUANDO** la lista de QSO esta vacia
- **ENTONCES** el resultado es el resultado vacio, con todo a cero
- **Test:** tests/RadioAficionado.Dominio.Tests/Contests/MotorContestTests.cs (CalcularPuntuacion_ConCeroQsos_RetornaResultadoVacio)

### Escenario: QSO invalidos
- **CUANDO** el modo o la banda del QSO no estan permitidos por la regla
- **ENTONCES** se cuentan como invalidos y no puntuan
- **Test:** tests/RadioAficionado.Dominio.Tests/Contests/MotorContestTests.cs (CalcularPuntuacion_ConQsosInvalidos_BandaNoPermitida_ExcluyeQsos)

### Escenario: QSO duplicados
- **CUANDO** hay otro QSO con el mismo indicativo y banda (y mismo modo si el concurso admite varios modos)
- **ENTONCES** se cuenta como duplicado y no puntua
- **Test:** tests/RadioAficionado.Dominio.Tests/Contests/MotorContestTests.cs (CalcularPuntuacion_ConQsosDuplicados_DetectaDuplicados)

### Escenario: Puntuacion final
- **CUANDO** se puntua una lista de QSO validos
- **ENTONCES** la puntuacion final es puntos por multiplicadores
- **Test:** tests/RadioAficionado.Dominio.Tests/Contests/MotorContestTests.cs (CalcularPuntuacion_PuntuacionFinal_EsProductoDePuntosPorMultiplicadores)

### Escenario: Puntos por modo (carencia conocida)
- **CUANDO** se asignan puntos a un QSO
- **ENTONCES** se usa una tabla fija e igual para todos los concursos (CW, RTTY, FT8 y FT4 valen 2; el resto 1), sin respetar el sistema real de cada concurso
- **Test:** tests/RadioAficionado.Dominio.Tests/Contests/MotorContestTests.cs (CalcularPuntuacion_CwValeMasQueSsb)

### Escenario: Argumentos nulos
- **CUANDO** la lista de QSO o la regla son nulas
- **ENTONCES** se lanza `ArgumentNullException`
- **Test:** tests/RadioAficionado.Dominio.Tests/Contests/MotorContestTests.cs (CalcularPuntuacion_ReglaNula_LanzaArgumentNullException)

---

## Requisito: Multiplicadores y ritmo

El sistema DEBE contar multiplicadores segun el metodo de la regla y calcular el ritmo de QSO por hora.

### Escenario: Multiplicador por prefijo
- **CUANDO** el metodo es por prefijo
- **ENTONCES** se cuentan los prefijos distintos, sin distinguir banda
- **Test:** tests/RadioAficionado.Dominio.Tests/Contests/MotorContestTests.cs (CalcularMultiplicadores_PorPrefijo_CuentaPrefijosUnicos)

### Escenario: Multiplicador por DXCC
- **CUANDO** el metodo es por DXCC
- **ENTONCES** se cuentan combinaciones de prefijo y banda distintas
- **Test:** tests/RadioAficionado.Dominio.Tests/Contests/MotorContestTests.cs (CalcularMultiplicadores_PorDxcc_CuentaPorBanda)

### Escenario: Multiplicadores aproximados (carencia conocida)
- **CUANDO** el metodo es por zona CQ, estado, zona ITU o seccion
- **ENTONCES** se usa el prefijo del indicativo por banda como aproximacion, porque el motor no lee el intercambio real ni usa el catalogo DXCC
- **Test:** (sin test)

### Escenario: Ritmo de QSO
- **CUANDO** se pide la tasa con una ventana de tiempo
- **ENTONCES** se cuentan los QSO desde el inicio de la ventana hasta el ultimo QSO y se divide por las horas; sin QSO o con ventana nula devuelve cero
- **Test:** tests/RadioAficionado.Dominio.Tests/Contests/MotorContestTests.cs (ObtenerTasaQsos_ConQsosEnVentana_RetornaTasaCorrecta)

---

## Requisito: Estadisticas de concurso en el servicio web

El sistema DEBE ofrecer en `GET /api/contest` estadisticas de las ultimas 48 horas para un concurso identificado.

### Escenario: Sin concurso activo
- **CUANDO** no se indica concurso
- **ENTONCES** se responde con `activo` falso y todo a cero
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/ContestApiControllerTests.cs (ObtenerEstadisticasAsync_SinContest_DevuelveInactivo)

### Escenario: Estadisticas reales
- **CUANDO** hay QSO en las ultimas 48 horas
- **ENTONCES** se calculan QSO, ritmo de la ultima hora, multiplicadores (entidades DXCC distintas por banda) y puntos (3 por otro continente y 1 por el propio), y el score es puntos por multiplicadores
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/ContestApiControllerTests.cs (ObtenerEstadisticasAsync_ScoreEsPuntosPorMultiplicadores)

### Escenario: Datos de ejemplo (carencia conocida)
- **CUANDO** hay un concurso indicado pero ningun QSO en las ultimas 48 horas
- **ENTONCES** se devuelven cifras de ejemplo fijas (347 QSO, 89 multiplicadores) como si fueran reales
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/ContestApiControllerTests.cs (ObtenerEstadisticasAsync_ConContestSinQsos_DevuelveDatosEjemplo)

### Escenario: Puntuacion distinta de la del motor (carencia conocida)
- **CUANDO** se calculan estadisticas por el servicio web
- **ENTONCES** no se usa `MotorContest` ni las reglas del registro, y el calculo difiere del de la ventana de escritorio; no se descartan duplicados
- **Test:** (sin test)

---

## Requisito: Exportacion Cabrillo

El sistema DEBE generar un registro Cabrillo 3.0 con cabecera de categorias y una linea por QSO.

### Escenario: Cabecera y cierre
- **CUANDO** se genera el registro
- **ENTONCES** empieza con `START-OF-LOG: 3.0`, incluye `CONTEST`, `CALLSIGN` y las categorias, y termina con `END-OF-LOG:`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Contests/GeneradorCabrilloTests.cs (GenerarCabrillo_ContieneCategorias)

### Escenario: Datos opcionales
- **CUANDO** hay nombre, club o ubicacion en la configuracion
- **ENTONCES** se anaden las lineas `NAME`, `CLUB` y `LOCATION`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Contests/GeneradorCabrilloTests.cs (GenerarCabrillo_ContieneNombreYClub)

### Escenario: Linea de QSO
- **CUANDO** hay QSO
- **ENTONCES** se emite una linea `QSO:` por contacto, en el orden recibido, con frecuencia en kHz, modo Cabrillo (CW, PH, FM, RY o DG), fecha y hora UTC e indicativos
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Contests/GeneradorCabrilloTests.cs (GenerarCabrillo_CwUsaModoCW)

### Escenario: Intercambio fijo (carencia conocida)
- **CUANDO** se escribe el intercambio enviado y recibido de cada QSO
- **ENTONCES** siempre se escribe `00`, sin zona, serial ni seccion reales, por lo que el registro no es valido para enviar a los organizadores de la mayoria de concursos
- **Test:** (sin test)

### Escenario: Argumentos nulos
- **CUANDO** algun argumento es nulo
- **ENTONCES** se lanza `ArgumentNullException`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Contests/GeneradorCabrilloTests.cs (GenerarCabrillo_ParametroNulo_LanzaExcepcion)
