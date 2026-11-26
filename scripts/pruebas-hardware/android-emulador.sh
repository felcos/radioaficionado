#!/usr/bin/env bash
# Crea (o reutiliza) un emulador de Android, instala la app movil y la abre.
# Uso: scripts/pruebas-hardware/android-emulador.sh [ruta/al/apk]
# Requiere ANDROID_HOME (o ANDROID_SDK_ROOT) con platform-tools, emulator y cmdline-tools.
set -euo pipefail

sdk="${ANDROID_HOME:-${ANDROID_SDK_ROOT:-$HOME/Android/Sdk}}"
avd="RA_Pruebas"
imagen="system-images;android-35;google_apis;x86_64"
paquete="com.radioaficionado.app"
apk="${1:-}"
adb="$sdk/platform-tools/adb"

# Que hace cada paso:
#  - avdmanager crea el dispositivo virtual (una sola vez).
#  - emulator lo arranca; -no-boot-anim acelera el arranque.
#  - adb wait-for-device espera a que el sistema responda; sys.boot_completed indica que ya termino de arrancar.
#  - adb reverse hace que localhost:5200 y localhost:5700 DENTRO del emulador lleguen al servicio o a la web local del equipo.
[ -x "$adb" ] || { echo "No se encuentra adb en $sdk/platform-tools. Define ANDROID_HOME. (ra-pruebas entorno lo explica)"; exit 2; }

if ! "$sdk/emulator/emulator" -list-avds | grep -qx "$avd"; then
  echo "Creando el emulador $avd..."
  echo no | "$sdk/cmdline-tools/latest/bin/avdmanager" create avd -n "$avd" -k "$imagen" -d pixel_6
fi

if ! "$adb" devices | grep -q "emulator-"; then
  echo "Arrancando el emulador (la primera vez tarda)..."
  nohup "$sdk/emulator/emulator" -avd "$avd" -no-boot-anim >/dev/null 2>&1 &
fi

"$adb" wait-for-device
until [ "$("$adb" shell getprop sys.boot_completed | tr -d '\r')" = "1" ]; do sleep 2; done

"$adb" reverse tcp:5200 tcp:5200 || true
"$adb" reverse tcp:5700 tcp:5700 || true

if [ -n "$apk" ]; then
  echo "Instalando $apk..."
  "$adb" install -r "$apk"
else
  echo "Sin APK: compila con dotnet build src/RadioAficionado.Mobile.Android -f net10.0-android y pasa la ruta del .apk."
fi

"$adb" shell monkey -p "$paquete" -c android.intent.category.LAUNCHER 1 >/dev/null 2>&1 || echo "La app $paquete aun no esta instalada."
echo "Listo. Desde el emulador, la web local es http://localhost:5700 (por adb reverse) o http://10.0.2.2:5700 (direccion especial del emulador hacia el equipo)."
