#!/usr/bin/env python3
"""Mete un doblaje en el juego, o devuelve las voces originales.

Uso:
    python aplicar.py                              pregunta la carpeta del doblaje
    python aplicar.py <carpeta> [<carpeta> ...]    si una voz está en varias, gana la última
    python aplicar.py --restaurar                  devuelve las voces en inglés

Opciones:  --juego <carpeta del juego>   --solo CREWH,COMP

Una carpeta de doblaje contiene <PERSONAJE>/<mediaID>.wav (lo que graba estudio.py) o .flac.
A cada audio se le recortan los silencios, se le iguala el volumen al de la voz original y se convierte al
formato del juego. Siempre se parte de los bancos originales, que se guardan la primera vez en
<juego>/Traduccion_ES/voces: lo que no esté en las carpetas elegidas suena en inglés.
"""
import argparse, hashlib, os, re, shutil, struct, sys, wave
import numpy as np
import comun
import bancos_wwise as bw

SR = 48000
# SHA-256 de los bancos originales de la versión de Steam probada
ORIGINALES = {"VO.bnk": "a776fc5c16b725e7fe64307e1805732518ed61e3e8f8092aeaa21d5df6b59074",
              "Quasar_VO.bnk": "b9eb927375681fea665b953058d01f3b70525a3456dca842b3ba819678095449"}


class Aviso(Exception):
    """Error que se explica al usuario sin volcado técnico."""


# ------------------------------------------------------------------ audio
def por_dos(a):
    """24 -> 48 kHz con un filtro de media banda (el mismo que usa el instalador)."""
    k = np.arange(24) + 0.5
    h = np.sinc(k) * (0.5 + 0.5 * np.cos(np.pi * k / 24))
    h = np.concatenate([h[::-1], h]) / (2 * h.sum())
    out = np.empty(len(a) * 2, np.float32)
    out[::2] = a
    out[1::2] = np.convolve(a, h)[24:24 + len(a)]
    return out


def leer_wav(ruta):
    if ruta.lower().endswith(".flac"):
        import soundfile as sf
        try:
            a, sr = sf.read(ruta, dtype="float32", always_2d=True)
        except RuntimeError:
            raise ValueError("archivo dañado")
        return a_48k(a.mean(1), sr)
    with wave.open(ruta, "rb") as w:
        sr, ch, sw = w.getframerate(), w.getnchannels(), w.getsampwidth()
        raw = w.readframes(w.getnframes())
    raw = raw[:len(raw) - len(raw) % (sw * ch)]
    if sw == 2:
        a = np.frombuffer(raw, "<i2").astype(np.float32) / 32768.0
    elif sw == 3:
        b = np.frombuffer(raw, np.uint8).reshape(-1, 3)
        x = np.zeros((len(b), 4), np.uint8)
        x[:, 1:] = b
        a = x.reshape(-1).view("<i4").astype(np.float32) / 2147483648.0
    elif sw == 4:
        a = np.frombuffer(raw, "<i4").astype(np.float32) / 2147483648.0
    else:
        raise ValueError("formato de %d bits no admitido" % (sw * 8))
    if ch > 1:
        a = a.reshape(-1, ch).mean(1)
    return a_48k(a, sr)


def a_48k(a, sr):
    if sr * 2 == SR and len(a):
        a = por_dos(a)
    elif sr != SR and len(a):
        a = np.interp(np.linspace(0, len(a) - 1, int(len(a) * SR / sr)), np.arange(len(a)), a).astype(np.float32)
    if len(a) < SR // 20:
        raise ValueError("está vacío")
    if np.abs(a).max() < 0.01:
        raise ValueError("está en silencio")
    return a


def pcm_de_wem(wem):
    i, data = 12, b""
    while i + 8 <= len(wem):
        t, l = wem[i:i + 4], struct.unpack("<I", wem[i + 4:i + 8])[0]
        if t == b"data":
            data = wem[i + 8:i + 8 + l]
        i += 8 + l + (l & 1)
    return np.frombuffer(data, "<i2").astype(np.float32) / 32768.0


def sonoridad(a):
    """dB con la ponderación K de ITU-R BS.1770, contando solo los tramos de 50 ms con voz."""
    n = 1 << int(np.ceil(np.log2(len(a) + SR // 10)))
    z = np.exp(-1j * np.arange(n // 2 + 1) * 2 * np.pi / n)
    h = ((1.53512485958697 - 2.69169618940638 * z + 1.19839281085285 * z * z) / (1 - 1.69065929318241 * z + .73248077421585 * z * z)
         * (1 - 2 * z + z * z) / (1 - 1.99004745483398 * z + .99007225036621 * z * z))
    k = np.fft.irfft(np.fft.rfft(a, n) * h, n)[:len(a)]
    f = SR // 20
    m = len(k) // f
    e = (k[:m * f].reshape(m, f) ** 2).mean(1) if m else np.array([(k ** 2).mean()])
    return 10 * np.log10(e[e >= e.max() * .01].mean() + 1e-12)


TECHO = 0.95


def limitar(a):
    """Limita los picos con suavidad (ataque ~3 ms, recuperación ~80 ms), en bloques de 1 ms."""
    b = SR // 1000
    n = -(-len(a) // b)
    y = np.zeros(n * b, np.float32)
    y[:len(a)] = a
    g = np.minimum(1, TECHO / np.maximum(np.abs(y.reshape(n, b)).max(1), 1e-9)).tolist()
    if min(g) >= 1:
        return a
    rec, ata = 1 - np.exp(-1 / 80), 1 - np.exp(-1 / 3)
    for i in range(1, n):
        g[i] = min(g[i], g[i - 1] + (1 - g[i - 1]) * rec)
    for i in range(n - 2, -1, -1):
        g[i] = min(g[i], g[i + 1] + (1 - g[i + 1]) * ata)
    g = np.array(g)
    e = np.minimum(np.r_[g[0], g], np.r_[g, g[-1]])
    return (y * (e[:-1, None] + (e[1:] - e[:-1])[:, None] * np.arange(b) / b).reshape(-1))[:len(a)]


def igualar(voz, objetivo):
    """Lleva la voz a la sonoridad pedida. Las originales están muy comprimidas: sin limitador, quedaría más baja."""
    maximo = 20 * np.log10(TECHO / np.abs(voz).max()) + 12
    g = objetivo - sonoridad(voz)
    for i in range(4):
        g = min(g, maximo)
        y = limitar(voz * 10 ** (g / 20))
        d = objetivo - sonoridad(y)
        if abs(d) < 0.3 or g >= maximo:
            break
        g += d
    return y


def leer_volumen(carpetas):
    """volumen.txt (opcional) en la carpeta del doblaje: «PERSONAJE = decibelios» respecto a la voz original."""
    out = {}
    for c in carpetas:
        p = os.path.join(c, "volumen.txt")
        if os.path.exists(p):
            with open(p, encoding="utf-8-sig") as f:
                for m in re.finditer(r"^[ \t]*(\w+)[ \t]*=[ \t]*([+-]?\d+(?:[.,]\d+)?)", f.read(), re.M):
                    out[m.group(1).upper()] = max(-12.0, min(12.0, float(m.group(2).replace(",", "."))))
    return out


def recortar(a, margen=0.06):
    """Quita el silencio del principio y del final, con un pequeño margen y fundidos de 10 ms."""
    fr = int(0.01 * SR)
    n = len(a) // fr
    if n < 3:
        return a
    e = np.sqrt((a[:n * fr].reshape(n, fr) ** 2).mean(1))
    act = np.where(e > max(np.percentile(e, 10) * 3, e.max() * 0.03))[0]
    if len(act) == 0:
        return a
    b = a[max(0, act[0] * fr - int(margen * SR)):min(len(a), (act[-1] + 1) * fr + int(margen * SR))].copy()
    f = min(int(0.01 * SR), len(b) // 4)
    if f > 0:
        b[:f] *= np.linspace(0, 1, f)
        b[-f:] *= np.linspace(1, 0, f)
    return b


def wav_bytes(a):
    pcm = (np.clip(a, -1, 1) * 32767).astype("<i2").tobytes()
    cab = b"RIFF" + struct.pack("<I", 36 + len(pcm)) + b"WAVE"
    cab += b"fmt " + struct.pack("<IHHIIHH", 16, 1, 1, SR, SR * 2, 2, 16)
    return cab + b"data" + struct.pack("<I", len(pcm)) + pcm


# ------------------------------------------------------------------ archivos
def sha(ruta):
    h = hashlib.sha256()
    with open(ruta, "rb") as f:
        for b in iter(lambda: f.read(1 << 20), b""):
            h.update(b)
    return h.hexdigest()


def tomas_de(carpeta, solo=()):
    """{mediaID: (personaje, ruta)} de todos los <número>.wav o .flac que haya dentro."""
    out = {}
    for d, subs, archivos in os.walk(carpeta):
        subs.sort()
        cod = os.path.basename(os.path.normpath(d)).upper()
        for f in archivos:
            m = re.fullmatch(r"(\d+)\.(?:wav|flac)", f, re.I)
            if not m or (solo and cod not in solo):
                continue
            mid, ruta = int(m.group(1)), os.path.join(d, f)
            if mid in out:
                raise Aviso("Dentro de esa carpeta hay más de un doblaje: la voz %d está repetida en\n  %s\n  %s\n"
                            "Elige una carpeta más concreta." % (mid, out[mid][1], ruta))
            out[mid] = (cod, ruta)
    return out


def copiar_seguro(origen, destino, esperado):
    """Copia a un .tmp, comprueba el hash y renombra: el destino nunca queda a medias."""
    tmp = destino + ".tmp"
    shutil.copyfile(origen, tmp)
    if sha(tmp) != esperado:
        os.remove(tmp)
        raise Aviso("La copia de %s ha salido mal (¿disco lleno?). No se ha tocado nada." % os.path.basename(origen))
    os.replace(tmp, destino)


def copia(juego, banco):
    return os.path.join(comun.dir_copia(juego), banco.replace(".bnk", ".original.bnk"))


def respaldar(juego):
    os.makedirs(comun.dir_copia(juego), exist_ok=True)
    for b in comun.BANCOS:
        o, actual = copia(juego, b), os.path.join(comun.dir_bancos(juego), b)
        if os.path.exists(o):
            continue
        print("Guardando el %s original..." % b, flush=True)
        h = sha(actual)
        if h != ORIGINALES[b]:
            raise Aviso("%s no es el original de la versión de Steam probada: o ya está doblado, o Steam ha actualizado "
                        "el juego.\nEn Steam: Propiedades > Archivos instalados > Verificar integridad, y vuelve a intentarlo.\n"
                        "Si sigue saliendo este aviso, tu versión del juego es distinta. No se ha tocado nada." % b)
        copiar_seguro(actual, o, h)


def restaurar(juego):
    n = 0
    for b in comun.BANCOS:
        o = copia(juego, b)
        if os.path.exists(o):
            copiar_seguro(o, os.path.join(comun.dir_bancos(juego), b), sha(o))
            print("Restaurado", b, flush=True)
            n += 1
    print("Listo: el juego vuelve a tener las voces en inglés." if n else "No hay ningún doblaje que quitar.")


def aplicar(juego, tomas):
    # El volumen.txt está en la carpeta que contiene a los personajes
    porcod = leer_volumen(sorted({os.path.dirname(os.path.dirname(r)) for _, r in tomas.values()}))
    volumen = {mid: porcod[cod] for mid, (cod, _) in tomas.items() if cod in porcod}
    respaldar(juego)
    usadas, fallos = 0, []
    for b in comun.BANCOS:
        orig, destino = copia(juego, b), os.path.join(comun.dir_bancos(juego), b)
        print("Preparando %s..." % b, flush=True)
        plantillas, total = bw.plantillas(orig, set(tomas))
        nuevos = {}
        for mid, plantilla in plantillas.items():
            cod, ruta = tomas[mid]
            try:
                voz = recortar(leer_wav(ruta))
            except (ValueError, EOFError, wave.Error) as e:
                fallos.append("%s\\%s: %s" % (cod, os.path.basename(ruta), str(e) or "archivo dañado"))
                continue
            voz = igualar(voz, sonoridad(pcm_de_wem(plantilla)))
            nuevos[mid] = bw.wav_a_wem(wav_bytes(voz), plantilla)
        if not nuevos:
            copiar_seguro(orig, destino, sha(orig))
            continue
        tmp, n = bw.reconstruir_flujo(orig, destino, nuevos, volumen)
        if not bw.comprobar_flujo(tmp, nuevos, total):
            os.remove(tmp)
            raise Aviso("El %s nuevo no pasó la comprobación: no se ha cambiado el del juego." % b)
        os.replace(tmp, destino)                 # el banco del juego solo cambia si el nuevo está bien
        usadas += n
        print("  %d voces cambiadas, comprobado" % n, flush=True)
    if fallos:
        print("\n%d audios no se han podido usar (esas frases suenan en inglés):" % len(fallos))
        print("\n".join("  " + f for f in fallos[:20]))
        if len(fallos) > 20:
            print("  ... y %d más" % (len(fallos) - 20))
    otras = len(tomas) - usadas - len(fallos)
    if otras:
        print("\n%d archivos no corresponden a ninguna voz del juego y se han ignorado." % otras)
    print("\nListo: %d voces dobladas en el juego." % usadas)


# ------------------------------------------------------------------ programa
def resumen(tomas):
    n = {}
    for cod, _ in tomas.values():
        n[cod] = n.get(cod, 0) + 1
    return ", ".join("%s (%d)" % x for x in sorted(n.items()))


def elegir(padre, solo):
    """Pregunta una o varias carpetas. Devuelve las tomas, o None si se cancela."""
    from tkinter import messagebox
    tomas, titulo = {}, "Elige la carpeta del doblaje"
    while True:
        d = comun.pedir_carpeta(padre, titulo, "doblaje")
        if not d and not tomas:
            return None
        if d:
            try:
                t = tomas_de(d, solo)
            except Aviso as e:
                messagebox.showerror("Doblaje", str(e), parent=padre)
                continue
            if not t:
                messagebox.showerror("Doblaje", "En esa carpeta no hay voces.\nTiene que contener carpetas de personajes "
                                     "(CREWH, COMP...) con archivos como 2067347509.wav.\nSi es un .zip, descomprímelo antes.", parent=padre)
                continue
            tomas.update(t)
        r = messagebox.askyesnocancel("Doblaje", "Se van a doblar %d voces:\n%s\n\nEl resto sonará en inglés, aunque ahora "
                                      "tengas otro doblaje puesto.\n\n¿Quieres añadir otra carpeta encima?\n"
                                      "Sí = elegir otra (sus voces mandan)\nNo = meterlas ya en el juego"
                                      % (len(tomas), resumen(tomas)), parent=padre)
        if r is None:
            return None
        if not r:
            return tomas
        titulo = "Elige la carpeta que va encima"


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("carpetas", nargs="*")
    ap.add_argument("--juego")
    ap.add_argument("--solo", default="", help="personajes separados por comas")
    ap.add_argument("--restaurar", action="store_true")
    a = ap.parse_args()
    if a.juego and not comun.es_juego(a.juego):
        raise Aviso("No parece la carpeta del juego: " + a.juego)
    juego = a.juego or comun.buscar_juego()
    padre = None
    if not juego or not (a.carpetas or a.restaurar):
        padre = comun.ventana()
        juego = juego or comun.pedir_juego(padre)
        if not juego:
            return print("Cancelado.")
    print("Juego:", juego, flush=True)
    if a.restaurar:
        return restaurar(juego)
    solo = {s.strip().upper() for s in a.solo.split(",") if s.strip()}
    if a.carpetas:
        tomas = {}
        for c in a.carpetas:
            if not os.path.isdir(c):
                raise Aviso("No existe la carpeta " + c)
            tomas.update(tomas_de(c, solo))
        if not tomas:
            raise Aviso("No hay voces (<PERSONAJE>\\<número>.wav o .flac) en las carpetas indicadas.")
        print("Voces: %s" % resumen(tomas), flush=True)
    else:
        tomas = elegir(padre, solo)
        if tomas is None:
            return print("Cancelado. No se ha tocado nada.")
    if padre:
        padre.destroy()
    aplicar(juego, tomas)


if __name__ == "__main__":
    try:
        main()
    except Aviso as e:
        sys.exit("\n" + str(e))
    except PermissionError as e:
        sys.exit("\nWindows no deja escribir en %s.\n¿Está el juego abierto? Ciérralo y vuelve a intentarlo." % (e.filename2 or e.filename))
    except OSError as e:
        sys.exit("\nError de disco: %s\nHacen falta unos 3 GB libres en la unidad del juego." % e)
