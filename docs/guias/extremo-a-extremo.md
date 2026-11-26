# Guia: prueba extremo a extremo radio, casa, web y movil (HW-E2E)

> Nada de esta guia se ha comprobado con hardware, cuentas ni telefono reales (ver `PENDIENTES.md`, `HW-E2E-01` a `HW-E2E-05`). La herramienta comprueba lo que puede medir sola (la web responde, la radio refleja el cambio, el PTT se libera a tiempo) y te pregunta el resto.

## Requisitos previos

1. La radio conectada y el servicio de casa funcionando (guia de [radio real](radio-real.md)).
2. La web **publica** o una **instalacion local** de la web. Si el servidor publico no esta disponible, usa la local: `scripts/pruebas-hardware/web-local.sh` (o `.ps1`), que arranca la web en `http://localhost:5700` con certificado de desarrollo.
3. Un movil (emulador o telefono) con la app y sesion iniciada. **Las credenciales de la cuenta web nunca se pasan como argumento a `ra-pruebas`**: escribelas solo en la app. Si en el futuro se automatiza el inicio de sesion, sera interactivo o por variable de entorno, sin escribirse en el informe.
4. La direccion de la web: `RA_HW_WEB_URL=http://localhost:5700` (o la publica).

## Pasos

1. **Comprueba la web.** `ra-pruebas remoto` hace una peticion a `/health` de la direccion indicada. Si no responde, las pruebas quedan **no probadas** con el motivo; no es un fallo.
2. **`HW-E2E-01`: cambio de frecuencia.** Cambia la frecuencia en el movil, espera 2 s y escribe la frecuencia en kHz que muestra el movil. La herramienta la compara con la que informa la radio real (tolerancia 500 Hz): deben coincidir los cuatro puntos.
3. **`HW-E2E-02`: revocar el dispositivo.** En la web, revoca el movil: debe perder el acceso en menos de 10 s (manual).
4. **`HW-E2E-03`: cae la conexion de casa.** Corta la red del equipo de casa: el movil debe mostrar "radio no disponible" (manual).
5. **`HW-E2E-04`: dos clientes.** Pide el PTT desde dos clientes a la vez con carga artificial: solo uno lo obtiene (manual, transmite: confirmacion escrita).
6. **`HW-E2E-05`: corte de red con PTT.** Con carga artificial, mantén el PTT en el movil, pulsa Intro; en el movil activa el modo avion y pulsa Intro **a la vez**. La herramienta lee la radio cada 50 ms y mide el tiempo hasta que deja de transmitir: debe ser menor de 2 s (tolerancia de medicion 0,5 s). Si no se libera, la herramienta suelta el PTT a la fuerza y marca la prueba como fallada. Exige las dos confirmaciones escritas.
7. **Guarda:** `ra-pruebas anadir-pendientes`.

## Si no sale

| Sintoma | Que hacer |
|---|---|
| "La web no esta disponible" | Comprueba `RA_HW_WEB_URL`, que la web este en marcha y el firewall; usa la instalacion local. |
| Las frecuencias no coinciden | Anota las dos y el modo; puede haber un retardo del relay o un VFO distinto. |
| El PTT tarda mas de 2 s en liberarse | Reabre la tarea del coordinador de PTT con el informe (version, sistema, ajustes y medidas). |
