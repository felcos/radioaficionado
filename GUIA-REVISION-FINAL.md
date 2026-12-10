# Guia de revision final (2026-11-30)

Lo que tienes que hacer tu antes de ordenar el cierre. `PENDIENTES.md` tiene el detalle de cada comprobacion (607 casillas abiertas, agrupadas por PRP); esta guia dice por donde empezar y que cambio mas riesgo.

## 0. Limpieza antes de nada

- [x] Borra a mano `.snapshots_tmp_baseline.sql` (confirmado 2026-12-10) de la raiz (es un volcado temporal de la linea base; no se borra por regla del proyecto).
- [ ] Revisa `git status`: nada debe quedar sin querer. La rama es `feature/plataforma-completa`, sin commits desde 9994f0f.

## 1. Cambios de esta sesion que debes comprobar (por orden de riesgo)

| # | Cambio | Como comprobarlo | Si falla |
|---|---|---|---|
| 1 | **H4: `T 1` por el proxy rigctl queda desactivado por defecto** (`PermitirPtt`). Quien use Direwolf con `PTT RIG` o un programa digital por el proxy deja de transmitir hasta activarlo. | Con WSJT-X o Direwolf por rigctl: debe NO transmitir. Activa el permiso (`PUT /api/control-rig/compartir` con `permitirPtt: true`; aun no hay interruptor en pantalla) y debe transmitir. | Cambiar el valor por defecto o anadir el interruptor. |
| 2 | **Buzon de emergencias del movil cifrado en reposo** (Data Protection, prefijo `enc1:`). | Enviar un mensaje desde el movil, comprobar en Postgres que `campos_json` empieza por `enc1:` y que la bandeja lo muestra en claro. **Conserva las claves de Data Protection**: si se pierden, los mensajes cifrados no se leen. | Ver `docs/migraciones/postgres-buzon-emergencias-movil.md`. |
| 3 | **Limite de `campos_json` del buzon: de 16384 a 32768 bytes** (CHECK en migracion, modelo y SQL manual). | Si ya aplicaste la migracion en produccion con 16384, hay que alterar la restriccion (el `.sql` lo indica). | Aplicar el SQL de `docs/migraciones/`. |
| 4 | **PSK31/63/125/250 reescritos** sobre un demodulador comun (sincronismo de simbolo y AFC). El PSK31 anterior **nunca decodificaba** (bug real). | **Contrasta con fldigi o una grabacion real**: solo esta probado contra mi propio modulador. Modula con fldigi un PSK31 y que la app lo decodifique, y al reves. | `PENDIENTES.md` (A5 PSK) y `docs/analisis/modos-digitales-vs-dm780.md`. |
| 5 | **Registro de decodificadores por sub-modo** (`ObtenerPorSubModo`). | Selecciona PSK63 en SDR/calidad/demo: aun se resuelve por `Modo=PSK` en esos consumidores (ver `DEUDA.md`, "Modos digitales"). | Hacer que `ServicioSdr` use `ObtenerPorSubModo`. |
| 4b | **QPSK31/63/125 nuevos (experimentales)**, Viterbi K=5. Mapa de fases y polinomios sin verificar. | Contrasta con fldigi igual que PSK. | `PENDIENTES.md` (A5, QPSK). |
| 4c | **`/Operacion` en vivo** (waterfall y spots del DX Cluster del propietario) y **pellizco tactil del panadapter**. Sin probar en navegador ni con servicio real. | Servicio conectado a la Web: abrir `/Operacion` con sesion; en tablet, pellizcar el panadapter. | `PENDIENTES.md` (A5). |
| 4d | **FT8 gestionado** (porte de `ft8_lib`) sustituye al decodificador FT8 anterior en DI. 81 % de lo que decodifica WSJT-X en WAV reales. | Receptor real en FT8 comparado con WSJT-X. | Revertir la línea de registro (ver `PENDIENTES.md`, FT8 gestionado). |
| 6 | **Proxy KISS protegido** (`ProxyKissProtegido`): hecho y probado, **sin cablear**: no hace nada hasta enchufarlo. | Nada que comprobar todavia. Decide si lo quieres cableado (opcion en Direwolf + arranque junto al gestor). | `PENDIENTES.md`, A3. |

## 2. Pruebas con hardware o cuentas reales

Hazlas en este orden (de menos a mas riesgo de transmitir). Cada una esta detallada en `PENDIENTES.md`, seccion "Comprobaciones con hardware o cuentas reales" (linea 87) y en `docs/` de cada PRP:

1. [ ] Receptor/decodificacion sin transmitir: SDR, FT8/PSK con audio real, waterfall.
2. [ ] CAT/rigctl: lectura de frecuencia y modo, sin PTT.
3. [ ] PTT con **carga ficticia**: CAT, serie, CM108/GPIO, y el limite de 180 s.
4. [ ] Packet: TNC o Direwolf con carga ficticia (puertos 8001/8000, byte de puerto de AGW).
5. [ ] Servicios con cuenta: Winlink/Pat, QRZ, LoTW, eQSL, push.
6. [ ] Movil: compilaciones iOS/Android y la pestana "Mas".
7. [ ] Revision visual de los temas (azul claro por defecto, oscuro, suaves, alto contraste, daltonismo).
8. [ ] Simulacro de emergencias con tablet.

## 3. Decisiones que son tuyas

- [ ] Modos de teclado restantes (QPSK, Hell, MFSK, Olivia, MT63, Contestia, Throb): los dejo hasta que haya fldigi o grabaciones para verificar. Alternativa: escribirlos sin referencia y marcarlos "no verificados" en la interfaz.
- [ ] DTO duplicados (estado del radio, espectro, decodificaciones): decidir nombres del JSON y migrar los dos JavaScript con prueba de navegador.
- [ ] Cache de servicios en linea en base de datos (hoy JSON): solo si necesitas compartirla entre equipos.
- [ ] Token por aplicacion en el proxy rigctl: el protocolo no lo admite; la alternativa es un puerto por aplicacion.
- [x] FT8 hecho en C# gestionado (81 %, no 95 %). FT4 y JT65/JT9/Q65/WSPR/FT2 siguen pendientes; estos ultimos exigen decidir la licencia (GPLv3 de WSJT-X).
- [x] Texto de privacidad (`/Inicio/Privacy`) (confirmado 2026-12-10): no editado; debe decir que el buzon de emergencias se guarda cifrado.

## 4. Lo que NO se ha hecho (para que no lo des por hecho)

- Fases pendientes del plan: A5 resto (WebRTC con Opus y los modos Hell, MFSK, Olivia, MT63, Contestia, Throb, DominoEX/Thor/FSQ rehechos), A6 (FT4, JT65/JT9/Q65/WSPR/FT2 completos), el resto de A4 (87 escenarios de spec sin test, DTO, migracion).
- El **paquete de despliegue no se ha reconstruido** (`dotnet publish`); se hace al final.
- Produccion (`ham.felcos.es`) sigue con la version anterior: faltan por desplegar los arreglos de la revision del 27-11, el buzon movil y todo lo de esta guia.

## 5. Cierre (solo cuando lo ordenes)

1. Revisar `PENDIENTES.md` y reabrir lo que corrijas.
2. `dotnet test` de toda la solucion en verde (ultima ejecucion completa: todo verde tras PSK; faltan por repetir tras A3/A4).
3. Commit y push de `feature/plataforma-completa` (Conventional Commits en espanol).
4. `dotnet publish src/RadioAficionado.Web -c Release -r linux-arm64 --self-contained`.
5. Despliegue en el servidor siguiendo `DESPLIEGUE.md` (nunca sobreescribir `appsettings.Production.json`).
6. Migraciones de Postgres (buzon de emergencias, etc.) con `pg_dump` previo, en transaccion.
7. Comprobaciones posteriores: login, SignalR, buzon movil, `/health`.
8. Vaciar `Remoto:ClaveApi` y rotar la contrasena de Postgres de desarrollo.
