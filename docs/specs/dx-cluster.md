# Especificacion: Cliente DX Cluster y spots

> **Linea base (PRP `saneamiento-tecnico`).** Describe el comportamiento ACTUAL, incluidas sus carencias conocidas, ANTES de cualquier cambio. Se actualiza al archivar el PRP que modifique esta area.

**Area:** Cliente DX Cluster (telnet) y spots
**Ultima actualizacion:** 2026-11-24 (PRP: saneamiento-tecnico, linea base)

---

## Requisito: Interpretacion de lineas de spot

El sistema DEBE reconocer las lineas `DX de ...` del cluster y extraer spotteador, frecuencia, indicativo DX, comentario y hora UTC; cualquier otra linea se ignora.

### Escenario: Spot en formato estandar
- **CUANDO** llega una linea `DX de EA4ABC: 14076.0 JA1XYZ FT8 -15dB 1845Z`
- **ENTONCES** se extraen spotteador, DX, frecuencia en kHz (convertida a Hz en el servicio web), comentario y hora
- **Test:** tests/RadioAficionado.Servicio.Tests/Servicios/ClienteDxClusterTelnetTests.cs (ParsearLineaSpot_FormatoEstandar_ExtraeCorrectamente)

### Escenario: Indicativos en mayusculas
- **CUANDO** el spot trae indicativos en minusculas
- **ENTONCES** se normalizan a mayusculas
- **Test:** tests/RadioAficionado.Servicio.Tests/Servicios/ClienteDxClusterTelnetTests.cs (ParsearLineaSpot_IndicativosEnMayusculas_SiempreUpperCase)

### Escenario: Linea que no es un spot
- **CUANDO** la linea esta vacia, es un saludo o un mensaje del servidor
- **ENTONCES** no se genera spot (resultado nulo)
- **Test:** tests/RadioAficionado.Servicio.Tests/Servicios/ClienteDxClusterTelnetTests.cs (ParsearLineaSpot_LineaNoSpot_RetornaNull)

### Escenario: Spot sin comentario o con indicativo con barra
- **CUANDO** el spot no tiene comentario o el indicativo lleva barra (por ejemplo `/P`)
- **ENTONCES** el comentario queda vacio o el indicativo se conserva completo
- **Test:** tests/RadioAficionado.Infraestructura.Tests/DxCluster/ClienteDxClusterTests.cs (ParsearSpot_IndicativoConBarra_ParseaCorrecto)

### Escenario: Hora del spot (carencia conocida)
- **CUANDO** el spot trae hora HHMM
- **ENTONCES** el cliente de infraestructura usa el dia actual y resta un dia si la hora es futura en mas de 5 minutos y rechaza horas invalidas, mientras que el cliente del servicio web usa siempre el dia actual sin esa correccion ni validacion de rango
- **Test:** tests/RadioAficionado.Servicio.Tests/Servicios/ClienteDxClusterTelnetTests.cs (ParsearLineaSpot_HoraUtc_ParseaHorasYMinutos)

---

## Requisito: Conexion, login y reconexion

El sistema DEBE conectarse al servidor por telnet, enviar el indicativo al detectar el prompt de login y reconectar solo con espera creciente.

### Escenario: Sin indicativo configurado
- **CUANDO** `DxCluster:IndicativoPropio` esta vacio
- **ENTONCES** el servicio de segundo plano no arranca, registra un aviso y no cuenta como fallo (`EstaConfigurado` es falso)
- **Test:** (sin test)

### Escenario: Login automatico
- **CUANDO** una linea del servidor contiene `login:`, `call:`, `callsign` o `please enter your call`
- **ENTONCES** se envia el indicativo propio y, tras el login, se marca la conexion como activa y se notifica `dxcluster-conexion: conectado` por SignalR
- **Test:** (sin test)

### Escenario: Perdida de conexion en el servicio web
- **CUANDO** el servidor cierra la conexion o falla el socket
- **ENTONCES** se notifica `desconectado` y se reintenta tras 5, 10, 30 y 60 segundos (se mantiene en 60) hasta la cancelacion del host
- **Test:** (sin test)

### Escenario: Validacion de parametros del cliente de infraestructura
- **CUANDO** se llama a `ConectarAsync` con servidor vacio, puerto fuera de 1 a 65535 o indicativo vacio
- **ENTONCES** se lanza `ArgumentException` o `ArgumentOutOfRangeException`; ademas enviar un spot sin conexion lanza `InvalidOperationException`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/DxCluster/ClienteDxClusterConexionTests.cs (ConectarAsync_ServidorVacio_Lanza, ConectarAsync_PuertoFueraDeRango_Lanza, ConectarAsync_IndicativoVacio_Lanza, EnviarSpotAsync_SinConexion_Lanza)

### Escenario: Configuracion por defecto y servidores conocidos
- **CUANDO** se crea `ConfiguracionDxCluster` sin valores
- **ENTONCES** usa `dxc.ve7cc.net`, puerto 7300, tiempo de espera de 10 s, reconexion a 5 s y hasta 5 intentos, y ofrece una lista de servidores conocidos con puertos validos
- **Test:** tests/RadioAficionado.Infraestructura.Tests/DxCluster/ClienteDxClusterTests.cs (ConfiguracionDxCluster_ValoresPorDefecto_SonCorrectos)

### Escenario: Puerto por defecto distinto entre implementaciones (carencia conocida)
- **CUANDO** el servicio web no encuentra `DxCluster:Puerto` en la configuracion
- **ENTONCES** usa el puerto 23 y no el 7300 de `ConfiguracionDxCluster`, lo que es una inconsistencia entre las dos implementaciones
- **Test:** (sin test)

---

## Requisito: Distribucion de spots a los clientes

El sistema DEBE publicar cada spot valido a los clientes conectados y evaluarlo contra las alertas.

### Escenario: Spot valido en el servicio web
- **CUANDO** el servicio web recibe un spot valido
- **ENTONCES** lo emite por el hub de estado (`RecibirSpotDx`) y lo evalua con el servicio de alertas, emitiendo `RecibirAlerta` por cada regla disparada
- **Test:** (sin test)

### Escenario: Cliente de infraestructura
- **CUANDO** el cliente de infraestructura recibe un spot valido
- **ENTONCES** dispara el evento `SpotRecibido` y, si se pierde la conexion, `ConexionPerdida` y, al volver, `Reconectado`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/DxCluster/ClienteDxClusterConexionTests.cs (SpotValido_DisparaElEvento, ServidorCierra_DisparaConexionPerdida, TrasLaPerdida_ReconectaYDisparaReconectado)

### Escenario: Envio de spot propio
- **CUANDO** se envia un spot con `EnviarSpotAsync`
- **ENTONCES** se manda al cluster el comando `DX <frecuencia kHz con un decimal> <indicativo> <comentario>`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/DxCluster/ClienteDxClusterConexionTests.cs (EnviarSpotAsync_ConConexion_MandaElComandoDx)
