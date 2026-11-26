# Especificacion: Seguimiento de satelites (Doppler, rotor, pasos y alertas)

> **Spec viva del PRP `prp-satelites-doppler-rotor`.** Describe el comportamiento ACTUAL de los satelites en la app de casa (Servicio y Escritorio) y en la Web publica (solo lectura). Se actualiza al archivar un PRP con delta de satelites.

**Area:** Satelites
**Ultima actualizacion:** 2026-11-25 (PRP: prp-satelites-doppler-rotor, fases construibles 0 a 8)

**Estado anterior (Fase 0, linea base):** el catalogo era estatico, los TLE vivian solo en memoria (descarga cada 360 min de CelesTrak, sin copia ni antiguedad, excepcion si no habia red), el calculo era un modelo kepleriano con J2 sin velocidad radial, el controlador y el panel de Escritorio usaban Madrid fijo, `ParsearTle` no comprobaba la suma de verificacion y el cliente de `rotctld` estaba registrado pero sin uso. Los tests que ya cubrian ese comportamiento (`CalculadorOrbitalTests`, `CatalogoSatelitesTests`, `ClienteRotctldTests`) siguen pasando; el modelo antiguo se conserva como `CalcularPosicionSimplificada` (respaldo para orbitas de espacio profundo y referencia de comparacion).

**Medida de la sustitucion del modelo (ADR-014):** contra SGP4 completo, el modelo simplificado difiere en la ISS hasta 149 Hz de Doppler a 435 MHz, 0,5 grados de elevacion y 19 km de distancia en las primeras 24 h tras la epoca (y mas con los dias): no cumple el criterio de 100 Hz, por lo que se sustituyo por SGP4.

---

## Requisito: Modelo orbital SGP4 con velocidad radial

El sistema DEBE calcular posicion, azimut, elevacion, distancia y velocidad radial de un satelite con SGP4 completo para orbitas de periodo menor de 225 minutos, con la precision de los vectores de referencia publicos.

### Escenario: Vectores de referencia
- **CUANDO** se propaga el caso 00005 (Vanguard 1) a 0 y 360 minutos
- **ENTONCES** posicion y velocidad coinciden con la referencia (1e-4 km en la epoca, 1e-3 km a 360 min)

### Escenario: Doppler analitico
- **CUANDO** se calcula el estado en 50 instantes de 10 pasos de la ISS
- **ENTONCES** la velocidad radial analitica coincide con la derivada numerica de la distancia dentro de 1 Hz a 435 MHz (el criterio era 100 Hz)

### Escenario: Orbita de espacio profundo
- **CUANDO** el periodo es de 225 minutos o mas (por ejemplo un satelite geoestacionario o Molniya)
- **ENTONCES** SGP4 lanza `PropagacionOrbitalException`, y `CalcularPosicion` y `CalcularEstado` recurren al modelo simplificado con una derivada numerica de la distancia (precision no garantizada, DEUDA.md)

---

## Requisito: Predictor de pasos refinado

El sistema DEBE predecir los pasos muestreando cada 30 s y refinando inicio, fin y elevacion maxima, con filtro de elevacion minima.

### Escenario: Contra un barrido de 1 s
- **CUANDO** se compara un paso con un barrido de 1 s del mismo modelo
- **ENTONCES** inicio y fin difieren menos de 1,5 s y la elevacion maxima menos de 0,05 grados (el criterio era 30 s y 1 grado)

### Escenario: Paso ya empezado
- **CUANDO** el rango de busqueda empieza con el satelite sobre el horizonte
- **ENTONCES** el paso se abre en el inicio del rango

### Escenario: Elevacion minima
- **CUANDO** se fija una elevacion minima en la llamada
- **ENTONCES** solo se listan pasos que la superan

---

## Requisito: Elementos orbitales guardados y verificados

El sistema DEBE guardar los elementos orbitales en el equipo con fecha, validar la suma de verificacion de cada linea, mostrar su antiguedad, actualizarlos de forma segura y funcionar sin conexion con la ultima copia.

### Escenario: Descarga valida
- **CUANDO** se descargan elementos con alguno corrupto
- **ENTONCES** las lineas corruptas se descartan (y se cuentan), la copia se sustituye de forma atomica y la fecha queda guardada

### Escenario: Sin conexion
- **CUANDO** la fuente no responde
- **ENTONCES** se usa la ultima copia guardada, se reintenta con espera creciente (5 min, 10, 20... hasta 6 h) y la copia no se sobrescribe

### Escenario: Descarga hostil
- **CUANDO** la respuesta supera el tamano maximo (4 MB), tarda mas de 20 s, no es HTTPS o no trae elementos validos
- **ENTONCES** se rechaza y se conserva la copia anterior

### Escenario: Antiguedad
- **CUANDO** los elementos tienen mas de 7 dias
- **ENTONCES** se marcan como antiguos y se propone actualizar; con mas de 30 dias el seguimiento exige confirmacion explicita

### Escenario: Importar un archivo
- **CUANDO** el usuario importa un archivo de elementos
- **ENTONCES** se validan y se anaden a la copia local sin perder los existentes, y un elemento mas antiguo no sustituye a uno mas nuevo

### Escenario: Descarga automatica desactivable
- **CUANDO** el usuario desactiva la descarga automatica
- **ENTONCES** solo se usa la copia guardada y la actualizacion o importacion manual

---

## Requisito: Correccion Doppler y relacion del transpondedor

El sistema DEBE calcular la frecuencia de bajada recibida y la de subida a transmitir en cada instante, con la relacion directa o invertida del transpondedor y el modo de cada sentido.

### Escenario: Sentido del Doppler
- **CUANDO** el satelite se acerca
- **ENTONCES** la frecuencia de bajada es mayor que la nominal y la de subida enviada menor, y al alejarse ocurre lo contrario

### Escenario: Lineal invertido
- **CUANDO** el usuario sube la frecuencia de bajada en un transpondedor lineal invertido
- **ENTONCES** la de subida baja la misma cantidad, la bajada va en USB y la subida en LSB

### Escenario: Lineal directo y FM
- **CUANDO** el transpondedor es lineal directo o de FM
- **ENTONCES** la subida sigue a la bajada con el mismo signo (directo) o permanece fija (FM), y los modos son SSB/SSB o FM/FM

### Escenario: Paso minimo
- **CUANDO** la variacion respecto de la ultima orden es menor que el paso minimo (10 Hz en SSB y CW, 100 Hz en FM)
- **ENTONCES** no se envia una orden nueva al radio

### Escenario: Offset de calibracion
- **CUANDO** el usuario fija un offset Doppler
- **ENTONCES** las frecuencias de bajada y subida se desplazan esos hercios sin cambiar la relacion entre ellas

### Escenario: Mientras se transmite
- **CUANDO** la subida cambiaria mas de 300 Hz y el radio transmite
- **ENTONCES** la subida se pospone hasta soltar el PTT

### Escenario: Girar el mando
- **CUANDO** el usuario gira el mando de bajada
- **ENTONCES** el programa toma la nueva bajada nominal (descontados Doppler y offset) y recalcula la subida; una frecuencia que coincide con una orden propia reciente no se toma por mando

---

## Requisito: Apuntado del rotor con limites

El sistema DEBE mover el rotor siguiendo el satelite, dentro de los limites confirmados por el usuario, eligiendo el sentido de giro que evita los topes y limitando la velocidad.

### Escenario: Sin limites
- **CUANDO** el rotor esta activado pero sus limites no estan confirmados
- **ENTONCES** el seguimiento no arranca (400) y el rotor no se toca

### Escenario: Cruce del norte
- **CUANDO** el paso cruza el norte
- **ENTONCES** se planifica la vuelta que evita el tope (recorrido de hasta 450 grados) y, si no cabe en los limites, el paso se rechaza (409) sin mover el rotor

### Escenario: Flip y cenit
- **CUANDO** el rotor admite elevacion hasta 180 grados y la posicion volteada esta mas cerca
- **ENTONCES** se usa; cerca del cenit se avisa de la perdida de apuntado

### Escenario: Velocidad maxima
- **CUANDO** el movimiento exigido supera la velocidad maxima configurada
- **ENTONCES** se recorta y se avisa; solo se envia la posicion mas reciente

### Escenario: Preparacion y reposo
- **CUANDO** empieza la ventana de preparacion
- **ENTONCES** el rotor se coloca donde estara el satelite al alcanzar la elevacion minima; al terminar el paso va al reposo configurado

### Escenario: Criterio de apuntado
- **CUANDO** se sigue la ISS con velocidad limitada a 6 grados por segundo en pasos no cenitales
- **ENTONCES** el error de apuntado es menor de 3 grados y no hay ningun incumplimiento de los limites (medido con SGP4 en 8 pasos)

---

## Requisito: Servicio de seguimiento por pasos

El sistema DEBE unir radio, rotor y calculo en un seguimiento con maquina de estados (inactivo, preparando, siguiendo, pausado, emergencia, finalizado), con preparacion, restauracion del radio al final, resumen del paso, modo solo mostrar y simulacion.

### Escenario: Paso completo
- **CUANDO** el usuario pulsa Seguir antes del inicio del paso
- **ENTONCES** se prepara el radio (modos y split), se coloca el rotor, se empieza a seguir al alcanzar la elevacion minima y al terminar el rotor va a reposo, el radio se restaura y se guarda un resumen

### Escenario: Solo mostrar
- **CUANDO** se activa solo mostrar
- **ENTONCES** se calcula y se muestra todo sin enviar ninguna orden al radio ni al rotor

### Escenario: Simulacion
- **CUANDO** se activa la simulacion
- **ENTONCES** el paso se reproduce con reloj acelerado (1 a 600) sobre un radio y un rotor simulados, sin tocar equipos reales y con el modo demo activo o sin radio

### Escenario: Un solo seguimiento
- **CUANDO** hay un seguimiento en curso y se pide otro
- **ENTONCES** se rechaza con 409 y el motivo; el seguimiento automatico lo anota en su alerta

### Escenario: Degradacion
- **CUANDO** falta el ejecutable `rotctld` o el rotor no conecta
- **ENTONCES** el seguimiento sigue solo con Doppler y avisa; sin radio ni rotor pasa a solo mostrar

### Escenario: Elementos o reloj dudosos
- **CUANDO** los elementos tienen mas de 30 dias, falta confirmarlos o el reloj difiere mas de 2 s del servidor de hora
- **ENTONCES** el seguimiento manual avisa (los elementos caducados exigen confirmacion) y el automatico no empieza

---

## Requisito: Seguridad del rotor y de la transmision

El sistema DEBE detener el rotor ante cualquier fallo, ofrecer parada de emergencia que libere la transmision por el coordinador unico de PTT y no activar nunca el PTT por si mismo.

### Escenario: Parada de emergencia
- **CUANDO** el usuario pulsa la parada de emergencia
- **ENTONCES** el rotor se detiene (parada confirmada), la transmision se libera por el coordinador con respaldo directo en el radio y el seguimiento queda en pausa, todo en menos de un segundo aunque rotor o coordinador no respondan

### Escenario: Fallos en pleno paso
- **CUANDO** fallan el radio, el rotor o el calculo
- **ENTONCES** el rotor se detiene, el seguimiento se pausa con el motivo y no se envian mas ordenes de movimiento

### Escenario: Vigilante independiente
- **CUANDO** el bucle de seguimiento deja de dar latido (5 s o cinco intervalos)
- **ENTONCES** un vigilante propio detiene el rotor y pausa

### Escenario: Contexto
- **CUANDO** el usuario cambia de perfil de radio o se activa el modo demo durante el seguimiento
- **ENTONCES** el seguimiento se pausa y no envia ordenes reales; reanudar exige confirmacion

### Escenario: Cierre de la aplicacion
- **CUANDO** se cierra la aplicacion durante un seguimiento
- **ENTONCES** el rotor queda detenido (sin ir a reposo) y la transmision liberada

### Escenario: Proceso del rotor
- **CUANDO** se arranca `rotctld`
- **ENTONCES** escucha SOLO en 127.0.0.1 (`-T 127.0.0.1` fijo, el perfil no puede cambiarlo), con los argumentos como lista sin shell, un puerto serie validado y un archivo de PID que limpia huerfanos del arranque anterior

---

## Requisito: Convivencia con el control remoto

El sistema DEBE impedir que las ordenes remotas pisen un seguimiento y admitir como unica orden remota la parada del propietario.

### Escenario: Ordenes de frecuencia
- **CUANDO** un cliente remoto ordena frecuencia, banda, modo, VFO o split mientras el seguimiento controla el radio
- **ENTONCES** se rechaza con 409 `seguimiento_activo` y queda en la auditoria; el usuario local puede girar el mando

### Escenario: Parada remota
- **CUANDO** el propietario autenticado envia `DetenerSeguimiento` por el relay
- **ENTONCES** se ejecuta la parada de emergencia (origen `remoto:usuario`); cualquier otro usuario recibe 403

### Escenario: Sin ordenes de movimiento desde fuera
- **CUANDO** se intenta iniciar, pausar, reanudar, ajustar o mover el rotor sin la cabecera del panel local
- **ENTONCES** la API local responde 403 y el contrato remoto no tiene ninguna orden de ese tipo

---

## Requisito: Ubicacion real de la estacion

El sistema DEBE calcular los pasos con la ubicacion de la estacion del usuario y no usar nunca una de ejemplo.

### Escenario: Ubicacion configurada
- **CUANDO** el usuario tiene localizador Maidenhead o coordenadas exactas en su configuracion
- **ENTONCES** las predicciones y el seguimiento las usan (las coordenadas exactas tienen prioridad)

### Escenario: Sin ubicacion
- **CUANDO** no hay ubicacion valida
- **ENTONCES** la API devuelve una lista vacia con `requiereUbicacion`, el seguimiento responde 400 y Escritorio avisa; no se calcula nada

---

## Requisito: Alertas y seguimiento automatico

El sistema DEBE avisar de los pasos de los satelites favoritos con la antelacion configurada y, si el usuario lo activa, iniciar el seguimiento solo.

### Escenario: Alerta
- **CUANDO** falta la antelacion configurada para un paso de un favorito que cumple sus filtros (elevacion minima, solo de dia, solo alta elevacion)
- **ENTONCES** se emite una alerta una sola vez con satelite, hora, elevacion y direccion; con las alertas desactivadas no se emite ninguna

### Escenario: Seguimiento automatico
- **CUANDO** el seguimiento automatico esta activo y llega la alerta
- **ENTONCES** se inicia solo, salvo que haya rotor sin confirmacion de zona despejada vigente (24 h), reloj desfasado o sin verificar, o otro seguimiento en curso; el motivo queda en la alerta

### Escenario: Autodiagnostico
- **CUANDO** el usuario pulsa Autodiagnostico
- **ENTONCES** se comprueban ubicacion, radio, rotor, elementos orbitales, hora y confirmacion de zona, con la accion recomendada de cada fallo

---

## Requisito: Pantallas y exportaciones

El sistema DEBE ofrecer un panel en el Servicio (web local) y en Escritorio, y una vista de solo lectura en la Web publica, con temas, i18n es/en, estados vacio, carga y error, accesibilidad, atajos, importar y exportar ajustes, calendario `.ics` y lista imprimible.

### Escenario: Primera vez
- **CUANDO** el usuario abre el panel sin seguimiento
- **ENTONCES** ve un texto de ayuda y un estado vacio que explica los pasos para empezar, en su idioma

### Escenario: Exportar ajustes
- **CUANDO** el usuario exporta ajustes y favoritos
- **ENTONCES** el archivo no incluye la ubicacion exacta salvo que se pida, y al importarlo nunca se importan la confirmacion de zona, el seguimiento automatico ni los limites confirmados del rotor

### Escenario: Calendario
- **CUANDO** el usuario descarga el calendario
- **ENTONCES** obtiene un `.ics` con satelite, inicio y fin en UTC, elevacion maxima y direccion

### Escenario: Web publica
- **CUANDO** el servicio local informa del seguimiento
- **ENTONCES** el navegador del propietario ve estado, azimut y elevacion (sin ubicacion ni configuracion del rotor) y un unico boton: la parada de emergencia
