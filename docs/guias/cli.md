# Guia de la herramienta de linea de comandos (`radioaficionado-cli`)

La herramienta usa SOLO la interfaz local documentada del Servicio (`http://localhost:5200/api/*`); no toca la base de datos. El Servicio tiene que estar en marcha.

## Compilar y publicar

```
dotnet publish src/RadioAficionado.Cli -c Release -r win-x64 --self-contained -o publish-cli
```

(Un solo fichero. Cambia `win-x64` por `linux-x64` u `osx-arm64`.)

## Credencial

Todo programa externo necesita una credencial local con permisos (ver la pantalla **Plataforma**, o `credencial crear`). La herramienta la busca en este orden:

1. `--credencial VALOR`
2. Variable `RADIOAFICIONADO_CREDENCIAL`
3. El fichero `sesion-local.token` de la carpeta de datos (lo crea el Servicio al arrancar con todos los permisos; solo sirve en el mismo equipo y se renueva en cada arranque). `--datos CARPETA` o `RADIOAFICIONADO_DATOS` indican otra carpeta.

Permisos: `lectura`, `escritura-log`, `control` (puede transmitir) y `config`.

## Comandos

| Comando | Para que sirve | Permiso |
|---|---|---|
| `estado` | Estado del Servicio y salud del equipo | lectura |
| `contactos listar [--buscar X] [--pagina N] [--por-pagina N]` | Lista contactos | lectura |
| `adif exportar [--salida f.adi]` / `adif importar f.adi` | Libro en ADIF | lectura / escritura-log |
| `copia crear` / `copia listar` / `copia verificar RUTA` / `copia restaurar RUTA [--fichero f]... [--con-bd]` | Copias de seguridad | config |
| `configuracion exportar [--salida f] [--areas a,b] [--secretos --frase F]` / `configuracion importar f [--previsualizar] [--frase F]` | Paquete de configuracion portable | config |
| `diagnostico [--salida diag.zip]` | Paquete de diagnostico sin secretos | config |
| `credencial crear NOMBRE --permisos lectura,control` / `listar` / `revocar ID` | Credenciales locales | config |
| `mantenedor generar-claves` / `sumas CARPETA --version X` / `firmar --manifiesto m.json --clave-privada k` | Herramientas del actualizador (ver `actualizador-publicacion.md`) | no usa el Servicio |

Opciones generales: `--json` (salida estructurada para scripts), `--url`, `--idioma es|en`.

## Codigos de salida

| Codigo | Significado |
|---|---|
| 0 | Correcto |
| 1 | Error no clasificado |
| 2 | Uso incorrecto (comando o argumentos) |
| 3 | El Servicio no esta disponible |
| 4 | No autorizado (credencial ausente o no valida) |
| 5 | Permiso insuficiente |
| 6 | No encontrado |
| 7 | Operacion en curso |
| 8 | Datos no validos (400, 413 o 422) |
| 9 | Error del Servicio |

Con `--json` los errores tambien salen como JSON: `{"error":"...","codigoSalida":4,"http":401}`.

## Ejemplo de tarea programada

```
set RADIOAFICIONADO_CREDENCIAL=ra_...
radioaficionado-cli copia crear --json
if %errorlevel% neq 0 echo La copia fallo
```
