#!/usr/bin/env python3
"""Lee y reconstruye bancos de voces de Wwise (versión 120, Wwise 2016) de Star Trek: Bridge Crew,
sustituyendo audios PCM incrustados.

Un .bnk es una sucesión de secciones: BKHD (cabecera), DIDX (índice: mediaID, desplazamiento, tamaño),
DATA (los .wem uno tras otro, alineados a 16 bytes), HIRC (objetos; los de tipo 2 son sonidos y guardan
el tamaño de su audio) y a veces STID. Para cambiar un audio hay que reescribir DATA, actualizar DIDX
y el tamaño que guarda cada objeto de sonido que lo usa.

Uso como programa (prueba de identidad: sin cambios debe salir el mismo archivo):
    python bancos_wwise.py identidad <banco.bnk> <salida.bnk>
"""
import os, struct, sys, hashlib

ALINEACION = 16


def leer_secciones(ruta):
    secs = []
    with open(ruta, "rb") as f:
        while True:
            h = f.read(8)
            if len(h) < 8:
                break
            tag, sz = h[:4], struct.unpack("<I", h[4:])[0]
            secs.append((tag, f.read(sz)))
    return secs


def indice(secs):
    didx = dict(secs)[b"DIDX"]
    return [struct.unpack("<3I", didx[i:i + 12]) for i in range(0, len(didx), 12)]


def medios(ruta):
    """{mediaID: bytes del .wem}"""
    secs = leer_secciones(ruta)
    data = dict(secs)[b"DATA"]
    return {a: data[o:o + s] for a, o, s in indice(secs)}


def wav_a_wem(wav, plantilla):
    """Crea un .wem PCM con la cabecera (fmt, JUNK…) del original y el audio de un WAV PCM16 mono."""
    def trozos(b):
        i, out = 12, []
        while i + 8 <= len(b):
            t, l = b[i:i + 4], struct.unpack("<I", b[i + 4:i + 8])[0]
            out.append((t, b[i + 8:i + 8 + l]))
            i += 8 + l + (l & 1)
        return out
    w = dict(trozos(wav))
    fmt = w[b"fmt "]
    tipo, can, fr = struct.unpack("<HHI", fmt[:8])
    bits = struct.unpack("<H", fmt[14:16])[0]
    pt = dict(trozos(plantilla))
    _, can0, fr0 = struct.unpack("<HHI", pt[b"fmt "][:8])
    if (can, fr, bits) != (can0, fr0, 16):
        raise ValueError("el WAV debe ser PCM16, %d canal(es), %d Hz (es %d, %d Hz, %d bits)" % (can0, fr0, can, fr, bits))
    cuerpo = b""
    for t, c in trozos(plantilla):
        c = w[b"data"] if t == b"data" else c
        cuerpo += t + struct.pack("<I", len(c)) + c + (b"\0" if len(c) & 1 else b"")
    return b"RIFF" + struct.pack("<I", 4 + len(cuerpo)) + b"WAVE" + cuerpo


def reconstruir(entrada, salida, reemplazos):
    """reemplazos: {mediaID: bytes .wem}. Escribe el banco nuevo y devuelve cuántos audios cambió."""
    secs = leer_secciones(entrada)
    ents = indice(secs)
    data_vieja = dict(secs)[b"DATA"]
    nueva_data, nuevo_didx, tam = bytearray(), bytearray(), {}
    for a, o, s in ents:
        wem = reemplazos.get(a, data_vieja[o:o + s])
        if len(nueva_data) % ALINEACION:
            nueva_data += b"\0" * (ALINEACION - len(nueva_data) % ALINEACION)
        nuevo_didx += struct.pack("<3I", a, len(nueva_data), len(wem))
        nueva_data += wem
        tam[a] = len(wem)
    # La DATA original termina justo en el último audio (sin relleno final): se respeta
    hirc = bytearray(dict(secs)[b"HIRC"])
    i = 4
    while i < len(hirc):
        t, l = hirc[i], struct.unpack("<I", hirc[i + 1:i + 5])[0]
        if t == 2:   # Sound: id(4) plugin(4) stream(1) sourceID(4) tamaño(4)
            src = struct.unpack("<I", hirc[i + 14:i + 18])[0]
            if src in tam:
                hirc[i + 18:i + 22] = struct.pack("<I", tam[src])
        i += 5 + l
    with open(salida, "wb") as f:
        for tag, cuerpo in secs:
            cuerpo = {b"DIDX": bytes(nuevo_didx), b"DATA": bytes(nueva_data), b"HIRC": bytes(hirc)}.get(tag, cuerpo)
            f.write(tag + struct.pack("<I", len(cuerpo)) + cuerpo)
    return sum(1 for a in reemplazos if a in tam)


def sha(ruta):
    h = hashlib.sha256()
    with open(ruta, "rb") as f:
        for b in iter(lambda: f.read(1 << 20), b""):
            h.update(b)
    return h.hexdigest()


# ---------------------------------------------------------------- versión en flujo (poca memoria)
def secciones_en_disco(ruta):
    """[(tag, offset_del_cuerpo, tamaño)] sin leer los cuerpos."""
    out = []
    with open(ruta, "rb") as f:
        while True:
            h = f.read(8)
            if len(h) < 8:
                break
            tag, sz = h[:4], struct.unpack("<I", h[4:])[0]
            out.append((tag, f.tell(), sz))
            f.seek(sz, 1)
    return out


def leer_seccion(ruta, secs, tag):
    for t, o, sz in secs:
        if t == tag:
            with open(ruta, "rb") as f:
                f.seek(o)
                return f.read(sz)
    return None


def ajustar_volumen(hirc, volumen):
    """Suma decibelios al volumen que el juego da a cada sonido (propiedad 0). volumen: {mediaID: dB}."""
    if not volumen:
        return hirc
    out, i = bytearray(hirc[:4]), 4
    while i < len(hirc):
        l = struct.unpack("<I", hirc[i + 1:i + 5])[0]
        ob = bytearray(hirc[i:i + 5 + l])
        i += 5 + l
        db = volumen.get(struct.unpack("<I", ob[14:18])[0]) if ob[0] == 2 else None
        if db is not None:
            # Tras los datos del audio (23 bytes): efectos, bus (4), padre (4), 1 byte y la lista de propiedades
            p = 25 + (1 + 7 * ob[24] if ob[24] else 0) + 1 + 9
            n = ob[p]
            ids = bytes(ob[p + 1:p + 1 + n])
            if 0 in ids:
                q = p + 1 + n + 4 * ids.index(0)
                ob[q:q + 4] = struct.pack("<f", struct.unpack("<f", ob[q:q + 4])[0] + db)
            else:
                ob = ob[:p] + bytes([n + 1, 0]) + ids + struct.pack("<f", db) + ob[p + 1 + n:]
                ob[1:5] = struct.pack("<I", l + 5)
        out += ob
    return out


def reconstruir_flujo(entrada, salida, reemplazos, volumen=None):
    """Igual que reconstruir(), pero copiando los audios uno a uno desde el disco.
    Escribe en salida + '.tmp' y lo renombra al final: si se interrumpe, 'salida' no se toca."""
    secs = secciones_en_disco(entrada)
    didx = leer_seccion(entrada, secs, b"DIDX")
    ents = [struct.unpack("<3I", didx[i:i + 12]) for i in range(0, len(didx), 12)]
    base_data = next(o for t, o, sz in secs if t == b"DATA")
    # nuevo índice y tamaños
    nuevo_didx, tam, pos = bytearray(), {}, 0
    for a, o, s in ents:
        n = len(reemplazos[a]) if a in reemplazos else s
        if pos % ALINEACION:
            pos += ALINEACION - pos % ALINEACION
        nuevo_didx += struct.pack("<3I", a, pos, n)
        tam[a] = n
        pos += n
    tam_data = pos
    hirc = ajustar_volumen(bytearray(leer_seccion(entrada, secs, b"HIRC")), volumen)
    i = 4
    while i < len(hirc):
        t, l = hirc[i], struct.unpack("<I", hirc[i + 1:i + 5])[0]
        if t == 2:
            src = struct.unpack("<I", hirc[i + 14:i + 18])[0]
            if src in tam:
                hirc[i + 18:i + 22] = struct.pack("<I", tam[src])
        i += 5 + l
    tmp = salida + ".tmp"
    with open(entrada, "rb") as fi, open(tmp, "wb") as fo:
        for tag, o, sz in secs:
            if tag == b"DIDX":
                fo.write(tag + struct.pack("<I", len(nuevo_didx)) + nuevo_didx)
            elif tag == b"HIRC":
                fo.write(tag + struct.pack("<I", len(hirc)) + hirc)
            elif tag == b"DATA":
                fo.write(tag + struct.pack("<I", tam_data))
                escrito = 0
                for a, oo, s in ents:
                    if escrito % ALINEACION:
                        relleno = ALINEACION - escrito % ALINEACION
                        fo.write(b"\0" * relleno)
                        escrito += relleno
                    if a in reemplazos:
                        w = reemplazos[a]
                    else:
                        fi.seek(base_data + oo)
                        w = fi.read(s)
                    fo.write(w)
                    escrito += len(w)
            else:
                fi.seek(o)
                fo.write(tag + struct.pack("<I", sz) + fi.read(sz))
    return tmp, sum(1 for a in reemplazos if a in tam)


def comprobar_flujo(ruta, reemplazos, total):
    """Relee el banco: nº de audios, audios nuevos intactos y tamaños de HIRC coherentes con DIDX."""
    secs = secciones_en_disco(ruta)
    didx = leer_seccion(ruta, secs, b"DIDX")
    ents = [struct.unpack("<3I", didx[i:i + 12]) for i in range(0, len(didx), 12)]
    if len(ents) != total:
        return False
    base = next(o for t, o, sz in secs if t == b"DATA")
    idx = {a: (o, s) for a, o, s in ents}
    with open(ruta, "rb") as f:
        for m, w in reemplazos.items():
            o, s = idx[m]
            f.seek(base + o)
            if f.read(s) != w:
                return False
    hirc, i = leer_seccion(ruta, secs, b"HIRC"), 4
    while i < len(hirc):
        t, l = hirc[i], struct.unpack("<I", hirc[i + 1:i + 5])[0]
        if t == 2:
            src, tm = struct.unpack("<II", hirc[i + 14:i + 22])
            if src in idx and idx[src][1] != tm:
                return False
        i += 5 + l
    return True


def plantillas(ruta, mids):
    """Lee solo los .wem pedidos: {mediaID: bytes}."""
    secs = secciones_en_disco(ruta)
    didx = leer_seccion(ruta, secs, b"DIDX")
    base = next(o for t, o, sz in secs if t == b"DATA")
    out = {}
    with open(ruta, "rb") as f:
        for i in range(0, len(didx), 12):
            a, o, s = struct.unpack("<3I", didx[i:i + 12])
            if a in mids:
                f.seek(base + o)
                out[a] = f.read(s)
    return out, len(didx) // 12


if __name__ == "__main__":
    if len(sys.argv) == 4 and sys.argv[1] == "identidad":
        tmp, _ = reconstruir_flujo(sys.argv[2], sys.argv[3], {})
        os.replace(tmp, sys.argv[3])
        a, b = sha(sys.argv[2]), sha(sys.argv[3])
        print("original :", a)
        print("reescrito:", b)
        print("IDÉNTICOS" if a == b else "DISTINTOS")
    else:
        print(__doc__)
