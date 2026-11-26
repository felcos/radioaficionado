# Recoge bateria y datos de red de la app movil con adb (HW-MOV-06). Guarda un fichero local; NO lo envia a ningun sitio.
# Uso: .\scripts\pruebas-hardware\datos-movil.ps1 [-Paquete com.radioaficionado.app]
# AVISO: el volcado puede contener direcciones IP del movil: no lo pegues en un chat tal cual (Art. 6).
param([string]$Paquete = 'com.radioaficionado.app')
$ErrorActionPreference = 'Stop'
$raiz = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$sdk = if ($env:ANDROID_HOME) { $env:ANDROID_HOME } elseif ($env:ANDROID_SDK_ROOT) { $env:ANDROID_SDK_ROOT } else { Join-Path $env:LOCALAPPDATA 'Android\Sdk' }
$adb = Join-Path $sdk 'platform-tools\adb.exe'
$carpeta = Join-Path $raiz 'pruebas-hardware\resultados'
New-Item -ItemType Directory -Force $carpeta | Out-Null
$salida = Join-Path $carpeta ('datos-movil-{0}.txt' -f (Get-Date -Format 'yyyyMMdd-HHmmss'))

# dumpsys battery: estado y nivel de bateria. dumpsys batterystats: consumo por aplicacion desde la ultima carga.
# dumpsys netstats: bytes enviados y recibidos por aplicacion (divide por los segundos de la prueba para obtener KB/s).
$lineas = @('== bateria ==') + (& $adb shell dumpsys battery) +
    @("== consumo de $Paquete ==") + ((& $adb shell dumpsys batterystats $Paquete) | Select-Object -First 80) +
    @('== datos de red ==') + ((& $adb shell dumpsys netstats detail) | Select-Object -First 200)
$lineas | Set-Content -Encoding utf8 $salida
Write-Host "Datos guardados en $salida"
