# ADR-015 — Coordinador unico de PTT con liberacion garantizada y hardware propio de la aplicacion

**Fecha:** 2026-11-25
**Estado:** Aceptada
**PRP:** `prp-ptt-gpio-cm108`
**Relacionadas:** ADR-006 (proyectos nativos aislados), ADR-007 (la Web no toca hardware), ADR-009 (Hamlib como motor), ADR-010 (el Servicio es el unico dueno del hardware)

## Contexto

La radio puede quedarse transmitiendo por un fallo del programa, del equipo o de la conexion, y eso es un problema de seguridad y de interferencias. El PTT por tarjeta de sonido CM108 (HID) y por pin de la placa no existia en la aplicacion, y Hamlib no los cubre igual en todos los sistemas (el modo CM108 de Hamlib en Windows no esta verificado). Ademas, el PTT por DTR o RTS con `rigctld` se convertia en la orden generica `T` sin avisar.

El PRP `control-rig-hamlib` ya habia creado `ICoordinadorPtt` (un titular, limite de 180 s, liberacion al perder al titular) en el Servicio.

## Decision

1. **Un unico coordinador.** `ICoordinadorPtt` (Dominio) con su implementacion `CoordinadorPtt` (Servicio) sigue siendo el unico punto que activa y libera el PTT, y se amplia en lugar de crear otro: limite configurable de 10 a 180 s por perfil (nunca mayor), retardo previo y cola, modo bloqueo persistente, comprobacion de arranque, aviso al 60 %, deteccion opcional de PTT pegado, liberacion por suspension y registro de cada transmision con su causa. La prueba de PTT tambien pasa por el coordinador (se vincula mientras dura).
2. **Controladores por metodo.** `IControladorPtt` (Dominio) con `ControladorPttCm108` y `ControladorPttGpio` (hardware propio de la aplicacion, en `Nativo.Rig`) y `ControladorPttOrdenRadio`, `ControladorPttLineaSerie` y `ControladorPttVox` (sobre `IControlRig`). `ControlRigConMetodoPtt` los usa: tarjeta y pin nunca se sustituyen por la orden generica.
3. **Hardware propio, no Hamlib, para tarjeta y pin.** Con el motor Hamlib se lanza `rigctld` con `-P None` para que nunca active el PTT por su cuenta. Asi el limite, el bloqueo y el registro valen igual para todos los metodos y no dependemos de que Hamlib lo soporte en cada sistema.
4. **Abstracciones para probar sin hardware.** `IProveedorHid`/`IDispositivoHid` e `IProveedorGpio`/`IPuertoGpio` en Dominio; implementaciones reales en `Nativo.Rig` (`HidSharp` 2.6.4, Apache-2.0; `System.Device.Gpio` 4.2.0, MIT, con respaldo a sysfs). Dominio no conoce ninguna biblioteca de HID ni de GPIO (probado).
5. **Estado seguro y vigilancia.** `ServicioEstadoSeguroPtt` (liberar al arrancar antes de que el servidor escuche, y al parar), `VigilanteEnergiaPtt` (suspension), `CorteDeAudioPorPtt` (corta el audio) y `BufferAvisosPtt`. Si la liberacion al arrancar falla, el coordinador responde 423 hasta que el usuario lo confirma.
6. **Proteccion de la API local.** Probar, bloquear, confirmar el arranque y listar dispositivos exigen la cabecera del panel, loopback y el token de sesion local; el `probar-ptt` anterior tambien.
7. **Solo en casa.** El cambio a tarjeta o pin y sus ajustes de hardware no se aceptan desde la web o el movil; el perfil remoto solo conserva los que ya tenia.
8. **Detalles de formato.** El bloque `PerfilRadio.Ptt` (`ConfiguracionPtt`, version de esquema 1) se incrusta en el perfil; `MetodoPtt` y `PuertoPtt` planos se conservan por compatibilidad (un perfil anterior se lee con los valores por defecto). La deteccion de PTT pegado esta **apagada por defecto**: con micro de mano o pedal daria falsos positivos.

## Alternativas descartadas

- **Dejar CM108 y GPIO a Hamlib (`ptt_type CM108|GPIO`):** no se controla el limite ni el registro, y el soporte en Windows no esta verificado.
- **Un segundo coordinador en `Aplicacion`** (como decia la Parte B del PRP): ya existia uno en el Servicio con sus clientes (hub, relay, radio compartido). Se amplio el existente; `Aplicacion` conserva la validacion pura (`ValidadorConfiguracionPtt`).
- **Un paquete de acceso HID propio por P/Invoke:** HidSharp esta mantenido (publicado en 2025), sin avisos de seguridad y con licencia Apache-2.0; escribir tres implementaciones nativas propias no mejora nada.
- **Solo la interfaz `/sys/class/gpio`:** esta obsoleta en el nucleo; se usa solo como ultimo recurso.

## Consecuencias

- Todo PTT del producto entra por `ICoordinadorPtt`: tests lo vigilan (invariantes en `docs/specs/ptt.md`).
- El formato del informe HID esta contrastado con dos fuentes, pero **no con una tarjeta real** (`PENDIENTES.md`).
- Los avisos de limite y de desconexion llegan a la pantalla por sondeo (`/api/control-rig/ptt/avisos`), no por SignalR; la vibracion en el movil queda para `movil-control-remoto`.
- DTR y RTS por el motor Hamlib no admiten polaridad invertida (Hamlib no la ofrece): el validador lo rechaza; con el respaldo nativo si se admite.
- `ClienteRigctld.CambiarPttDtrAsync/Rts` conservan el envio de `T` (protegido por una prueba de caracterizacion); el error explicito esta en el controlador, que no los llama con el motor Hamlib.
