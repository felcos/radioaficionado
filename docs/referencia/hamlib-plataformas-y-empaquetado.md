# Hamlib: empaquetado en Windows y guia para Linux y macOS

> Fase 8 del PRP `control-rig-hamlib`. Decisiones en `docs/adr/ADR-009-hamlib-como-motor-licencia-y-valores-por-defecto.md`. Avisos de licencia en `NOTICES.md`. Nada de esto descarga binarios: los pasos de "descargar" los hace una persona desde el repositorio oficial.

## 1. Windows: incluir Hamlib en el publish (sin guardar binarios en el repositorio)

Los binarios de Hamlib **nunca se versionan** (`.gitignore` los excluye). Se pasan al publish desde una carpeta local y el publish los verifica antes de copiarlos.

### 1.1 Preparar el manifiesto (una vez por version de Hamlib)

1. Descargar a mano la release **oficial** de Hamlib para Windows desde <https://github.com/Hamlib/Hamlib/releases> (nunca snapshots ni builds de terceros) y descomprimirla en una carpeta fuera del repositorio, por ejemplo `C:\hamlib-oficial\bin`.
2. Listar las huellas de esa carpeta: `dotnet run --project src/RadioAficionado.Herramientas.Hamlib -- --directorio C:\hamlib-oficial\bin --mostrar-hashes`. **Comparar** esas huellas con las que publique el canal oficial de la release antes de fiarse de ellas: la herramienta solo calcula lo que hay en la carpeta, no sabe si es legitimo.
3. Rellenar `empaquetado/hamlib/hamlib-manifiesto.json`: `versionHamlib` y, para cada archivo, su `sha256`. Incluir **todas** las DLL que traiga la distribucion (si falta alguna, `rigctld` no arrancaria; el modo estricto avisa de los binarios no declarados).
4. **Verificar `rotctld.exe`.** Lo usa el PRP `prp-satelites-doppler-rotor`; la copia de WSJT-X solo trae `rigctld-wsjtx.exe`. Si la distribucion oficial lo trae, declararlo (queda como opcional con aviso o como obligatorio con `--exigir-rotctld`); si no, anotar la decision en el PRP de satelites.
5. Confirmar los nombres de los textos de licencia (`COPYING`, `COPYING.LIB` en el manifiesto es lo esperado) tal como vienen en la release.

### 1.2 Publicar

```
dotnet publish src/RadioAficionado.Servicio -c Release -r win-x64 --self-contained ^
    -p:HamlibDir=C:\hamlib-oficial\bin -p:HamlibObligatorio=true
```

- `HamlibDir`: carpeta con los binarios oficiales. Sin ella, el publish **no** incluye Hamlib (la aplicacion lo busca despues en `RADIOAFICIONADO_HAMLIB_DIR`, en el PATH o en instalaciones habituales).
- `HamlibObligatorio=true`: falla si no se indica `HamlibDir` (recomendado para el publish de entrega).
- `HamlibExigirRotctld=true`: exige `rotctld.exe`.
- El publish ejecuta `VerificarHamlib`: comprueba **SHA-256 de cada archivo** y la **version** de `rigctld` (`rigctld --version`, solo si su huella ya coincide: nunca se ejecuta un binario no verificado), y **solo si todo coincide** copia los binarios a `<publish>\hamlib\bin` y los textos de licencia a `<publish>\hamlib\licencias`. Cualquier diferencia (huella, version, archivo que falta, binario no declarado, nombre con carpetas, enlace simbolico, manifiesto sin rellenar) hace fallar el publish y no copia nada.
- El Servicio encuentra el motor en `hamlib\` o `hamlib\bin\` junto al ejecutable (`LocalizadorHamlib`).

Codigos de salida de la herramienta: `0` correcto, `1` huella, version u otro error de contenido, `2` manifiesto sin rellenar o invalido, `3` faltan archivos o el directorio, `64` uso incorrecto.

### 1.3 Licencias

`rigctld` (GPL-2.0) se ejecuta como proceso aparte y se habla con el por TCP en 127.0.0.1; `libhamlib` (LGPL-2.1) la carga solo ese proceso. El publish incluye los textos de licencia y `NOTICES.md` lleva la oferta de codigo fuente. **Antes de distribuir:** rellenar el contacto de la oferta escrita en `NOTICES.md` y que alguien con criterio legal confirme el texto.

## 2. Linux y macOS: Hamlib del sistema

Hamlib no publica binarios oficiales para Linux ni macOS, asi que **no se empaquetan**: la aplicacion usa el Hamlib que el usuario tenga instalado y lo detecta sola (`LocalizadorHamlib`), en este orden: variable `RADIOAFICIONADO_HAMLIB_DIR`, carpeta `hamlib` junto a la aplicacion, `PATH`, `/usr/local/bin`, `/usr/bin` y `/opt/homebrew/bin`.

### 2.1 Instalar

| Sistema | Comando |
|---|---|
| Debian, Ubuntu y derivadas | `sudo apt install libhamlib-utils` (trae `rigctl`, `rigctld` y `rotctld`) |
| Fedora y derivadas | `sudo dnf install hamlib` (el nombre del paquete que incluye las utilidades `rigctld` y `rotctld` varia segun la distribucion: comprobarlo con `rigctld --version` tras instalar) |
| Arch | `sudo pacman -S hamlib` |
| macOS (Homebrew) | `brew install hamlib` |

> Las distribuciones suelen ir por detras de la ultima version de Hamlib. Comprobarlo con `rigctld --version`. El catalogo de modelos se obtiene del propio motor instalado (`rigctl -l`), asi que funciona con cualquier version razonablemente reciente; lo que puede cambiar con la version es el nombre de algun modelo del respaldo nativo (tabla de equivalencias validada contra 4.6.1, ver ADR-009).

### 2.2 Permisos del puerto serie

- **Linux:** el usuario debe poder abrir `/dev/ttyUSB*` o `/dev/ttyACM*`: anadirlo al grupo `dialout` (`sudo usermod -aG dialout $USER`; en algunas distribuciones el grupo es `uucp`) y volver a iniciar sesion.
- **macOS:** no suele hacer falta nada, pero algunos adaptadores USB-serie necesitan su controlador (FTDI, Silicon Labs, CH340).

### 2.3 Si la aplicacion no encuentra Hamlib

Indicar la carpeta con `RADIOAFICIONADO_HAMLIB_DIR` (la que contiene `rigctld`). Si no hay motor disponible, la aplicacion lo indica y ofrece el respaldo de control directo por puerto serie (41 modelos, sin modelos nuevos).

## 3. Pendiente de comprobar con una persona

Ver `PENDIENTES.md` (seccion "control-rig-hamlib / Fase 8"): version y huellas oficiales, contenido real del zip oficial (DLL, `rotctld.exe`, nombres de licencias), contacto de la oferta de codigo fuente y revision legal.
