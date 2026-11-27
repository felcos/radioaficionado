# Guia de seguridad operativa

> Que protege cada capa de la plataforma y que hacer ante un incidente. Para el administrador y el propietario de una estacion. Los comandos de servidor suponen el despliegue de `DESPLIEGUE.md`, seccion 12. **Nunca pegues secretos en tickets, chats ni commits.**

## 1. Que protege cada capa

| Capa | Que hace | Donde |
|---|---|---|
| **CSP y cabeceras** | Politica de seguridad de contenido sin estilos ni scripts en linea, `connect-src 'self'`, HSTS (tras nginx con `X-Forwarded-Proto`), `X-Content-Type-Options`, anti-clickjacking. Limita el daño de un XSS. | Middleware `CabecerasSeguridadMiddleware` |
| **Cookies** | De sesion con HttpOnly, Secure y SameSite; antifalsificacion en formularios; las sesiones se revalidan cada minuto (un bloqueo o cambio de contrasena las corta en como maximo 1 minuto). | Identity |
| **Cuentas** | Bloqueo por intentos fallidos, mensajes de login y de registro sin distinguir el motivo, hash ficticio en el login movil para igualar tiempos. | Web |
| **Administracion** | `/Admin` solo para `Sitio:Propietarios` por **Id**; el resto recibe 404 uniforme, con limite por IP. Doble confirmacion al eliminar. | `AdminController` |
| **API y claves** | Claves de API con huella (solo se muestra una vez), rechazadas si el usuario esta bloqueado; `/api/qsos` y ADIF solo para el propietario del sitio. | `ServicioApiKeys` |
| **Moviles** | Credencial de dispositivo en el almacen seguro del sistema, rotada en cada renovacion y revocable; ticket de un solo uso (30 s) para el hub. | Web y app |
| **PTT garantizado** | Varias barreras: latido del movil (si se pierde, suelta), limite de transmision continua (180 s), `ControladorTimeoutPtt` de la web como segunda barrera, y el PTT de un tercero se rechaza si no se conoce el estado de la radio. Los terceros nunca controlan VFO, perfiles ni politica. | Servicio y relay |
| **Estacion compartida** | Roles y limites por licencia, invitaciones con solo hash HMAC en la base de datos, aprobacion **local** de quien transmite (modo estricto). | Servicio |
| **Emergencias** | Rutas solo locales salvo dispositivos con PIN (PBKDF2, bloqueo de origen); cola de movil cifrada; exportacion con aviso. | Servicio y movil |
| **Secretos** | Fuera del repositorio: User Secrets en desarrollo, `appsettings.Production.json` y drop-ins de systemd en el servidor. El anillo de claves de Data Protection esta en `/var/lib/radioaficionado-keys`. | Servidor |
| **Base de datos** | Usuario de aplicacion con permisos minimos; consultas parametrizadas; `pg_dump` antes de cada cambio. | Postgres |

## 2. Rutina preventiva

1. Comprueba cada semana **Admin, Seguridad** (denegados y acciones).
2. Mira los logs: `journalctl -u radioaficionado --since "1 day ago" | grep "\[ERR\]"`.
3. Haz copias periodicas de la base de datos y del directorio de claves (`/var/lib/radioaficionado-keys`).
4. Mantén el sistema y .NET al dia; renueva el certificado (certbot) antes de que caduque.
5. Revisa invitaciones y dispositivos activos y revoca los que sobren.

## 3. Ante un incidente

Orden general: **contener, rotar, revocar, restaurar, revisar**.

### 3.1 Sospecha de cuenta comprometida

1. **Admin, Usuarios, Bloquear** a la cuenta (efecto en menos de 1 minuto).
2. Restablece su contrasena (enlace por correo) cuando el dueño recupere el control.
3. Pidele revocar sus **dispositivos moviles** y **claves de API** y repasar sus invitaciones.
4. Revisa **Seguridad** para ver que hizo.

### 3.2 Rotar claves y secretos

- **Contrasena de la base de datos**: cambiala en Postgres (`ALTER ROLE radioaficionado_app PASSWORD '...'` desde `psql`), actualiza la cadena de conexion en `appsettings.Production.json` sin sobreescribir el resto y reinicia.
- **Contrasena SMTP**: cambia la de aplicacion en el proveedor y actualiza el panel Admin, Correo.
- **Claves de API**: revoca y vuelve a crear (cada usuario, o todas desde la base de datos si hay filtracion general).
- **Anillo de claves de Data Protection**: si se filtra la carpeta, mueve `/var/lib/radioaficionado-keys` a una copia segura, reinicia (se genera un anillo nuevo) y avisa de que **todos los moviles tendran que iniciar sesion de nuevo** y se invalidan las sesiones.
- **Clave de firma de actualizaciones**: ver `actualizador-publicacion.md` (hay que repartir una clave publica nueva).
- **PIN de emergencias**: revoca el dispositivo y crea otro.

### 3.3 Invitaciones y accesos compartidos

1. En la app de casa, **revoca** las invitaciones de estacion compartida y de SDR (corte inmediato; los miembros ya dentro se expulsan aparte).
2. Si hay duda, **desactiva el uso compartido**: toda orden de terceros se rechaza.
3. Si la transmision es peligrosa, **suelta el PTT en local** (el propietario siempre gana) y desconecta la radio.

### 3.4 Sospecha de intrusion en el servidor

1. Aisla: `sudo systemctl stop radioaficionado` si hace falta.
2. Haz copia de los logs y del estado antes de tocar nada.
3. Rota todos los secretos de 3.2 y cambia las claves SSH.
4. Restaura (3.5) desde una copia anterior al incidente.

### 3.5 Restaurar copia

1. Parar el servicio.
2. Restaurar el tar de `~/backups` (aplicacion) y el volcado `pg_dump` (datos); el procedimiento exacto esta en `DESPLIEGUE.md`, seccion 12, "Rollback".
3. Arrancar y comprobar cabeceras, `/Admin` anonimo (404) y logs sin `[ERR]`.

## 4. Despues del incidente

- Anota que paso, cuando y como se detecto en `ERRORES.md` y, si es deuda, en `DEUDA.md`.
- Si hubo datos de terceros afectados, valora la obligacion de notificar (RGPD).
- Añade una prueba o una comprobacion para que no se repita.
