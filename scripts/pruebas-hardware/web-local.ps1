# Arranca la web publica en local (para las pruebas extremo a extremo sin tocar el servidor publico) con certificado de desarrollo.
# Uso: .\scripts\pruebas-hardware\web-local.ps1
$ErrorActionPreference = 'Stop'
$raiz = Resolve-Path (Join-Path $PSScriptRoot '..\..')

# dev-certs crea un certificado HTTPS de desarrollo y --trust lo marca como fiable en este equipo.
# El emulador de Android NO confia en ese certificado: usa HTTP en 5700 (por adb reverse) o instala el certificado en el emulador.
& dotnet dev-certs https --trust
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = 'http://0.0.0.0:5700;https://0.0.0.0:5701'
Write-Host 'Web local en http://localhost:5700 y https://localhost:5701. Para ra-pruebas: $env:RA_HW_WEB_URL = "http://localhost:5700"'
& dotnet run --project (Join-Path $raiz 'src\RadioAficionado.Web')
