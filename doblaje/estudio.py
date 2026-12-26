#!/usr/bin/env python3
"""Estudio de grabación para doblar a los personajes de Star Trek: Bridge Crew.

Uso:  python estudio.py [<carpeta de grabaciones>] [--juego <carpeta del juego>]

Teclas:  Espacio = grabar / parar   O = escuchar original   E = escuchar tu toma
         Flecha derecha = siguiente   Flecha izquierda = anterior   Supr = borrar tu toma
Cada toma se guarda sola al parar (WAV 48 kHz mono) en <grabaciones>/<PERSONAJE>/<mediaID>.wav.
Al repetir o borrar una frase, la toma anterior pasa a <grabaciones>/_borradas. Se puede cerrar y seguir otro día.
«Crear .zip» empaqueta lo grabado para meterlo en el juego con el instalador, o para compartirlo.
"""
import argparse, io, os, re, subprocess, sys, time, json, shutil, zipfile
import tkinter as tk
from tkinter import ttk, messagebox, filedialog
import numpy as np
import sounddevice as sd
import soundfile as sf

import comun
import extraer_y_transcribir as ex

SR = 48000
PERSONAJES = {
    "ACOMS": "Comunicaciones", "ASCIO": "Oficial científico", "CREWH": "Timonel", "CREWT": "Táctico", "CREWE": "Ingeniería",
    "COMP": "Ordenador de a bordo", "SFADM": "Mando de la Flota", "CHUX": "Capitana de la Huxley", "CSURI": "Capitán de la Suribachi",
    "CRAL": "Capitán de la Raleigh", "ICAP1": "Nave civil 1", "ICAP2": "Nave civil 2", "ICAP3": "Nave civil 3", "ICAP4": "Nave civil 4",
    "CAPTM": "Diario del capitán (él)", "CAPTF": "Diario del capitán (ella)", "KLFCPT": "Klingon 1", "KLCPT2": "Klingon 2",
    "ROMAD": "Almirante romulana", "ROMCP": "Comandante romulano", "PIRCP": "Pirata", "BORG": "Borg", "INTEL": "Inteligencia",
    "AMBM1": "Fondo, él 1", "AMBM2": "Fondo, él 2", "AMBM3": "Fondo, él 3", "AMBF1": "Fondo, ella 1", "AMBF2": "Fondo, ella 2",
    "AMBF3": "Fondo, ella 3", "OPSA": "Operaciones 1", "OPSB2": "Operaciones 2", "OPSD3": "Operaciones 3", "OPSE4": "Operaciones 4",
    "OPSZ5": "Operaciones 5"}


# ------------------------------------------------------------------ datos
def cargar(juego, salida):
    """Lista de frases por personaje: mediaID, línea, texto ES, estilo, texto EN, banco, offset, tamaño."""
    info = ex.leer_info(juego)                      # mediaID -> nombre .wav original
    es, clave, en, voces = {}, {}, {}, {}
    # Texto en español: el de este repositorio, así no hace falta tener instalada la traducción
    for l in open(os.path.join(comun.REPO, "datos", "es.tsv"), encoding="utf-8-sig"):
        p = l.rstrip("\r\n").split("\t", 1)
        if len(p) == 2 and p[0].isdigit():
            es[int(p[0])] = p[1]
    for l in open(os.path.join(comun.REPO, "datos", "voces_es.tsv"), encoding="utf-8-sig"):
        p = l.rstrip("\r\n").split("\t", 2)
        if len(p) == 3 and p[0].isdigit():
            voces[int(p[0])] = p[2]
    # Texto en inglés e indicaciones para el actor: del propio juego
    ori = os.path.join(juego, "Traduccion_ES", "english_original.txt")
    if not os.path.exists(ori):
        ori = os.path.join(juego, "stbc_Data", "StreamingAssets", "Localization", "english.txt")
    for l in open(ori, encoding="utf-8-sig"):
        p = l.rstrip("\r\n").split("\t", 2)
        if len(p) == 3 and p[0].isdigit():
            clave[int(p[0])], en[int(p[0])] = p[1], p[2]
    trans = {}
    tf = os.path.join(os.path.dirname(os.path.abspath(salida)), "transcripciones.tsv")   # texto en inglés de las respuestas
    if os.path.exists(tf):
        for l in open(tf, encoding="utf-8"):
            p = l.rstrip("\n").split("\t")
            if len(p) > 6 and p[0].isdigit():
                trans[int(p[0])] = p[6]
    pos = {}
    for banco in ex.BANCOS:
        # Si hay un doblaje puesto, el original está en la copia de seguridad
        ruta = os.path.join(comun.dir_copia(juego), banco.replace(".bnk", ".original.bnk"))
        if not os.path.exists(ruta):
            ruta = os.path.join(comun.dir_bancos(juego), banco)
        if os.path.exists(ruta):
            for mid, off, sz in ex.medios_del_banco(ruta):
                pos[mid] = (ruta, off, sz)
    pj = {}
    for mid, n in info.items():
        m = re.search(r"_\d*([A-Z][A-Z0-9]+)_(?:DRY|FUTZ)_(\d+)\.wav$", n, re.I)
        if not m or mid not in pos:
            continue
        cod, linea = m.group(1).upper(), int(m.group(2))
        texto = es.get(linea) if not n.upper().startswith("AI_") else voces.get(mid)
        texto = texto or voces.get(mid) or es.get(linea)
        if not texto or re.fullmatch(r"\s*<[^>]*>\s*", texto):   # «<Vítores>» y similares: no se doblan
            continue
        pj.setdefault(cod, []).append({
            "mid": mid, "linea": linea, "es": texto, "estilo": clave.get(linea, "") if clave.get(linea, "").startswith("(") else "",
            "en": en.get(linea) or trans.get(mid, ""), "radio": "_FUTZ_" in n.upper(), "pos": pos[mid], "nombre": n})
    for cod in pj:
        pj[cod].sort(key=lambda f: (f["nombre"].upper().startswith("AI_"), f["linea"], f["mid"]))
        # Las frases con el mismo texto (y misma forma de sonar: radio o no) se graban una sola vez
        grupos, orden = {}, []
        for f in pj[cod]:
            k = (f["es"], f["radio"])
            if k not in grupos:
                grupos[k] = dict(f, mids=[f["mid"]])
                orden.append(grupos[k])
            else:
                grupos[k]["mids"].append(f["mid"])
        pj[cod] = orden
    return pj


def leer_original(f):
    ruta, off, sz = f["pos"]
    with open(ruta, "rb") as fh:
        fh.seek(off)
        wav, seg = ex.wem_a_wav(fh.read(sz))
    a = np.frombuffer(wav[44:], dtype="<i2").astype(np.float32) / 32768.0
    return a, seg


# ------------------------------------------------------------------ interfaz
class Estudio(tk.Tk):
    def __init__(self, juego, salida):
        super().__init__()
        self.title("Estudio de doblaje - Star Trek: Bridge Crew")
        self.geometry("1180x620")
        self.configure(bg="#14161c")
        self.juego, self.salida = juego, salida
        self.pj = cargar(juego, salida)
        self.cod, self.i = None, 0
        self.grabando, self.buf, self.stream, self.nivel = False, [], None, 0.0

        st = ttk.Style(self)
        st.theme_use("clam")
        st.configure("TFrame", background="#14161c")
        for w in ("TLabel", "TCheckbutton"):
            st.configure(w, background="#14161c", foreground="#dde")
        st.configure("TButton", font=("Segoe UI", 11), padding=6)

        top = ttk.Frame(self, padding=10)
        top.pack(fill="x")
        ttk.Label(top, text="Personaje:").pack(side="left")
        orden = sorted(self.pj, key=lambda c: len(self.pj[c]))
        self.cb_pj = ttk.Combobox(top, state="readonly", width=36,
                                  values=[self.etiqueta(c) for c in orden])   # nº de frases distintas
        self.cb_pj.pack(side="left", padx=6)
        self.cb_pj.bind("<<ComboboxSelected>>", lambda e: (self.elegir(self.cb_pj.get().split()[0]), self.focus_set()))
        ttk.Label(top, text="Micrófono:").pack(side="left", padx=(20, 0))
        self.entradas = [(i, d["name"]) for i, d in enumerate(sd.query_devices()) if d["max_input_channels"] > 0
                         and (sys.platform != "win32" or sd.query_hostapis(d["hostapi"])["name"] == "MME")]
        self.cb_mic = ttk.Combobox(top, state="readonly", width=32, values=[n for _, n in self.entradas])
        self.cb_mic.pack(side="left", padx=6)
        try:
            dflt = sd.default.device[0]
            self.cb_mic.current([i for i, _ in self.entradas].index(dflt))
        except Exception:
            if self.entradas:
                self.cb_mic.current(0)
        self.var_pend = tk.BooleanVar(value=True)
        ttk.Checkbutton(top, text="Saltar las ya grabadas", variable=self.var_pend).pack(side="left", padx=14)

        fila = ttk.Frame(self, padding=(10, 0))
        fila.pack(fill="x")
        ttk.Label(fila, text="Grabaciones:").pack(side="left")
        self.lbl_dir = ttk.Label(fila, text=salida)
        self.lbl_dir.pack(side="left", padx=6)
        ttk.Button(fila, text="Cambiar carpeta…", command=self.cambiar_carpeta, takefocus=False).pack(side="right")
        self.b_zip = ttk.Button(fila, text="Crear .zip…", command=self.crear_zip, takefocus=False)
        self.b_zip.pack(side="right", padx=8)

        self.lbl_prog = tk.Label(self, text="Elige un personaje", font=("Segoe UI", 11), bg="#14161c", fg="#8ab")
        self.lbl_prog.pack(anchor="w", padx=14)
        self.lbl_estilo = tk.Label(self, text="", font=("Segoe UI", 12, "italic"), bg="#14161c", fg="#e9b44c")
        self.lbl_estilo.pack(anchor="w", padx=14, pady=(10, 0))
        self.lbl_es = tk.Label(self, text="", font=("Segoe UI", 22, "bold"), bg="#14161c", fg="white",
                               wraplength=1040, justify="left")
        self.lbl_es.pack(anchor="w", padx=14, pady=8)
        self.lbl_en = tk.Label(self, text="", font=("Segoe UI", 12), bg="#14161c", fg="#889", wraplength=1040, justify="left")
        self.lbl_en.pack(anchor="w", padx=14)

        self.cv = tk.Canvas(self, height=22, bg="#22252e", highlightthickness=0)
        self.cv.pack(fill="x", padx=14, pady=12)
        self.lbl_info = tk.Label(self, text="", font=("Segoe UI", 11), bg="#14161c", fg="#bcd")
        self.lbl_info.pack(anchor="w", padx=14)
        self.lbl_arch = tk.Label(self, text="", font=("Segoe UI", 10, "underline"), bg="#14161c", fg="#8ab", cursor="hand2")
        self.lbl_arch.pack(anchor="w", padx=14, pady=(4, 0))
        self.lbl_arch.bind("<Button-1>", lambda e: self.ver_archivo())

        bar = ttk.Frame(self, padding=10)
        bar.pack(side="bottom", fill="x")
        ttk.Button(bar, text="◀ Anterior", command=lambda: self.mover(-1), takefocus=False).pack(side="left")
        ttk.Button(bar, text="▶ Original (O)", command=self.oir_original, takefocus=False).pack(side="left", padx=8)
        self.b_rec = ttk.Button(bar, text="● Grabar (Espacio)", command=self.alternar, takefocus=False)
        self.b_rec.pack(side="left", padx=8)
        ttk.Button(bar, text="▶ Mi toma (E)", command=self.oir_toma, takefocus=False).pack(side="left", padx=8)
        ttk.Button(bar, text="Elegir audio…", command=self.elegir_audio, takefocus=False).pack(side="left", padx=8)
        self.b_borrar = ttk.Button(bar, text="Borrar toma (Supr)", command=self.borrar_toma, takefocus=False)
        self.b_borrar.pack(side="left", padx=8)
        ttk.Button(bar, text="Siguiente ▶", command=lambda: self.mover(1), takefocus=False).pack(side="right")

        self.bind("<space>", lambda e: self.alternar())
        self.bind("<Right>", lambda e: self.mover(1))
        self.bind("<Left>", lambda e: self.mover(-1))
        self.bind("o", lambda e: self.oir_original())
        self.bind("e", lambda e: self.oir_toma())
        self.bind("<Delete>", lambda e: self.borrar_toma())
        self.retomar()
        self.after(50, self.pintar_nivel)

    # ---- carpeta y personaje
    def etiqueta(self, cod):
        return "%s · %s (%d frases)" % (cod, PERSONAJES.get(cod, "otro"), len(self.pj[cod]))

    def retomar(self):
        """Vuelve al último personaje que se grabó en esta carpeta."""
        try:
            with open(os.path.join(self.salida, "progreso.json"), encoding="utf-8") as fh:
                cod = json.load(fh).get("cod")
        except (OSError, ValueError):
            cod = None
        if cod in self.pj:
            self.cb_pj.set(self.etiqueta(cod))
            self.elegir(cod)   # empieza por la primera pendiente
        elif self.cod:
            self.elegir(self.cod)

    def cambiar_carpeta(self):
        if self.grabando:
            return
        d = comun.pedir_carpeta(self, "Carpeta donde guardar tus grabaciones", "grabaciones", existe=False)
        if d:
            os.makedirs(d, exist_ok=True)
            self.salida = d
            self.lbl_dir.config(text=d)
            self.retomar()

    def crear_zip(self):
        """Empaqueta todo lo grabado en esta carpeta, en FLAC, para el botón «Instalar doblaje…» del instalador."""
        if self.grabando:
            return
        tomas = []
        for cod in sorted(self.pj):
            for f in self.pj[cod]:
                hay = [p for p in (os.path.join(self.salida, cod, "%d.wav" % m) for m in f["mids"]) if os.path.exists(p)]
                if hay:   # la misma toma vale para todas las veces que se dice la frase
                    tomas += [(cod, m, hay[0]) for m in f["mids"]]
        if not tomas:
            messagebox.showinfo("Crear .zip", "Todavía no hay nada grabado en esta carpeta.", parent=self)
            return
        destino = filedialog.asksaveasfilename(parent=self, title="Guardar el doblaje", defaultextension=".zip",
                                               filetypes=[("Doblaje", "*.zip")], initialfile="Mi_doblaje.zip")
        if not destino:
            return
        texto = self.b_zip.cget("text")
        try:
            malas = self.escribir_zip(destino, tomas)
        except OSError as e:
            messagebox.showerror("Crear .zip", "No se ha podido guardar:\n%s" % e, parent=self)
            return
        finally:
            self.b_zip.config(text=texto)
        n = {}
        for cod, _, _ in tomas:
            n[cod] = n.get(cod, 0) + 1
        messagebox.showinfo("Crear .zip", "Listo: %s\n\n%s\n%s\nPara oírlo en el juego, abre el instalador, pulsa «Instalar doblaje…» y elige "
                            "este .zip. Si ya tienes otro doblaje, solo cambiarán estas voces." % (
                                destino, ", ".join("%s (%d)" % x for x in n.items()),
                                "%d tomas no se han podido leer.\n" % malas if malas else ""), parent=self)

    def escribir_zip(self, destino, tomas):
        malas, tmp, leida, datos = 0, destino + ".tmp", None, None
        with zipfile.ZipFile(tmp, "w", zipfile.ZIP_STORED) as z:
            for i, (cod, mid, ruta) in enumerate(tomas):
                if i % 10 == 0:
                    self.b_zip.config(text="%d %%" % (100 * i // len(tomas)))
                    self.update_idletasks()
                if ruta != leida:
                    leida, datos = ruta, None
                    try:
                        a, sr = sf.read(ruta, dtype="int16")
                        b = io.BytesIO()
                        sf.write(b, a, sr, format="FLAC", subtype="PCM_16")
                        datos = b.getvalue()
                    except RuntimeError:
                        pass
                if datos is None:
                    malas += 1
                else:
                    z.writestr("%s/%d.flac" % (cod, mid), datos)
            vol = os.path.join(self.salida, "volumen.txt")
            if os.path.exists(vol):
                z.write(vol, "volumen.txt")
        os.replace(tmp, destino)
        return malas

    # ---- navegación
    def ruta(self, f):
        """Toma del grupo: la primera que exista (o la del primer mediaID si aún no hay)."""
        for mid in f["mids"]:
            p = os.path.join(self.salida, self.cod, "%d.wav" % mid)
            if os.path.exists(p):
                return p
        return os.path.join(self.salida, self.cod, "%d.wav" % f["mids"][0])

    def completar_repetidas(self):
        """Copia cada toma a los demás mediaID con el mismo texto."""
        n = 0
        for f in self.pj[self.cod]:
            src = self.ruta(f)
            if os.path.exists(src):
                for mid in f["mids"]:
                    dst = os.path.join(self.salida, self.cod, "%d.wav" % mid)
                    if dst != src:
                        shutil.copyfile(src, dst)
                        n += 1
        return n

    def elegir(self, cod, i=0):
        self.parar()
        self.cod, self.i = cod, i
        os.makedirs(os.path.join(self.salida, cod), exist_ok=True)
        self.completar_repetidas()
        if self.var_pend.get() and i == 0:
            self.i = next((k for k, f in enumerate(self.pj[cod]) if not os.path.exists(self.ruta(f))), 0)
        self.mostrar()

    def mover(self, d):
        if not self.cod or self.grabando:
            return
        lista, k = self.pj[self.cod], self.i
        while True:
            k += d
            if k < 0 or k >= len(lista):
                return
            if not (self.var_pend.get() and d > 0 and os.path.exists(self.ruta(lista[k]))):
                break
        self.i = k
        self.mostrar()

    def mostrar(self):
        lista = self.pj[self.cod]
        f = lista[self.i]
        hechas = sum(1 for x in lista if os.path.exists(self.ruta(x)))
        self.lbl_prog.config(text="%s · frase %d de %d distintas · grabadas %d · quedan %d%s%s" % (
            self.cod, self.i + 1, len(lista), hechas, len(lista) - hechas,
            " · se usa %d veces en el juego" % len(f["mids"]) if len(f["mids"]) > 1 else "",
            " · (suena por radio en el juego)" if f["radio"] else ""))
        self.lbl_estilo.config(text=f["estilo"])
        self.lbl_es.config(text=f["es"])
        self.lbl_en.config(text=("Original: " + f["en"]) if f["en"] else "")
        _, seg = leer_original(f)
        f["seg"] = seg
        toma = self.ruta(f)
        extra = ""
        if os.path.exists(toma):
            d = sf.info(toma).duration
            extra = "   ·   tu toma: %.1f s %s" % (d, self.aviso(d, seg))
        self.lbl_info.config(text="Duración del original: %.1f s%s" % (seg, extra))
        self.lbl_arch.config(text=("Archivo de tu toma: " + toma) if extra else "")
        self.b_borrar.state(["!disabled" if extra else "disabled"])
        json.dump({"cod": self.cod, "i": self.i}, open(os.path.join(self.salida, "progreso.json"), "w", encoding="utf-8"))

    @staticmethod
    def aviso(d, seg):
        r = d / max(seg, 0.3)
        return "✓" if r <= 1.4 else ("(algo larga)" if r <= 1.8 else "(bastante más larga que el original)")

    # ---- audio
    def oir_original(self):
        if self.cod and not self.grabando:
            a, _ = leer_original(self.pj[self.cod][self.i])
            sd.play(a, SR)

    def oir_toma(self):
        if self.cod and not self.grabando and os.path.exists(self.ruta(self.pj[self.cod][self.i])):
            a, sr = sf.read(self.ruta(self.pj[self.cod][self.i]), dtype="float32")
            sd.play(a, sr)

    def ver_archivo(self):
        """Abre la carpeta de la toma con el archivo seleccionado."""
        toma = self.cod and self.ruta(self.pj[self.cod][self.i])
        if toma and os.path.exists(toma) and sys.platform == "win32":
            subprocess.Popen('explorer /select,"%s"' % os.path.normpath(toma))

    def borrar_toma(self):
        """Quita la toma de esta frase. No la destruye: la mueve a _borradas, por si acaso."""
        if not self.cod or self.grabando:
            return
        f = self.pj[self.cod][self.i]
        hay = [m for m in f["mids"] if os.path.exists(os.path.join(self.salida, self.cod, "%d.wav" % m))]
        if not hay or not messagebox.askyesno("Borrar toma", "¿Borrar tu toma de esta frase?\n\n«%s»\n\nSe guarda una copia en la carpeta "
                                              "_borradas de tus grabaciones." % f["es"], parent=self):
            return
        sd.stop()
        try:
            self.apartar_toma()
        except OSError as e:
            messagebox.showerror("Borrar toma", "No se ha podido borrar:\n%s" % e, parent=self)
        self.mostrar()

    def elegir_audio(self):
        """Usa como toma un audio hecho en otro sitio (otra grabadora, un generador de voz...)."""
        if not self.cod or self.grabando:
            return
        ini = comun.config().get("audios", "")
        ruta = filedialog.askopenfilename(parent=self, title="Audio para: " + self.pj[self.cod][self.i]["es"][:80],
                                          initialdir=ini if os.path.isdir(ini) else None,
                                          filetypes=[("Audio", "*.wav *.flac *.mp3 *.ogg"), ("Todos", "*.*")])
        if not ruta:
            return
        comun.recordar(audios=os.path.dirname(ruta))
        try:
            a, sr = sf.read(ruta, dtype="float32", always_2d=True)
        except RuntimeError:
            messagebox.showerror("Elegir audio", "No se puede leer ese archivo. Usa WAV, FLAC, MP3 u OGG.", parent=self)
            return
        self.guardar_toma(a.mean(1), sr)
        self.mostrar()

    def apartar_toma(self):
        """Mueve la toma actual a _borradas, para poder recuperarla."""
        d = os.path.join(self.salida, "_borradas", self.cod)
        guardada = False
        for m in self.pj[self.cod][self.i]["mids"]:   # la misma toma está copiada en todas las veces que se dice la frase
            p = os.path.join(self.salida, self.cod, "%d.wav" % m)
            if os.path.exists(p):
                if guardada:
                    os.remove(p)
                else:
                    os.makedirs(d, exist_ok=True)
                    os.replace(p, os.path.join(d, "%d_%s.wav" % (m, time.strftime("%Y%m%d_%H%M%S"))))
                    guardada = True

    def guardar_toma(self, a, sr):
        sd.stop()
        self.apartar_toma()
        for mid in self.pj[self.cod][self.i]["mids"]:   # misma toma para todas las frases con este texto
            sf.write(os.path.join(self.salida, self.cod, "%d.wav" % mid), a.astype(np.float32), sr, subtype="PCM_16")

    def alternar(self):
        if not self.cod:
            return
        if self.grabando:
            self.parar(guardar=True)
        else:
            self.empezar()

    def empezar(self):
        sd.stop()
        try:
            dev = self.entradas[self.cb_mic.current()][0]
        except Exception:
            dev = None
        self.buf, self.grabando = [], True
        self.sr_rec = SR

        def cb(indata, frames, t, status):
            m = indata[:, 0].copy()
            self.buf.append(m)
            self.nivel = max(self.nivel * 0.8, float(np.abs(m).max()))
        try:
            self.stream = sd.InputStream(device=dev, channels=1, samplerate=SR, callback=cb)
        except Exception:
            self.sr_rec = int(sd.query_devices(dev)["default_samplerate"])
            self.stream = sd.InputStream(device=dev, channels=1, samplerate=self.sr_rec, callback=cb)
        self.stream.start()
        self.b_rec.config(text="■ Parar (Espacio)")
        self.lbl_info.config(text="● GRABANDO…  (duración del original: %.1f s)" % self.pj[self.cod][self.i]["seg"])

    def parar(self, guardar=False):
        if not self.grabando:
            return
        self.stream.stop()
        self.stream.close()
        self.grabando = False
        self.b_rec.config(text="● Grabar (Espacio)")
        if guardar and self.buf:
            a = np.concatenate(self.buf)
            if self.sr_rec != SR:
                a = np.interp(np.linspace(0, len(a) - 1, int(len(a) * SR / self.sr_rec)), np.arange(len(a)), a)
            if len(a) > SR:
                a = a[int(0.15 * SR):len(a) - int(0.1 * SR)]   # quita el ruido de pulsar la tecla al empezar y al parar
            pico = float(np.abs(a).max()) if len(a) else 0
            if pico < 0.02:
                messagebox.showwarning("Sin sonido", "La toma está casi en silencio. ¿Es el micrófono correcto?")
            self.guardar_toma(a, SR)
            if pico > 0.98:
                messagebox.showinfo("Saturación", "La toma satura (demasiado fuerte). Aléjate un poco del micrófono y repítela.")
            self.mostrar()

    def pintar_nivel(self):
        self.cv.delete("all")
        w = self.cv.winfo_width()
        n = self.nivel if self.grabando else 0
        col = "#4caf50" if n < 0.7 else ("#e9b44c" if n < 0.95 else "#e53935")
        self.cv.create_rectangle(0, 0, int(w * min(n, 1.0)), 22, fill=col, width=0)
        self.nivel *= 0.9
        self.after(50, self.pintar_nivel)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("grabaciones", nargs="?")
    ap.add_argument("--juego")
    a = ap.parse_args()
    if a.juego and not comun.es_juego(a.juego):
        sys.exit("No parece la carpeta del juego: " + a.juego)
    padre = comun.ventana()
    juego = a.juego or comun.pedir_juego(padre)
    salida = a.grabaciones or comun.config().get("grabaciones")
    if juego and not (salida and (a.grabaciones or os.path.isdir(salida))):
        salida = comun.pedir_carpeta(padre, "Elige (o crea) la carpeta donde guardar tus grabaciones", "grabaciones", existe=False)
    padre.destroy()
    if not juego or not salida:
        return
    salida = os.path.abspath(salida)
    os.makedirs(salida, exist_ok=True)
    print("Abriendo el estudio...", flush=True)
    Estudio(juego, salida).mainloop()


if __name__ == "__main__":
    main()
