# Guia: probar con una radio real (HW-ENT, HW-RIG)

> Tiempo estimado: menos de 30 minutos. Esta guia **no transmite**: la transmision esta en la guia de [transmision con carga artificial](transmision-carga-artificial.md). Objetivo del PRP, pendiente de comprobar por una persona: que alguien sin conocimientos tecnicos la complete en ese tiempo.

## Requisitos previos

1. Una radio con interfaz de control (CAT por USB o por cable serie) encendida y conectada al equipo.
2. El motor Hamlib (`rigctld`) instalado. `ra-pruebas entorno` te dice si falta y como instalarlo.
3. Que ningun otro programa (WSJT-X, fldigi...) tenga el puerto de la radio abierto.
4. La app de casa (Servicio) configurada con el perfil de tu radio, o `rigctld` ya en marcha en `localhost:4532`.

## Pasos

1. **Verifica el entorno.** Ejecuta `ra-pruebas entorno`.
   - Resultado esperado: una lista con `[OK]` en el motor de la radio y en los puertos serie.
   - Si sale `[X]` o `[?]`: debajo de cada elemento se explica que es, para que sirve y como instalarlo en tu sistema.
2. **Comprueba la conexion.** Ejecuta `ra-pruebas rig --solo-lectura --rig localhost:4532` (cambia el destino si tu `rigctld` esta en otro sitio).
   - `HW-RIG-01`: debe leer la frecuencia en menos de 5 s.
   - `HW-RIG-02`: 50 cambios de frecuencia de 1 kHz con lectura de comprobacion; el percentil 95 debe ser menor de 500 ms. La frecuencia original se restaura al terminar.
   - `HW-RIG-03`: cambia USB y LSB y de banda; la radio debe reflejarlo.
   - `HW-RIG-05`: split ninguno y split de la radio.
   - Si no sale: ver "Si no sale" mas abajo.
3. **Pruebas de fallo (con la radio conectada, sin transmitir).** Ejecuta `ra-pruebas guiada rig --solo-lectura` y sigue las instrucciones:
   - `HW-RIG-06`: te pide desenchufar el cable USB, comprueba que se detecta, te pide enchufarlo y mide cuanto tarda en recuperarse.
   - `HW-RIG-07`: igual apagando la radio.
   - `HW-RIG-08`: te pide matar el proceso `rigctld`; la app debe reiniciarlo en menos de 10 s.
   - `HW-RIG-09`: te pide abrir el puerto con otro programa; la app debe mostrar "puerto ocupado" sin reintentar en bucle.
   En cada una la herramienta te pregunta ademas si la app mostro el estado correcto sin cerrarse. Responde `s`, `n` u `o` (omitir o "no se"): lo omitido queda **no probado**, nunca superado.
4. **Revisa el resumen.** Al final aparece el semaforo (`[VERDE]`, `[AMBAR]`, `[ROJO]`) con texto, los recuentos y el porcentaje confirmado.
5. **Guarda el resultado.** Ejecuta `ra-pruebas anadir-pendientes`. Se anade una seccion nueva al final de `PENDIENTES.md`; las lineas existentes no se modifican. Marca como confirmadas (`[x]`) las entradas del PRP de control de radio que correspondan.
6. **Ficha de compatibilidad.** En la carpeta de la sesion queda `ficha-<modelo>.md`. Si quieres, indica el fabricante de tu adaptador con `--adaptador "Silicon Labs CP2102"`.

## Si no sale

| Sintoma | Que hacer |
|---|---|
| "El motor de la radio no responde" | Arranca `rigctld` (la app lo hace sola si el perfil esta guardado) o pasa `--rig host:puerto`. Comprueba el firewall. |
| `HW-RIG-01` tarda mas de 5 s | Baja la velocidad en baudios al valor de la radio, comprueba el cable y que no haya otro programa en el puerto. |
| `HW-RIG-02` no cumple | El percentil 95 se informa con el valor medido. Anota la radio, la velocidad y el modo CAT en la ficha; puede ser el cuello del cable o de la radio. |
| Resultado "no concluyente" | Hubo menos de 50 muestras validas: la lectura de comprobacion no coincidio. Repite con la radio en reposo. |
| Permiso denegado en el puerto (Linux) | `sudo usermod -aG dialout $USER` y vuelve a iniciar sesion. |
| Ningun puerto en Windows | Instala el controlador del cable (Silicon Labs CP210x, FTDI...) y mira el Administrador de dispositivos. |

## Comandos por sistema

| Accion | Windows | Linux | macOS |
|---|---|---|---|
| Ver puertos | Administrador de dispositivos o `mode` | `ls /dev/ttyUSB* /dev/ttyACM*` | `ls /dev/cu.usb*` |
| Instalar Hamlib | Instalador de github.com/Hamlib/Hamlib/releases | `sudo apt install libhamlib-utils` | `brew install hamlib` |
| Ver quien usa el puerto | `handle` de Sysinternals | `sudo lsof /dev/ttyUSB0` | `lsof /dev/cu.usbserial*` |

## Anexo: Raspberry Pi como equipo de casa (arm64)

Lista especifica (pendiente de comprobar con una Raspberry Pi real):

1. Usa Raspberry Pi OS de 64 bits. Instala Hamlib con `sudo apt install libhamlib-utils` y el SDK de .NET 10 para arm64.
2. Puertos: el cable USB aparece como `/dev/ttyUSB0` o `/dev/ttyACM0`; tu usuario debe estar en el grupo `dialout`.
3. PTT por pin: `HW-PTT-04` con `RA_HW_GPIO=gpiochip0:17` (cambia la linea). Hace falta un transistor o un optoacoplador; ver la guia de montaje del PTT.
4. Rendimiento: ejecuta `ra-pruebas rig` con la app abierta y vigila que el percentil 95 siga bajo 500 ms; en una Pi 3 o anterior puede no cumplirse.
5. Para dejar la app como servicio, mira la guia de despliegue.
