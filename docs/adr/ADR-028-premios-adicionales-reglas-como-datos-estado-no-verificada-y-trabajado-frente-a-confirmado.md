# ADR-028: Premios adicionales — reglas como datos, estado "no verificada" y trabajado frente a confirmado

**Fecha:** 2026-11-26
**Estado:** Aceptada (PRP `prp-servicios-en-linea`)
**Relacionada con:** `docs/specs/dxcc-diplomas.md` (DXCC, WAZ, WAS, WAC y VUCC no cambian).

## Contexto

`TipoDiploma.Iota` existia solo como nombre, sin calculo ni datos. Hacen falta IOTA, CQ WPX, CQ DX Marathon y cazador de parques y cumbres. Las reglas oficiales no tienen API, cambian y no se han contrastado con la fuente en esta construccion. Un premio mal calculado puede hacer que el usuario crea tener un diploma que se le rechazara.

## Decision

1. **Motor generico y declarativo** (`MotorPremios`): cuenta elementos distintos segun una `DefinicionPremio` (id, version, bandera `verificada`, enlace a las reglas oficiales, elemento a contar, umbrales, ano natural). Las definiciones son un recurso JSON incrustado que se puede **sustituir por un fichero local** (`premios.json`) sin cambiar el programa; `MotorPremiosRecargable` detecta el cambio. No se ha modificado ni borrado `EstadisticasAwards`.
2. **Todas las definiciones de fabrica estan `verificada: false`** y la pantalla lo dice con texto y simbolo junto al enlace oficial. Pasar a `true` es un cambio de datos tras contrastar con la fuente (anotado en `PENDIENTES.md`).
3. **Trabajado y confirmado se cuentan por separado.** Solo cuenta como confirmado un contacto con una confirmacion valida (`ConfirmacionesParaPremios`); "enviado" no cuenta.
4. **Referencias por contacto** (`ReferenciaPremioQso`: IOTA, zona CQ, parque, cumbre) con formato validado, una por tipo y contacto, y origen (`Adif`, `Manual`, `Consulta`): lo manual **nunca** se sobrescribe por consultas o importaciones posteriores. Se importan y exportan por los campos ADIF estandar `IOTA`, `CQZ`, `POTA_REF` y `SOTA_REF`.
5. **CQ WPX**: `ExtractorPrefijoWpx` aplica la regla de prefijo (letras y primer digito, prefijo de visita, sufijo numerico, `/MM` y `/AM` no cuentan). Un indicativo con dos partes que parecen indicativos completos es ambiguo y se resuelve por longitud; se documenta como limite conocido.
6. **CQ DX Marathon** cuenta entidades vigentes y zonas CQ del **ano natural elegido** (por defecto el actual); la zona manual prevalece sobre la de la entidad.
7. **IOTA no lleva lista de fabrica**: la disponibilidad y licencia de los datos oficiales son desconocidas. Un `iota.json` local opcional da total y faltantes; sin el no se inventa ninguno.

## Consecuencias

- Cada premio nuevo tiene al menos 30 casos de prueba de calculo y la validacion de formatos tiene mas de 30.
- La tabla de referencias queda por ahora en un fichero JSON; pasar a `ReferenciasPremioQso` en el contexto compartido (sin `ToTable`, ADR-008) es una migracion diferida (`DEUDA.md`).
