# Guia del mantenedor: publicar una actualizacion firmada

Para quien publica versiones (ADR-033). Todo esto se hace en el equipo del mantenedor; **la clave privada nunca se incluye en la aplicacion ni en el repositorio**.

## 1. Generar el par de claves (una sola vez)

```
radioaficionado-cli mantenedor generar-claves --privada clave-privada.txt --publica clave-publica.txt
```

Guarda `clave-privada.txt` en un gestor de secretos o en un equipo seguro. La **clave publica** (base64) se pone en el ajuste `Clave publica` de la pantalla Plataforma (o en `plataforma.json`, `actualizaciones.clavePublica`) de cada instalacion que deba verificar las actualizaciones. Si se pierde la privada hay que repartir una clave publica nueva.

## 2. Preparar los componentes de una version

Mete en una carpeta los paquetes (`.zip`) de la plataforma, por ejemplo `Servicio-2.1.0-win-x64.zip`. Genera el manifiesto con las sumas SHA-256 (y `SHA256SUMS.txt` para que cualquiera verifique la descarga):

```
radioaficionado-cli mantenedor sumas paquetes --version 2.1.0 --canal estable --plataforma win-x64 --novedades-es "Novedades..." --novedades-en "What's new..." --salida manifiesto.json
```

## 3. Firmar

```
radioaficionado-cli mantenedor firmar --manifiesto manifiesto.json --clave-privada clave-privada.txt --salida estable.json
```

El fichero `estable.json` (o `beta.json`) es el **sobre firmado**: la carga exacta firmada y la firma ECDSA P-256.

## 4. Publicar

Sube `estable.json`, los `.zip` y `SHA256SUMS.txt` a una misma direccion HTTPS (o a una carpeta compartida o memoria USB). El usuario pone esa direccion en `Servidor HTTPS o carpeta local` y elige el modo (`avisar` o `descargar`). **Publicar en el servidor real queda para el final y solo con orden del usuario (PENDIENTES.md).**

## Que garantiza el cliente

- Sin clave publica configurada no acepta nada.
- Verifica la firma antes de leer el manifiesto; rechaza otro canal y versiones iguales o anteriores.
- Verifica tamano y SHA-256 de cada componente; nada se instala sin consentimiento.
- Instala en `versiones/<version>/`, cambia el puntero `actual.json` de forma atomica y vuelve a la anterior si la nueva no confirma el arranque.

## Pendiente de integrar

El Lanzador debe leer `actual.json` (`ResolverVersionAArrancarAsync`) y la version nueva debe llamar a `ConfirmarArranqueAsync` al arrancar bien (DEUDA.md).
