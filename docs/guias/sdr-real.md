# Guia: probar con un receptor SDR real (HW-ENT-03, HW-SDR)

> Esta guia no transmite. Nada se ha comprobado con un receptor real (ver `PENDIENTES.md`, `HW-SDR-01` a `HW-SDR-06`): el codigo se probo con un receptor simulado con tono sintetico, ruido determinista, error de reloj en ppm y perdida de bloques configurables.

## Requisitos previos

1. Un receptor SDR conectado (RTL-SDR u otro con modulo de SoapySDR).
2. SoapySDR con el modulo de tu receptor y su controlador. `ra-pruebas entorno` te dice que falta.
3. Para `HW-SDR-04`: una emisora de frecuencia conocida y estable (una emisora de FM comercial, un baliza o un canal de tiempo) y su frecuencia exacta.

## Instalacion de controladores

| Sistema | Pasos |
|---|---|
| Windows | Instala SoapySDR con modulos (por ejemplo PothosSDR). Para un RTL-SDR, sustituye el controlador de television con **Zadig** (WinUSB). |
| Linux | `sudo apt install soapysdr-tools soapysdr-module-rtlsdr` (o el modulo de tu receptor). Comprueba con `SoapySDRUtil --find`. Anade las reglas udev del receptor y vuelve a conectarlo. |
| macOS | `brew install soapysdr soapyrtlsdr`. Comprueba con `SoapySDRUtil --find`. |

La eleccion exacta de paquete por sistema **no esta verificada** (queda anotada para la Fase 3 del PRP): ajusta segun tu receptor.

## Pasos

1. **Entorno:** `ra-pruebas entorno`. `HW-ENT-03` debe salir `[OK]` con el nombre del receptor.
2. **Listar y abrir:** `ra-pruebas sdr`. `HW-SDR-01` abre el primer receptor.
3. **Captura de 10 s:** `HW-SDR-02` captura a 2,4 Msps (cambia con `--tasa-sdr 2048000` si tu equipo no llega). Se informa de las muestras recibidas, las esperadas y las **perdidas estimadas**. Son estimadas porque el receptor no las cuenta: se comparan las recibidas con las esperadas por tiempo y tasa. Si hay perdidas, baja la tasa y anota el limite de tu equipo.
4. **Ganancia y ancho de banda:** `HW-SDR-03` sube 20 dB la ganancia y reduce a la mitad el ancho de banda y mide el cambio de potencia. Comprueba ademas el espectro en la app.
5. **Emisora de referencia:** `ra-pruebas sdr --referencia-mhz 100.5` (tu emisora). `HW-SDR-04` sintoniza esa frecuencia y mide la desviacion en partes por millon (positiva: la emisora aparece por encima de lo que deberia). Si la senal es debil o hay varias emisoras, sale "no concluyente".
6. **Waterfall (`HW-SDR-05`) y desconexion en caliente (`HW-SDR-06`):** `ra-pruebas guiada sdr`. La segunda te pide desenchufar el receptor y comprueba que los bloques dejan de llegar; tu confirmas que la app avisa sin cerrarse de golpe.

## Grabar y repetir sin receptor

- `ra-pruebas sdr --grabar` guarda la captura (`captura-<fecha>.iq` y un `.json` con la tasa y la frecuencia) en `pruebas-hardware/resultados/capturas`.
- `ra-pruebas sdr --reproducir captura.iq` repite la prueba con esa captura, sin receptor, y sirve para detectar regresiones.

## Si no sale

| Sintoma | Que hacer |
|---|---|
| "SoapySDR no esta disponible" | Instala SoapySDR y comprueba que su libreria esta en la ruta de bibliotecas del sistema. |
| "No hay ningun receptor" | Revisa el cable, el controlador (Zadig en Windows) y las reglas udev (Linux). |
| Muchas muestras perdidas | Usa un puerto USB 2.0 directo (sin concentrador), baja la tasa y cierra otros programas que usen el receptor. |
| "No concluyente" en `HW-SDR-04` | Elige una emisora mas fuerte o una antena mejor. |
