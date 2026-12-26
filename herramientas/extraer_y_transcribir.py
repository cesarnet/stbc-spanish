#!/usr/bin/env python3
"""Extrae las voces de la tripulación de IA de Star Trek: Bridge Crew que no tienen texto
y las transcribe en inglés con Whisper (GPU).

Uso:
    python extraer_y_transcribir.py "<carpeta del juego>" "<carpeta de trabajo>" [--modelo large-v3] [--todas]

Crea en la carpeta de trabajo:
    wav\\<nombre>.wav        audio extraído (PCM 48 kHz, mono)
    transcripciones.tsv     mediaID, archivo, ID de línea, grupo, hablante, segundos, texto en inglés
Se puede interrumpir y relanzar: continúa donde lo dejó.
Solo lee los archivos del juego; no modifica nada.
"""
import argparse, os, re, struct, sys, time

VOCES = "stbc_Data/StreamingAssets/Audio/GeneratedSoundBanks/Windows"
BANCOS = ["VO.bnk", "Quasar_VO.bnk"]
PROMPT = ("Star Trek Bridge Crew. Aye, Captain. Helm, Tactical, Engineering, Science. "
          "Warp, impulse, phasers, photon torpedoes, shields, Aegis, Enterprise, Starfleet, "
          "Klingon, Bird-of-Prey, the Trench, Kepler, Vulcan, Borg.")


def leer_info(juego):
    """mediaID -> nombre corto del .wav original, solo voces en inglés."""
    x = open(os.path.join(juego, VOCES, "SoundbanksInfo.xml"), encoding="utf-8").read()
    pat = re.compile(r'<File Id="(\d+)" Language="English\(US\)">\s*<ShortName>([^<]+)</ShortName>')
    return {int(m.group(1)): m.group(2) for m in pat.finditer(x)}


def lineas_con_texto(juego):
    """IDs de english.txt con texto. Usa el original en inglés si la traducción está instalada."""
    for rel in ("Traduccion_ES/english_original.txt", "stbc_Data/StreamingAssets/Localization/english.txt"):
        p = os.path.join(juego, rel)
        if os.path.exists(p):
            ids = set()
            for l in open(p, encoding="utf-8-sig"):
                c = l.rstrip("\r\n").split("\t", 2)
                if len(c) == 3 and c[0].isdigit() and c[2].strip():
                    ids.add(int(c[0]))
            return ids
    sys.exit("No encuentro english.txt en la carpeta del juego")


def medios_del_banco(ruta):
    """Devuelve [(mediaID, offset_absoluto, tamaño)] de un .bnk de Wwise (DIDX + DATA)."""
    out, ents = [], None
    with open(ruta, "rb") as f:
        while True:
            h = f.read(8)
            if len(h) < 8:
                break
            tag, sz = h[:4], struct.unpack("<I", h[4:])[0]
            if tag == b"DIDX":
                d = f.read(sz)
                ents = [struct.unpack("<3I", d[i:i + 12]) for i in range(0, sz, 12)]
            elif tag == b"DATA":
                base = f.tell()
                out = [(a, base + o, s) for a, o, s in ents or []]
                break
            else:
                f.seek(sz, 1)
    return out


def wem_a_wav(wem):
    """Wwise PCM (RIFF con WAVE_FORMAT_EXTENSIBLE) -> WAV PCM estándar. Devuelve (bytes, segundos)."""
    if wem[:4] != b"RIFF":
        raise ValueError("no es RIFF")
    i, fmt, data = 12, None, None
    while i + 8 <= len(wem):
        tag, sz = wem[i:i + 4], struct.unpack("<I", wem[i + 4:i + 8])[0]
        cuerpo = wem[i + 8:i + 8 + sz]
        if tag == b"fmt ":
            fmt = cuerpo
        elif tag == b"data":
            data = cuerpo
        i += 8 + sz + (sz & 1)
    if fmt is None or data is None:
        raise ValueError("faltan fmt/data")
    tipo, canales, frecuencia = struct.unpack("<HHI", fmt[:8])
    bits = struct.unpack("<H", fmt[14:16])[0]
    if tipo not in (1, 0xFFFE) or bits != 16:
        raise ValueError("códec no PCM16 (0x%04x, %d bits)" % (tipo, bits))
    blk = canales * bits // 8
    cab = b"RIFF" + struct.pack("<I", 36 + len(data)) + b"WAVE"
    cab += b"fmt " + struct.pack("<IHHIIHH", 16, 1, canales, frecuencia, frecuencia * blk, blk, bits)
    cab += b"data" + struct.pack("<I", len(data))
    return cab + data, len(data) / float(frecuencia * blk)


def extraer(juego, trabajo, todas):
    info, con_texto = leer_info(juego), lineas_con_texto(juego)
    dwav = os.path.join(trabajo, "wav")
    os.makedirs(dwav, exist_ok=True)
    lista = []
    for banco in BANCOS:
        ruta = os.path.join(juego, VOCES, "English(US)", banco)
        if not os.path.exists(ruta):
            continue
        with open(ruta, "rb") as f:
            for mid, off, sz in medios_del_banco(ruta):
                nombre = info.get(mid)
                if not nombre:
                    continue
                m = re.search(r"_(\d+)\.wav$", nombre, re.I)
                lid = int(m.group(1)) if m else 0
                if not todas and (lid in con_texto or not nombre.upper().startswith("AI_")):
                    continue
                base = nombre[:-4]
                destino = os.path.join(dwav, base + ".wav")
                if os.path.exists(destino):
                    seg = (os.path.getsize(destino) - 44) / 96000.0
                else:
                    f.seek(off)
                    wav, seg = wem_a_wav(f.read(sz))
                    with open(destino, "wb") as o:
                        o.write(wav)
                p = base.split("_")          # AI_CREWH_YESN_011_01CREWH_DRY_2091
                grupo = "_".join(p[1:3]) if len(p) > 3 else ""
                hab = re.sub(r"^\d+", "", p[-3]) if len(p) >= 3 else ""
                lista.append((mid, base, lid, grupo, hab, seg, destino))
    print("Extraídas %d voces (%.1f minutos de audio) en %s" % (len(lista), sum(x[5] for x in lista) / 60, dwav))
    return lista


def cargar_modelo(nombre):
    try:
        from faster_whisper import WhisperModel
        try:
            m = WhisperModel(nombre, device="cuda", compute_type="float16")
            print("Usando faster-whisper %s en GPU" % nombre)
        except Exception as e:
            print("GPU no disponible para faster-whisper (%s); usando CPU, irá lento" % e)
            m = WhisperModel(nombre, device="cpu", compute_type="int8")

        def tr(ruta):
            segs, _ = m.transcribe(ruta, language="en", beam_size=5, vad_filter=False,
                                   condition_on_previous_text=False, initial_prompt=PROMPT)
            return " ".join(s.text.strip() for s in segs).strip()
        return tr
    except ImportError:
        pass
    try:
        import whisper, torch
        dev = "cuda" if torch.cuda.is_available() else "cpu"
        m = whisper.load_model(nombre, device=dev)
        print("Usando openai-whisper %s en %s" % (nombre, dev))

        def tr(ruta):
            r = m.transcribe(ruta, language="en", fp16=(dev == "cuda"), beam_size=5,
                             condition_on_previous_text=False, initial_prompt=PROMPT)
            return r["text"].strip()
        return tr
    except ImportError:
        sys.exit("No encuentro faster-whisper ni whisper en este entorno.\n"
                 "Instálalo con:  pip install faster-whisper")


def transcribir(lista, trabajo, modelo):
    salida = os.path.join(trabajo, "transcripciones.tsv")
    hechas = set()
    if os.path.exists(salida):
        for l in open(salida, encoding="utf-8"):
            c = l.split("\t")
            if c and c[0].isdigit():
                hechas.add(int(c[0]))
    pendientes = [x for x in lista if x[0] not in hechas]
    print("%d ya transcritas, %d pendientes" % (len(hechas), len(pendientes)))
    if not pendientes:
        return salida
    tr = cargar_modelo(modelo)
    nueva = not os.path.exists(salida)
    t0 = time.time()
    with open(salida, "a", encoding="utf-8", newline="\n") as o:
        if nueva:
            o.write("mediaID\tarchivo\tlinea\tgrupo\thablante\tsegundos\ttexto_en\n")
        for n, (mid, base, lid, grupo, hab, seg, ruta) in enumerate(pendientes, 1):
            try:
                txt = tr(ruta).replace("\t", " ").replace("\n", " ")
            except Exception as e:
                txt = "#ERROR " + str(e).replace("\t", " ")
            o.write("%d\t%s\t%d\t%s\t%s\t%.2f\t%s\n" % (mid, base, lid, grupo, hab, seg, txt))
            o.flush()
            if n % 25 == 0 or n == len(pendientes):
                v = n / (time.time() - t0)
                print("  %d/%d  (%.1f/s, quedan ~%d min)  %s: %s" %
                      (n, len(pendientes), v, (len(pendientes) - n) / v / 60, base, txt[:60]))
    return salida


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("juego")
    ap.add_argument("trabajo")
    ap.add_argument("--modelo", default="large-v3")
    ap.add_argument("--todas", action="store_true", help="también las voces que ya tienen texto")
    ap.add_argument("--solo-extraer", action="store_true")
    a = ap.parse_args()
    if not os.path.isdir(os.path.join(a.juego, VOCES)):
        sys.exit("No parece la carpeta del juego: " + a.juego)
    os.makedirs(a.trabajo, exist_ok=True)
    lista = extraer(a.juego, a.trabajo, a.todas)
    if not a.solo_extraer:
        print("Listo:", transcribir(lista, a.trabajo, a.modelo))


if __name__ == "__main__":
    main()
