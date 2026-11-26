# ADR-012: Esquema de produccion versionado con linea base y aplicacion manual

**Fecha:** 2026-11-24
**Estado:** ACEPTADO (preparado; la linea base y las fechas NO estan aplicadas en produccion)
**Relacionado:** ADR-004 (DbContext de Identity separado), ADR-008 (nomenclatura de BD), ADR-006 (proyectos nativos aislados). PRP `saneamiento-tecnico`, Fases 2, 3 y 6.

## Contexto

El esquema de PostgreSQL de produccion (`qsos`, `activaciones`) se creo y se renombro con SQL a mano (ADR-008): no se puede reconstruir desde el codigo. La Web no llama a `Migrate()` y comparte servidor con otras 11 aplicaciones. Ademas las fechas se guardan como texto ISO en ambos proveedores, lo que degrada las busquedas por rango en PostgreSQL.

## Decision

1. **Linea base de migraciones en `Infraestructura.Postgres`:** `LineaBaseContextoRadioAficionado` reproduce el esquema real (`text` para las fechas, igual que produccion) y `FechasATimestamptz` es la migracion siguiente. Historial propio `__ef_historial_radioaficionado`, distinto del de Identity.
2. **Nunca se aplican solas.** La Web NO llama a `Migrate()` (probado: `LaWeb_NoAplicaMigracionesAlArrancar`). Se aplican a mano con scripts revisados y una transaccion: `docs/migraciones/postgres-baseline-ef-registrar.sql` (registra la linea base **sin** crear `qsos` ni `activaciones`) y `docs/migraciones/postgres-fechas-timestamptz.sql` (con recuento y fechas minima y maxima antes y despues, y vuelta atras).
3. **Fechas nativas solo en PostgreSQL** (actualiza ADR-008): `UsarFechasNativas` en `ContextoRadioAficionado.OnModelCreating`, solo si el proveedor es Npgsql; se escribe en UTC (Npgsql solo acepta desfase cero), asi que se conserva el instante, no el desfase. SQLite conserva el texto ISO.
4. **El `USING` se escribe a mano:** EF genera `ALTER COLUMN ... TYPE` sin `USING` y PostgreSQL no convierte `text` a `timestamptz` por si solo.
5. **`ServicioExterno.RelayWeb`** se anade al final del enum para la clave de la app de casa hacia la Web; se **excluye** de la restriccion CHECK de `RegistrosConfirmacion` para no cambiar la restriccion ya migrada en SQLite (nunca se guarda una confirmacion con ese valor).

## Consecuencias

- (+) El esquema es reproducible desde el codigo; las diferencias con la base real se revisan una a una antes de aplicar (nunca se fuerza).
- (+) Un cambio de modelo sin migracion nueva rompe una prueba (`Migraciones_ElSnapshotCoincideConElModeloActual`).
- (-) Mientras no se ejecuten los scripts, el codigo nuevo de la Web (que escribe `timestamptz`) **no debe desplegarse solo**: el codigo y el script de fechas van juntos en la misma ventana de mantenimiento.
- (-) La linea base incluye tablas que produccion aun no tiene (`campos_adif_qsos`, `entregas_qso`, `registros_confirmacion`): el script de registro las crea vacias.
- (-) No se pudo comparar con una exportacion real de produccion ni ejecutar contra un PostgreSQL local (sin acceso ni instalacion): la comparacion queda como Paso 0 del runbook.
