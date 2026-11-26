# Guia: probar la app movil en un emulador Android (HW-ENT-04, HW-ENT-05, HW-MOV)

> Los scripts se **compilaron y revisaron, pero no se ejecutaron** contra un emulador real (ver `PENDIENTES.md`, `HW-MOV-01` a `HW-MOV-08`). Un emulador **no puede acceder al USB del equipo**: ni a la radio ni al SDR; para eso se usa el servicio de casa y la web, como en un telefono.

## Requisitos previos

1. SDK de Android con `platform-tools`, `emulator` y `cmdline-tools`. `ra-pruebas entorno` (`HW-ENT-04`) lo comprueba y explica como instalarlo.
2. Virtualizacion activa (`HW-ENT-05`).
3. El workload `android` de .NET (ya instalado en el equipo de desarrollo).
4. La web local o publica disponible (ver la guia [extremo a extremo](extremo-a-extremo.md)).

## Virtualizacion

| Sistema | Como activarla |
|---|---|
| Windows | Activa VT-x o AMD-V en la BIOS y habilita "Plataforma del hipervisor de Windows" en Caracteristicas de Windows; reinicia. |
| Linux | Activa VT-x o AMD-V en la BIOS, `sudo apt install qemu-kvm` y anade tu usuario al grupo `kvm`. |
| macOS | Usa Hypervisor.framework (incluido). En Apple Silicon usa imagenes arm64. |

Si el emulador no arranca por falta de virtualizacion, prueba solo en un **telefono fisico** (activa la depuracion USB y usa `adb devices`).

## Pasos

1. **Compila la app:** `dotnet build src/RadioAficionado.Mobile.Android -f net10.0-android -c Debug`. El `.apk` queda en `bin/Debug/net10.0-android/` (el nombre exacto depende de la configuracion).
2. **Lanza el script:**
   - Windows: `.\scripts\pruebas-hardware\android-emulador.ps1 -Apk ruta\al.apk`
   - Linux y macOS: `scripts/pruebas-hardware/android-emulador.sh ruta/al.apk`
   El script crea o reutiliza el emulador `RA_Pruebas`, espera a que arranque, hace `adb reverse` de los puertos 5200 y 5700, instala la app y la abre. `HW-MOV-01`: debe arrancar en menos de 3 s tras el primer arranque.
3. **Web local desde el emulador.** Hay dos caminos:
   - `adb reverse` (lo hace el script): dentro del emulador, `http://localhost:5700` llega al equipo.
   - La direccion especial del emulador: `http://10.0.2.2:5700` apunta al equipo anfitrion.
   El emulador **no confia** en el certificado de desarrollo de `dotnet dev-certs`: usa HTTP en la web local, o instala el certificado en el emulador (Ajustes > Seguridad > Cifrado y credenciales > Instalar un certificado) y usa `https://10.0.2.2:5701`.
4. **Arranca la web local:** `scripts/pruebas-hardware/web-local.sh` (o `.ps1`).
5. **Recorre las comprobaciones:** `ra-pruebas guiada movil`. `HW-MOV-02` a `HW-MOV-08` son manuales (sesion, frecuencia, bajo consumo, giro de pantalla...). `HW-MOV-04` y `HW-MOV-05` transmiten (carga artificial, dos confirmaciones) y comprueban con la radio que el PTT se libera en menos de 2 s al bloquear la pantalla, mandar la app a segundo plano o activar el modo avion.
6. **Bateria y datos (`HW-MOV-06`):** `scripts/pruebas-hardware/datos-movil.sh` guarda `dumpsys` de bateria y red. Divide los bytes por los segundos de la prueba: el waterfall en bajo consumo debe estar por debajo de 5 KB/s. El volcado puede incluir direcciones IP: no lo pegues tal cual.
7. **Telefono fisico (`HW-MOV-08`):** repite y anota diferencias.

## Si no sale

| Sintoma | Que hacer |
|---|---|
| El emulador no arranca | Revisa la virtualizacion y la memoria libre; prueba una imagen de sistema mas ligera. |
| La app no conecta con la web local | Comprueba `adb reverse --list`, que la web escucha en `0.0.0.0` y el firewall. |
| Error de certificado | Usa HTTP o instala el certificado de desarrollo en el emulador. |
| `adb` no se encuentra | Define `ANDROID_HOME` (o `ANDROID_SDK_ROOT`). |
