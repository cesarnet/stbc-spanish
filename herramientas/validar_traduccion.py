#!/usr/bin/env python3
"""Comprueba datos/es.tsv contra el english.txt de tu juego antes de publicar una versión.

Uso: python herramientas/validar_traduccion.py "<carpeta del juego>/stbc_Data/StreamingAssets/Localization/english.txt"

Usa preferiblemente el english.txt ORIGINAL (o Traduccion_ES/english_original.txt si ya instalaste).
Revisa que cada línea conserve los marcadores {0}, {1}..., los saltos \\n y las etiquetas <...>,
que no haya tabuladores dentro del texto y qué IDs faltan o sobran.
"""
import re, sys, os

def cargar_es(ruta):
    es = {}
    for n, l in enumerate(open(ruta, encoding="utf-8").read().splitlines(), 1):
        if not l:
            continue
        if l.count("\t") != 1:
            print(f"es.tsv línea {n}: debe tener exactamente un tabulador: {l[:80]!r}")
            continue
        i, t = l.split("\t")
        es[i] = t
    return es

def main():
    if len(sys.argv) != 2:
        print(__doc__); sys.exit(2)
    base = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    es = cargar_es(os.path.join(base, "datos", "es.tsv"))
    en = {}
    for l in open(sys.argv[1], encoding="utf-8-sig").read().splitlines():
        p = l.split("\t", 2)
        if len(p) == 3:
            en[p[0]] = p[2]
    problemas = 0
    for i, t in es.items():
        if i not in en:
            print(f"ID {i}: no existe en tu english.txt"); problemas += 1; continue
        s = en[i]
        for pat in (r"\{\d+\}", r"\\n"):
            if sorted(re.findall(pat, s)) != sorted(re.findall(pat, t)):
                print(f"ID {i}: {pat} no coincide\n  EN: {s[:100]}\n  ES: {t[:100]}"); problemas += 1
        if len(re.findall(r"<[^>]+>", s)) != len(re.findall(r"<[^>]+>", t)):
            print(f"ID {i}: etiquetas <...> no coinciden"); problemas += 1
    faltan = [i for i in en if i not in es]
    if faltan:
        print(f"{len(faltan)} IDs del juego sin traducción (se quedan en inglés): {faltan[:15]}")
    print(f"{len(es)} traducciones revisadas, {problemas} problemas.")
    sys.exit(1 if problemas else 0)

if __name__ == "__main__":
    main()
