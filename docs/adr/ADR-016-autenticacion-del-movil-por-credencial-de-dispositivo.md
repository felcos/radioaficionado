# ADR-016 — Autenticacion de la app movil por credencial de dispositivo

**Fecha:** 2026-11-25
**Estado:** Aceptada (implementada y probada en servidor y cliente; sin probar en telefono real)
**PRP:** `prp-movil-control-remoto`
**Relacionadas:** ADR-004 (Identity en contexto separado), ADR-005 (control remoto), ADR-007 (la Web no toca hardware), ADR-012 (esquema versionado y aplicado a mano), ADR-015 (coordinador unico de PTT)

## Contexto

El acceso remoto de la Web solo admitia la sesion de navegador (cookie de Identity). Una app nativa no puede reutilizarla y guardar la contrasena en el telefono no es aceptable. Ademas, perder un telefono no debe dejar abierto el acceso a la radio (y a transmitir con el indicativo del usuario), y una red movil inestable no debe dejar la radio transmitiendo.

## Decision

1. **Credencial por dispositivo.** `POST /api/movil/login` valida usuario y contrasena con la politica de Identity (5 intentos, 5 min de bloqueo) y emite un token de acceso corto (15 min, protegido con Data Protection, lleva el dispositivo y el sello de seguridad de la cuenta) y una **credencial de renovacion opaca** de 256 bits. En la BD solo vive su hash SHA-256 (`dispositivos_movil`). La contrasena solo viaja en esa peticion y no se registra ni se guarda.
2. **Rotacion con deteccion de reutilizacion.** Cada renovacion rota la credencial. La anterior sigue valiendo 60 s (ventana de gracia, misma respuesta para reintentos por mala red; las rotaciones del mismo dispositivo se serializan). Usada despues de la gracia se considera robada: el dispositivo se **revoca**, tambien la credencial nueva. Caducidad: 30 dias de inactividad y 90 absolutos.
3. **Revocacion inmediata.** Aunque el token viva 15 min, cada peticion y cada comando del hub comprueban la vigencia del dispositivo (revocado, caducado, sello cambiado) con una cache de 3 s y un registro en memoria de revocados que invalida la cache y **cierra las conexiones abiertas** del dispositivo. Un vigilante en segundo plano (`VigilanteConexionesMovil`, 5 s) cierra las conexiones inactivas de dispositivos que dejaron de ser vigentes (cambio de contrasena, caducidad), de modo que ninguna sigue abierta mas de 10 s.
4. **Esquemas separados.** Bearer del movil (`MovilBearer`) solo en `/api/movil/*`; nunca cookie, asi no hay CSRF. La gestion web ("Mis dispositivos moviles") es un controlador MVC aparte con cookie y antifalsificacion. El hub `/hubs/relay-rig` acepta cookie (navegador) o **ticket**.
5. **Ticket de hub de un solo uso (30 s).** El token no viaja nunca en la URL: el telefono lo envia por cabecera a `POST /api/movil/ticket-hub` y conecta con `?ticket=`. El esquema `TicketHub` lo consume al autenticar. Como vale una sola vez, el cliente conecta **sin negociacion y solo por WebSockets** (una unica peticion) y pide un ticket nuevo en cada reconexion. El registro de peticiones del host (que escribe la URL) se sube de nivel (`Microsoft.AspNetCore.Hosting.Diagnostics` a Warning) y `EnmascaradorTickets` queda para el resto; revisar el proxy inverso del servidor (PENDIENTES).
6. **PTT seguro desde el movil.** El movil se identifica ante el arbitro de PTT como `movil:<dispositivo>` (el servidor web lo pone; el cliente no puede suplantarlo). Armar, mantener pulsado, latido de 500 ms y liberacion a los 2 s sin latido (coordinador del Servicio, ADR-015). El movil libera al pasar a segundo plano, al perder la conexion (sin reanudar) y al desarmar. No existe ningun comando para aprobar perfiles.
7. **Versionado.** `ObtenerVersion` (protocolo, version minima de la app, funciones del servidor) se comprueba al conectar y en el login (426 si la app es antigua).
8. **Claves de Data Protection de la Web.** Los tokens y el identificador de push dependen del anillo de claves. `DataProtection:RutaClaves` (o la variable `DataProtection__RutaClaves`) lo persiste en disco fuera del repositorio (permisos 700 en Linux) y `VerificadorAnilloClaves` avisa en el arranque si no es persistente. No se toca `appsettings.Production.json`: la accion en el servidor queda en `PENDIENTES.md`.
9. **Almacen seguro del telefono.** Interfaz propia `IAlmacenSeguroCredencial` (Android Keystore con AES-GCM de clave no exportable, iOS Keychain `WhenUnlockedThisDeviceOnly`). Si no hay almacen la app avisa y pide iniciar sesion cada vez; la credencial nunca va a ajustes legibles.
10. **Push.** Solo el registro (identificador cifrado con Data Protection, `PUT /api/movil/push`) y el contrato `IProveedorPush`; el envio real queda diferido (cuentas de FCM y APNs).

## Consecuencias

- Una credencial robada solo sirve hasta que su dueno revoca el dispositivo (web o app) o hasta que se detecta la reutilizacion.
- Cambiar la contrasena invalida todos los telefonos (sello de seguridad de Identity) sin accion adicional.
- Hay estado en memoria (tickets, revocados, cache de gracia, limitador de login): vale para una sola instancia de la Web, como hoy. Con varias instancias habria que moverlo a un almacen compartido (DEUDA).
- El cliente no puede usar el reintento automatico de SignalR: tiene su propia reconexion con espera creciente (1 a 30 s), pausa tras 10 fallos seguidos y nuevo ticket en cada intento.
- La migracion `dispositivos_movil` esta preparada y NO aplicada (`docs/migraciones/postgres-dispositivos-movil.md`).

## Alternativas descartadas

- **Token largo sin renovacion:** una filtracion daria acceso hasta la caducidad y revocar exigiria consultar igualmente la BD.
- **Token en la URL del hub (`access_token`):** queda en registros de proxies; se sustituye por un ticket de un solo uso y 30 s.
- **Reutilizar la cookie de Identity en la app:** no es revocable por dispositivo y obliga a guardar mas de lo necesario.
- **Fijado de certificado (pinning):** los certificados de Let's Encrypt rotan y un error bloquearia todos los telefonos; pasa a un PRP futuro con respaldo.
