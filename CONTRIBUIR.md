# Contribuir a RadioAficionado

Guia breve (PRP `saneamiento-tecnico`, ronda R2.4). Si algo no esta claro, abre una incidencia con la plantilla de abajo.

## Antes de empezar

- .NET 10 SDK. Solucion: `RadioAficionado.slnx`. Codigo y comentarios en espanol, **sin `var`** (tipo explicito siempre), `async/await` para todo I/O.
- Compila y prueba todo antes de enviar cambios: `dotnet build RadioAficionado.slnx` y `dotnet test RadioAficionado.slnx`. Cada cambio lleva sus tests (xUnit + FluentAssertions + Moq).
- **Secretos:** nunca en ficheros versionados (ver `docs/guias/secretos-desarrollo.md`). Una prueba automatica lo comprueba.
- **Base de datos:** el esquema de PostgreSQL de produccion solo cambia con migraciones revisadas y aplicadas a mano (ver `docs/migraciones/` y ADR-012). No llames a `Migrate()` desde la Web.
- **Dependencias:** si una dependencia nueva tiene una vulnerabilidad alta, la integracion continua falla y nombra el paquete (`scripts/comprobar_vulnerabilidades.py`). Excepciones solo en `docs/seguridad/excepciones-vulnerabilidades.json`, con motivo, aviso y fecha de revision.
- **Arquitectura:** respeta las dependencias de `ARQUITECTURA.md` (una prueba las comprueba). La Web no toca hardware.

## Plantilla de incidencia

```
Titulo: <que falla o que se pide, en una frase>

Version / sistema: <version de la app, Windows/Linux/macOS, escritorio o web>
Que esperabas:
Que ha pasado:
Pasos para reproducirlo:
1.
2.
Registros o capturas (sin claves ni indicativos de terceros que no quieras publicar):
```
