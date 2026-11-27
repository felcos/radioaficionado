# ADR-038: Liberacion garantizada del PTT: titular hasta confirmar y concesion explicita

- Estado: Aceptada
- Fecha: 2026-11-27
- Relacionada con: ADR-015 (coordinador unico de PTT), ADR-010, ADR-026 (estacion compartida), auditoria de codigo 2026-11-26 (CR-1, H-1, H-2, M-1, M-4, M-5)

## Contexto
ADR-015 fijo un coordinador unico con limite de tiempo. La auditoria de codigo encontro tres caminos por los que un transmisor podia quedar activo o contabilizarse mal: cancelar al llamante con la orden de PTT en vuelo, borrar el titular antes de confirmar que el radio solto, y arrancar la cuota de un tercero al aceptar la orden en lugar de al conceder el PTT.

## Decision
1. **El titular no se borra hasta confirmar la liberacion.** Si la orden de soltar falla, el coordinador queda en `LiberacionPendiente`: reintenta en cada tick del vigilante (1 s) y no concede PTT nuevo hasta confirmar.
2. **La liberacion no depende del llamante:** si el llamante cancela con la orden en vuelo, se envia la liberacion sin su token; si falla, se fija titular y limite de 180 s y el vigilante reintenta. `ServicioConexionRig.CerrarConexionActualAsync` reintenta 3 veces y comprueba antes de cerrar el puerto; la transmision FT8 suelta siempre en `finally` sin token del llamante.
3. **`Vincular` suelta el PTT del control anterior** (mejor esfuerzo, fuera del candado) si habia titular o liberacion pendiente, y avisa si tampoco se confirma.
4. **Aviso al usuario:** `TipoAvisoPtt.LiberacionPendiente`, una sola vez por transicion, con la clave `Rig_Ptt_Aviso_LiberacionPendiente` (es y en) en la interfaz.
5. **Concesion explicita:** nuevo evento `ICoordinadorPtt.PttConcedido` (`ConcesionPtt`; implementacion por defecto vacia en la interfaz para no romper dobles ni `tools/PruebasHardware`), que `CoordinadorPtt` dispara solo cuando el resultado es `Hecho`. `GuardiaTerceros` empieza a contar la cuota y anota `TransmisionInicio` en `AlConcederseElPtt`, no al aceptar la orden. La mitigacion de 210 s para una transmision en vivo que nadie cierra se conserva como red de seguridad.
6. `ArbitroTurnosEstacion.TerminarAsync` notifica siempre el turno terminado, tambien si el llamante cancela durante la liberacion.
7. Tests: `LiberacionGarantizadaPttTests`, `RegresionesAuditoriaCodigoPttTests`, `RegresionesAuditoriaCodigoTests`.

## Alternativas descartadas
- Borrar el titular y confiar en el limite de tiempo: deja una ventana en la que el sistema "cree" que no transmite.
- Bloquear el cierre del puerto hasta soltar: dejaria la aplicacion colgada si la radio no responde; tras 3 intentos fallidos el puerto se cierra igualmente (se registra el error y se anota en `PENDIENTES.md`).
- Contar la cuota desde la aceptacion: penaliza al segundo cliente (`OcupadoPorOtro`), que no transmite.

## Consecuencias
- Positivas: ningun camino de cancelacion o fallo deja al radio transmitiendo sin que el sistema lo sepa; la cuota de terceros cuenta tiempo realmente transmitido.
- Negativas: si la radio nunca responde, el PTT queda bloqueado hasta reconectar (`Vincular` reinicia el estado); `PttConcedido` es un punto de extension mas que mantener.
- Pendiente (`DEUDA.md`): `ICoordinadorPtt.VincularAsync` e `IAsyncDisposable`; partir el tramo vivo por periodo y limitarlo al limite del perfil (hoy 210 s fijos). Nada de esto se probo con radio real (`PENDIENTES.md`).
