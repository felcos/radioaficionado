# Guia: PTT por tarjeta de sonido, por pin de la placa y resto de metodos

> Guia del PRP `prp-ptt-gpio-cm108`. Lo escrito aqui sobre el cableado y los permisos **no se ha comprobado con un equipo real** (ver `PENDIENTES.md`, `HW-PTT-01` a `HW-PTT-03`): el codigo se ha probado con dispositivos simulados. Antes de transmitir con un montaje nuevo, usa carga artificial, baja la potencia y empieza por la **prueba en seco**.

## 1. Que metodo elegir

| Tu interfaz o montaje | Metodo habitual | Notas |
|---|---|---|
| El propio radio sabe activar el PTT por el cable CAT/USB | **Orden a la radio (CAT)** | Es el valor por defecto. Con Hamlib se envia `T 1`. |
| Interfaz con una linea del puerto serie para el PTT (adaptador USB-serie) | **Linea DTR** o **Linea RTS** | Segun a cual cablee el fabricante. Con Hamlib se lanza `rigctld` con `-P DTR|RTS`. |
| Tarjeta de sonido USB con chip C-Media (CM108, CM109, CM119) o SSS1621/1623 con salida de PTT | **Tarjeta de sonido (CM108)** | Es el caso de muchas interfaces baratas. La app escribe un informe HID; no depende de Hamlib. |
| Interfaz que conmuta sola al detectar audio (tipo SignaLink) | **VOX** | La app no activa ninguna linea; ajusta el VOX de la interfaz o de la radio. |
| Raspberry Pi u otra placa con pines GPIO | **Pin de la placa (GPIO)** | Solo Linux. Hace falta un transistor o un optoacoplador. |

> La columna "Metodo habitual" es orientativa y **no esta verificada producto a producto**: consulta la documentacion de tu interfaz.

## 2. Tarjetas CM108: que se envia y que se configura

- La app escribe en el dispositivo HID un informe de 5 bytes: identificador (0), escribir GPIO (0), valores de salida, direccion (1 = salida) y SPDIF (0). Por ejemplo, la salida 3 en alto es `00 00 04 04 00` y en bajo `00 00 00 04 00`. El formato se contrasto con el codigo de Hamlib y de Direwolf.
- **Salida (1 a 8):** casi todas las interfaces usan la 3 (GPIO3, la esquina del chip). Los SSS1621/SSS1623 solo tienen dos. Si tu interfaz usa otra, cambia el numero y prueba en seco.
- **Dos tarjetas iguales:** aparecen con distinta ruta USB; elige una. Si no eliges ninguna se usa la primera compatible.
- **Tarjetas conocidas** (con aviso "no verificada" si no estan): C-Media `0d8c:0008` a `000f`, `0012` (CM108B), `0013` (CM119B), `0139` (CM108AH), `013a` (CM119A), `013c`; SSS `0c76:1605`, `1607`, `160b`; AIOC `1209:7388`.
- **"Ocupado":** otra aplicacion (WSJT-X, Direwolf...) tiene la tarjeta. Cierrala y pulsa "Actualizar dispositivos".

### Permisos

| Sistema | Que hacer |
|---|---|
| Linux | Crea `/etc/udev/rules.d/99-ptt-cm108.rules` con `KERNEL=="hidraw*", ATTRS{idVendor}=="0d8c", MODE="0660", GROUP="plugdev"` (cambia el `idVendor` si tu tarjeta es otra); `sudo usermod -aG plugdev $USER`; `sudo udevadm control --reload-rules && sudo udevadm trigger`; vuelve a conectar la tarjeta y a iniciar sesion. La app **no instala nada sola**. |
| macOS | Ajustes del Sistema > Privacidad y seguridad > Monitorizacion de entradas: permite a la aplicacion y reiniciala. |
| Windows | No hace falta nada especial; solo cerrar los demas programas que usen la tarjeta. |

## 3. Pin de la placa (GPIO, solo Linux)

- **Chip y linea:** normalmente `gpiochip0` y el numero de linea del pin (en una Raspberry Pi, el numero BCM). La lista de chips sale de `/dev/gpiochip*`.
- **Libgpiod y sysfs:** la app usa libgpiod (`System.Device.Gpio`); si no esta, usa `/sys/class/gpio` como ultimo recurso. Con libgpiod, al cerrar la aplicacion el sistema libera la linea y puede quedar flotante: pon una resistencia de unos 10 kΩ de la base a masa para que no se active sola.
- **Permisos:** `sudo usermod -aG gpio $USER` y volver a iniciar sesion.
- **Nunca conectes el pin directamente a la radio.** El pin da 3,3 V y solo unos pocos mA (consulta la documentacion de tu placa para el limite exacto).

### Montaje con transistor (ejemplo)

```mermaid
flowchart LR
    GPIO["Pin GPIO (3,3 V)"] --> R1["Resistencia 1 kΩ"]
    R1 --> B["Base del NPN (2N2222, BC547...)"]
    B --- R2["10 kΩ a masa"]
    E["Emisor"] --> GND["Masa comun"]
    C["Colector"] --> PTT["Linea PTT de la radio (activa a masa)"]
```

Esto vale para radios cuyo PTT se activa **uniendo la linea de PTT a masa**. Si tu radio es distinta (PTT por tension, por un contacto de rele...), consulta su manual. Con un **optoacoplador**: pin → resistencia de 330 a 470 Ω → LED del optoacoplador → masa; el fototransistor une la linea de PTT a la masa de la radio (el aislamiento evita lazos de masa).

## 4. Polaridad, retardo, cola y limite

- **Polaridad invertida:** el reposo pasa a nivel alto y el PTT activo a nivel bajo. Util si la radio transmite al abrir el puerto o al arrancar el equipo. No existe para la orden a la radio, VOX ni DTR/RTS por el motor Hamlib (si lo necesitas, usa el respaldo nativo).
- **Retardo antes del audio** (0 a 2000 ms): da tiempo al rele o a la radio a conmutar antes de que salga audio.
- **Cola** (0 a 2000 ms): mantiene el PTT un poco tras el audio, para no cortar el final.
- **Limite** (10 a 180 s): la app suelta sola el PTT al llegar. **Nunca** puede superar 180 s. Al 60 % avisa con texto, sonido y vibracion.
- **Detectar PTT pegado:** desactivado por defecto. Si lo activas y la radio informa de transmision durante mas de 1 s sin que la app lo haya pedido, fuerza la liberacion. **No lo actives** si usas micro de mano o pedal en la radio: la app te cortaria.

## 5. Seguridad y comprobaciones

1. **Prueba en seco** (sin audio): activa y libera la salida unos 0,3 s y lee el estado. Ojo: **si la radio esta cableada a esa salida, transmitira**. Desconecta el cable de PTT o usa carga artificial.
2. **Probar PTT:** transmite como maximo 2 s y libera siempre. Pide confirmacion y exige el token de la sesion local.
3. **Modo bloqueo:** el interruptor "Bloquear PTT" suelta lo que este activo y rechaza toda peticion (pantalla local, web, movil, programas conectados). Se conserva al reiniciar.
4. **Estado seguro al arrancar:** el Servicio libera la salida de cada perfil con tarjeta o pin antes de aceptar ordenes. Si falla (por ejemplo, sin permisos), no se transmite hasta que lo confirmes en la pantalla de radio.
5. **Historial:** cada transmision queda registrada (inicio, duracion, metodo, origen y por que termino) y se puede exportar a CSV. Sirve para aclarar una incidencia de interferencias.
6. **Suspension del equipo:** el PTT se libera antes de suspender (Windows) o al reanudar (red de seguridad en todos los sistemas).

> Ningun software puede garantizar la liberacion si el propio PC se cuelga. Para eso hace falta un interruptor de seguridad por hardware ("hombre muerto"), anotado como PRP futuro `prp-ptt-hombre-muerto`.
