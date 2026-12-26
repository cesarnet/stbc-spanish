// Copyright (c) 2026 César Sandín - Licencia MIT (ver LICENSE)
// Subtítulos en español para Star Trek: Bridge Crew — versión estática (sin BepInEx).
// Assembly-CSharp.dll se parchea para llamar a SubHook.Str(nombre)/SubHook.Id(id) al inicio de
// cada PostEvent de Wwise. Esta DLL vive en stbc_Data\Managed, en el mismo dominio que el juego.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace SubtitulosHook
{
    public static class SubHook
    {
        public static int Llamadas;
        private static bool iniciado, fallo;
        private static readonly Dictionary<int, string> textos = new Dictionary<int, string>();
        private static readonly Dictionary<int, bool> esDialogo = new Dictionary<int, bool>();
        private static readonly Dictionary<int, int> largoIngles = new Dictionary<int, int>();
        private static readonly Dictionary<uint, string> eventos = new Dictionary<uint, string>();
        // Audio concreto (mediaID de Wwise) -> línea y personaje, y textos de las voces que el juego no trae
        private static readonly Dictionary<uint, int> medioLinea = new Dictionary<uint, int>();
        private static readonly Dictionary<uint, string> medioHablante = new Dictionary<uint, string>();
        private static readonly Dictionary<uint, string> voces = new Dictionary<uint, string>();
        internal static readonly Dictionary<string, string> cfg = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        internal static readonly Dictionary<string, string> hablantes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static SubtitleView vista;
        private static StreamWriter log;
        private static int registradas;

        // ---- puntos de entrada llamados desde el código del juego ----
        public static void Str(string nombre)
        {
            Llamadas++;
            try { Evento(nombre); } catch (Exception e) { Log("Error: " + e); }
        }

        public static void Id(uint id)
        {
            Llamadas++;
            try
            {
                if (!Iniciar()) return;
                string n;
                if (eventos.TryGetValue(id, out n)) Evento(n);
                else if (CfgB("RegistrarEventos", false) && registradas < 2000) { registradas++; Log("[otro] id " + id); }
            }
            catch (Exception e) { Log("Error: " + e); }
        }

        // ---- configuración y carga ----
        internal static string Cfg(string k, string def) { string v; return cfg.TryGetValue(k, out v) ? v : def; }
        internal static float CfgF(string k, float def) { float f; return float.TryParse(Cfg(k, ""), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f) ? f : def; }
        internal static bool CfgB(string k, bool def) { var v = Cfg(k, "").ToLowerInvariant(); return v == "" ? def : (v == "1" || v == "true" || v == "si" || v == "sí"); }

        private static string Carpeta()
        {
            return Path.Combine(Path.Combine(Path.GetDirectoryName(Application.dataPath), "Traduccion_ES"), "subtitulos");
        }

        internal static void Log(string s)
        {
            try
            {
                if (log == null)
                {
                    Directory.CreateDirectory(Carpeta());
                    log = new StreamWriter(Path.Combine(Carpeta(), "subtitulos.log"), false, System.Text.Encoding.UTF8);
                    log.AutoFlush = true;
                }
                log.WriteLine(DateTime.Now.ToString("HH:mm:ss") + " " + s);
            }
            catch { }
        }

        private static bool Iniciar()
        {
            if (iniciado) return !fallo;
            iniciado = true;
            try
            {
                Log("Subtítulos ES iniciando");
                // subtitulos.ini (opcional): clave = valor; sección [Hablantes] con CODIGO = Nombre
                string ini = Path.Combine(Carpeta(), "subtitulos.ini");
                if (File.Exists(ini))
                {
                    string sec = "";
                    foreach (var l0 in File.ReadAllLines(ini))
                    {
                        var l = l0.Trim();
                        if (l.Length == 0 || l[0] == '#' || l[0] == ';') continue;
                        if (l[0] == '[') { sec = l.Trim('[', ']').ToLowerInvariant(); continue; }
                        int i = l.IndexOf('=');
                        if (i <= 0) continue;
                        string k = l.Substring(0, i).Trim(), v = l.Substring(i + 1).Trim();
                        if (sec == "hablantes") hablantes[k] = v; else cfg[k] = v;
                    }
                }

                string loc = Path.Combine(Path.Combine(Application.streamingAssetsPath, "Localization"), "english.txt");
                foreach (var linea in File.ReadAllLines(loc, System.Text.Encoding.UTF8))
                {
                    var p = linea.Split(new[] { '\t' }, 3);
                    int id;
                    if (p.Length < 3 || !int.TryParse(p[0].Trim('\uFEFF', ' '), out id)) continue;
                    textos[id] = p[2].Replace("\\n", "\n").Replace("\\r", "").Trim();
                    esDialogo[id] = p[1].StartsWith("(");
                }

                // Longitud del texto inglés original: la voz está en inglés, así que su duración sigue a ese texto
                string en = Path.Combine(Path.GetDirectoryName(Carpeta()), "english_original.txt");
                if (File.Exists(en))
                    foreach (var linea in File.ReadAllLines(en, System.Text.Encoding.UTF8))
                    {
                        var p = linea.Split(new[] { '\t' }, 3);
                        int id;
                        if (p.Length == 3 && int.TryParse(p[0].Trim('\uFEFF', ' '), out id)) largoIngles[id] = p[2].Length;
                    }

                string dir = Path.Combine(Path.Combine(Path.Combine(Application.streamingAssetsPath, "Audio"), "GeneratedSoundBanks"), "Windows");
                if (Directory.Exists(dir))
                    foreach (var f in Directory.GetFiles(dir, "*.txt", SearchOption.AllDirectories))
                    {
                        bool enEventos = false;
                        foreach (var l in File.ReadAllLines(f))
                        {
                            if (l.Length > 0 && l[0] != '\t') { enEventos = l.StartsWith("Event"); continue; }
                            if (!enEventos) continue;
                            var p = l.Split('\t');
                            uint id;
                            if (p.Length > 2 && uint.TryParse(p[1], out id)) eventos[id] = p[2];
                        }
                    }
                // SoundbanksInfo.xml: cada audio en inglés con su nombre original (..._CREWH_DRY_1654.wav)
                string info = Path.Combine(dir, "SoundbanksInfo.xml");
                if (File.Exists(info))
                {
                    var rx = new System.Text.RegularExpressions.Regex(
                        "<File Id=\"(\\d+)\" Language=\"English\\(US\\)\">\\s*<ShortName>([^<]+)_(\\d+)\\.wav</ShortName>");
                    foreach (System.Text.RegularExpressions.Match mt in rx.Matches(File.ReadAllText(info)))
                    {
                        uint mid = uint.Parse(mt.Groups[1].Value);
                        medioLinea[mid] = int.Parse(mt.Groups[3].Value);
                        medioHablante[mid] = Hablante(mt.Groups[2].Value + "_0");
                    }
                }
                // voces_es.tsv: mediaID <tab> línea <tab> texto, para las voces que no tienen texto en el juego
                string vf = Path.Combine(Carpeta(), "voces_es.tsv");
                if (File.Exists(vf))
                    foreach (var l in File.ReadAllLines(vf, System.Text.Encoding.UTF8))
                    {
                        var p = l.Split('\t');
                        uint mid;
                        if (p.Length >= 3 && uint.TryParse(p[0], out mid)) voces[mid] = p[2];
                    }
                Log("Textos: " + textos.Count + "  longitudes EN: " + largoIngles.Count + "  eventos con ID: " + eventos.Count +
                    "  audios: " + medioLinea.Count + "  voces sin texto traducidas: " + voces.Count + "  hablantes con nombre: " + hablantes.Count);
                return true;
            }
            catch (Exception e) { fallo = true; Log("Fallo al iniciar: " + e); return false; }
        }

        private static void Mostrar(string texto, float dur)
        {
            if (vista == null)
            {
                var go = new GameObject("SubtitulosES");
                UnityEngine.Object.DontDestroyOnLoad(go);
                vista = go.AddComponent<SubtitleView>();
                Log("Vista creada");
            }
            vista.Mostrar(texto, dur);
        }

        // ---- aviso de duración de Wwise ----
        internal static bool QuiereDuracion(string n)
        {
            if (string.IsNullOrEmpty(n) || !Iniciar() || !CfgB("Activado", true) || !CfgB("DuracionReal", true)) return false;
            return n.IndexOf("_VO_", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("_AI_", StringComparison.OrdinalIgnoreCase) >= 0;
        }
        internal static bool QuiereDuracion(uint id)
        {
            string n;
            return Iniciar() && eventos.TryGetValue(id, out n) && QuiereDuracion(n);
        }

        private static System.Reflection.FieldInfo fMedio, fDur;
        // Llega con cada voz que empieza a sonar: qué audio es y cuánto dura (ms)
        internal static void Duracion(object info)
        {
            if (info == null) return;
            if (fMedio == null) { var t = info.GetType(); fMedio = t.GetField("mediaID"); fDur = t.GetField("fDuration"); }
            uint mid = (uint)fMedio.GetValue(info);
            float ms = (float)fDur.GetValue(info);
            string texto = null, cod;
            int linea;
            bool registrar = CfgB("RegistrarEventos", false);
            if (medioLinea.TryGetValue(mid, out linea) && textos.TryGetValue(linea, out texto) && texto.Length > 0)
            {
                bool dialogo;
                if (CfgB("SoloLineasDeDialogo", true) && !(esDialogo.TryGetValue(linea, out dialogo) && dialogo)) texto = null;
            }
            else if (!voces.TryGetValue(mid, out texto)) texto = null;
            medioHablante.TryGetValue(mid, out cod);
            if (texto != null && cod != null && cod.StartsWith("AMB", StringComparison.OrdinalIgnoreCase) && !CfgB("CharlaDeFondo", false)) texto = null;
            if (registrar && registradas < 2000) { registradas++; Log("[audio " + mid + " " + cod + " " + (ms / 1000f).ToString("0.0") + " s] " + (texto ?? "(sin texto)")); }
            if (texto == null || SubtitleView.Oculto) return;
            string nom;
            if (cod != null && hablantes.TryGetValue(cod, out nom) && nom.Length > 0) texto = nom + ": " + texto;
            Mostrar(texto, Mathf.Max(1.2f, ms / 1000f + CfgF("SegundosExtra", 0.8f)));
        }

        // ---- lógica ----
        private static void Evento(string nombre)
        {
            if (string.IsNullOrEmpty(nombre) || !Iniciar()) return;
            bool registrar = CfgB("RegistrarEventos", false);
            bool voz = char.IsDigit(nombre[nombre.Length - 1]) &&
                (nombre.IndexOf("_VO_", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 nombre.IndexOf("_AI_", StringComparison.OrdinalIgnoreCase) >= 0);
            if (!voz)
            {
                // En modo registro también se anotan los sonidos que no son voces (para localizar intros, vídeos…)
                if (registrar && registradas < 2000 && nombre.IndexOf("Stop", StringComparison.OrdinalIgnoreCase) != 0) { registradas++; Log("[otro] " + nombre); }
                return;
            }

            int ini = nombre.Length;
            while (ini > 0 && char.IsDigit(nombre[ini - 1])) ini--;
            if (ini == 0 || nombre[ini - 1] != '_') return;
            int id;
            if (!int.TryParse(nombre.Substring(ini), out id)) return;

            string texto;
            bool hay = textos.TryGetValue(id, out texto) && texto.Length > 0;
            bool dialogo;
            if (hay && CfgB("SoloLineasDeDialogo", true)) hay = esDialogo.TryGetValue(id, out dialogo) && dialogo;
            if (registrar && registradas < 2000) { registradas++; Log((hay ? "[SUB] " : "[sin texto] ") + nombre); }
            if (!hay || !CfgB("Activado", true) || SubtitleView.Oculto) return;

            string cod = Hablante(nombre), nom;
            if (cod != null && hablantes.TryGetValue(cod, out nom) && nom.Length > 0) texto = nom + ": " + texto;

            float dur;
            int largo;
            if (CfgB("DuracionSegunVoz", true) && largoIngles.TryGetValue(id, out largo))
                // ~14 caracteres por segundo en la locución inglesa + un margen corto
                dur = Mathf.Max(1.5f, largo / Mathf.Max(5f, CfgF("CaracteresPorSegundoVoz", 14f)) + CfgF("SegundosExtra", 0.8f));
            else
                dur = Mathf.Max(CfgF("SegundosMinimos", 2.5f), texto.Length / Mathf.Max(5f, CfgF("CaracteresPorSegundo", 15f)));
            Mostrar(texto, dur);
        }

        // Código del personaje: bloque antes de _DRY_/_FUTZ_ sin los dígitos iniciales (p. ej. 01CHUX -> CHUX)
        private static string Hablante(string ev)
        {
            int i = ev.LastIndexOf("_DRY_", StringComparison.OrdinalIgnoreCase);
            if (i < 0) i = ev.LastIndexOf("_FUTZ_", StringComparison.OrdinalIgnoreCase);
            if (i < 3) return null;
            int j = ev.LastIndexOf('_', i - 1);
            if (j < 0) return null;
            return ev.Substring(j + 1, i - j - 1).TrimStart('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
        }
    }

    // Panel de subtítulos: en RV, lienzo en el mundo que sigue la mirada; sin RV, superpuesto abajo
    // Puente con Wwise. Usa tipos del juego (ofuscados): EHGCBBNIJLI = AkSoundEngine,
    // CACKKPBNJEL = AkCallbackManager, MJMPNDIBFHD = su EventCallback, IBCBIMEFEIH = AkCallbackType.
    // Si algo falla, se desactiva y el juego sigue como si no existiera.
    public static class Wwise
    {
        private const uint AK_Duration = 0x8;
        [ThreadStatic] private static bool dentro;
        private static bool desactivado;

        private class Envoltorio
        {
            private readonly CACKKPBNJEL.MJMPNDIBFHD original;
            private readonly uint flagsOriginales;
            public Envoltorio(CACKKPBNJEL.MJMPNDIBFHD cb, uint flags) { original = cb; flagsOriginales = flags; }
            public void Invoke(object cookie, IBCBIMEFEIH tipo, object info)
            {
                if (((uint)tipo & AK_Duration) != 0)
                    try { SubHook.Duracion(info); } catch (Exception e) { SubHook.Log("Error en aviso de duración: " + e.Message); }
                if (original != null && ((uint)tipo & flagsOriginales) != 0) original(cookie, tipo, info);
            }
        }

        private static void Fallo(Exception e) { desactivado = true; SubHook.Log("Aviso de duración desactivado: " + e); }

        // Sobrecargas simples de PostEvent: se relanza la misma llamada pidiendo el aviso. 0 = seguir normal.
        public static uint RedirS(string nombre, GameObject go, uint flags)
        {
            if (desactivado || dentro) return 0;
            try
            {
                if (!SubHook.QuiereDuracion(nombre)) return 0;
                dentro = true;
                var e = new Envoltorio(null, 0);
                return EHGCBBNIJLI.PostEvent(nombre, go, flags | AK_Duration, new CACKKPBNJEL.MJMPNDIBFHD(e.Invoke), null);
            }
            catch (Exception ex) { Fallo(ex); return 0; }
            finally { dentro = false; }
        }

        public static uint RedirI(uint id, GameObject go, uint flags)
        {
            if (desactivado || dentro) return 0;
            try
            {
                if (!SubHook.QuiereDuracion(id)) return 0;
                dentro = true;
                var e = new Envoltorio(null, 0);
                return EHGCBBNIJLI.PostEvent(id, go, flags | AK_Duration, new CACKKPBNJEL.MJMPNDIBFHD(e.Invoke), null);
            }
            catch (Exception ex) { Fallo(ex); return 0; }
            finally { dentro = false; }
        }

        // Sobrecargas completas (las que ya llevan callback del juego): se envuelve el callback y se añade el aviso.
        // El cookie no se toca, para que el juego pueda seguir anulando sus callbacks por cookie.
        public static void EnvS(string nombre, ref uint flags, ref CACKKPBNJEL.MJMPNDIBFHD cb)
        {
            if (desactivado || dentro) return;
            try { if (SubHook.QuiereDuracion(nombre)) Envolver(ref flags, ref cb); } catch (Exception ex) { Fallo(ex); }
        }

        public static void EnvI(uint id, ref uint flags, ref CACKKPBNJEL.MJMPNDIBFHD cb)
        {
            if (desactivado || dentro) return;
            try { if (SubHook.QuiereDuracion(id)) Envolver(ref flags, ref cb); } catch (Exception ex) { Fallo(ex); }
        }

        private static void Envolver(ref uint flags, ref CACKKPBNJEL.MJMPNDIBFHD cb)
        {
            if (cb != null && cb.Target is Envoltorio) return;
            var e = new Envoltorio(cb, flags);
            cb = new CACKKPBNJEL.MJMPNDIBFHD(e.Invoke);
            flags |= AK_Duration;
        }
    }

    public class SubtitleView : MonoBehaviour
    {
        public static bool Oculto;
        private class Linea { public string Texto; public float Hasta; }
        private readonly List<Linea> lineas = new List<Linea>();
        private Canvas canvas;
        private Text texto;
        private RectTransform panel;
        private bool modoVR;
        private Camera cam;
        private float proximaBusqueda;

        // La cámara de las gafas: la activa de mayor profundidad que pinta en pantalla (no en una textura).
        // Camera.main no sirve siempre: en algunas secuencias (registro del capitán) la cámara del jugador no lleva esa etiqueta.
        private void BuscarCamara()
        {
            proximaBusqueda = Time.unscaledTime + 1f;
            Camera mejor = null;
            foreach (var c in Camera.allCameras)
            {
                if (!c.isActiveAndEnabled || c.targetTexture != null || c.orthographic) continue;   // las ortográficas son de interfaz plana
                if (mejor == null || c.depth > mejor.depth) mejor = c;
            }
            if (mejor == null) mejor = Camera.main;
            if (mejor != cam && mejor != null)
            {
                bool primera = cam == null;
                cam = mejor;
                // Cada cámara solo pinta algunas capas: el panel se pasa a una que esta cámara sí dibuje
                int capa = 0;
                if ((cam.cullingMask & (1 << 5)) != 0) capa = 5;            // "UI" si la pinta
                else if ((cam.cullingMask & 1) != 0) capa = 0;              // "Default"
                else for (int b = 0; b < 32; b++) if ((cam.cullingMask & (1 << b)) != 0) { capa = b; break; }
                foreach (var t in canvas.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = capa;
                if (SubHook.CfgB("RegistrarEventos", false)) SubHook.Log("Cámara: " + cam.name + " (prof. " + cam.depth + ", capa " + capa + ")");
                if (primera) canvas.transform.position = cam.transform.position + cam.transform.forward * SubHook.CfgF("DistanciaVR", 1.6f);
            }
        }

        public void Mostrar(string t, float seg)
        {
            if (lineas.Count > 0 && lineas[lineas.Count - 1].Texto == t) { lineas[lineas.Count - 1].Hasta = Time.unscaledTime + seg; return; }
            lineas.Add(new Linea { Texto = t, Hasta = Time.unscaledTime + seg });
            int max = (int)Mathf.Max(1f, SubHook.CfgF("SubtitulosSimultaneos", 2f));
            while (lineas.Count > max) lineas.RemoveAt(0);
            Refrescar();
        }

        private static bool VR()
        {
            try { return UnityEngine.VR.VRSettings.enabled && UnityEngine.VR.VRDevice.isPresent; } catch { return false; }
        }

        private void Construir()
        {
            if (canvas != null) Destroy(canvas.gameObject);
            modoVR = VR();
            var go = new GameObject("SubtitulosCanvas");
            go.transform.SetParent(transform, false);
            canvas = go.AddComponent<Canvas>();
            canvas.sortingOrder = 32000;

            var pgo = new GameObject("Panel");
            pgo.transform.SetParent(go.transform, false);
            panel = pgo.AddComponent<RectTransform>();
            var fondo = pgo.AddComponent<Image>();
            fondo.color = new Color(0f, 0f, 0f, 0.6f);
            fondo.raycastTarget = false;

            var tgo = new GameObject("Texto");
            tgo.transform.SetParent(pgo.transform, false);
            var trt = tgo.AddComponent<RectTransform>();
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(16, 8); trt.offsetMax = new Vector2(-16, -8);
            texto = tgo.AddComponent<Text>();
            texto.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            texto.alignment = TextAnchor.MiddleCenter;
            texto.horizontalOverflow = HorizontalWrapMode.Wrap;
            texto.verticalOverflow = VerticalWrapMode.Overflow;
            texto.color = Color.white;
            texto.raycastTarget = false;
            tgo.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.9f);

            int tam = (int)SubHook.CfgF("TamanoLetra", 34f);
            var crt = go.GetComponent<RectTransform>();
            if (modoVR)
            {
                canvas.renderMode = RenderMode.WorldSpace;
                float ancho = SubHook.CfgF("AnchoVR", 1.3f) * 1000f;     // 1 unidad = 1 mm
                crt.sizeDelta = new Vector2(ancho, 400);
                crt.localScale = Vector3.one * 0.001f;
                panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
                panel.sizeDelta = new Vector2(ancho, 160);
                texto.fontSize = tam + 10;
            }
            else
            {
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                var sc = go.AddComponent<CanvasScaler>();
                sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                sc.referenceResolution = new Vector2(1920, 1080);
                panel.anchorMin = new Vector2(0.15f, 0.04f);
                panel.anchorMax = new Vector2(0.85f, 0.04f);
                panel.pivot = new Vector2(0.5f, 0f);
                panel.sizeDelta = new Vector2(0, 140);
                texto.fontSize = tam;
            }
            Refrescar();
        }

        private void Refrescar()
        {
            if (canvas == null) return;
            bool hay = lineas.Count > 0 && !Oculto;
            panel.gameObject.SetActive(hay);
            if (!hay) return;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < lineas.Count; i++) { if (i > 0) sb.Append('\n'); sb.Append(lineas[i].Texto); }
            texto.text = sb.ToString();
            panel.sizeDelta = new Vector2(panel.sizeDelta.x, Mathf.Max(60f, texto.preferredHeight + 20f));
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F8))
            {
                Oculto = !Oculto;
                SubHook.Log("Subtítulos " + (Oculto ? "ocultos" : "visibles"));
                Refrescar();
            }
        }

        private void LateUpdate()
        {
            if (canvas == null || modoVR != VR()) Construir();
            bool cambio = false;
            for (int i = lineas.Count - 1; i >= 0; i--)
                if (Time.unscaledTime > lineas[i].Hasta) { lineas.RemoveAt(i); cambio = true; }
            if (cambio) Refrescar();
            if (!modoVR || lineas.Count == 0) return;
            if (cam == null || !cam.isActiveAndEnabled || Time.unscaledTime > proximaBusqueda) BuscarCamara();
            if (cam == null) return;
            var c = cam.transform;
            Vector3 pos = c.position + c.forward * SubHook.CfgF("DistanciaVR", 1.6f) + Vector3.up * SubHook.CfgF("AlturaVR", -0.35f);
            canvas.transform.position = Vector3.Lerp(canvas.transform.position, pos, 0.25f);
            canvas.transform.rotation = Quaternion.LookRotation(canvas.transform.position - c.position, Vector3.up);
        }
    }
}
