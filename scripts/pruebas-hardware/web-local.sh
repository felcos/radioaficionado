#!/usr/bin/env bash
# Arranca la web publica en local (para las pruebas extremo a extremo sin tocar el servidor publico) con certificado de desarrollo.
# Uso: scripts/pruebas-hardware/web-local.sh
set -euo pipefail
raiz="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"

# dev-certs crea un certificado HTTPS de desarrollo y --trust lo marca como fiable en este equipo.
# El emulador de Android NO confia en ese certificado: usa HTTP en 5700 (por adb reverse) o instala el certificado en el emulador.
dotnet dev-certs https --trust || echo "No se pudo confiar el certificado (en Linux hay que importarlo a mano; ver la guia)."
export ASPNETCORE_ENVIRONMENT=Development
export ASPNETCORE_URLS="http://0.0.0.0:5700;https://0.0.0.0:5701"
echo "Web local en http://localhost:5700 y https://localhost:5701. Para ra-pruebas: export RA_HW_WEB_URL=http://localhost:5700"
exec dotnet run --project "$raiz/src/RadioAficionado.Web"
