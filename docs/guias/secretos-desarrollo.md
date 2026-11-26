# Secretos en desarrollo

> PRP `saneamiento-tecnico`, Fase 4. Ningun fichero versionado puede contener contrasenas ni claves reales: lo comprueba la prueba `RepositorioSinSecretosTests` en cada `dotnet test` (y, por tanto, en la integracion continua).

## Web publica: cadena de conexion de PostgreSQL

`appsettings.json` y `appsettings.Development.json` YA NO llevan `ConnectionStrings`. Si falta la cadena, la Web **no arranca** y el mensaje indica donde configurarla (sin mostrar valores).

### Desarrollo: User Secrets (recomendado)

El proyecto `RadioAficionado.Web` ya tiene `UserSecretsId`. Los secretos se guardan fuera del repositorio, en tu perfil de usuario.

```bash
cd src/RadioAficionado.Web
dotnet user-secrets set "ConnectionStrings:RadioAficionado" "Host=localhost;Database=radioaficionado;Username=postgres;Password=<tu-contrasena-local>"
dotnet user-secrets list     # comprobar
dotnet user-secrets clear    # borrarlos todos
```

### Alternativa: variable de entorno

```bash
# Linux / macOS / Git Bash
export ConnectionStrings__RadioAficionado="Host=localhost;Database=radioaficionado;Username=postgres;Password=<tu-contrasena-local>"
# PowerShell
$env:ConnectionStrings__RadioAficionado = "Host=localhost;Database=radioaficionado;Username=postgres;Password=<tu-contrasena-local>"
```

(El doble guion bajo `__` equivale a `:` en la jerarquia de configuracion de .NET.)

### Produccion

Va en `appsettings.Production.json` del servidor (nunca se sobrescribe desde el repositorio) o en la variable de entorno `ConnectionStrings__RadioAficionado`. `docker-compose.yml` usa `${DB_PASSWORD}` de un `.env` (en `.gitignore`; plantilla en `.env.example`).

## App de casa (Servicio): clave de API hacia la Web

La clave `Remoto:ClaveApi` se guarda **cifrada** (Data Protection) en el almacen de credenciales con `ServicioExterno.RelayWeb`.

- Compatibilidad: si `Remoto:ClaveApi` (o la variable `Remoto__ClaveApi`) trae un valor, se usa y ademas se copia al almacen cifrado la primera vez.
- La copia en claro de `appsettings.json` **no se borra sola**. Cuando compruebes que la app de casa conecta con la Web, dejala vacia (`"ClaveApi": ""`).
- Si la clave se uso fuera de tu equipo o crees que se filtro: genera una nueva en la Web (Claves API) y desactiva la anterior.

## Que revisa la prueba automatica

Contrasenas dentro de cadenas de conexion (la clave "Password"), claves de acceso en JSON (`ClaveApi`, `ApiKey`, `Secret`, `Token` con valor), cabeceras de clave privada y tokens de servicios conocidos. Se permiten marcadores (`${...}`, `<...>`) y la contrasena de la base de datos de pruebas de CI (`test_password`).
