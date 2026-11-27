# Guia del administrador de la web

> Para quien administra `https://ham.felcos.es`. El panel esta en `/Admin`. Nadie mas lo ve: a cualquiera que no sea propietario (anonimo incluido) la web le responde **404** igual que a una pagina inexistente, y los intentos se limitan por IP.

## 1. Quien es administrador: `Sitio:Propietarios`

El administrador se define por **Id de usuario**, **no por nombre ni indicativo** (el indicativo es editable y se registra sin verificar; usarlo permitiria que alguien se registrara con el nombre del administrador).

1. Obtener el Id (tabla `usuarios`, columnas en snake_case):

```bash
ssh -i ~/.ssh/deploy_key ubuntu@79.72.56.98 \
  "sudo -u postgres psql -d radioaficionado_db -Atc \"SELECT id, indicativo, email FROM usuarios WHERE indicativo = 'TU_INDICATIVO';\""
```

2. Crear un **drop-in de systemd** (no se toca `appsettings.Production.json`):

```bash
sudo mkdir -p /etc/systemd/system/radioaficionado.service.d
sudo tee /etc/systemd/system/radioaficionado.service.d/propietarios.conf >/dev/null <<'CONF'
[Service]
Environment=Sitio__Propietarios__0=<ID_DEL_USUARIO>
CONF
sudo systemctl daemon-reload
sudo systemctl restart radioaficionado
```

Para varios administradores añade `Sitio__Propietarios__1=<otro Id>`, y asi sucesivamente. Los Id se comparan sin distinguir mayusculas. Si la lista esta vacia **nadie** es administrador y el panel avisa de ello.

3. Comprueba: entra con tu cuenta y abre `/Admin`; sin iniciar sesion debe dar 404.

## 2. Secciones del panel

| Seccion | Contenido |
|---|---|
| **Sitio** | Version, entorno, hora del servidor, estado del anillo de claves de proteccion de datos y numero de claves activas, aviso si no hay propietarios. |
| **Correo** | Configuracion SMTP editable sin reiniciar y correo de prueba. |
| **Usuarios** | Buscar, filtrar (todos, no verificados, bloqueados) y actuar sobre cuentas. |
| **Seguridad** | Accesos denegados recientes y registro de acciones de administrador. |

## 3. Correo (SMTP)

Campos: servidor, puerto, usuario, contrasena, remitente, nombre del remitente y SSL/TLS. La contrasena **no se vuelve a mostrar** (solo si esta establecida); dejarla vacia conserva la actual y hay una casilla para quitarla. Los ajustes del panel mandan sobre la configuracion del servidor (`Email:Smtp`).

> **Puerto 587 con STARTTLS.** El puerto **465 (TLS implicito) no funciona** con el cliente SMTP de .NET que usa la web. Usa siempre 587 con SSL/TLS activado (la conexion empieza en claro y se eleva con STARTTLS).

| Proveedor | Servidor | Puerto | Usuario | Contrasena | Remitente |
|---|---|---|---|---|---|
| Gmail | `smtp.gmail.com` | 587 | tu correo completo | **contrasena de aplicacion** (16 caracteres) | la misma cuenta |
| Outlook / Office 365 | `smtp.office365.com` | 587 | tu correo completo | la de la cuenta (o de aplicacion si hay MFA) | la misma cuenta |
| SMTP propio | `smtp.tudominio.es` | 587 | cuenta SMTP | la de esa cuenta | direccion de tu dominio |

**Gmail, contrasena de aplicacion.** Activa la verificacion en dos pasos en tu cuenta Google, entra en Seguridad, Contrasenas de aplicaciones, crea una para "RadioAficionado" y pega los 16 caracteres (sin espacios) en el campo de contrasena. La contrasena normal de Gmail no funciona.

**Office 365.** El administrador del tenant debe tener activo el *SMTP autenticado* para ese buzon, y el remitente debe coincidir con la cuenta.

**SMTP propio.** Debe ofrecer STARTTLS en el 587 y autenticacion, y el remitente debe pertenecer al dominio. Configura SPF y DKIM en el DNS para evitar el spam.

**Correo de prueba.** Tras guardar pulsa el boton de correo de prueba (llega a tu propio correo). Si falla, el panel muestra el motivo sin la contrasena. Con el puerto 465 o un servidor que no responde, revisa puerto y cortafuegos. **Restablecer** vuelve a la configuracion del servidor.

## 4. Usuarios

| Accion | Efecto |
|---|---|
| **Verificar correo** | Marca el correo como confirmado sin que la persona abra el enlace. |
| **Restablecer contrasena** | Envia a la persona un enlace para elegir contrasena nueva; el administrador nunca ve ni fija contrasenas. |
| **Bloquear** | Sin fecha de fin; sus sesiones se invalidan en como maximo 1 minuto y sus claves de API y conexiones en tiempo real se rechazan. Reversible con **Desbloquear**. |
| **Eliminar** | Irreversible. Doble confirmacion: marcar "entiendo" **y** escribir el indicativo de la cuenta. Si la persona tiene mensajes en el foro se rechaza con un aviso: bloquea en su lugar. |

Todas las acciones quedan en el registro de **Seguridad** con tu usuario.

## 5. Seguridad

La pagina muestra los accesos denegados (fecha, IP, detalle) y el limite activo (intentos por IP y ventana). Un pico de denegados desde una IP indica sondeo del panel: puedes bloquear esa IP en nginx. Protocolo ante incidentes en `guia-seguridad-operativa.md`.

## 6. Variables relacionadas

| Clave | Uso |
|---|---|
| `Sitio__Propietarios__N` | Ids de administrador (drop-in `propietarios.conf`). |
| `DataProtection__RutaClaves` | Carpeta persistente del anillo de claves (drop-in `dataprotection.conf`, `/var/lib/radioaficionado-keys`). Sin ella los tokens de los moviles se invalidan al reiniciar. |
| `Email__Smtp__*` | Respaldo de correo a nivel de servidor (el panel tiene prioridad). |

Nunca edites ni sobreescribas `appsettings.Production.json` en un despliegue. El procedimiento completo esta en `DESPLIEGUE.md`, seccion 12.
