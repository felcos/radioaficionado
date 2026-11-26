#!/usr/bin/env bash
# Recoge bateria y datos de red de la app movil con adb (HW-MOV-06). Guarda un fichero local; NO lo envia a ningun sitio.
# Uso: scripts/pruebas-hardware/datos-movil.sh [paquete]
# AVISO: el volcado puede contener direcciones IP del movil: no lo pegues en un chat tal cual (Art. 6).
set -euo pipefail
raiz="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
sdk="${ANDROID_HOME:-${ANDROID_SDK_ROOT:-$HOME/Android/Sdk}}"
adb="$sdk/platform-tools/adb"
paquete="${1:-com.radioaficionado.app}"
salida="$raiz/pruebas-hardware/resultados/datos-movil-$(date +%Y%m%d-%H%M%S).txt"
mkdir -p "$(dirname "$salida")"

# dumpsys battery: estado y nivel de bateria. dumpsys batterystats: consumo por aplicacion desde la ultima carga.
# dumpsys netstats: bytes enviados y recibidos por aplicacion (divide por los segundos de la prueba para obtener KB/s).
{
  echo "== bateria =="; "$adb" shell dumpsys battery
  echo "== consumo de $paquete =="; "$adb" shell dumpsys batterystats "$paquete" | head -80
  echo "== datos de red =="; "$adb" shell dumpsys netstats detail | head -200
} > "$salida"
echo "Datos guardados en $salida"
