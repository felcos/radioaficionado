# Especificacion: PTT (metodos, coordinador unico, estado seguro y registro)

> **Spec viva del PRP `prp-ptt-gpio-cm108`.** Describe el comportamiento ACTUAL del PTT en la app de casa (Servicio y su pantalla de radio). La primera parte recoge la linea base (Fase 0) y esta protegida por pruebas de caracterizacion. Se actualiza al archivar un PRP con delta de PTT.

**Area:** PTT (activar y liberar la transmision de la radio)
**Ultima actualizacion:** 2026-11-27 (puesta al dia: liberacion pendiente, aviso y concesion explicita del PTT; antes 2026-11-25, PRP: prp-ptt-gpio-cm108)

---

# PARTE 1 — LINEA BASE (antes de la Fase 1)

## Requisito: Comportamiento del PTT antes del PRP

El sistema DEBE conservar el PTT que ya existia (orden a la radio, DTR, RTS y VOX del control por perfiles) sin cambios de comportamiento observables para esos metodos.

### Escenario: PTT por DTR o RTS con Hamlib (carencia conocida)
- **CUANDO** `ClienteRigctld` recibe `CambiarPttDtrAsync` o `CambiarPttRtsAsync`
- **ENTONCES** solo envia la orden generica `T`: la linea la maneja `rigctld`, que debe haberse lanzado con `-P DTR|RTS` y el puerto (lo hace `ConstructorArgumentosRigctld`); es correcto con ese motor y esta fijado por `ControlRigCaracterizacionTests`
- **Decision del PRP:** nadie llama a esos dos metodos con el motor Hamlib; `ControladorPttLineaSerie` envia `T` cuando la linea la lleva el motor y maneja `DtrEnable`/`RtsEnable` cuando el control es el respaldo nativo, de modo que nunca se sustituye en silencio

### Escenario: Valores por defecto de las lineas (carencia conocida)
- **CUANDO** se usa el codigo heredado `ConfiguracionPuertoSerie` sin pasar por un perfil
- **ENTONCES** `RtsEnable` vale `true` (puede disparar el PTT al abrir en algunos adaptadores); es historico, no se cambia (Art. 5) y lo vigila un test de caracterizacion
- **Los perfiles no heredan ese valor:** `ConfiguracionDesdePerfil.ParaCatNativo` fija DTR y RTS en reposo salvo `EstadoDtr/EstadoRts = Alta` o polaridad invertida

---

# PARTE 2 — LO CONSTRUIDO

## Requisito: Metodos de PTT por perfil

El sistema DEBE permitir elegir por perfil el metodo de PTT entre orden a la radio, linea DTR, linea RTS, VOX, tarjeta de sonido con PTT incorporado (CM108/CM119) y pin de la placa (solo Linux), y mostrar solo los ajustes que aplican a cada metodo.

### Escenario: Ajustes segun el metodo
- **CUANDO** el usuario elige un metodo en la pantalla de radio del Servicio
- **ENTONCES** se muestran solo sus ajustes: dispositivo y salida (1 a 8) para la tarjeta; chip y linea para el pin; puerto para DTR y RTS; y para todos polaridad, retardo previo, cola y limite

### Escenario: Metodo no disponible en el sistema
- **CUANDO** el metodo no esta disponible (pin fuera de Linux, o HID no enumerable)
- **ENTONCES** la opcion aparece desactivada con el motivo, y el validador rechaza guardarlo como activo en un perfil local; un perfil que llega de fuera queda pendiente y se rechaza al aprobarlo en casa

### Escenario: DTR y RTS se activan de verdad
- **CUANDO** el perfil usa DTR o RTS
- **ENTONCES** la linea se activa de verdad y no se sustituye por la orden generica: con Hamlib el motor se lanza con `-P` y el puerto; con el respaldo nativo se cambia `DtrEnable` o `RtsEnable`

### Escenario: Tarjeta o pin con Hamlib
- **CUANDO** el perfil usa tarjeta o pin y el motor es Hamlib
- **ENTONCES** `rigctld` se lanza con `-P None` (nunca activa el PTT por su cuenta) y el PTT lo activa la aplicacion; si falta el controlador la conexion falla con un mensaje claro y no se usa la orden generica

### Escenario: Solo en el PC de casa
- **CUANDO** una orden remota (web o movil) intenta cambiar a tarjeta o pin, o tocar su dispositivo, chip, linea o salida
- **ENTONCES** se rechaza (el cambio de metodo) o se ignora (los ajustes de hardware se conservan); el retardo, la cola, el limite y la polaridad si pueden editarse desde fuera y el perfil queda pendiente de aprobacion

## Requisito: PTT por tarjeta de sonido con PTT incorporado

El sistema DEBE detectar las tarjetas USB con chip de la familia CM108 y activar el PTT por su salida digital con un informe HID de salida, eligiendo el numero de salida.

### Escenario: Formato del informe
- **CUANDO** se activa la salida N
- **ENTONCES** se escribe un informe de 5 bytes `00 00 <datos> <direccion> 00` con el bit `N-1` (GPIO3 = `0x04`); el formato esta contrastado con `cm108.c` de Hamlib y de Direwolf; la prueba con una tarjeta real queda en `PENDIENTES.md`

### Escenario: Deteccion y lista
- **CUANDO** el usuario abre o actualiza la lista de dispositivos
- **ENTONCES** ve las tarjetas compatibles conocidas (C-Media 0d8c:0008-000f, 0012, 0013, 0139, 013a, 013c; SSS1621/23 0c76:1605, 1607, 160b; AIOC 1209:7388) con su ruta y chip, las no verificadas si lo pide y, aparte, las que detecta pero no puede abrir con el motivo (`sin_permisos`, `ocupado`) y la guia del sistema

### Escenario: Dos tarjetas iguales
- **CUANDO** hay dos tarjetas iguales conectadas
- **ENTONCES** se distinguen por su ruta y el usuario elige una; sin eleccion se usa la primera compatible

### Escenario: Tarjeta no verificada
- **CUANDO** el usuario elige un dispositivo que no esta en la lista conocida
- **ENTONCES** se muestra el aviso "no verificada" y se recomienda la prueba en seco

### Escenario: Desenchufar transmitiendo
- **CUANDO** se desenchufa la tarjeta con el PTT activo
- **ENTONCES** el controlador lo detecta en menos de 500 ms, el coordinador da el PTT por liberado (causa `DispositivoDesconectado`), avisa y el audio de transmision se corta

## Requisito: PTT por pin de la placa

El sistema DEBE permitir activar el PTT con un pin de una placa tipo Raspberry Pi, eligiendo chip y linea, solo en Linux, con libgpiod y, si falta, con sysfs como ultimo recurso.

### Escenario: Abrir sin disparar
- **CUANDO** se abre la linea
- **ENTONCES** nace ya como salida en su nivel de reposo (con la polaridad aplicada), de modo que abrirla nunca activa el PTT; al cerrar se deja en reposo antes de soltarla (con sysfs la linea ni siquiera se desexporta; con libgpiod el sistema libera la linea al cerrar y puede quedar flotante, por eso la guia pide una resistencia a masa)

### Escenario: Fuera de Linux o sin permisos
- **CUANDO** el sistema no es Linux o no hay chips accesibles
- **ENTONCES** el metodo aparece como no disponible con el motivo (`solo_linux`, `sin_chips_gpio`) y la pantalla muestra la guia de montaje y de permisos (grupo `gpio`)

## Requisito: Polaridad y temporizaciones

El sistema DEBE permitir invertir la polaridad y fijar un retardo previo y una cola de 0 a 2000 ms.

### Escenario: Polaridad invertida
- **CUANDO** se invierte la polaridad en tarjeta, pin o lineas del respaldo
- **ENTONCES** el reposo es nivel alto y el PTT activo nivel bajo; no se admite con la orden a la radio, VOX ni con DTR o RTS por el motor Hamlib (el validador lo rechaza)

### Escenario: Retardo previo
- **CUANDO** hay un retardo configurado
- **ENTONCES** el coordinador activa el PTT y espera ese tiempo antes de devolver, de modo que el audio no empieza antes; soltar el PTT no queda bloqueado durante la espera

### Escenario: Cola
- **CUANDO** el titular suelta el PTT y hay cola
- **ENTONCES** el PTT se libera pasado ese tiempo; en liberaciones de emergencia (limite, bloqueo, desconexion, suspension) se suelta de inmediato

## Requisito: Todo PTT pasa por el coordinador unico

El sistema DEBE hacer pasar todo PTT por `ICoordinadorPtt` (un titular, limite de tiempo, bloqueo, registro), venga de la pantalla local, la web, el movil, el radio compartido, el codigo interno o las pruebas.

### Escenario: Un solo punto
- **CUANDO** cualquier parte del Servicio activa o suelta el PTT
- **ENTONCES** lo hace por el coordinador, incluida la prueba de PTT (vinculando el coordinador mientras dura), de modo que el limite, el bloqueo y el registro valen para todo

### Escenario: Soltar es rapido
- **CUANDO** el coordinador recibe la orden de soltar
- **ENTONCES** la salida queda liberada en menos de 100 ms (P95) con tarjeta o pin y menos de 200 ms con el coordinador completo, medido con 50 muestras y dispositivos simulados

## Requisito: Liberacion garantizada del PTT

El sistema DEBE liberar el PTT en todos los caminos de salida: soltar, error, cierre normal, cierre brusco, perdida del cliente, desconexion del dispositivo, cambio de perfil, suspension y bloqueo.

### Escenario: Caminos de salida
- **CUANDO** ocurre un error al activar, se cierra el Servicio, se pierde el cliente o el tunel, se cambia de perfil o de radio, se desconecta el dispositivo, el sistema se suspende o se activa el bloqueo
- **ENTONCES** el PTT se libera y se registra la causa (`Error`, `CierreAplicacion`, `TitularDesconectado`, `SinLatido`, `ConexionPerdida`, `Forzada`, `RadioDesconectado`, `DispositivoDesconectado`, `Suspension`, `Bloqueo`)

### Escenario: Suspension del sistema
- **CUANDO** el sistema entra en suspension (evento de energia en Windows) o se detecta un salto de reloj de 8 s o mas al reanudar (red de seguridad en todos los sistemas)
- **ENTONCES** se libera el PTT y se registra `Suspension`; en Linux y macOS solo actua la red de seguridad (al reanudar), no hay evento previo

### Escenario: Audio de transmision
- **CUANDO** el coordinador libera el PTT del cliente `interno` por su cuenta (limite, bloqueo, suspension, dispositivo desconectado)
- **ENTONCES** `CorteDeAudioPorPtt` cancela el audio que se estaba emitiendo; si lo suelta el propio titular no se cancela nada

## Requisito: Estado seguro al arrancar

El sistema DEBE dejar liberado el PTT de los perfiles con tarjeta o pin al arrancar, antes de aceptar ordenes de transmitir, y no permitir transmitir si no lo consigue hasta que el usuario lo confirme.

### Escenario: Arranque correcto
- **CUANDO** el Servicio arranca
- **ENTONCES** `ServicioEstadoSeguroPtt` libera la salida de cada perfil con hardware propio (sin repetir las iguales) en menos de 3 s, antes de que el servidor escuche, y anota el arranque como listo; una tarjeta desenchufada o un metodo no disponible en el sistema no son fallo

### Escenario: Arranque fallido
- **CUANDO** la liberacion falla (por ejemplo sin permisos) o pasa de 3 s
- **ENTONCES** el coordinador rechaza todo PTT con 423 hasta que el usuario lo confirma en la pantalla (`POST /api/control-rig/ptt/confirmar-arranque`, con token) y se emite un aviso
- **Alcance:** las lineas DTR y RTS no se liberan al arrancar: el sistema las devuelve a reposo al morir el proceso

## Requisito: Limite de tiempo de transmision

El sistema DEBE liberar el PTT al alcanzar el limite configurado (10 a 180 s, por defecto 180 s, nunca mayor) y avisar al 60 % del limite.

### Escenario: Limite
- **CUANDO** una transmision alcanza el limite
- **ENTONCES** se libera y se registra `LimiteDeTiempo`; repetir la orden no lo amplia

### Escenario: Limite fuera de rango
- **CUANDO** el perfil trae un limite mayor de 180 s o menor de 10 s
- **ENTONCES** se rechaza indicando el maximo o el minimo (tambien desde fuera), y el coordinador acota siempre a ese rango

### Escenario: Aviso al 60 %
- **CUANDO** una transmision llega al 60 % del limite
- **ENTONCES** se emite un aviso con el tiempo restante una sola vez por transmision; la pantalla lo muestra con texto, sonido (dos pitidos) y vibracion si el navegador la permite

## Requisito: Prueba de PTT con aviso y prueba en seco

El sistema DEBE ofrecer una prueba que avise antes de transmitir, dure como maximo 2 s, libere siempre y exija el token de sesion local, y una prueba en seco sin audio que lea el estado de la salida.

### Escenario: Prueba normal
- **CUANDO** el usuario pulsa "Probar PTT"
- **ENTONCES** la pantalla pide confirmacion (antena o carga artificial), el Servicio transmite hasta 2 s por el coordinador y libera siempre, aunque falle; si no puede confirmar la liberacion desconecta la radio

### Escenario: Prueba en seco
- **CUANDO** el usuario elige "Prueba en seco"
- **ENTONCES** se activa y libera la salida unos 0,3 s sin audio y se muestra el estado leido con la salida activa y tras liberar (el pin se lee; la tarjeta no se puede leer y se indica); el aviso previo recuerda que una radio cableada a esa salida transmitira

### Escenario: Sin token
- **CUANDO** una peticion de probar, bloquear, confirmar el arranque o listar dispositivos llega sin el token de sesion local (otra pagina del equipo, la web o el movil)
- **ENTONCES** se responde 403 sin hacer nada; el antiguo `POST /api/control-rig/probar-ptt` y `HubRig.ProbarPtt` (hub local) tambien lo exigen

## Requisito: Registro de transmisiones

El sistema DEBE registrar cada transmision con inicio, duracion, metodo, origen y causa de liberacion en un historial local de 500 entradas, exportable sin datos de acceso.

### Escenario: Registro
- **CUANDO** termina una transmision por la causa que sea
- **ENTONCES** se anota en `transmisiones.jsonl` (JSON Lines, maximo 10 MB, se reescribe con las ultimas 500); el origen es solo la etiqueta (`local`, `web`, `movil`, `proxy`, `interno`, `radio`), nunca el identificador del usuario; un fallo de disco nunca impide soltar el PTT

### Escenario: Consulta y exportacion
- **CUANDO** el usuario abre el historial o lo exporta
- **ENTONCES** ve las ultimas 500 transmisiones de la mas reciente a la mas antigua y obtiene un CSV (`inicio_utc,duracion_ms,metodo,origen,causa`) con el origen neutralizado frente a formulas de hoja de calculo

## Requisito: Modo bloqueo de PTT

El sistema DEBE ofrecer un interruptor persistente que impida transmitir a todos los clientes.

### Escenario: Bloquear
- **CUANDO** el usuario activa el bloqueo (con confirmacion y token)
- **ENTONCES** primero se rechazan las nuevas peticiones (423, "PTT bloqueado") y despues se libera el PTT activo en menos de 200 ms con causa `Bloqueo`; la prueba de PTT, el codigo interno y el radio compartido tambien quedan bloqueados

### Escenario: Desbloquear y reiniciar
- **CUANDO** se desactiva el bloqueo o se reinicia el Servicio
- **ENTONCES** se puede transmitir sin reiniciar al desbloquear, y el estado se conserva al reiniciar (`bloqueo-ptt.json`); un archivo ilegible arranca desbloqueado con un aviso en el registro

## Requisito: Deteccion de PTT pegado (opcional)

El sistema DEBE poder contrastar su estado con el que informa la radio y forzar la liberacion si discrepan, pero apagado por defecto.

### Escenario: Pegado
- **CUANDO** la deteccion esta activada en el perfil y la radio informa de transmision durante mas de 1 s sin que ningun cliente la haya pedido
- **ENTONCES** se fuerza la liberacion, se avisa y se registra `PttPegado`

### Escenario: Por que esta apagada
- **CUANDO** la deteccion esta apagada (valor por defecto)
- **ENTONCES** no se hace nada: con un microfono de mano o un pedal conectado a la radio daria falsos positivos y pisaria al operador; con VOX queda siempre desactivada

## Requisito: Exportar e importar los ajustes de PTT

El sistema DEBE incluir los ajustes de PTT en la exportacion e importacion de perfiles, validandolos al importar.

### Escenario: Exportar
- **CUANDO** se exporta un perfil
- **ENTONCES** el archivo lleva metodo, salida, chip, linea, polaridad, retardo, cola y limite, pero no la ruta del dispositivo ni puertos

### Escenario: Importar
- **CUANDO** se importa un perfil con un metodo no disponible en este sistema
- **ENTONCES** se importa pendiente (inactivo) con un aviso que dice por que; un archivo anterior sin el bloque de PTT se lee con los valores por defecto

## Requisito: Compatibilidad con los perfiles anteriores

El sistema DEBE leer los perfiles guardados antes de este PRP sin perdida.

### Escenario: Formato anterior
- **CUANDO** un perfil guardado no tiene el bloque `Ptt`
- **ENTONCES** `MetodoPtt` y `PuertoPtt` se conservan tal cual y los ajustes nuevos toman los valores por defecto (180 s, sin retardo ni cola, polaridad normal, salida 3, deteccion de pegado apagada)

---

## Requisito: Liberacion pendiente, aviso y concesion explicita

El sistema DEBE conservar al titular hasta confirmar que el radio solto, avisar de una liberacion pendiente y anunciar la concesion del PTT solo cuando se concede de verdad.

### Escenario: La orden de soltar falla
- **CUANDO** la orden de soltar falla (cancelacion del llamante, error del radio o del puerto)
- **ENTONCES** el titular no se borra: queda `LiberacionPendiente`, el vigilante reintenta en cada tick (1 s) sin token del llamante y no se concede PTT nuevo hasta confirmar
- **Test:** tests/RadioAficionado.Servicio.Tests/ControlRig/LiberacionGarantizadaPttTests.cs

### Escenario: Aviso al usuario
- **CUANDO** el coordinador entra en liberacion pendiente
- **ENTONCES** emite `TipoAvisoPtt.LiberacionPendiente` una sola vez por transicion, con el texto `Rig_Ptt_Aviso_LiberacionPendiente` (es y en)
- **Test:** tests/RadioAficionado.Servicio.Tests/ControlRig/RegresionesAuditoriaCodigoPttTests.cs

### Escenario: Cambio de radio y cierre
- **CUANDO** `Vincular` recibe otro control con titular o liberacion pendiente, o se cierra la conexion del radio
- **ENTONCES** se suelta el PTT del control anterior (mejor esfuerzo, fuera del candado, 3 intentos al cerrar) y se avisa si no se confirma
- **Test:** tests/RadioAficionado.Servicio.Tests/ControlRig/RegresionesAuditoriaCodigoPttTests.cs

### Escenario: Concesion
- **CUANDO** el coordinador concede el PTT (resultado `Hecho`)
- **ENTONCES** dispara `ICoordinadorPtt.PttConcedido` (`ConcesionPtt`); un rechazo (`OcupadoPorOtro`) no lo dispara, y la implementacion por defecto de la interfaz no hace nada
- **Test:** tests/RadioAficionado.Servicio.Tests/ControlRig/RegresionesAuditoriaCodigoPttTests.cs

### Escenario: Transmision FT8
- **CUANDO** termina o se cancela una transmision FT8
- **ENTONCES** el PTT se suelta siempre en `finally` sin el token del llamante y detener la transmision corta el audio en curso
- **Test:** tests/RadioAficionado.Servicio.Tests/ControlRig/LiberacionGarantizadaPttTests.cs

## No construido todavia

- **Hardware real:** ninguna prueba se hizo con una tarjeta CM108 ni con una placa (`HW-PTT-01` a `HW-PTT-03` en `PENDIENTES.md`): el formato del informe esta contrastado con dos fuentes, pero no con un equipo.
- **Pantalla web publica y movil:** la Web conserva el selector de los cuatro metodos de siempre y los tiempos; el PTT por tarjeta o pin solo se configura en casa (decision del PRP). La vibracion en el movil es del PRP `movil-control-remoto`.
- **PRP futuros ya anotados:** `prp-ptt-heredado` (puerto paralelo), `prp-ptt-por-red`, `prp-ptt-hombre-muerto`.
