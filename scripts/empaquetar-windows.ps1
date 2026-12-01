<#
.SYNOPSIS
  Publica Escritorio y Servicio (win-x64, autocontenidos) y compila el instalador con Inno Setup.
.PARAMETER Version
  Version que lleva el instalador (por defecto 1.0.0).
.NOTES
  Requiere: .NET SDK y Inno Setup 6 (winget install JRSoftware.InnoSetup).
  El SHA-256 de WSJT-X sale de instaladores/wsjtx-manifiesto.json (una sola fuente).
#>
param([string]$Version = '1.0.0')

$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
$trabajo = Join-Path $raiz 'instaladores\obj'
$esc = Join-Path $trabajo 'escritorio'
$svc = Join-Path $trabajo 'servicio'
Remove-Item $esc, $svc -Recurse -Force -ErrorAction SilentlyContinue

dotnet publish (Join-Path $raiz 'src\RadioAficionado.Escritorio') -c Release -r win-x64 --self-contained -o $esc --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Fallo la publicacion del Escritorio' }
dotnet publish (Join-Path $raiz 'src\RadioAficionado.Servicio') -c Release -r win-x64 --self-contained -o $svc --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Fallo la publicacion del Servicio' }

$manifiesto = Get-Content (Join-Path $raiz 'instaladores\wsjtx-manifiesto.json') -Raw | ConvertFrom-Json
$ws = $manifiesto.wsjtx.'windows-x64'

$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup no esta instalado: winget install JRSoftware.InnoSetup' }

& $iscc /Q "/DVersion=$Version" "/DCarpetaEscritorio=$esc" "/DCarpetaServicio=$svc" "/DWsjtxUrl=$($ws.url)" "/DWsjtxSha256=$($ws.sha256)" (Join-Path $raiz 'instaladores\windows\RadioAficionado.iss')
if ($LASTEXITCODE -ne 0) { throw 'Fallo la compilacion del instalador' }

$salida = Join-Path $raiz "instaladores\salida\RadioAficionado-Setup-$Version-win-x64.exe"
$hash = (Get-FileHash $salida -Algorithm SHA256).Hash.ToLower()
"$hash  $(Split-Path $salida -Leaf)" | Set-Content (Join-Path $raiz "instaladores\salida\SHA256SUMS-windows-$Version.txt") -Encoding ascii
Write-Host "Instalador listo: $salida"
Write-Host "SHA-256: $hash"
