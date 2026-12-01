<#
.SYNOPSIS
  Genera instaladores/salida/manifiesto.json (con SHA-256 reales) y sube los instaladores al servidor.
.PARAMETER Version
  Version de los instaladores (por defecto 1.0.0).
.PARAMETER Servidor
  Destino ssh (por defecto el de produccion). Ver DESPLIEGUE.md.
.NOTES
  La carpeta de destino es /var/www/radioaficionado/descargas (Sitio:RutaDescargas). La Web solo ofrece
  lo que el manifiesto lista Y existe en disco. No toca appsettings.Production.json.
#>
param(
    [string]$Version = '1.0.0',
    [string]$Servidor = 'ubuntu@79.72.56.98',
    [string]$Clave = "$HOME\.ssh\deploy_key"
)

$ErrorActionPreference = 'Stop'
$salida = Join-Path (Split-Path -Parent $PSScriptRoot) 'instaladores\salida'

$candidatos = @(
    @{ Archivo = "RadioAficionado-Setup-$Version-win-x64.exe"; Sistema = 'windows' },
    @{ Archivo = "RadioAficionado-$Version-linux-x64.AppImage"; Sistema = 'linux-appimage' },
    @{ Archivo = "radioaficionado_${Version}_amd64.deb"; Sistema = 'linux-deb' },
    @{ Archivo = "RadioAficionado-$Version-macos-arm64.dmg"; Sistema = 'macos' }
)

$archivos = @()
foreach ($c in $candidatos) {
    $ruta = Join-Path $salida $c.Archivo
    if (Test-Path $ruta) {
        $archivos += [ordered]@{
            archivo = $c.Archivo
            sistema = $c.Sistema
            sha256  = (Get-FileHash $ruta -Algorithm SHA256).Hash.ToLower()
        }
    }
}
if ($archivos.Count -eq 0) { throw "No hay instaladores en $salida" }

$manifiesto = [ordered]@{ version = $Version; generado = (Get-Date).ToUniversalTime().ToString('o'); archivos = $archivos }
$rutaManifiesto = Join-Path $salida 'manifiesto.json'
$manifiesto | ConvertTo-Json -Depth 4 | Set-Content $rutaManifiesto -Encoding utf8

ssh -i $Clave $Servidor 'sudo mkdir -p /var/www/radioaficionado/descargas && sudo chown ubuntu:www-data /var/www/radioaficionado/descargas && sudo chmod 775 /var/www/radioaficionado/descargas'
foreach ($a in $archivos) {
    Write-Host "Subiendo $($a.archivo)..."
    scp -i $Clave (Join-Path $salida $a.archivo) "${Servidor}:/var/www/radioaficionado/descargas/"
}
# El manifiesto va el ultimo: hasta ese momento la Web sigue ofreciendo lo anterior.
scp -i $Clave $rutaManifiesto "${Servidor}:/var/www/radioaficionado/descargas/manifiesto.json"
ssh -i $Clave $Servidor 'sudo chmod 644 /var/www/radioaficionado/descargas/*; ls -l /var/www/radioaficionado/descargas'
