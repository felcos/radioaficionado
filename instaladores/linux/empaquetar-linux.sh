#!/usr/bin/env bash
# Empaqueta RadioAficionado para Linux x64: .deb (Ubuntu/Debian) y AppImage (cualquier distro, sin root).
# Uso: empaquetar-linux.sh <carpeta_publish_escritorio> <carpeta_publish_servicio> <icono_png> <version> <salida>
# Requiere: dpkg-deb, tar, curl. El AppImage descarga appimagetool (se ejecuta con extraccion, sin FUSE).
set -euo pipefail

ESC="$1"; SVC="$2"; ICONO="$3"; VERSION="$4"; SALIDA="$5"
TRAB="$(mktemp -d)"
trap 'rm -rf "$TRAB"' EXIT
mkdir -p "$SALIDA"

crear_desktop() {
  cat > "$1" <<EOF
[Desktop Entry]
Type=Application
Name=RadioAficionado
GenericName=Estacion de radioaficion
Comment=Logbook, modos digitales, SDR y control de radio
Exec=$2
Icon=radioaficionado
Terminal=false
Categories=HamRadio;Network;AudioVideo;
Keywords=radio;ham;ft8;logbook;sdr;
EOF
}

# ------------------------------------------------------------------ .deb
DEB="$TRAB/deb"
mkdir -p "$DEB/DEBIAN" "$DEB/opt/radioaficionado/servicio" "$DEB/usr/bin" "$DEB/usr/share/applications" "$DEB/usr/share/icons/hicolor/512x512/apps"
cp -a "$ESC/." "$DEB/opt/radioaficionado/"
cp -a "$SVC/." "$DEB/opt/radioaficionado/servicio/"
chmod 755 "$DEB/opt/radioaficionado/RadioAficionado.Escritorio" "$DEB/opt/radioaficionado/servicio/RadioAficionado.Servicio"
ln -s /opt/radioaficionado/RadioAficionado.Escritorio "$DEB/usr/bin/radioaficionado"
cp "$ICONO" "$DEB/usr/share/icons/hicolor/512x512/apps/radioaficionado.png"
crear_desktop "$DEB/usr/share/applications/radioaficionado.desktop" "radioaficionado"
TAM_KB=$(du -sk "$DEB/opt" | cut -f1)
cat > "$DEB/DEBIAN/control" <<EOF
Package: radioaficionado
Version: $VERSION
Section: hamradio
Priority: optional
Architecture: amd64
Installed-Size: $TAM_KB
Maintainer: ETER <https://ham.felcos.es>
Depends: libc6, libx11-6, libice6, libsm6, libfontconfig1, libasound2t64 | libasound2
Recommends: wsjtx, libhamlib-utils
Description: RadioAficionado (ETER) - toda la estacion, un programa
 Logbook ADIF, FT8 y PSK, SDR, control de radio con Hamlib, satelites y mas.
 WSJT-X es opcional y se instala aparte: anade FT4, JT65, JT9, Q65 y WSPR.
EOF
dpkg-deb --root-owner-group --build "$DEB" "$SALIDA/radioaficionado_${VERSION}_amd64.deb" >/dev/null
echo "deb listo"

# ------------------------------------------------------------------ AppImage
APP="$TRAB/RadioAficionado.AppDir"
mkdir -p "$APP/usr/bin" "$APP/usr/share/icons/hicolor/512x512/apps"
cp -a "$ESC/." "$APP/usr/bin/"
mkdir -p "$APP/usr/bin/servicio" && cp -a "$SVC/." "$APP/usr/bin/servicio/"
chmod 755 "$APP/usr/bin/RadioAficionado.Escritorio" "$APP/usr/bin/servicio/RadioAficionado.Servicio"
cp "$ICONO" "$APP/radioaficionado.png"
cp "$ICONO" "$APP/usr/share/icons/hicolor/512x512/apps/radioaficionado.png"
crear_desktop "$APP/radioaficionado.desktop" "RadioAficionado.Escritorio"
cat > "$APP/AppRun" <<'EOF'
#!/bin/sh
AQUI="$(dirname "$(readlink -f "$0")")"
export DOTNET_BUNDLE_EXTRACT_BASE_DIR="${XDG_CACHE_HOME:-$HOME/.cache}/radioaficionado"
exec "$AQUI/usr/bin/RadioAficionado.Escritorio" "$@"
EOF
chmod 755 "$APP/AppRun"
HERR="$TRAB/appimagetool"
curl -fsSL -o "$HERR" "https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-x86_64.AppImage"
chmod +x "$HERR"
ARCH=x86_64 APPIMAGE_EXTRACT_AND_RUN=1 "$HERR" --no-appstream "$APP" "$SALIDA/RadioAficionado-${VERSION}-linux-x64.AppImage" >/dev/null 2>&1
echo "appimage listo"

( cd "$SALIDA" && sha256sum radioaficionado_${VERSION}_amd64.deb RadioAficionado-${VERSION}-linux-x64.AppImage > "SHA256SUMS-linux-${VERSION}.txt" )
ls -l "$SALIDA"
