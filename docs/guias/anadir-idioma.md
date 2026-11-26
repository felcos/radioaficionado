# Como anadir un idioma

Espanol (`es`) es el idioma por defecto y de referencia; ingles (`en`) es obligatorio y completo. El resto cae al espanol hasta que tiene traduccion. Esta guia es para quien traduce o mantiene idiomas (ADR-013, `docs/specs/i18n.md`).

## 1. Registrar el idioma (1 linea)

En `src/RadioAficionado.Compartido/Idiomas/IdiomasDisponibles.cs` anade `new DefinicionIdioma("fr", "Français", Visible: false)`. El codigo, el selector, las culturas soportadas y la ruta con prefijo del Servicio salen de esa lista. Pt, ca, gl y eu ya estan registrados y ocultos.

## 2. Crear su fichero de textos (1 fichero por aplicacion)

- Web publica: `src/RadioAficionado.Web/Resources/RecursoWeb.fr.resx`
- Servicio local: `src/RadioAficionado.Servicio/Resources/RecursoCompartido.fr.resx`

Copia `RecursoWeb.en.resx` y traduce solo los `<value>`. Puedes dejar claves sin traducir (o el fichero vacio): salen en espanol, nunca la clave.

## 3. Reglas al traducir

- **Marcadores:** conserva exactamente los mismos (`{0}`, `{valor}`, `{n}`); puedes reordenarlos. Si pierdes o inventas uno, el test lo detecta.
- **Plurales:** donde hay `x.one` y `x.other`, traduce las dos formas segun la regla de tu idioma (portugues trata 0 y 1 como singular).
- **Mensajes de validacion:** en `RecursoWeb` la CLAVE es el texto en espanol (`<data name="El titulo es obligatorio.">`): no cambies el nombre, solo el valor.
- **Textos de scripts:** son las claves que empiezan por `js.`.
- **No traduzcas** indicativos, localizadores, frecuencias, ni siglas (CW, SSB, MHz...).
- **Longitud:** las traducciones suelen ser un 30 % mas largas; activa la pseudo-localizacion para ver desbordes.

## 4. Comprobar

```
python scripts/i18n_cobertura.py --falta      # % traducido por idioma y recurso, y claves que faltan
dotnet test tests/RadioAficionado.Web.Tests --filter FullyQualifiedName~Idiomas
dotnet test tests/RadioAficionado.Servicio.Tests --filter FullyQualifiedName~IdiomasIntegracion
```

Modos de desarrollo (solo en `Development`, en `appsettings.Development.json` o variables de entorno): `Idiomas:ClavesVisibles=true` muestra las claves; `Idiomas:Pseudo=true` muestra los textos alargados y acentuados (`[Gúárdár ~~]`), y lo que siga legible tal cual es un texto fijo que no pasa por recursos.

## 5. Hacerlo visible

Tras la revision de un hablante nativo, cambia `Visible: false` a `true` en el registro. Hasta entonces el idioma funciona si llega por cookie o ruta, pero no aparece en el selector ni se elige por el navegador.

## Anadir textos nuevos

- **Vista Razor:** `@L["Area_Vista_Texto"]` (nunca texto fijo; el test `EscanerLiteralesTests` lo exige). Con la herramienta `python scripts/i18n_vistas.py` puedes extraer los textos fijos de una carpeta de vistas, traducirlos y reescribirlas.
- **Script:** `RA.i18n.t('js.area.texto', { valor: x })` y la clave `js.area.texto` en los dos `.resx` (es y en). `RA.i18n.plural('js.area.cosas', n)` usa `.one` y `.other`.
- **Controlador:** `this.Texto("Texto en espanol")` y ese mismo texto como clave en los dos `.resx`.
- **Fechas y numeros:** formatos con la cultura actual (`ToString("g", CultureInfo.CurrentCulture)`, `FormatosRegionales`, `RA.i18n.fecha/numero/frecuencia`).

## Cobertura actual (2026-11-25)

| Recurso | es | en | pt, ca, gl, eu |
|---|---|---|---|
| Web (`RecursoWeb`) | 100 % (609 claves) | 100 % | 0 % (caen al espanol, ocultos) |
| Servicio (`RecursoCompartido`) | 100 % (913 claves) | 100 % | 0 % (caen al espanol, ocultos) |
