// Copyright (c) 2026 César Sandín - Licencia MIT (ver LICENSE)
// Instalador de la traducción al español y los subtítulos de Star Trek: Bridge Crew (Steam, PC).
// No incluye ningún archivo del juego: genera el texto en español a partir del english.txt del
// jugador y parchea en su propia copia de Assembly-CSharp.dll los métodos PostEvent de Wwise.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Mono.Cecil;
using Mono.Cecil.Cil;

[assembly: AssemblyTitle("Star Trek: Bridge Crew en español")]
[assembly: AssemblyProduct("STBC Traducción ES")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace StbcEs
{
    // ------------------------------------------------------------------ lógica
    public class Instalador
    {
        public string Juego;
        public Action<string> Log = s => Console.WriteLine(s);

        string Loc { get { return Path.Combine(Juego, @"stbc_Data\StreamingAssets\Localization".Replace('\\', Path.DirectorySeparatorChar)); } }
        string Managed { get { return Path.Combine(Juego, @"stbc_Data\Managed".Replace('\\', Path.DirectorySeparatorChar)); } }
        string Carpeta { get { return Path.Combine(Juego, "Traduccion_ES"); } }
        string CarpetaSubs { get { return Path.Combine(Carpeta, "subtitulos"); } }
        string BackupTexto { get { return Path.Combine(Carpeta, "english_original.txt"); } }
        string BackupDll { get { return Path.Combine(CarpetaSubs, "Assembly-CSharp.original.dll"); } }

        public static bool EsCarpetaJuego(string d)
        {
            return d != null && File.Exists(Path.Combine(d, "stbc.exe")) &&
                   File.Exists(Path.Combine(Path.Combine(Path.Combine(Path.Combine(d, "stbc_Data"), "StreamingAssets"), "Localization"), "english.txt"));
        }

        public static string Detectar()
        {
            var libs = new List<string>();
            try
            {
                foreach (var k in new[] { @"HKEY_CURRENT_USER\Software\Valve\Steam|SteamPath", @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam|InstallPath", @"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam|InstallPath" })
                {
                    var p = k.Split('|');
                    var v = Registry.GetValue(p[0], p[1], null) as string;
                    if (!string.IsNullOrEmpty(v)) libs.Add(v.Replace('/', '\\'));
                }
            }
            catch { }
            foreach (var steam in libs.ToArray())
            {
                try
                {
                    var vdf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
                    if (!File.Exists(vdf)) continue;
                    foreach (var l in File.ReadAllLines(vdf))
                    {
                        var t = l.Trim();
                        if (!t.StartsWith("\"path\"")) continue;
                        var partes = t.Split('"');
                        if (partes.Length >= 4) libs.Add(partes[3].Replace(@"\\", @"\"));
                    }
                }
                catch { }
            }
            foreach (var d in DriveInfo.GetDrives())
                try { if (d.IsReady) libs.Add(Path.Combine(d.RootDirectory.FullName, "SteamLibrary")); } catch { }
            foreach (var lib in libs.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var c = Path.Combine(lib, @"steamapps\common\Star Trek Bridge Crew");
                if (EsCarpetaJuego(c)) return c;
            }
            return null;
        }

        static byte[] Recurso(string nombre)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(nombre))
            using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
        }

        static string Sha256(string f)
        {
            using (var h = SHA256.Create()) using (var s = File.OpenRead(f))
                return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
        }

        static Dictionary<string, string> Traducciones()
        {
            var d = new Dictionary<string, string>();
            using (var r = new StreamReader(new MemoryStream(Recurso("es.tsv")), new UTF8Encoding(false)))
            {
                string l;
                while ((l = r.ReadLine()) != null)
                {
                    int i = l.IndexOf('\t');
                    if (i > 0) d[l.Substring(0, i)] = l.Substring(i + 1);
                }
            }
            return d;
        }

        public static bool JuegoAbierto()
        {
            try { return Process.GetProcessesByName("stbc").Length > 0; } catch { return false; }
        }

        // ---------- traducción
        // Explica qué es Traduccion_ES a quien la encuentre dentro del juego
        public static void Leeme(string juego)
        {
            var c = Path.Combine(juego, "Traduccion_ES");
            Directory.CreateDirectory(c);
            File.WriteAllText(Path.Combine(c, "LEEME.txt"),
                "Esta carpeta la crea el instalador de la traducción al español de Star Trek: Bridge Crew.\r\n\r\n" +
                "Contiene las copias de los archivos ORIGINALES en inglés (textos, código y voces) y los ajustes de los subtítulos.\r\n\r\n" +
                "- Mientras tengas la traducción o el doblaje instalados, NO la borres: hace falta para volver al inglés.\r\n" +
                "- Después de pulsar «Desinstalar» ya no hace falta y puedes borrarla. Si vuelves a instalar, se crea sola.\r\n\r\n" +
                Info.Repositorio + "\r\n", new UTF8Encoding(true));
        }

        public void InstalarTraduccion()
        {
            Leeme(Juego);
            string actual = Path.Combine(Loc, "english.txt");
            var es = Traducciones();

            if (!File.Exists(BackupTexto))
            {
                // No guardar como «original» un fichero que ya esté en español
                int iguales = 0, total = 0;
                foreach (var l in File.ReadAllLines(actual, Encoding.UTF8))
                {
                    var p = l.Split(new[] { '\t' }, 3);
                    string t;
                    if (p.Length == 3 && es.TryGetValue(p[0], out t) && p[2].Length > 3) { total++; if (t == p[2] && Regex(t)) iguales++; }
                }
                if (total > 0 && iguales > total / 3)
                    throw new Exception("El english.txt del juego ya parece estar en español y no hay copia del original. Usa «Verificar integridad de los archivos» en Steam y vuelve a instalar.");
                File.Copy(actual, BackupTexto);
                Log("Copia de seguridad de los textos en inglés: Traduccion_ES\\english_original.txt");
            }

            var bytes = File.ReadAllBytes(BackupTexto);
            bool bom = bytes.Length > 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            var lineas = Encoding.UTF8.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0)).Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            int traducidas = 0, sin = 0;
            var sb = new StringBuilder();
            for (int n = 0; n < lineas.Length; n++)
            {
                var l = lineas[n];
                if (n == lineas.Length - 1 && l.Length == 0) break;
                var p = l.Split(new[] { '\t' }, 3);
                string t;
                if (p.Length == 3 && es.TryGetValue(p[0], out t)) { l = p[0] + "\t" + p[1] + "\t" + t; traducidas++; }
                else if (p.Length == 3) sin++;
                sb.Append(l).Append("\r\n");
            }
            var salida = new UTF8Encoding(bom).GetPreamble().Concat(new UTF8Encoding(false).GetBytes(sb.ToString())).ToArray();
            File.WriteAllBytes(actual, salida);
            File.WriteAllBytes(Path.Combine(Loc, "englishus.txt"), salida);
            Log("Traducción aplicada: " + traducidas + " textos" + (sin > 0 ? " (" + sin + " sin traducción, se quedan en inglés)" : "") + ".");
            Log("En el juego, deja el idioma en «Inglés».");
        }

        static bool Regex(string t) { return t.IndexOfAny("áéíóúñ¿¡".ToCharArray()) >= 0; }

        // ---------- subtítulos
        static TypeDefinition TipoWwise(ModuleDefinition m)
        {
            foreach (var n in new[] { "AkSoundEngine", "EHGCBBNIJLI" })
            {
                var t = m.GetType(n);
                if (t != null && t.Methods.Any(x => x.Name == "PostEvent")) return t;
            }
            return m.Types.FirstOrDefault(t => t.Name != "WwiseSoundUtil" &&
                t.Methods.Count(x => x.Name == "PostEvent" && x.IsStatic && x.Parameters.Count > 0) >= 6);
        }

        public static int Parchear(string origen, string destino)
        {
            var res = new DefaultAssemblyResolver();
            res.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(origen)));
            res.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(destino)));
            using (var asm = AssemblyDefinition.ReadAssembly(origen, new ReaderParameters { AssemblyResolver = res, InMemory = true }))
            {
                var m = asm.MainModule;
                if (m.AssemblyReferences.Any(r => r.Name == "SubtitulosHook"))
                    throw new Exception("Ese Assembly-CSharp.dll ya está parcheado.");
                var t = TipoWwise(m);
                if (t == null) throw new Exception("No encuentro el motor de sonido (Wwise) en Assembly-CSharp.dll. ¿Es otra versión del juego?");

                var hookAsm = new AssemblyNameReference("SubtitulosHook", new Version(0, 0, 0, 0));
                m.AssemblyReferences.Add(hookAsm);
                var hookType = new TypeReference("SubtitulosHook", "SubHook", m, hookAsm);
                var mStr = new MethodReference("Str", m.TypeSystem.Void, hookType); mStr.Parameters.Add(new ParameterDefinition(m.TypeSystem.String));
                var mId = new MethodReference("Id", m.TypeSystem.Void, hookType); mId.Parameters.Add(new ParameterDefinition(m.TypeSystem.UInt32));
                var wwiseType = new TypeReference("SubtitulosHook", "Wwise", m, hookAsm);

                int n = 0;
                foreach (var me in t.Methods.Where(x => x.Name == "PostEvent" && x.IsStatic && x.HasBody && x.Parameters.Count > 0))
                {
                    var p0 = me.Parameters[0].ParameterType.FullName;
                    var dst = p0 == "System.String" ? mStr : p0 == "System.UInt32" ? mId : null;
                    if (dst == null) continue;
                    var il = me.Body.GetILProcessor();
                    var primera = me.Body.Instructions[0];
                    il.InsertBefore(primera, il.Create(OpCodes.Ldarg_0));
                    il.InsertBefore(primera, il.Create(OpCodes.Call, dst));
                    n++;

                    // Aviso de duración de Wwise: dice qué grabación concreta suena (también en los eventos
                    // aleatorios) y cuánto dura. Se pide antes de la llamada del subtítulo.
                    bool esStr = p0 == "System.String";
                    var ps = me.Parameters;
                    var inicio = me.Body.Instructions[0];
                    if (ps.Count >= 4 && ps[2].ParameterType.FullName == "System.UInt32" && ps[3].ParameterType.Resolve() != null
                        && ps[3].ParameterType.Resolve().BaseType != null && ps[3].ParameterType.Resolve().BaseType.FullName == "System.MulticastDelegate")
                    {
                        // Sobrecarga completa: Wwise.Env(nombre|id, ref flags, ref callback)
                        var env = new MethodReference(esStr ? "EnvS" : "EnvI", m.TypeSystem.Void, wwiseType);
                        env.Parameters.Add(new ParameterDefinition(ps[0].ParameterType));
                        env.Parameters.Add(new ParameterDefinition(new ByReferenceType(m.TypeSystem.UInt32)));
                        env.Parameters.Add(new ParameterDefinition(new ByReferenceType(ps[3].ParameterType)));
                        il.InsertBefore(inicio, il.Create(OpCodes.Ldarg_0));
                        il.InsertBefore(inicio, il.Create(OpCodes.Ldarga, ps[2]));
                        il.InsertBefore(inicio, il.Create(OpCodes.Ldarga, ps[3]));
                        il.InsertBefore(inicio, il.Create(OpCodes.Call, env));
                    }
                    else if ((ps.Count == 2 || ps.Count == 3) && ps[1].ParameterType.Name == "GameObject"
                        && (ps.Count == 2 || ps[2].ParameterType.FullName == "System.UInt32"))
                    {
                        // Sobrecarga simple: si Wwise.Redir la relanza con aviso, se devuelve su playingID
                        var red = new MethodReference(esStr ? "RedirS" : "RedirI", m.TypeSystem.UInt32, wwiseType);
                        red.Parameters.Add(new ParameterDefinition(ps[0].ParameterType));
                        red.Parameters.Add(new ParameterDefinition(ps[1].ParameterType));
                        red.Parameters.Add(new ParameterDefinition(m.TypeSystem.UInt32));
                        var pop = il.Create(OpCodes.Pop);
                        il.InsertBefore(inicio, il.Create(OpCodes.Ldarg_0));
                        il.InsertBefore(inicio, il.Create(OpCodes.Ldarg_1));
                        il.InsertBefore(inicio, ps.Count == 3 ? il.Create(OpCodes.Ldarg_2) : il.Create(OpCodes.Ldc_I4_0));
                        il.InsertBefore(inicio, il.Create(OpCodes.Call, red));
                        il.InsertBefore(inicio, il.Create(OpCodes.Dup));
                        il.InsertBefore(inicio, il.Create(OpCodes.Brfalse, pop));
                        il.InsertBefore(inicio, il.Create(OpCodes.Ret));
                        il.InsertBefore(inicio, pop);
                    }
                }
                if (n == 0) throw new Exception("No se encontraron métodos PostEvent que parchear.");
                asm.Write(destino);
                return n;
            }
        }

        public void InstalarSubtitulos()
        {
            Leeme(Juego);
            Directory.CreateDirectory(CarpetaSubs);
            string dll = Path.Combine(Managed, "Assembly-CSharp.dll");
            if (!File.Exists(BackupDll))
            {
                using (var a = AssemblyDefinition.ReadAssembly(dll))
                    if (a.MainModule.AssemblyReferences.Any(r => r.Name == "SubtitulosHook"))
                        throw new Exception("Assembly-CSharp.dll ya está parcheado y no hay copia del original. Usa «Verificar integridad de los archivos» en Steam y vuelve a instalar.");
                File.Copy(dll, BackupDll);
                Log("Copia de seguridad del código original: Traduccion_ES\\subtitulos\\Assembly-CSharp.original.dll");
            }
            var sha = Sha256(BackupDll);
            if (sha != Info.ShaOriginal)
                Log("Aviso: tu Assembly-CSharp.dll no es la versión con la que se probó el parche. Se intentará igualmente.");

            string tmp = dll + ".nuevo";
            int n = Parchear(BackupDll, tmp);
            File.Copy(tmp, dll, true);
            File.Delete(tmp);
            File.WriteAllBytes(Path.Combine(Managed, "SubtitulosHook.dll"), Recurso("SubtitulosHook.dll"));
            string ini = Path.Combine(CarpetaSubs, "subtitulos.ini");
            if (!File.Exists(ini)) File.WriteAllBytes(ini, Recurso("subtitulos.ini"));
            else AnadirClavesNuevas(ini);
            File.WriteAllBytes(Path.Combine(CarpetaSubs, "voces_es.tsv"), Recurso("voces_es.tsv"));
            if (!File.Exists(BackupTexto)) File.Copy(Path.Combine(Loc, "english.txt"), BackupTexto);
            Log("Subtítulos activados (" + n + " puntos de enganche). F8 los oculta o muestra.");
        }

        // Un subtitulos.ini de una versión anterior se conserva (tiene los ajustes del jugador); solo se le añaden las claves nuevas
        static void AnadirClavesNuevas(string ini)
        {
            var actual = File.ReadAllText(ini);
            var extra = new StringBuilder();
            foreach (var par in new[] {
                new[] { "DuracionReal", "# Usa la duración real de cada voz (aviso de Wwise) y subtitula también las respuestas de la tripulación\r\nDuracionReal = true" },
                new[] { "CharlaDeFondo", "# Subtitula también las conversaciones de fondo del puente\r\nCharlaDeFondo = false" } })
                if (actual.IndexOf(par[0], StringComparison.OrdinalIgnoreCase) < 0) extra.Append(par[1] + "\r\n");
            if (extra.Length == 0) return;
            int i = actual.IndexOf("[Hablantes]", StringComparison.OrdinalIgnoreCase);
            actual = i >= 0 ? actual.Substring(0, i) + extra + "\r\n" + actual.Substring(i) : actual + "\r\n" + extra;
            File.WriteAllText(ini, actual, new UTF8Encoding(false));
        }

        // ---------- desinstalar
        public void Desinstalar()
        {
            new Doblaje { Juego = Juego, Log = Log }.Quitar();
            if (File.Exists(BackupTexto))
            {
                File.Copy(BackupTexto, Path.Combine(Loc, "english.txt"), true);
                File.Copy(BackupTexto, Path.Combine(Loc, "englishus.txt"), true);
                Log("Textos en inglés restaurados.");
            }
            else Log("No hay copia de los textos originales (la traducción no estaba instalada).");

            if (File.Exists(BackupDll))
            {
                File.Copy(BackupDll, Path.Combine(Managed, "Assembly-CSharp.dll"), true);
                Log("Assembly-CSharp.dll original restaurado.");
            }
            else Log("No hay copia del Assembly-CSharp.dll original (los subtítulos no estaban instalados).");

            var hook = Path.Combine(Managed, "SubtitulosHook.dll");
            if (File.Exists(hook)) { File.Delete(hook); Log("SubtitulosHook.dll eliminado."); }
            Log("Listo: el juego vuelve a estar como el original, en inglés. La carpeta Traduccion_ES ya no hace falta y puedes borrarla; si vuelves a instalar, se crea sola.");
        }

        public string Estado()
        {
            try
            {
                bool trad = File.Exists(BackupTexto) && File.ReadAllText(Path.Combine(Loc, "english.txt"), Encoding.UTF8).Contains("Flota Estelar");
                bool subs = File.Exists(Path.Combine(Managed, "SubtitulosHook.dll"));
                if (subs) using (var a = AssemblyDefinition.ReadAssembly(Path.Combine(Managed, "Assembly-CSharp.dll")))
                    subs = a.MainModule.AssemblyReferences.Any(r => r.Name == "SubtitulosHook");
                bool dob = new Doblaje { Juego = Juego }.Instalado;
                return "Textos: " + (trad ? "instalados" : "no") + "   ·   Subtítulos: " + (subs ? "instalados" : "no") + "   ·   Doblaje: " + (dob ? "instalado" : "no");
            }
            catch (Exception e) { return "Estado desconocido: " + e.Message; }
        }
    }

    // ------------------------------------------------------------------ ventana
    public class Ventana : Form
    {
        TextBox ruta = new TextBox(), log = new TextBox();
        CheckBox chkTrad = new CheckBox(), chkSubs = new CheckBox();
        Button bInstalar = new Button(), bDesinstalar = new Button(), bBuscar = new Button(), bIni = new Button();
        Button bDoblar = new Button(), bIngles = new Button();
        ProgressBar barra = new ProgressBar();
        Label estado = new Label();

        public Ventana()
        {
            Text = "Star Trek: Bridge Crew en español " + Info.Version;
            Font = new Font("Segoe UI", 9.5f);
            ClientSize = new Size(620, 548);
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var titulo = new Label { Text = "Traducción, subtítulos y doblaje en español", Font = new Font("Segoe UI", 14f, FontStyle.Bold), AutoSize = true, Location = new Point(16, 12) };
            var sub = new Label { Text = "Traducción no oficial de fans. No incluye archivos del juego: se aplica sobre tu copia de Steam.", AutoSize = true, Location = new Point(18, 44), ForeColor = Color.DimGray };
            var lr = new Label { Text = "Carpeta del juego:", AutoSize = true, Location = new Point(18, 78) };
            ruta.SetBounds(18, 98, 490, 26);
            bBuscar.Text = "Buscar…"; bBuscar.SetBounds(514, 96, 88, 28);
            bBuscar.Click += (s, e) => { using (var f = new FolderBrowserDialog { Description = "Elige la carpeta «Star Trek Bridge Crew»" }) if (f.ShowDialog() == DialogResult.OK) { ruta.Text = f.SelectedPath; Refrescar(); } };
            ruta.TextChanged += (s, e) => Refrescar();

            chkTrad.Text = "Textos en español (menús, interfaz, misiones)"; chkTrad.Checked = true; chkTrad.SetBounds(18, 134, 400, 24);
            chkSubs.Text = "Subtítulos en español para las voces"; chkSubs.Checked = true; chkSubs.SetBounds(18, 158, 400, 24);

            bInstalar.Text = "Instalar"; bInstalar.SetBounds(18, 192, 130, 34); bInstalar.Font = new Font(Font, FontStyle.Bold);
            bDesinstalar.Text = "Desinstalar"; bDesinstalar.SetBounds(156, 192, 130, 34);
            bIni.Text = "Ajustes de subtítulos…"; bIni.SetBounds(294, 192, 180, 34);
            bInstalar.Click += (s, e) => Ejecutar(true);
            bDesinstalar.Click += (s, e) => Ejecutar(false);
            bIni.Click += (s, e) =>
            {
                var ini = Path.Combine(ruta.Text, @"Traduccion_ES\subtitulos\subtitulos.ini");
                if (File.Exists(ini)) Process.Start("notepad.exe", "\"" + ini + "\"");
                else MessageBox.Show("Instala primero los subtítulos.", Text);
            };

            // Doblaje: se descarga aparte, en un .zip
            var ld = new Label { Text = "Doblaje (opcional): elige un .zip descargado o creado con el estudio, sin descomprimir.", AutoSize = true, Location = new Point(18, 240) };
            bDoblar.Text = "Instalar doblaje…"; bDoblar.SetBounds(18, 262, 160, 34);
            bIngles.Text = "Volver a voces en inglés"; bIngles.SetBounds(186, 262, 190, 34);
            barra.SetBounds(388, 268, 214, 22); barra.Visible = false;
            bDoblar.Click += (s, e) =>
            {
                using (var f = new OpenFileDialog { Title = "Elige el .zip del doblaje", Filter = "Doblaje (*.zip)|*.zip" })
                    if (f.ShowDialog() == DialogResult.OK) { var zip = f.FileName; Tarea(d1 => d1.Instalar(zip), "¡Listo! Ya puedes abrir el juego."); }
            };
            bIngles.Click += (s, e) => Tarea(d1 => { if (d1.Instalado) d1.Quitar(); else d1.Log("No hay ningún doblaje instalado."); }, null);
            Controls.AddRange(new Control[] { ld, bDoblar, bIngles, barra });

            estado.SetBounds(18, 306, 590, 22); estado.ForeColor = Color.DarkSlateBlue;
            log.Multiline = true; log.ReadOnly = true; log.ScrollBars = ScrollBars.Vertical; log.SetBounds(18, 332, 584, 160); log.BackColor = Color.White;

            Controls.AddRange(new Control[] { titulo, sub, lr, ruta, bBuscar, chkTrad, chkSubs, bInstalar, bDesinstalar, bIni, estado, log });

            var cred = new LinkLabel { Text = "Hecho por " + Info.Autor + " con ayuda de Claude (Anthropic) · descarga oficial", AutoSize = true, Location = new Point(18, 504) };
            cred.LinkClicked += (s, e) => { try { Process.Start(Info.Repositorio); } catch { } };
            Controls.Add(cred);
            var aviso = new Label { Text = "Traducción no oficial, sin relación con Ubisoft, Red Storm ni CBS/Paramount.", AutoSize = true, ForeColor = Color.Gray, Font = new Font("Segoe UI", 8f) };
            aviso.Location = new Point(18, 522);
            Controls.Add(aviso);

            var d = Instalador.Detectar();
            if (d != null) { ruta.Text = d; Escribir("Juego encontrado en: " + d); }
            else Escribir("No he encontrado el juego automáticamente. Pulsa «Buscar…» y elige su carpeta.");
            Refrescar();
        }

        void Escribir(string s) { log.AppendText(s + Environment.NewLine); }

        void Refrescar()
        {
            bool ok = Instalador.EsCarpetaJuego(ruta.Text);
            bInstalar.Enabled = bDesinstalar.Enabled = bDoblar.Enabled = bIngles.Enabled = ok;
            estado.Text = ok ? new Instalador { Juego = ruta.Text }.Estado() : "Esa carpeta no parece la de Star Trek: Bridge Crew (falta stbc.exe).";
        }

        bool ocupado;
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (ocupado && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; MessageBox.Show("Espera a que termine.", Text); }
            base.OnFormClosing(e);
        }

        // El doblaje tarda un par de minutos: va en otro hilo para que la ventana siga respondiendo
        void Tarea(Action<Doblaje> que, string alAcabar)
        {
            if (Instalador.JuegoAbierto()) { MessageBox.Show("Cierra el juego antes de continuar.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            Escribir("");
            ocupado = true;
            var botones = new Control[] { bInstalar, bDesinstalar, bBuscar, bIni, bDoblar, bIngles, ruta, chkTrad, chkSubs };
            foreach (var b in botones) b.Enabled = false;
            barra.Value = 0; barra.Visible = true;
            int antes = -1;
            var d = new Doblaje { Juego = ruta.Text };
            d.Log = s => Invoke((Action)(() => Escribir(s)));
            d.Progreso = p => { if (p != antes) { antes = p; Invoke((Action)(() => barra.Value = p)); } };
            new Thread(() =>
            {
                string fin = alAcabar;
                try { que(d); }
                catch (UnauthorizedAccessException) { fin = "ERROR: sin permiso para escribir en la carpeta del juego. Ejecuta el instalador como administrador."; }
                catch (Exception e) { fin = "ERROR: " + e.Message; }
                Invoke((Action)(() =>
                {
                    ocupado = false;
                    if (fin != null) Escribir(fin);
                    barra.Visible = false;
                    foreach (var b in botones) b.Enabled = true;
                    Refrescar();
                }));
            }) { IsBackground = true }.Start();
        }

        void Ejecutar(bool instalar)
        {
            if (Instalador.JuegoAbierto()) { MessageBox.Show("Cierra el juego antes de continuar.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (instalar && !chkTrad.Checked && !chkSubs.Checked) return;
            Cursor = Cursors.WaitCursor; Enabled = false;
            var ins = new Instalador { Juego = ruta.Text, Log = Escribir };
            try
            {
                Escribir("");
                if (!instalar) ins.Desinstalar();
                else
                {
                    if (chkTrad.Checked) ins.InstalarTraduccion();
                    if (chkSubs.Checked) { Escribir("Parcheando los subtítulos (puede tardar unos segundos)…"); Application.DoEvents(); ins.InstalarSubtitulos(); }
                    Escribir("¡Instalación completada! Ya puedes abrir el juego.");
                }
            }
            catch (UnauthorizedAccessException) { Escribir("ERROR: sin permiso para escribir en la carpeta del juego. Ejecuta el instalador como administrador."); }
            catch (Exception e) { Escribir("ERROR: " + e.Message); }
            finally { Cursor = Cursors.Default; Enabled = true; Refrescar(); }
        }
    }

    // ------------------------------------------------------------------ arranque
    public static class Programa
    {
        [STAThread]
        public static int Main(string[] args)
        {
            // Mono.Cecil va incrustado en el .exe
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
            {
                if (!e.Name.StartsWith("Mono.Cecil")) return null;
                using (var st = Assembly.GetExecutingAssembly().GetManifestResourceStream("Mono.Cecil.dll"))
                using (var m = new MemoryStream()) { st.CopyTo(m); return Assembly.Load(m.ToArray()); }
            };
            return Arrancar(args);
        }

        static int Arrancar(string[] args)
        {
            // Modo consola (para pruebas): instalador.exe --instalar|--desinstalar|--quitar-doblaje <carpeta>  o  --doblar <carpeta> <zip>
            if (args.Length >= 2 && args[0].StartsWith("--"))
            {
                var ins = new Instalador { Juego = args[1] };
                try
                {
                    if (args[0] == "--instalar") { ins.InstalarTraduccion(); ins.InstalarSubtitulos(); }
                    else if (args[0] == "--desinstalar") ins.Desinstalar();
                    else if (args[0] == "--doblar" && args.Length == 3) new Doblaje { Juego = args[1] }.Instalar(args[2]);
                    else if (args[0] == "--quitar-doblaje") new Doblaje { Juego = args[1] }.Quitar();
                    Console.WriteLine(ins.Estado());
                    return 0;
                }
                catch (Exception e) { Console.WriteLine("ERROR: " + e); return 1; }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Ventana());
            return 0;
        }
    }
}
