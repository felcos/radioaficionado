# ADR-025 — Estacion compartida: la estacion de casa es la autoridad de seguridad y la web solo identifica y reenvia

**Fecha:** 2026-11-26
**Estado:** Aceptada
**PRP:** `prp-estacion-compartida-roles`
**Relacionadas:** ADR-005 (control remoto), ADR-007 (la web publica solo enruta), ADR-010 (el Servicio es el dueno del hardware), ADR-015 (coordinador unico de PTT), ADR-016 (credencial de dispositivo del movil), ADR-019 (SDR: comparticion con invitados)

## Contexto

Hasta ahora solo el propietario podia operar su radio: el relay de la web comprobaba que el usuario autenticado era el dueno del comando y lo reenviaba a su Servicio. Compartir la radio con otras personas obliga a que una cuenta distinta del propietario envie ordenes a una estacion que no es suya. Si los limites (turno unico, licencia, cuotas, 180 s de PTT, corte) se aplicaran en la web, una web comprometida, una cuenta de miembro comprometida o un enlace caido dejarian el PTT abierto o permitirian transmitir fuera de lo permitido: la web no controla el hardware.

## Decision

1. **La estacion de casa decide y aplica; la web identifica, reenvia y guarda.** Toda orden de un tercero llega al Servicio con `ActorId` (quien) y `EstacionId` y pasa por `GuardiaTerceros` antes de tocar la radio. La web solo pone el actor a partir de la sesion autenticada (el navegador no puede fijarlo: `HubRelayRig.Sanear` lo borra) y descarta lo que no corresponde al rol.
2. **Politica firmada y lista local que siempre gana.** La web entrega la politica (miembros con permisos resueltos, limites, invitaciones solo con hash, reservas) por el tunel. La estacion la guarda en `estacion-compartida.json` con una firma HMAC-SHA256 y una clave que no sale del equipo; descarta una politica con firma invalida, de otro propietario, de otra estacion o mas antigua que la guardada. Un actor que no este en la politica se rechaza aunque la web lo envie. La lista local de bloqueo y el corte local ganan a la web.
3. **Aprobacion local en modo estricto.** No existe ningun comando para aprobar miembros: la aprobacion es una ruta del PC de casa (`/api/estacion-compartida/aprobar`, con cabecera del panel, loopback y token de sesion local). La aprobacion congela los permisos operativos y el nivel de licencia que la web declaraba; una politica posterior que los amplie no los concede hasta reaprobar (los permisos efectivos son la interseccion). El aviso a la web ("aprobado en casa") solo llega por el tunel autenticado con la clave de API del propietario (`HubTunelServicio.ReportarAprobacionLocal`).
4. **Turnos, cuotas, presencia y proteccion de SWR en casa.** `ArbitroTurnosEstacion` (un titular, cola, tiempo maximo, inactividad, reservas, prioridad del propietario) decide el turno; el PTT lo sigue ejecutando `ICoordinadorPtt`, a quien el arbitro ordena soltar al terminar cada turno. `ContadoresCuotaEstacion` y `VigilanteEstacion` viven en el Servicio. Al caerse el tunel, `ServicioComandosRemotosRig.AlPerderElTunelAsync` libera el PTT remoto y vacia turno y cola sin consultar a la web.
5. **Registro duradero en la web, encadenado por hash.** Los eventos los genera la estacion (cola `eventos-estacion-pendientes.jsonl` si no hay tunel) y la web los anota en `registro_actividad_estacion` con `hash_previo`/`hash` y una `secuencia` asignada por el servicio. El actor entra en el hash como huella SHA-256, no como identificador: se puede anonimizar sin romper la cadena.
6. **Tabla unica de invitaciones y gestor unico de pares WebRTC.** `invitaciones_estacion` (solo hash con sal y prefijo, nunca el codigo) sirve tambien al SDR: `ProveedorInvitacionesSdrEstacion` sustituye a `ProveedorInvitacionesSdrMinimo` sin tocar la politica del SDR (el permiso `EscucharSdr` del rol decide). `GestorParesWebRtc` (un par por oyente, tope de oyentes de la estacion, el propietario no cuenta) es el unico gestor de pares.
7. **Ordenes solo del servidor.** `SincronizarPolitica`, `ExpulsarMiembro`, `CorteGeneral` y `PresenciaPropietario` solo las envia el servidor web; un navegador o un movil que las envie por el relay recibe un rechazo. Las ordenes de terceros se limitan a una lista cerrada (estado, frecuencia, modo, potencia, PTT y turnos): VFO, split, perfiles, conexion, aprobaciones y cualquier valor desconocido son siempre del propietario.

## Consecuencias

- Una web comprometida puede cambiar la politica, pero no puede dar transmision a nadie en modo estricto (falta la aprobacion local), no puede reponer una politica antigua, no puede saltarse la lista local de bloqueo ni el corte local, y los limites de licencia, turno y cuotas se aplican en casa. Si la web amplia limites (potencia, bandas) de alguien ya aprobado, esa ampliacion SI se aplica (acotada siempre por la clase de licencia declarada y el plan de banda): se anota en `DEUDA.md` como riesgo residual.
- Los usos de invitaciones del SDR consumidos en casa se guardan en la politica local (`usos` y `revocada` sobreviven a una politica nueva) pero la web no los ve hasta una futura sincronizacion inversa (`DEUDA.md`).
- El corte local y las aprobaciones locales hechos sin internet se sincronizan con la web al reconectar (`PendienteDeSincronizar`).
- `ControladorTimeoutPtt` de la web (segunda barrera de 180 s) ya estaba alimentado por el PRP de control de radio; se conserva como respaldo.
- Verificado con dobles (sin radio ni red reales): PTT, SWR, subida real, escaneo del QR y comportamiento de la radio ante `PTT` por varios clientes quedan en `PENDIENTES.md`.
