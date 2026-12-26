"""Lo que comparten el estudio y el aplicador: localizar el juego, elegir carpetas y recordar lo elegido."""
import json, os, re, string, sys

AQUI = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(AQUI)
sys.path.insert(0, os.path.join(REPO, "herramientas"))
CONFIG = os.path.join(AQUI, "config.json")
NOMBRE = "Star Trek Bridge Crew"
BANCOS = ["VO.bnk", "Quasar_VO.bnk"]


def config():
    try:
        with open(CONFIG, encoding="utf-8") as f:
            return json.load(f)
    except (OSError, ValueError):
        return {}


def recordar(**datos):
    c = config()
    c.update(datos)
    with open(CONFIG, "w", encoding="utf-8") as f:
        json.dump(c, f, ensure_ascii=False, indent=1)


def dir_bancos(juego):
    return os.path.join(juego, "stbc_Data", "StreamingAssets", "Audio", "GeneratedSoundBanks", "Windows", "English(US)")


def dir_copia(juego):
    return os.path.join(juego, "Traduccion_ES", "voces")


def es_juego(ruta):
    return bool(ruta) and os.path.exists(os.path.join(dir_bancos(ruta), BANCOS[0]))


def buscar_juego():
    """Carpeta del juego: la recordada, las bibliotecas de Steam o las rutas típicas. None si no aparece."""
    candidatas = [config().get("juego")]
    steam = []
    try:
        import winreg
        for raiz, clave, valor in ((winreg.HKEY_CURRENT_USER, r"Software\Valve\Steam", "SteamPath"),
                                   (winreg.HKEY_LOCAL_MACHINE, r"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath")):
            try:
                with winreg.OpenKey(raiz, clave) as k:
                    steam.append(winreg.QueryValueEx(k, valor)[0])
            except OSError:
                pass
    except ImportError:
        pass
    for s in list(steam):
        try:
            with open(os.path.join(s, "steamapps", "libraryfolders.vdf"), encoding="utf-8", errors="ignore") as f:
                steam += [p.replace("\\\\", "\\") for p in re.findall(r'"path"\s+"([^"]+)"', f.read())]
        except OSError:
            pass
    if sys.platform == "win32":
        steam += ["%s:\\SteamLibrary" % l for l in string.ascii_uppercase[2:]]
    candidatas += [os.path.join(s, "steamapps", "common", NOMBRE) for s in steam]
    return next((os.path.normpath(c) for c in candidatas if es_juego(c)), None)


def ventana():
    """Ventana raíz invisible para poder mostrar diálogos sueltos."""
    import tkinter as tk
    r = tk.Tk()
    r.withdraw()
    r.attributes("-topmost", True)
    return r


def pedir_juego(padre):
    """Localiza el juego o lo pregunta. None si se cancela."""
    from tkinter import filedialog, messagebox
    juego = buscar_juego()
    while not juego:
        r = filedialog.askdirectory(parent=padre, mustexist=True, title="No encuentro el juego: elige la carpeta «%s»" % NOMBRE)
        if not r:
            return None
        if es_juego(r):
            juego = os.path.normpath(r)
        else:
            messagebox.showerror("Carpeta del juego", "En esa carpeta no están las voces del juego.", parent=padre)
    recordar(juego=juego)
    return juego


def pedir_carpeta(padre, titulo, recuerdo, existe=True):
    """Diálogo de carpeta que se abre en la última elegida. None si se cancela."""
    from tkinter import filedialog
    ini = config().get(recuerdo, "")
    r = filedialog.askdirectory(parent=padre, title=titulo, mustexist=existe, initialdir=ini if os.path.isdir(ini) else None)
    if not r:
        return None
    r = os.path.normpath(r)
    recordar(**{recuerdo: r})
    return r
