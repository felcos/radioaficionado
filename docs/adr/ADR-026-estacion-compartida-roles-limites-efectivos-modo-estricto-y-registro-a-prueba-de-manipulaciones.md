# ADR-026 — Estacion compartida: roles, limites efectivos, modo estricto y registro a prueba de manipulaciones

**Fecha:** 2026-11-26
**Estado:** Aceptada
**PRP:** `prp-estacion-compartida-roles`
**Relacionadas:** ADR-025 (autoridad de seguridad en casa), ADR-003 (compliance regulatorio), ADR-004 (identidad en contexto separado), ADR-012 (esquema de produccion versionado y aplicacion manual)

## Contexto

Prestar la radio exige decidir quien puede hacer que, hasta donde llega su licencia, cuanto puede usarla y como se demuestra despues quien hizo que. El producto no verifica licencias ni da asesoramiento legal, y la norma depende del pais.

## Decision

1. **Cuatro roles base y plantillas propias.** Propietario (derivado de `estaciones_compartidas.propietario_id`, nunca una fila de miembros), operador, invitado con limites y solo escucha, mas plantillas de rol del propietario (permisos y limites). Nueve permisos (`VerEstado`, `EscucharAudio`, `VerEspectro`, `VerDecodificaciones`, `CambiarFrecuencia`, `CambiarModo`, `Transmitir`, `EnviarAudio`, `EscucharSdr`). Un solo escucha no puede enviar ninguna orden (prueba por cada valor de `TipoComandoRig`). Si cambia una plantilla, aplica a las ordenes siguientes de quien la usa.
2. **Limites efectivos = interseccion.** `CalculadorLimitesEfectivos` combina los privilegios de la licencia declarada (`IServicioCompliance` y plan de banda ITU), los limites de la estacion y los del propietario (bandas, modos, potencia con rechazo o recorte, franjas en la zona horaria de la estacion). La potencia maxima por clase es un dato configurable con valores de partida NO verificados (50, 100 y 1000 W). Datos danados se interpretan como "bloqueado", nunca como "sin restriccion".
3. **Licencia declarada, no verificada.** La declara el invitado (pais, clase y caducidad) y el propietario confirma haberla comprobado; sin confirmar solo se transmite si el propietario lo permite de forma expresa. Una licencia caducada suspende al miembro (puede seguir escuchando si su rol lo permite). Sin texto legal por pais: aviso general versionado (`2026-11-25.1-sin-revisar`); al cambiar la version hay que aceptarlo de nuevo antes de volver a transmitir.
4. **Modo estricto por defecto.** Exige presencia del propietario (senal cada 15 s desde navegador, movil o panel local; los terceros se suspenden pasados 60 s), aprobacion local de quien puede operar la radio y de toda ampliacion de privilegios, recordatorio de identificacion a los 10 minutos y desactivacion solo con confirmacion registrada.
5. **Turnos y cuotas.** Un titular, cola con posicion, turno maximo de 10 minutos, inactividad de 60 s, relevo cedido por el titular, reservas con prioridad en la cola (con 120 s de gracia si el titular no aparece) y prioridad absoluta del propietario (el titular desplazado pasa a primero de la cola). Cuotas por dia, semana y mes de transmision y conexion, y sesiones por dia, reiniciadas segun la zona horaria de la estacion; avisos al 80 % y al 100 %. Estos valores son de partida de diseno, no verificados con usuarios, y configurables.
6. **Registro encadenado.** Solo se anade; cada entrada incluye el hash de la anterior; la verificacion detecta contenido alterado, entradas borradas o reordenadas, y (con el ultimo hash anotado aparte) el borrado del final. La retencion borra un prefijo antiguo (por defecto 365 dias, minimo 30) y nunca la ultima entrada; la anonimizacion quita el identificador del usuario manteniendo la huella dentro del hash. El detalle nunca guarda codigos, claves ni IP (se descartan por nombre de clave).
7. **Invitaciones.** Codigo aleatorio de 24 bytes, hash HMAC-SHA256 con sal por invitacion, prefijo de 8 caracteres para buscarla, caducidad (48 h; 4 h en emergencia), usos maximos y revocacion inmediata; un codigo incorrecto, caducado, agotado o revocado se rechaza con motivo y queda registrado. Una persona revocada no puede volver con la misma invitacion. Enlace y QR se generan en local con un generador propio (no se evaluo una biblioteca; Art. 22) y el enlace nunca sale a un servicio de terceros.
8. **Migracion.** Seis tablas nuevas en el contexto de identidad (snake_case explicito), preparada y revisada pero NO aplicada; runbook en `docs/migraciones/postgres-estacion-compartida.md`.

## Consecuencias

- Todos los textos legales, las potencias por pais y los valores de partida requieren revision humana antes de publicar (`PENDIENTES.md`).
- El enlace de invitacion lleva el codigo en la query: se sirve con `Cache-Control: no-store` y `Referrer-Policy: no-referrer`; usar el fragmento (`#`) evitaria los registros del servidor y queda en `DEUDA.md`.
- Los contactos del libro de estacion se atribuyen por ventana de turno y se exportan con `OPERATOR`/`STATION_CALLSIGN`; la entidad `Qso` no cambia. En la web se toman los contactos del libro sincronizado cuyo indicativo propio coincide con el del propietario.
