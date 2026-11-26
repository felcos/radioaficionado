# Listas de comprobacion con identificadores

> Generada desde el catalogo de `ra-pruebas` (`ra-pruebas catalogo`). Los identificadores son estables y **no se reutilizan**: una prueba nueva recibe el siguiente numero libre. Cada resultado se vincula a su identificador. `[transmite]` indica que la prueba puede transmitir (exige `--transmitir`, `RA_HW_PERMITIR_TX=SI`, aviso y confirmacion escrita).

Columna Estado: marca a mano `superada`, `fallada` o `no probada` (la herramienta lo hace por ti con `anadir-pendientes`). Una prueba no probada nunca cuenta como superada.


## Entorno (HW-ENT)

| ID | Prueba | Accion | Resultado esperado o medida | Transmite | Estado |
|----|--------|--------|------------------------------|-----------|--------|
| HW-ENT-01 | Motor de la radio presente y version fijada | Buscar rigctld y rigctl | Version y huella coinciden con las del PRP de control de radio | no | |
| HW-ENT-02 | Puertos serie y dispositivos de audio detectados | Listar puertos serie y audio | Lista con al menos el de la radio | no | |
| HW-ENT-03 | Receptor SDR y controladores | Cargar SoapySDR y listar dispositivos | Dispositivo listado | no | |
| HW-ENT-04 | Emulador Android y adb | Buscar adb y emulator | Emulador arrancable | no | |
| HW-ENT-05 | Virtualizacion activa | Comprobar KVM, Hyper-V o HAXM | Sin error de aceleracion | no | |

## Radio y CAT (HW-RIG)

| ID | Prueba | Accion | Resultado esperado o medida | Transmite | Estado |
|----|--------|--------|------------------------------|-----------|--------|
| HW-RIG-01 | Conectar con el perfil y probar CAT | Conectar y leer el estado | Frecuencia leida en menos de 5 s | no | |
| HW-RIG-02 | Cambiar frecuencia desde la app | 50 cambios de frecuencia con lectura de comprobacion | Radio y app coinciden; p95 menor de 500 ms | no | |
| HW-RIG-03 | Cambiar modo y banda | Cambiar modo y banda y leer | La radio refleja el cambio | no | |
| HW-RIG-04 | Leer S-meter, SWR y ALC en transmision de prueba | Transmitir 2 s con carga artificial y leer | Valores plausibles, sin error | si | |
| HW-RIG-05 | Split ninguno, radio y simulado | Activar cada tipo de split y leer | La frecuencia de transmision es la esperada | no | |
| HW-RIG-06 | Desenchufar el cable USB | Desenchufar y volver a enchufar | Estado desconectado y reconexion al volver | no | |
| HW-RIG-07 | Apagar la radio | Apagar y encender la radio | Estado desconectado y reintento con espera creciente | no | |
| HW-RIG-08 | Matar el proceso del motor | Terminar rigctld | Reinicio en menos de 10 s | no | |
| HW-RIG-09 | Puerto ocupado por otro programa | Abrir el puerto con otro programa | Mensaje de puerto ocupado sin reintento en bucle | no | |
| HW-RIG-10 | Prueba de larga duracion de 8 horas sin transmitir (solo con --larga) | Leer la radio durante 8 horas y registrar reconexiones, memoria y muestras perdidas | Sin errores sin recuperar y sin crecimiento anormal de memoria | no | |

## PTT y transmision (HW-PTT)

| ID | Prueba | Accion | Resultado esperado o medida | Transmite | Estado |
|----|--------|--------|------------------------------|-----------|--------|
| HW-PTT-01 | Probar PTT por orden con carga artificial | Transmitir 2 s y liberar | Transmite 2 s como maximo y libera | si | |
| HW-PTT-02 | Probar PTT por DTR y por RTS | Activar cada linea 1 s | La linea activa la radio; libera siempre | si | |
| HW-PTT-03 | Probar PTT por tarjeta CM108 | Activar y soltar la salida de la tarjeta | Transmite y libera; p95 de liberacion menor de 100 ms | si | |
| HW-PTT-04 | Probar PTT por pin de placa (Linux) | Activar y soltar el pin | Transmite y libera | si | |
| HW-PTT-05 | Cierre brusco de la app transmitiendo | Matar la app durante una transmision de prueba | Al volver a abrir, PTT liberado en menos de 3 s | si | |
| HW-PTT-06 | Limite de tiempo con el limite del perfil reducido a 10 s | Reducir el limite a 10 s, transmitir y esperar | Se libera sin intervencion a los 10 s (carga artificial); tope duro 12 s | si | |
| HW-PTT-07 | Latencia de PTT | Ciclos de activar y liberar con tope de 2 s de transmision | p95 menor de 200 ms | si | |

## Receptor SDR (HW-SDR)

| ID | Prueba | Accion | Resultado esperado o medida | Transmite | Estado |
|----|--------|--------|------------------------------|-----------|--------|
| HW-SDR-01 | Listar y abrir receptor | Listar dispositivos y abrir el primero | Abre sin error | no | |
| HW-SDR-02 | Capturar 10 s a 2,4 Msps | Capturar y contar muestras | Muestras perdidas igual a 0 o informadas | no | |
| HW-SDR-03 | Ganancia y ancho de banda | Cambiar ganancia y ancho de banda | Cambios reflejados en el espectro | no | |
| HW-SDR-04 | Emisora de referencia | Medir la desviacion de una emisora de frecuencia conocida | Desviacion en partes por millon informada | no | |
| HW-SDR-05 | Waterfall del SDR en la app | Abrir el waterfall en la app | Imagen en vivo con la emisora visible | no | |
| HW-SDR-06 | Desconectar el receptor en caliente | Desenchufar el receptor | Aviso sin cierre brusco de la app | no | |

## Movil (HW-MOV)

| ID | Prueba | Accion | Resultado esperado o medida | Transmite | Estado |
|----|--------|--------|------------------------------|-----------|--------|
| HW-MOV-01 | Instalar y abrir en el emulador | Instalar la app y abrirla | Arranca en menos de 3 s tras el primer arranque | no | |
| HW-MOV-02 | Iniciar sesion contra la web local o publica | Iniciar sesion en el movil | Panel visible; sin contrasena guardada | no | |
| HW-MOV-03 | Cambiar frecuencia desde el movil | Cambiar la frecuencia 50 veces | p95 menor de 500 ms | no | |
| HW-MOV-04 | PTT mantenido, soltar, bloqueo de pantalla y segundo plano | Mantener PTT y bloquear la pantalla o enviar la app a segundo plano | Siempre liberado; en menos de 2 s | si | |
| HW-MOV-05 | Modo avion durante una transmision de prueba | Activar modo avion con el PTT mantenido | PTT liberado en menos de 2 s | si | |
| HW-MOV-06 | Waterfall en bajo consumo | Medir el trafico con el waterfall abierto | Trafico menor de 5 KB/s | no | |
| HW-MOV-07 | Giro de pantalla y una mano | Girar la pantalla y manejar con una mano | Controles accesibles | no | |
| HW-MOV-08 | Telefono fisico (si lo hay) | Repetir las pruebas en un telefono | Mismos resultados que en el emulador | no | |

## Extremo a extremo (HW-E2E)

| ID | Prueba | Accion | Resultado esperado o medida | Transmite | Estado |
|----|--------|--------|------------------------------|-----------|--------|
| HW-E2E-01 | Radio, casa, web y movil: cambio de frecuencia | Cambiar la frecuencia en el movil y comprobar la radio | Coinciden los cuatro puntos | no | |
| HW-E2E-02 | Revocar el dispositivo desde la web | Revocar el movil en la web | El movil pierde acceso en menos de 10 s | no | |
| HW-E2E-03 | Cae la conexion de casa | Cortar la red del equipo de casa | El movil muestra radio no disponible | no | |
| HW-E2E-04 | Dos clientes pidiendo PTT | Pedir PTT desde dos clientes a la vez | Solo uno lo obtiene | si | |
| HW-E2E-05 | Corte de red del movil en mitad de una transmision de prueba | Cortar la red del movil con el PTT mantenido | PTT liberado en menos de 2 s | si | |

## TNC KISS (HW-TNC)

| ID | Prueba | Accion | Resultado esperado o medida | Transmite | Estado |
|----|--------|--------|------------------------------|-----------|--------|
| HW-TNC-01 | Bucle KISS del TNC simulado o propio | Enviar una trama KISS y leerla de vuelta | La trama vuelve identica | no | |
| HW-TNC-02 | TNC real por TCP KISS (solo escucha, sin transmitir) | Conectar al TNC y escuchar 2 s | Conexion abierta sin error | no | |

## Umbrales

| Medida | Umbral |
|---|---|
| Cambio de frecuencia (percentil 95) | 500 ms |
| Activacion de PTT (percentil 95) | 200 ms |
| Liberacion de PTT por tarjeta CM108 (percentil 95) | 100 ms |
| Muestras minimas para concluir | 50 |
| Regresion de latencia que se avisa | mas de un 20 % respecto a la ultima medicion |
| Liberacion por corte de red | menos de 2 s (tolerancia de medicion 0,5 s) |

