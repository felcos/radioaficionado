# ADR-042: Almacenes de secretos con permisos desde el primer byte (`ArchivoSecreto`)

- Estado: Aceptada
- Fecha: 2026-11-27
- Relacionada con: ADR-032 (credenciales locales), ADR-022 (cifrado en reposo), auditoria de seguridad 2026-11-26 (M8)

## Contexto
Varios ficheros con secretos (claves de invitaciones SDR y de estacion compartida, `sesion-local.token`, clave del protector local, almacen de credenciales) se escribian con `File.WriteAllBytes` y luego se ajustaban los permisos, o no se ajustaban: durante un instante, o siempre, otro usuario del equipo podia leerlos.

## Decision
1. **`Compartido/Seguridad/ArchivoSecreto.Escribir`** crea el fichero con permisos restrictivos desde el primer byte: en Linux y macOS con `UnixCreateMode` 0600 (sin ventana de lectura); en Windows se crea vacio, se le pone una ACL solo para el usuario actual y despues se escribe el contenido.
2. **Escritura atomica:** temporal con nombre aleatorio en la misma carpeta y movimiento al destino.
3. Se usa en todos los almacenes de secretos listados arriba. Un secreto nuevo debe usar esta puerta.
4. Tests: `Compartido.Tests/Seguridad/ArchivoSecretoTests`.

## Alternativas descartadas
- `chmod` o ACL despues de escribir: deja una ventana de lectura.
- DPAPI o `IDataProtector` para todos los ficheros: ya se usa donde el secreto debe viajar cifrado (credenciales, buzones); aqui se trata de claves y tokens que el propio proceso debe leer sin dependencias del sistema.

## Consecuencias
- Positivas: ningun secreto es legible por otros usuarios en ningun momento; escritura sin corrupcion ante cortes.
- Negativas: en Windows, si el Servicio corre como otra cuenta (SYSTEM) sin acceso a los ficheros creados por el usuario, falla; se debe ejecutar con el mismo usuario. No se avisa si la carpeta de datos esta en una ruta sincronizada (OneDrive). `CarpetaPrivada.EscribirFicheroPrivado` (Winlink) y `ServicioKiosco` conservan su propia escritura (`DEUDA.md`).
- Pendiente de comprobar: arrancar el Servicio como servicio de Windows (`PENDIENTES.md`).
