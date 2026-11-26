# Verifica el entorno de pruebas (motor de la radio, puertos, SDR, Android, virtualizacion) y explica como arreglar lo que falte.
# Uso: .\scripts\pruebas-hardware\entorno.ps1 [--simulado] [--idioma es|en]
$ErrorActionPreference = 'Stop'
$raiz = Resolve-Path (Join-Path $PSScriptRoot '..\..')
& dotnet run --project (Join-Path $raiz 'tools\RadioAficionado.PruebasHardware') -c Release -- entorno @args
exit $LASTEXITCODE
