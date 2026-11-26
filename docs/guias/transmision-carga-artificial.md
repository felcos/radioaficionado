# Guia: pruebas de transmision con carga artificial (HW-PTT, HW-RIG-04)

> **AVISO DE SEGURIDAD.** Estas pruebas hacen que la radio **transmita**. Hazlas solo con una **carga artificial** (o la potencia minima), en una frecuencia y con una potencia que **permita tu licencia**. El PTT se libera siempre al terminar, falle o se cancele la prueba. Nada de esta guia se ha comprobado con una radio real: ver `PENDIENTES.md`, `HW-PTT-01` a `HW-PTT-07`.

## Requisitos previos

1. Haber completado la guia de [radio real](radio-real.md).
2. Una carga artificial conectada a la salida de antena (o la antena desconectada y la potencia al minimo si tu radio lo permite).
3. La potencia de la radio al minimo.
4. Una frecuencia dentro de tu licencia.

## Los cuatro cerrojos

La herramienta solo transmite si se cumplen **los cuatro**:

1. Das la orden explicita `--transmitir`.
2. La variable de entorno `RA_HW_PERMITIR_TX` vale `SI` (en modo simulado no hace falta).
3. Lees el aviso (carga artificial, licencia, duracion).
4. Escribes la **confirmacion** que se te pide (`TRANSMITIR`, o `TRANSMIT` si usas `--idioma en`).

Si falta la orden, la prueba queda **no probada**. Si falta la variable o escribes otra cosa, queda **cancelada** y el codigo de salida es 4. En el modo `--solo-lectura` todas estas pruebas se omiten.

Cada prueba dura **2 s como maximo**. Hay cuatro excepciones (`HW-PTT-06`, `HW-MOV-04`, `HW-MOV-05` y `HW-E2E-05`) con tope duro de 12 s que piden una **segunda** frase (`CONFIRMO`, o `I CONFIRM`).

## Pasos

1. Windows (PowerShell): `$env:RA_HW_PERMITIR_TX = 'SI'`. Linux y macOS: `export RA_HW_PERMITIR_TX=SI`.
2. **Entrena sin riesgo.** Ejecuta `ra-pruebas ptt --simulado --transmitir` para ver los avisos y el flujo sin tocar nada.
3. **Transmision por orden.** `ra-pruebas ptt --transmitir`:
   - `HW-PTT-01`: transmite 2 s por orden CAT y libera.
   - `HW-PTT-02`: activa DTR y RTS 1 s cada uno (si tu interfaz usa linea para el PTT).
   - `HW-PTT-03`: tarjeta CM108 (si la tienes): transmite y libera; el percentil 95 de la liberacion debe ser menor de 100 ms.
   - `HW-PTT-04`: pin de la placa en Linux (`RA_HW_GPIO=gpiochip0:17`).
   - `HW-PTT-05`: cierre brusco de la app transmitiendo: tu inicias una transmision de prueba en la app, la matas, la vuelves a abrir y el PTT debe estar liberado en menos de 3 s (comprobacion manual).
   - `HW-PTT-06`: **limite de tiempo**. Reduce el limite a 10 s, transmite y espera sin tocar nada: la liberacion debe llegar sola a los 10 s (tope duro 12 s) y el limite anterior se restaura aunque falle.
   - `HW-PTT-07`: latencia de PTT (percentil 95 menor de 200 ms) con un tope acumulado de 2 s de transmision. Con radios lentas puede salir "no concluyente" porque el tope impide llegar a 50 ciclos: repite o anota el caso.
4. **Medidores.** `ra-pruebas rig --transmitir` incluye `HW-RIG-04`: transmite 2 s y lee S-meter, SWR y ALC (valores plausibles, SWR entre 1 y 10; un SWR 0 significa que la radio no lo informa).
5. **Guarda el resultado:** `ra-pruebas anadir-pendientes`.

## Si no sale

| Sintoma | Que hacer |
|---|---|
| "Falta la variable RA_HW_PERMITIR_TX" | Define la variable en la misma terminal. |
| El PTT no se libero | **Apaga la radio o quita el cable inmediatamente.** Anota el modelo y el metodo y reabre la tarea del coordinador de PTT (prioridad maxima). |
| `HW-PTT-06` queda no probada | El coordinador no permitia limite configurable; se anota y se reabre. |
| Una prueba se cancela a medias | El PTT se libera de inmediato; repite cuando quieras. |
