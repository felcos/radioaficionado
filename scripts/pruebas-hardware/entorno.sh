#!/usr/bin/env bash
# Verifica el entorno de pruebas (motor de la radio, puertos, SDR, Android, virtualizacion) y explica como arreglar lo que falte.
# Uso: scripts/pruebas-hardware/entorno.sh [--simulado] [--idioma es|en]
set -euo pipefail
raiz="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
exec dotnet run --project "$raiz/tools/RadioAficionado.PruebasHardware" -c Release -- entorno "$@"
