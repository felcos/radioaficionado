# ADR-040: Catalogo DXCC renumerado con la enumeracion de ADIF 3.1.4

- Estado: Aceptada
- Fecha: 2026-11-27
- Relacionada con: ADR-028 (premios adicionales: trabajado frente a confirmado), ADR-035 (nombres de radio como datos), `docs/specs/dxcc-diplomas.md`

## Contexto
`Dominio/Dxcc/CatalogoDxcc.cs` tenia numeros de entidad repetidos (088, 230, 284, 354, 404 y 514) y, ademas, mas de 150 numeros que no coincidian con los de la ARRL. Como `EstadisticasDxcc` y `/Estadisticas` agrupan por numero, contaban de menos (Suiza y Suecia compartian el 284) y el progreso de diplomas era incorrecto. Un test existente (`ClaveEntidad_DistingueEntidadesConElMismoNumero...`) codificaba el error.

## Decision
1. **La fuente del numero es la enumeracion "DXCC Entity Code" de ADIF 3.1.4** (https://www.adif.org/314/ADIF_314.htm, consultada el 2026-11-27), que replica la lista de la ARRL. Se renumero entidad por entidad.
2. **Los numeros son unicos** (test `ObtenerTodas_NumerosDeEntidad_SonUnicos`) y una muestra coincide con la lista oficial (`ObtenerTodas_NumerosOficialesArrl_Coinciden`).
3. **Entidades sin codigo vigente:** Yugoslavia, Alemania Federal historica y URSS llevan numero interno 901 a 903 (904 reservado a Turquia Europea, que se elimina del catalogo).
4. Corea del Sur pasa de continente SA a AS.
5. Los nombres de entidad es y en viven en `nombres-radio-{es,en}.json` (ADR-035), indexados por el numero.

## Alternativas descartadas
- Mantener los numeros antiguos y deduplicar solo los repetidos: dejaria 150 numeros distintos de los que usan LoTW y los diplomas.
- Copiar la lista de arrl.org a mano: sin acceso fiable a la pagina; ADIF es abierta, versionada y legible.

## Consecuencias
- Positivas: numeros unicos y compatibles con ADIF; las estadisticas dejan de contar de menos.
- Negativas: los numeros 901 a 903 no existen fuera de la aplicacion; el catalogo sigue sin unas 100 entidades (islas y territorios).
- Verificacion pendiente: la enumeracion se leyo con una herramienta de resumen web, no directamente de arrl.org; contrastar una muestra (Suiza 287, Suecia 284, Croacia 497, Kuwait 348, Kirguistan 135, Panama 88) con https://www.arrl.org/dxcc-list (`PENDIENTES.md`).
