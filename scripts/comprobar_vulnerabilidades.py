#!/usr/bin/env python3
"""Puerta de vulnerabilidades de dependencias (PRP saneamiento-tecnico, Fase 1).

Ejecuta ``dotnet list package --vulnerable --include-transitive --format json`` sobre la solucion (o lee un JSON ya generado con
``--json``) y FALLA (codigo 1) ante cualquier paquete de severidad ALTA o CRITICA que no tenga una excepcion VIGENTE en
``docs/seguridad/excepciones-vulnerabilidades.json``. Una excepcion vencida vuelve a hacer fallar la integracion. El mensaje nombra el
paquete, la version y el aviso.

Formato de las excepciones (lista JSON)::

    [{"paquete": "Nombre.Del.Paquete", "aviso": "https://github.com/advisories/GHSA-xxxx", "motivo": "por que no afecta",
      "revision": "2027-03-01"}]

Uso: ``python scripts/comprobar_vulnerabilidades.py [--solucion RadioAficionado.slnx] [--json salida.json] [--hoy AAAA-MM-DD]``
"""
from __future__ import annotations

import argparse
import datetime
import json
import subprocess
import sys
from pathlib import Path

SEVERIDADES_BLOQUEANTES = {"high", "critical"}
RAIZ = Path(__file__).resolve().parent.parent
EXCEPCIONES = RAIZ / "docs" / "seguridad" / "excepciones-vulnerabilidades.json"


def cargar_excepciones(ruta: Path) -> list[dict]:
    if not ruta.exists():
        return []
    datos = json.loads(ruta.read_text(encoding="utf-8"))
    if not isinstance(datos, list):
        raise SystemExit(f"{ruta}: debe ser una lista de excepciones")
    for e in datos:
        faltan = [c for c in ("paquete", "aviso", "motivo", "revision") if not str(e.get(c, "")).strip()]
        if faltan:
            raise SystemExit(f"{ruta}: excepcion sin los campos {faltan}: {e}")
    return datos


def listar_vulnerables(solucion: str) -> dict:
    proceso = subprocess.run(
        ["dotnet", "list", solucion, "package", "--vulnerable", "--include-transitive", "--format", "json"],
        capture_output=True, text=True, cwd=RAIZ,
    )
    if proceso.returncode != 0:
        sys.stderr.write(proceso.stdout + proceso.stderr)
        raise SystemExit("dotnet list package fallo")
    return json.loads(proceso.stdout)


def hallazgos(datos: dict) -> list[tuple[str, str, str, str, str]]:
    """Devuelve (proyecto, paquete, version, severidad, aviso) de cada vulnerabilidad."""
    resultado = []
    for proyecto in datos.get("projects", []):
        for marco in proyecto.get("frameworks", []):
            for clave in ("topLevelPackages", "transitivePackages"):
                for paquete in marco.get(clave, []):
                    for v in paquete.get("vulnerabilities", []):
                        resultado.append((
                            Path(proyecto.get("path", "?")).stem,
                            paquete.get("id", "?"),
                            paquete.get("resolvedVersion", "?"),
                            str(v.get("severity", "")).lower(),
                            v.get("advisoryurl", ""),
                        ))
    return resultado


def evaluar(datos: dict, excepciones: list[dict], hoy: datetime.date) -> tuple[list[str], list[str]]:
    """Devuelve (errores, avisos). Un error por cada vulnerabilidad alta o critica sin excepcion vigente."""
    errores: list[str] = []
    avisos: list[str] = []
    vistos: set[tuple[str, str, str]] = set()
    for proyecto, paquete, version, severidad, aviso in hallazgos(datos):
        if severidad not in SEVERIDADES_BLOQUEANTES:
            continue
        clave = (paquete, version, aviso)
        if clave in vistos:
            continue
        vistos.add(clave)
        excepcion = next((e for e in excepciones if e["paquete"].lower() == paquete.lower() and e["aviso"] == aviso), None)
        if excepcion is None:
            errores.append(f"{paquete} {version} ({severidad}): {aviso} [proyecto {proyecto}] sin excepcion documentada")
            continue
        revision = datetime.date.fromisoformat(excepcion["revision"])
        if revision < hoy:
            errores.append(f"{paquete} {version} ({severidad}): la excepcion vencio el {revision} (revisar): {aviso}")
        else:
            avisos.append(f"{paquete} {version}: excepcion vigente hasta {revision}: {excepcion['motivo']} ({aviso})")
    return errores, avisos


def main() -> int:
    analizador = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    analizador.add_argument("--solucion", default="RadioAficionado.slnx")
    analizador.add_argument("--json", help="usar un JSON de dotnet list ya generado en lugar de ejecutarlo")
    analizador.add_argument("--excepciones", default=str(EXCEPCIONES))
    analizador.add_argument("--hoy", help="fecha de referencia AAAA-MM-DD (por defecto, hoy)")
    argumentos = analizador.parse_args()

    hoy = datetime.date.fromisoformat(argumentos.hoy) if argumentos.hoy else datetime.date.today()
    datos = json.loads(Path(argumentos.json).read_text(encoding="utf-8")) if argumentos.json else listar_vulnerables(argumentos.solucion)
    errores, avisos = evaluar(datos, cargar_excepciones(Path(argumentos.excepciones)), hoy)

    for aviso in avisos:
        print(f"AVISO  {aviso}")
    for error in errores:
        print(f"ERROR  {error}")
    if errores:
        print(f"\n{len(errores)} vulnerabilidad(es) alta(s) o critica(s) sin excepcion vigente.")
        return 1
    print("Sin vulnerabilidades altas o criticas sin excepcion vigente.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
