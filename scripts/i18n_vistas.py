#!/usr/bin/env python3
"""Herramienta de desarrollo del PRP i18n-web: extrae los textos fijos de las vistas .cshtml, los mueve a los
recursos (RecursoWeb.es.resx / RecursoWeb.en.resx) y deja en la vista `@L["clave"]`.

Dos fases (no se tocan ficheros hasta `aplicar`):
  python scripts/i18n_vistas.py extraer  <carpeta_vistas> <salida.json>
      Lista los textos candidatos y la clave propuesta. Redactar la traduccion al ingles de cada uno.
  python scripts/i18n_vistas.py aplicar  <carpeta_vistas> <traducciones.json> <carpeta_resources>
      Reescribe las vistas y anade las claves a los .resx (es y en). traducciones.json: {"texto es": "texto en"}.
      Los textos sin traduccion se escriben igual en ingles (nombres propios, siglas) y se avisan.

Que se convierte: texto entre etiquetas (una linea o varias), atributos placeholder/title/aria-label/alt/
data-msg-*/data-descripcion con valor fijo, y ViewData["Title"] = "...". NO se tocan scripts ni estilos ni
textos que mezclan expresiones Razor (@...): esos se migran a mano. Los marcadores de formato se escriben
como {nombre} en el recurso; este script no genera marcadores (solo textos sin expresiones).
"""
import html
import json
import re
import sys
import unicodedata
from pathlib import Path
from xml.sax.saxutils import escape

ATRIBUTOS = r"(?:placeholder|title|aria-label|alt|data-msg-[a-z-]+|data-descripcion)"
RE_PALABRA = re.compile(r"[A-Za-zÁÉÍÓÚÜáéíóúüñÑ]{2,}")

# Tokens que no se traducen: unidades, modos y alfabeto fonetico OACI. El escaner de literales
# (tests/.../EscanerLiteralesTests.cs) usa la misma lista.
NO_TRADUCIBLES = {
    "mhz", "khz", "ghz", "hz", "km", "dbm", "mw", "kw", "db", "ssb", "usb", "lsb", "cw", "fm", "am",
    "alfa", "bravo", "charlie", "delta", "echo", "foxtrot", "golf", "hotel", "india", "juliet", "kilo",
    "lima", "mike", "november", "oscar", "papa", "quebec", "romeo", "sierra", "tango", "uniform",
    "victor", "whiskey", "ray", "yankee", "zulu", "aficionado", "radio",
}


# Textos exactos que no se traducen (marca, atributos tecnicos) o que se migran a mano.
EXACTOS_NO = {"Radio", "Aficionado", "breadcrumb", "Aficionado - Logbook de contactos de radio"}
RE_CODIGO = re.compile(r";|=>|Math\.|Model\.|\(int\)")


class _Traducible:
    @staticmethod
    def search(texto):
        if texto in EXACTOS_NO or RE_CODIGO.search(texto):
            return False
        for palabra in RE_PALABRA.findall(texto):
            if palabra.lower() in NO_TRADUCIBLES:
                continue
            if any(c.islower() for c in palabra):
                return True
        return False


RE_LETRAS = _Traducible()


def enmascarar(texto):
    """Devuelve una copia con scripts, estilos, comentarios y bloques @{...} sustituidos por espacios (misma longitud)."""
    def blanco(m):
        return re.sub(r"[^\n]", " ", m.group(0))

    texto = re.sub(r"@\*.*?\*@", blanco, texto, flags=re.S)
    texto = re.sub(r"<!--.*?-->", blanco, texto, flags=re.S)
    texto = re.sub(r"<script\b.*?</script>", blanco, texto, flags=re.S | re.I)
    texto = re.sub(r"<style\b.*?</style>", blanco, texto, flags=re.S | re.I)
    return texto


def bloques_codigo(texto):
    """Rangos (inicio, fin) de bloques '@{ ... }' con llaves equilibradas."""
    rangos = []
    for m in re.finditer(r"@\{", texto):
        nivel = 0
        i = m.end() - 1
        while i < len(texto):
            if texto[i] == "{":
                nivel += 1
            elif texto[i] == "}":
                nivel -= 1
                if nivel == 0:
                    break
            i += 1
        rangos.append((m.start(), i + 1))
    return rangos


def eslug(texto, maximo=5):
    sin = unicodedata.normalize("NFKD", texto).encode("ascii", "ignore").decode("ascii")
    palabras = re.findall(r"[A-Za-z0-9]+", sin)[:maximo]
    return "".join(p.capitalize() for p in palabras) or "Texto"


def candidatos_texto(contenido):
    """Genera (inicio, fin, texto_es) de los nodos de texto traducibles."""
    mascara = enmascarar(contenido)
    dentro = bloques_codigo(mascara)
    for m in re.finditer(r">([^<>]+)(?=<)", mascara):
        ini, fin = m.start(1), m.end(1)
        if any(a <= ini < b for a, b in dentro):
            continue
        crudo = contenido[ini:fin]
        if crudo != mascara[ini:fin]:
            continue  # contiene comentarios o scripts enmascarados
        if any(c in crudo for c in "@{}"):
            continue
        decodificado = html.unescape(re.sub(r"\s+", " ", crudo)).strip()
        if not RE_LETRAS.search(decodificado):
            continue
        yield ini, fin, decodificado


def candidatos_atributo(contenido):
    mascara = enmascarar(contenido)
    dentro = bloques_codigo(mascara)
    for m in re.finditer(r"(\s)(" + ATRIBUTOS + r')="([^"@]*)"', mascara):
        ini, fin = m.start(3), m.end(3)
        if any(a <= ini < b for a, b in dentro):
            continue
        if contenido[ini:fin] != mascara[ini:fin]:
            continue
        valor = html.unescape(contenido[ini:fin]).strip()
        if RE_LETRAS.search(valor):
            yield ini, fin, valor


def candidatos_titulo(contenido):
    for m in re.finditer(r'(ViewData\["Title"\]\s*=\s*)"([^"@]*)"', contenido):
        valor = m.group(2).strip()
        if RE_LETRAS.search(valor):
            yield m.start(2) - 1, m.end(2) + 1, valor


def leer_resx(ruta):
    if not ruta.exists():
        return {}
    contenido = ruta.read_text(encoding="utf-8")
    pares = {}
    for m in re.finditer(r'<data name="([^"]+)" xml:space="preserve"><value>(.*?)</value></data>', contenido, flags=re.S):
        pares[html.unescape(m.group(1))] = html.unescape(m.group(2))
    return pares


CABECERA = """<?xml version="1.0" encoding="utf-8"?>
<root>
  <xsd:schema id="root" xmlns="" xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:msdata="urn:schemas-microsoft-com:xml-msdata">
    <xsd:element name="root" msdata:IsDataSet="true">
      <xsd:complexType>
        <xsd:choice maxOccurs="unbounded">
          <xsd:element name="data">
            <xsd:complexType>
              <xsd:sequence>
                <xsd:element name="value" type="xsd:string" minOccurs="0" msdata:Ordinal="1" />
                <xsd:element name="comment" type="xsd:string" minOccurs="0" msdata:Ordinal="2" />
              </xsd:sequence>
              <xsd:attribute name="name" type="xsd:string" use="required" />
            </xsd:complexType>
          </xsd:element>
        </xsd:choice>
      </xsd:complexType>
    </xsd:element>
  </xsd:schema>
  <resheader name="resmimetype"><value>text/microsoft-resx</value></resheader>
  <resheader name="version"><value>2.0</value></resheader>
  <resheader name="reader"><value>System.Resources.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>
  <resheader name="writer"><value>System.Resources.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>
"""


def escribir_resx(ruta, pares):
    lineas = [CABECERA]
    for clave in sorted(pares, key=lambda k: k.lower()):
        lineas.append('  <data name="%s" xml:space="preserve"><value>%s</value></data>\n' % (escape(clave, {'"': "&quot;"}), escape(pares[clave])))
    lineas.append("</root>\n")
    ruta.write_text("".join(lineas), encoding="utf-8")


def vistas(carpeta):
    for ruta in sorted(Path(carpeta).rglob("*.cshtml")):
        if ruta.name.startswith("_ViewImports") or ruta.name.startswith("_ViewStart"):
            continue
        yield ruta


def nombre_area(ruta, carpeta):
    rel = ruta.relative_to(carpeta)
    partes = [p for p in rel.with_suffix("").parts]
    return "_".join(re.sub(r"[^A-Za-z0-9]", "", p) for p in partes if p)


def recopilar(carpeta):
    """Devuelve lista de (ruta, contenido, [(ini, fin, texto, tipo)]) ordenada por posicion."""
    resultado = []
    for ruta in vistas(carpeta):
        contenido = ruta.read_text(encoding="utf-8")
        hallados = []
        for ini, fin, texto in candidatos_texto(contenido):
            hallados.append((ini, fin, texto, "texto"))
        for ini, fin, texto in candidatos_atributo(contenido):
            hallados.append((ini, fin, texto, "atributo"))
        for ini, fin, texto in candidatos_titulo(contenido):
            hallados.append((ini, fin, texto, "titulo"))
        hallados.sort()
        resultado.append((ruta, contenido, hallados))
    return resultado


def asignar_claves(recopilado, carpeta, existentes_es):
    claves = {}
    inverso = {v: k for k, v in existentes_es.items()}
    usadas = set(existentes_es)
    for ruta, _, hallados in recopilado:
        area = nombre_area(ruta, Path(carpeta))
        for _, _, texto, _ in hallados:
            if texto in claves:
                continue
            if texto in inverso:
                claves[texto] = inverso[texto]
                continue
            base = "%s_%s" % (area, eslug(texto))
            clave, n = base, 2
            while clave in usadas:
                clave = "%s%d" % (base, n)
                n += 1
            usadas.add(clave)
            claves[texto] = clave
    return claves


def extraer(carpeta, salida):
    recopilado = recopilar(carpeta)
    claves = asignar_claves(recopilado, carpeta, {})
    datos = [{"es": t, "clave": c} for t, c in claves.items()]
    Path(salida).write_text(json.dumps(datos, ensure_ascii=False, indent=1), encoding="utf-8")
    print("Textos unicos:", len(datos), "en", len(recopilado), "vistas")


def anexar_pares(ruta, pares):
    """Anade pares al final de un .resx existente sin reformatearlo."""
    if not pares:
        return
    contenido = ruta.read_text(encoding="utf-8")
    lineas = "".join('  <data name="%s" xml:space="preserve"><value>%s</value></data>\n' % (escape(k, {'"': "&quot;"}), escape(v)) for k, v in pares.items())
    ruta.write_text(contenido.replace("</root>", "  <!-- ==================== i18n-web: textos de vistas ==================== -->\n" + lineas + "</root>"), encoding="utf-8")


def aplicar(carpeta, traducciones_json, carpeta_recursos, nombre_recurso="RecursoWeb"):
    traducciones = json.loads(Path(traducciones_json).read_text(encoding="utf-8"))
    recursos = Path(carpeta_recursos)
    ruta_es, ruta_en = recursos / (nombre_recurso + ".es.resx"), recursos / (nombre_recurso + ".en.resx")
    es, en = leer_resx(ruta_es), leer_resx(ruta_en)
    originales_es, originales_en = dict(es), dict(en)
    recopilado = recopilar(carpeta)
    claves = asignar_claves(recopilado, carpeta, es)
    sin_traducir = []
    for texto, clave in claves.items():
        es.setdefault(clave, texto)
        if clave in traducciones or texto in traducciones:
            en.setdefault(clave, traducciones.get(clave, traducciones.get(texto)))
        else:
            en.setdefault(clave, texto)
            sin_traducir.append(texto)

    total = 0
    for ruta, contenido, hallados in recopilado:
        if not hallados:
            continue
        for ini, fin, texto, tipo in reversed(hallados):
            clave = claves[texto]
            if tipo == "texto":
                original = contenido[ini:fin]
                izq = original[: len(original) - len(original.lstrip())]
                der = original[len(original.rstrip()):]
                nuevo = '%s@L["%s"]%s' % (izq, clave, der)
            elif tipo == "atributo":
                nuevo = '@L["%s"]' % clave
            else:
                nuevo = 'L["%s"].Value' % clave
            contenido = contenido[:ini] + nuevo + contenido[fin:]
            total += 1
        ruta.write_text(contenido, encoding="utf-8")
    if nombre_recurso == "RecursoWeb":
        escribir_resx(ruta_es, es)
        escribir_resx(ruta_en, en)
    else:
        anexar_pares(ruta_es, {k: v for k, v in es.items() if k not in originales_es})
        anexar_pares(ruta_en, {k: v for k, v in en.items() if k not in originales_en})
    print("Sustituciones:", total, "| claves es:", len(es), "| claves en:", len(en))
    print("Sin traduccion (iguales en ingles):", len(sin_traducir))
    for t in sin_traducir:
        print("  -", t)


def anadir(carpeta_recursos, json_ruta):
    """Anade claves manuales: {"clave": {"es": "...", "en": "..."}}. Si falta "es", la clave es el propio texto
    en espanol (textos de atributos de validacion y de controladores, donde la clave ES el texto)."""
    datos = json.loads(Path(json_ruta).read_text(encoding="utf-8"))
    recursos = Path(carpeta_recursos)
    ruta_es, ruta_en = recursos / "RecursoWeb.es.resx", recursos / "RecursoWeb.en.resx"
    es, en = leer_resx(ruta_es), leer_resx(ruta_en)
    for clave, valor in datos.items():
        es[clave] = valor.get("es", clave)
        en[clave] = valor["en"]
    escribir_resx(ruta_es, es)
    escribir_resx(ruta_en, en)
    print("Claves manuales anadidas/actualizadas:", len(datos), "| total es:", len(es), "| en:", len(en))


def anexar(ruta_base, json_ruta):
    """Anade claves al final de un par de .resx existente SIN reformatearlos (el del Servicio lleva comentarios).
    ruta_base: ruta sin sufijo, por ejemplo src/RadioAficionado.Servicio/Resources/RecursoCompartido."""
    datos = json.loads(Path(json_ruta).read_text(encoding="utf-8"))
    for idioma in ("es", "en"):
        ruta = Path("%s.%s.resx" % (ruta_base, idioma))
        contenido = ruta.read_text(encoding="utf-8")
        existentes = set(html.unescape(m) for m in re.findall(r'<data name="([^"]+)"', contenido))
        lineas = []
        for clave, valor in datos.items():
            if clave in existentes:
                continue
            texto = valor["es"] if idioma == "es" else valor["en"]
            lineas.append('  <data name="%s" xml:space="preserve"><value>%s</value></data>\n' % (escape(clave, {'"': "&quot;"}), escape(texto)))
        if lineas:
            nuevo = contenido.replace("</root>", "  <!-- ==================== i18n-web: textos de scripts (js.*) ==================== -->\n" + "".join(lineas) + "</root>")
            ruta.write_text(nuevo, encoding="utf-8")
        print(ruta.name, "anadidas:", len(lineas))


if __name__ == "__main__":
    if len(sys.argv) >= 4 and sys.argv[1] == "extraer":
        extraer(sys.argv[2], sys.argv[3])
    elif len(sys.argv) >= 5 and sys.argv[1] == "aplicar":
        aplicar(sys.argv[2], sys.argv[3], sys.argv[4], *(sys.argv[5:6]))
    elif len(sys.argv) >= 4 and sys.argv[1] == "anexar":
        anexar(sys.argv[2], sys.argv[3])
    elif len(sys.argv) >= 4 and sys.argv[1] == "anadir":
        anadir(sys.argv[2], sys.argv[3])
    else:
        print(__doc__)
        sys.exit(2)
