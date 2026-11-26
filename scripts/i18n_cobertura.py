#!/usr/bin/env python3
"""Informe de cobertura de traduccion por idioma (PRP i18n-web).

Uso:  python scripts/i18n_cobertura.py [--falta]

Para cada conjunto de recursos (Web y Servicio) y cada idioma registrado muestra el porcentaje de claves del
espanol (idioma de referencia) que tienen texto, y con --falta lista las claves que faltan. El espanol cuenta
como 100 %. Los idiomas con menos del 100 % caen al espanol en pantalla (nunca se ve una clave).
"""
import html
import re
import sys
from pathlib import Path

RAIZ = Path(__file__).resolve().parent.parent
CONJUNTOS = {
    "Web": RAIZ / "src" / "RadioAficionado.Web" / "Resources" / "RecursoWeb",
    "Servicio": RAIZ / "src" / "RadioAficionado.Servicio" / "Resources" / "RecursoCompartido",
}
IDIOMAS = ["es", "en", "pt", "ca", "gl", "eu"]
PATRON = re.compile(r'<data name="([^"]+)" xml:space="preserve"><value>(.*?)</value></data>', re.S)


def leer(ruta):
    if not ruta.exists():
        return None
    return {html.unescape(k): html.unescape(v) for k, v in PATRON.findall(ruta.read_text(encoding="utf-8"))}


def main():
    listar = "--falta" in sys.argv
    for nombre, base in CONJUNTOS.items():
        es = leer(Path(str(base) + ".es.resx")) or {}
        print("== %s: %d claves en espanol (referencia)" % (nombre, len(es)))
        for idioma in IDIOMAS:
            datos = leer(Path("%s.%s.resx" % (base, idioma)))
            if datos is None:
                print("  %-3s  SIN FICHERO" % idioma)
                continue
            traducidas = [k for k in es if datos.get(k, "").strip()]
            porcentaje = 100.0 * len(traducidas) / len(es) if es else 100.0
            print("  %-3s  %6.1f %%  (%d de %d)" % (idioma, porcentaje, len(traducidas), len(es)))
            if listar and idioma != "es":
                for k in es:
                    if k not in traducidas:
                        print("        falta: %s" % k)


if __name__ == "__main__":
    main()
