# Crea (o reutiliza) un emulador de Android, instala la app movil y la abre.
# Uso: .\scripts\pruebas-hardware\android-emulador.ps1 [-Apk ruta\al.apk]
# Requiere ANDROID_HOME (o ANDROID_SDK_ROOT) con platform-tools, emulator y cmdline-tools.
param([string]$Apk = '')
$ErrorActionPreference = 'Stop'

$sdk = if ($env:ANDROID_HOME) { $env:ANDROID_HOME } elseif ($env:ANDROID_SDK_ROOT) { $env:ANDROID_SDK_ROOT } else { Join-Path $env:LOCALAPPDATA 'Android\Sdk' }
$avd = 'RA_Pruebas'
$imagen = 'system-images;android-35;google_apis;x86_64'
$paquete = 'com.radioaficionado.app'
$adb = Join-Path $sdk 'platform-tools\adb.exe'
$emulador = Join-Path $sdk 'emulator\emulator.exe'

# Que hace cada paso:
#  - avdmanager crea el dispositivo virtual (una sola vez).
#  - emulator lo arranca; -no-boot-anim acelera el arranque.
#  - adb wait-for-device espera a que el sistema responda; sys.boot_completed indica que ya termino de arrancar.
#  - adb reverse hace que localhost:5200 y localhost:5700 DENTRO del emulador lleguen al servicio o a la web local del equipo.
if (-not (Test-Path $adb)) { Write-Host "No se encuentra adb en $sdk. Define ANDROID_HOME. (ra-pruebas entorno lo explica)"; exit 2 }

if (-not ((& $emulador -list-avds) -contains $avd)) {
    Write-Host "Creando el emulador $avd..."
    'no' | & (Join-Path $sdk 'cmdline-tools\latest\bin\avdmanager.bat') create avd -n $avd -k $imagen -d pixel_6
}

if (-not ((& $adb devices) -match 'emulator-')) {
    Write-Host 'Arrancando el emulador (la primera vez tarda)...'
    Start-Process -FilePath $emulador -ArgumentList @('-avd', $avd, '-no-boot-anim')
}

& $adb wait-for-device
while ((& $adb shell getprop sys.boot_completed).Trim() -ne '1') { Start-Sleep -Seconds 2 }

& $adb reverse tcp:5200 tcp:5200
& $adb reverse tcp:5700 tcp:5700

if ($Apk) {
    Write-Host "Instalando $Apk..."
    & $adb install -r $Apk
} else {
    Write-Host 'Sin APK: compila con dotnet build src/RadioAficionado.Mobile.Android -f net10.0-android y pasa -Apk ruta.'
}

& $adb shell monkey -p $paquete -c android.intent.category.LAUNCHER 1 | Out-Null
Write-Host 'Listo. Desde el emulador, la web local es http://localhost:5700 (por adb reverse) o http://10.0.2.2:5700 (direccion especial del emulador hacia el equipo).'
