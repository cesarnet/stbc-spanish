// Copyright (c) 2026 César Sandín - Licencia MIT (ver LICENSE)
// Mete un doblaje (.zip con <PERSONAJE>/<mediaID>.flac o .wav) en los bancos de voces de Wwise.
// Los bancos originales se guardan la primera vez en Traduccion_ES\voces. Cada .zip cambia solo
// las voces que trae: las demás se quedan como estén (en inglés o con el doblaje que hubiera).
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace StbcEs
{
    public class Doblaje
    {
        const int SR = 48000;
        static readonly string[] Bancos = { "VO.bnk", "Quasar_VO.bnk" };
        // SHA-256 de los bancos de la versión de Steam probada
        static readonly string[] Originales = {
            "a776fc5c16b725e7fe64307e1805732518ed61e3e8f8092aeaa21d5df6b59074",
            "b9eb927375681fea665b953058d01f3b70525a3456dca842b3ba819678095449" };

        public string Juego;
        public Action<string> Log = s => Console.WriteLine(s);
        public Action<int> Progreso = p => { };   // 0-100

        static string Unir(params string[] p) { return Path.Combine(p); }
        string Actual(int b) { return Unir(Juego, "stbc_Data", "StreamingAssets", "Audio", "GeneratedSoundBanks", "Windows", "English(US)", Bancos[b]); }
        string Copia(int b) { return Unir(Juego, "Traduccion_ES", "voces", Bancos[b].Replace(".bnk", ".original.bnk")); }

        public bool Instalado
        {
            get
            {
                for (int b = 0; b < 2; b++)
                    if (File.Exists(Copia(b)) && File.Exists(Actual(b)) && new FileInfo(Copia(b)).Length != new FileInfo(Actual(b)).Length) return true;
                return false;
            }
        }

        static void Sustituir(string tmp, string destino)
        {
            if (File.Exists(destino)) File.Replace(tmp, destino, null); else File.Move(tmp, destino);
        }

        // Copia a un .tmp calculando el hash y renombra: el destino nunca queda a medias
        static string Copiar(string origen, string destino, string esperado)
        {
            string tmp = destino + ".tmp", h;
            try
            {
                using (var sha = SHA256.Create())
                {
                    using (var i = File.OpenRead(origen)) using (var o = File.Create(tmp))
                    using (var c = new CryptoStream(o, sha, CryptoStreamMode.Write))
                        i.CopyTo(c, 1 << 20);
                    h = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
                }
                if (esperado == null || h == esperado) Sustituir(tmp, destino);
                return h;
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }

        void Espacio(long necesario)
        {
            long libre;
            try { libre = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Juego))).AvailableFreeSpace; } catch { return; }
            if (libre < necesario)
                throw new Exception(string.Format("Hacen falta {0:0.0} GB libres en la unidad del juego y hay {1:0.0} GB.", necesario / 1e9, libre / 1e9));
        }

        public void Quitar()
        {
            for (int b = 0; b < 2; b++)
                if (File.Exists(Copia(b)) && File.Exists(Actual(b)) && new FileInfo(Copia(b)).Length != new FileInfo(Actual(b)).Length)
                {
                    Copiar(Copia(b), Actual(b), Originales[b]);
                    Log("Voces originales restauradas: " + Bancos[b]);
                }
            for (int b = 0; b < 2; b++)
                if (File.Exists(Copia(b)) && File.Exists(Actual(b)) && new FileInfo(Copia(b)).Length != new FileInfo(Actual(b)).Length)
                    throw new Exception("La copia de seguridad de " + Bancos[b] + " está dañada. Recupera las voces con «Verificar integridad de los archivos» en Steam.");
        }

        public void Instalar(string rutaZip)
        {
            using (var zip = ZipFile.OpenRead(rutaZip))
            {
                var voces = new Dictionary<uint, ZipArchiveEntry>();
                foreach (var e in zip.Entries)
                {
                    var m = Regex.Match(e.Name, @"^(\d{1,10})\.(flac|wav)$", RegexOptions.IgnoreCase);
                    uint id;
                    if (!m.Success || !uint.TryParse(m.Groups[1].Value, out id)) continue;
                    if (voces.ContainsKey(id)) throw new Exception("Ese .zip contiene más de un doblaje: la voz " + id + " está repetida.");
                    voces[id] = e;
                }
                if (voces.Count == 0) throw new Exception("Ese .zip no es un doblaje: no contiene voces (<PERSONAJE>/<número>.flac o .wav).");
                Log("Doblaje con " + voces.Count + " voces.");
                var porPersonaje = LeerVolumen(zip);
                var volumen = new Dictionary<uint, float>();     // id del audio -> decibelios
                foreach (var v in voces)
                {
                    double db;
                    if (porPersonaje.TryGetValue((Path.GetFileName(Path.GetDirectoryName(v.Value.FullName)) ?? "").ToUpperInvariant(), out db)) volumen[v.Key] = (float)db;
                }

                Instalador.Leeme(Juego);
                Directory.CreateDirectory(Path.GetDirectoryName(Copia(0)));
                long falta = 1300000000;
                for (int b = 0; b < 2; b++) if (!File.Exists(Copia(b))) falta += new FileInfo(Actual(b)).Length;
                Espacio(falta);
                for (int b = 0; b < 2; b++)
                {
                    if (File.Exists(Copia(b))) continue;
                    Log("Guardando las voces originales: " + Bancos[b] + "…");
                    if (Copiar(Actual(b), Copia(b), Originales[b]) != Originales[b])
                        throw new Exception(Bancos[b] + " no es el original de la versión de Steam probada: o ya está doblado, o es otra versión del juego. " +
                            "Usa «Verificar integridad de los archivos» en Steam y vuelve a intentarlo. No se ha tocado nada.");
                }

                bool encima = Instalado;
                Log("Solo cambian las voces que trae el .zip; las demás se quedan como están.");

                int hechas = 0, fallos = 0, total = voces.Count;
                var tmps = new string[2];
                try
                {
                    // Primero se preparan y comprueban los dos bancos; el juego solo cambia si ambos están bien
                    for (int b = 0; b < 2; b++)
                    {
                        Log("Preparando " + Bancos[b] + "…");
                        tmps[b] = Actual(b) + ".tmp";
                        Reconstruir(Copia(b), encima ? Actual(b) : null, tmps[b], volumen, (id, original) =>
                        {
                            ZipArchiveEntry e;
                            if (!voces.TryGetValue(id, out e)) return null;
                            Progreso(Math.Min(100, 100 * (hechas + fallos) / total));
                            try { var w = Convertir(e, original); hechas++; return w; }
                            catch (Exception x)
                            {
                                if (++fallos <= 10) Log("  No se puede usar " + e.FullName + ": " + x.Message);
                                return null;
                            }
                        });
                        Comprobar(Copia(b), tmps[b]);
                    }
                    if (hechas == 0) throw new Exception("Ninguna voz de ese .zip corresponde a este juego. No se ha tocado nada.");
                    for (int b = 0; b < 2; b++) Sustituir(tmps[b], Actual(b));
                }
                finally { foreach (var t in tmps) if (t != null && File.Exists(t)) File.Delete(t); }
                Progreso(100);
                Log("Doblaje instalado: " + hechas + " voces." + (fallos > 0 ? " " + fallos + " no se han podido usar y se quedan como estaban." : ""));
            }
        }

        // volumen.txt (opcional): «PERSONAJE = decibelios», para subir o bajar a alguien respecto a la voz original
        static Dictionary<string, double> LeerVolumen(ZipArchive zip)
        {
            var d = new Dictionary<string, double>();
            var e = zip.Entries.FirstOrDefault(x => x.Name.Equals("volumen.txt", StringComparison.OrdinalIgnoreCase));
            if (e == null || e.Length > 100000) return d;
            using (var r = new StreamReader(e.Open()))
                foreach (Match m in Regex.Matches(r.ReadToEnd(), @"^[ \t]*(\w+)[ \t]*=[ \t]*([+-]?\d+(?:[.,]\d+)?)", RegexOptions.Multiline))
                    d[m.Groups[1].Value.ToUpperInvariant()] = Math.Max(-12, Math.Min(12,
                        double.Parse(m.Groups[2].Value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture)));
            return d;
        }

        // ---------- bancos de Wwise
        class Seccion { public string Tag; public long Pos; public uint Tam; }

        static List<Seccion> Secciones(Stream f)
        {
            var l = new List<Seccion>();
            f.Position = 0;
            var r = new BinaryReader(f);
            while (f.Position + 8 <= f.Length)
            {
                var tag = System.Text.Encoding.ASCII.GetString(r.ReadBytes(4));
                uint n = r.ReadUInt32();
                l.Add(new Seccion { Tag = tag, Pos = f.Position, Tam = n });
                f.Position += n;
            }
            return l;
        }

        static byte[] Leer(Stream f, long pos, int n)
        {
            f.Position = pos;
            var b = new byte[n];
            for (int i = 0; i < n;) { int k = f.Read(b, i, n - i); if (k <= 0) throw new EndOfStreamException("Banco de voces incompleto"); i += k; }
            return b;
        }

        static byte[] Cuerpo(Stream f, List<Seccion> s, string tag) { var x = s.First(y => y.Tag == tag); return Leer(f, x.Pos, (int)x.Tam); }

        static void Poner(byte[] b, int i, uint v) { b[i] = (byte)v; b[i + 1] = (byte)(v >> 8); b[i + 2] = (byte)(v >> 16); b[i + 3] = (byte)(v >> 24); }

        // Recorre los objetos de sonido del HIRC: (posición del tamaño, id del audio)
        static IEnumerable<KeyValuePair<int, uint>> Sonidos(byte[] h)
        {
            for (int i = 4; i + 5 <= h.Length;)
            {
                int l = (int)BitConverter.ToUInt32(h, i + 1);
                if (h[i] == 2) yield return new KeyValuePair<int, uint>(i + 18, BitConverter.ToUInt32(h, i + 14));
                i += 5 + l;
            }
        }

        // Suma decibelios al volumen que el juego da a cada sonido (propiedad 0 de Wwise). Así se sube a un personaje sin comprimir su audio
        static byte[] AjustarVolumen(byte[] h, Dictionary<uint, float> volumen)
        {
            if (volumen.Count == 0) return h;
            var o = new MemoryStream(h.Length + 65536);
            o.Write(h, 0, 4);
            for (int i = 4; i + 5 <= h.Length;)
            {
                int l = (int)BitConverter.ToUInt32(h, i + 1);
                float db;
                if (h[i] != 2 || !volumen.TryGetValue(BitConverter.ToUInt32(h, i + 14), out db)) { o.Write(h, i, 5 + l); i += 5 + l; continue; }
                var ob = new byte[5 + l];
                Array.Copy(h, i, ob, 0, ob.Length);
                // Tras los datos del audio (23 bytes): efectos, bus (4), padre (4), 1 byte y la lista de propiedades (nº, ids, valores)
                int fx = ob[24], p = 25 + (fx > 0 ? 1 + 7 * fx : 0) + 1 + 9, n = ob[p], k = Array.IndexOf(ob, (byte)0, p + 1, n);
                if (k >= 0)
                {
                    int q = p + 1 + n + 4 * (k - p - 1);
                    BitConverter.GetBytes(BitConverter.ToSingle(ob, q) + db).CopyTo(ob, q);
                    o.Write(ob, 0, ob.Length);
                }
                else
                {
                    Poner(ob, 1, (uint)l + 5);
                    ob[p]++;
                    o.Write(ob, 0, p + 1); o.WriteByte(0);
                    o.Write(ob, p + 1, n); o.Write(BitConverter.GetBytes(db), 0, 4);
                    o.Write(ob, p + 1 + n, ob.Length - p - 1 - n);
                }
                i += 5 + l;
            }
            return o.ToArray();
        }

        // Volumen que da el banco a cada sonido: id del objeto -> (id del audio, dB)
        static Dictionary<uint, KeyValuePair<uint, float>> Volumenes(byte[] h)
        {
            var d = new Dictionary<uint, KeyValuePair<uint, float>>();
            for (int i = 4; i + 5 <= h.Length; i += 5 + (int)BitConverter.ToUInt32(h, i + 1))
            {
                if (h[i] != 2) continue;
                int fx = h[i + 24], p = i + 25 + (fx > 0 ? 1 + 7 * fx : 0) + 1 + 9, n = h[p], k = Array.IndexOf(h, (byte)0, p + 1, n);
                d[BitConverter.ToUInt32(h, i + 5)] = new KeyValuePair<uint, float>(BitConverter.ToUInt32(h, i + 14),
                    k < 0 ? 0 : BitConverter.ToSingle(h, p + 1 + n + 4 * (k - p - 1)));
            }
            return d;
        }

        // Copia el banco cambiando audios. nuevo(id, original) devuelve el .wem que lo sustituye, o null para dejar el que haya:
        // el de «puesto» (el banco ya doblado, si se dobla encima) o el original.
        // Va escribiendo según convierte (poca memoria) y al final corrige índice y tamaños.
        static void Reconstruir(string origen, string puesto, string destino, Dictionary<uint, float> volumen, Func<uint, byte[], byte[]> nuevo)
        {
            using (var fi = new FileStream(origen, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
            using (var fp = new FileStream(puesto ?? origen, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
            using (var fo = new FileStream(destino, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1 << 20))
            {
                var secs = Secciones(fi);
                byte[] didx = Cuerpo(fi, secs, "DIDX"), hirc = Cuerpo(fi, secs, "HIRC");
                var secsP = Secciones(fp);
                byte[] didxP = Cuerpo(fp, secsP, "DIDX");
                long datosP = secsP.First(s => s.Tag == "DATA").Pos;
                if (didxP.Length != didx.Length) throw new Exception("El doblaje instalado está dañado. Pulsa «Volver a voces en inglés» y vuelve a intentarlo.");
                if (puesto != null)
                {
                    // Se conserva el volumen que el doblaje anterior dio a cada personaje, salvo que el nuevo diga otra cosa
                    volumen = new Dictionary<uint, float>(volumen);
                    var antes = Volumenes(hirc);
                    foreach (var x in Volumenes(Cuerpo(fp, secsP, "HIRC")))
                    {
                        KeyValuePair<uint, float> o;
                        if (antes.TryGetValue(x.Key, out o) && o.Value != x.Value.Value && !volumen.ContainsKey(o.Key)) volumen[o.Key] = x.Value.Value - o.Value;
                    }
                }
                hirc = AjustarVolumen(hirc, volumen);
                long datos = secs.First(s => s.Tag == "DATA").Pos, pDidx = 0, pHirc = 0, pData = 0, tamData = 0;
                var tam = new Dictionary<uint, uint>();
                var w = new BinaryWriter(fo);
                foreach (var s in secs)
                {
                    w.Write(System.Text.Encoding.ASCII.GetBytes(s.Tag));
                    w.Write(s.Tag == "HIRC" ? (uint)hirc.Length : s.Tam);
                    w.Flush();
                    long ini = fo.Position;
                    if (s.Tag == "DIDX") { pDidx = ini; w.Write(didx); }
                    else if (s.Tag == "HIRC") { pHirc = ini; w.Write(hirc); }
                    else if (s.Tag == "DATA")
                    {
                        pData = ini;
                        long n = 0;
                        for (int i = 0; i < didx.Length; i += 12)
                        {
                            uint id = BitConverter.ToUInt32(didx, i);
                            var wem = Leer(fi, datos + BitConverter.ToUInt32(didx, i + 4), (int)BitConverter.ToUInt32(didx, i + 8));
                            wem = nuevo(id, wem) ?? (puesto == null ? wem :
                                Leer(fp, datosP + BitConverter.ToUInt32(didxP, i + 4), (int)BitConverter.ToUInt32(didxP, i + 8)));
                            while (n % 16 != 0) { w.Write((byte)0); n++; }
                            Poner(didx, i + 4, (uint)n);
                            Poner(didx, i + 8, (uint)wem.Length);
                            tam[id] = (uint)wem.Length;
                            w.Write(wem);
                            n += wem.Length;
                        }
                        tamData = n;
                    }
                    else w.Write(Leer(fi, s.Pos, (int)s.Tam));
                    w.Flush();
                }
                foreach (var x in Sonidos(hirc)) { uint t; if (tam.TryGetValue(x.Value, out t)) Poner(hirc, x.Key, t); }
                fo.Position = pDidx; w.Write(didx); w.Flush();
                fo.Position = pHirc; w.Write(hirc); w.Flush();
                fo.Position = pData - 4; w.Write((uint)tamData); w.Flush();
            }
        }

        // Relee el banco nuevo: mismos audios que el original, cada uno en su sitio y con tamaños coherentes
        static void Comprobar(string original, string nuevo)
        {
            using (var a = File.OpenRead(original)) using (var b = File.OpenRead(nuevo))
            {
                var sa = Secciones(a); var sb = Secciones(b);
                bool ok = sa.Select(x => x.Tag).SequenceEqual(sb.Select(x => x.Tag)) && sb.Last().Pos + sb.Last().Tam == b.Length;
                if (ok)
                {
                    byte[] da = Cuerpo(a, sa, "DIDX"), db = Cuerpo(b, sb, "DIDX");
                    var data = sb.First(x => x.Tag == "DATA");
                    var tam = new Dictionary<uint, uint>();
                    ok = da.Length == db.Length;
                    for (int i = 0; ok && i < db.Length; i += 12)
                    {
                        uint id = BitConverter.ToUInt32(db, i), pos = BitConverter.ToUInt32(db, i + 4), n = BitConverter.ToUInt32(db, i + 8);
                        tam[id] = n;
                        ok = id == BitConverter.ToUInt32(da, i) && (long)pos + n <= data.Tam;
                        if (ok) { var c = Leer(b, data.Pos + pos, 8); ok = c[0] == 'R' && c[1] == 'I' && c[2] == 'F' && c[3] == 'F' && BitConverter.ToUInt32(c, 4) + 8 <= n + 1; }
                    }
                    if (ok) { var h = Cuerpo(b, sb, "HIRC"); foreach (var x in Sonidos(h)) { uint t; if (tam.TryGetValue(x.Value, out t) && t != BitConverter.ToUInt32(h, x.Key)) ok = false; } }
                }
                if (!ok) throw new Exception("El banco de voces nuevo no pasó la comprobación. No se ha tocado el del juego.");
            }
        }

        // ---------- audio
        static byte[] Convertir(ZipArchiveEntry e, byte[] original)
        {
            if (e.Length > 100000000) throw new Exception("archivo demasiado grande");
            byte[] b;
            using (var s = e.Open()) using (var m = new MemoryStream()) { s.CopyTo(m); b = m.ToArray(); }
            int sr;
            float[] v = e.Name.EndsWith(".flac", StringComparison.OrdinalIgnoreCase) ? Flac.Leer(b, out sr) : LeerWav(b, out sr);
            v = Remuestrear(v, sr);
            if (v.Length < SR / 20) throw new Exception("está vacío");
            if (v.Max(x => Math.Abs(x)) < 0.01f) throw new Exception("está en silencio");
            v = Recortar(v);
            int srO;
            v = Igualar(v, Sonoridad(LeerWav(original, out srO)));
            var pcm = new byte[v.Length * 2];
            for (int i = 0; i < v.Length; i++)
            {
                short x = (short)(Math.Max(-1f, Math.Min(1f, v[i])) * 32767);
                pcm[2 * i] = (byte)x; pcm[2 * i + 1] = (byte)(x >> 8);
            }
            // Misma cabecera que el audio original (fmt, JUNK…), con otro contenido en «data»
            var o = new MemoryStream();
            var w = new BinaryWriter(o);
            w.Write(original, 0, 12);
            for (int i = 12; i + 8 <= original.Length;)
            {
                int n = (int)BitConverter.ToUInt32(original, i + 4);
                bool d = original[i] == 'd' && original[i + 1] == 'a' && original[i + 2] == 't' && original[i + 3] == 'a';
                w.Write(original, i, 4);
                w.Write((uint)(d ? pcm.Length : n));
                if (d) w.Write(pcm); else w.Write(original, i + 8, n);
                if (((d ? pcm.Length : n) & 1) == 1) w.Write((byte)0);
                i += 8 + n + (n & 1);
            }
            w.Flush();
            var r = o.ToArray();
            Poner(r, 4, (uint)(r.Length - 8));
            return r;
        }

        static float[] LeerWav(byte[] b, out int sr)
        {
            sr = 0;
            int can = 0, bits = 0, tipo = 0;
            if (b.Length < 12 || b[0] != 'R' || b[1] != 'I') throw new Exception("no es un WAV");
            for (int i = 12; i + 8 <= b.Length;)
            {
                string t = System.Text.Encoding.ASCII.GetString(b, i, 4);
                long n = BitConverter.ToUInt32(b, i + 4);
                if (t == "fmt ") { tipo = BitConverter.ToUInt16(b, i + 8); can = BitConverter.ToUInt16(b, i + 10); sr = BitConverter.ToInt32(b, i + 12); bits = BitConverter.ToUInt16(b, i + 22); }
                else if (t == "data")
                {
                    int by = bits / 8;
                    if (can < 1 || sr < 1 || (tipo != 1 && tipo != 0xFFFE) || by < 2 || by > 4) throw new Exception("formato de WAV no admitido (usa PCM de 16, 24 o 32 bits)");
                    int c = (int)(Math.Min(n, b.Length - i - 8) / (by * can));
                    var v = new float[c];
                    for (int k = 0, p = i + 8; k < c; k++)
                    {
                        float x = 0;
                        for (int q = 0; q < can; q++, p += by) x += (short)(b[p + by - 2] | b[p + by - 1] << 8) / 32768f;
                        v[k] = x / can;
                    }
                    return v;
                }
                if (n > b.Length) break;
                i += 8 + (int)n + (int)(n & 1);
            }
            throw new Exception("WAV sin audio");
        }

        static readonly float[] Fir = CrearFir();
        static float[] CrearFir()
        {
            var h = new double[24]; double s = 0;
            for (int k = 0; k < 24; k++) { double x = Math.PI * (k + .5); h[k] = Math.Sin(x) / x * (0.5 + 0.5 * Math.Cos(x / 24)); s += 2 * h[k]; }
            return h.Select(x => (float)(x / s)).ToArray();
        }

        static float[] Remuestrear(float[] a, int sr)
        {
            if (sr == SR || a.Length == 0) return a;
            if (sr * 2 == SR)   // 24 kHz (lo que genera la IA): interpolación por 2 con un filtro de media banda
            {
                var r = new float[a.Length * 2];
                for (int i = 0; i < a.Length; i++)
                {
                    r[2 * i] = a[i];
                    float s = 0;
                    for (int k = 0; k < 24; k++) s += Fir[k] * ((i - k >= 0 ? a[i - k] : 0) + (i + 1 + k < a.Length ? a[i + 1 + k] : 0));
                    r[2 * i + 1] = s;
                }
                return r;
            }
            var o = new float[(int)((long)a.Length * SR / sr)];
            for (int i = 0; i < o.Length; i++)
            {
                double p = o.Length > 1 ? (double)i * (a.Length - 1) / (o.Length - 1) : 0;
                int k = (int)p;
                o[i] = k + 1 < a.Length ? (float)(a[k] + (a[k + 1] - a[k]) * (p - k)) : a[k];
            }
            return o;
        }

        static float[] Rms(float[] a, int tramo)
        {
            var e = new float[a.Length / tramo];
            for (int i = 0; i < e.Length; i++)
            {
                double s = 0;
                for (int k = i * tramo; k < (i + 1) * tramo; k++) s += a[k] * a[k];
                e[i] = (float)Math.Sqrt(s / tramo);
            }
            return e;
        }

        static float Percentil(float[] a, double p)
        {
            var o = (float[])a.Clone(); Array.Sort(o);
            double x = p * (o.Length - 1); int k = (int)x;
            return k + 1 < o.Length ? (float)(o[k] + (o[k + 1] - o[k]) * (x - k)) : o[k];
        }

        // Sonoridad en dB con la ponderación K de la norma ITU-R BS.1770, contando solo los tramos de 50 ms con voz
        static double Sonoridad(float[] a)
        {
            const int F = SR / 20;
            double x1 = 0, x2 = 0, y1 = 0, y2 = 0, z1 = 0, z2 = 0, s = 0;
            var e = new List<double>();
            for (int i = 0; i < a.Length; i++)
            {
                double x = a[i];
                double y = 1.53512485958697 * x - 2.69169618940638 * x1 + 1.19839281085285 * x2 + 1.69065929318241 * y1 - .73248077421585 * y2;
                double z = y - 2 * y1 + y2 + 1.99004745483398 * z1 - .99007225036621 * z2;
                x2 = x1; x1 = x; y2 = y1; y1 = y; z2 = z1; z1 = z;
                s += z * z;
                if ((i + 1) % F == 0) { e.Add(s / F); s = 0; }
            }
            if (e.Count == 0) return 10 * Math.Log10(s / Math.Max(1, a.Length) + 1e-12);
            double u = e.Max() * .01;
            return 10 * Math.Log10(e.Where(q => q >= u).Average() + 1e-12);
        }

        const double Techo = .95;

        // Aplica una ganancia y limita los picos con suavidad (ataque ~3 ms, recuperación ~80 ms), en bloques de 1 ms
        static float[] Limitar(float[] a, double gan)
        {
            const int B = SR / 1000;
            int n = (a.Length + B - 1) / B;
            var g = new double[n];
            for (int b = 0; b < n; b++)
            {
                double p = 0;
                for (int i = b * B; i < Math.Min(a.Length, (b + 1) * B); i++) p = Math.Max(p, Math.Abs(a[i]) * gan);
                g[b] = p > Techo ? Techo / p : 1;
            }
            double rec = 1 - Math.Exp(-1 / 80.0), ata = 1 - Math.Exp(-1 / 3.0);
            for (int b = 1; b < n; b++) g[b] = Math.Min(g[b], g[b - 1] + (1 - g[b - 1]) * rec);
            for (int b = n - 2; b >= 0; b--) g[b] = Math.Min(g[b], g[b + 1] + (1 - g[b + 1]) * ata);
            var o = new float[a.Length];
            for (int i = 0; i < a.Length; i++)
            {
                int b = i / B;
                double p = Math.Min(g[Math.Max(0, b - 1)], g[b]), q = Math.Min(g[b], g[Math.Min(n - 1, b + 1)]);
                o[i] = (float)(a[i] * gan * (p + (q - p) * (i % B) / B));
            }
            return o;
        }

        // Lleva la voz a la sonoridad pedida. Las originales están muy comprimidas: sin limitador, las nuevas quedarían más bajas
        static float[] Igualar(float[] v, double objetivo)
        {
            double maximo = 20 * Math.Log10(Techo / v.Max(x => Math.Abs(x))) + 12, g = objetivo - Sonoridad(v);
            for (int i = 0; ; i++)
            {
                g = Math.Min(g, maximo);
                var y = Limitar(v, Math.Pow(10, g / 20));
                double d = objetivo - Sonoridad(y);
                if (i == 3 || Math.Abs(d) < .3 || g >= maximo) return y;
                g += d;
            }
        }

        // Quita el silencio de los extremos, con 60 ms de margen y fundidos de 10 ms
        static float[] Recortar(float[] a)
        {
            int fr = SR / 100, mar = SR * 6 / 100;
            var e = Rms(a, fr);
            if (e.Length < 3) return a;
            float u = Math.Max(Percentil(e, .1) * 3, e.Max() * .03f);
            int p = Array.FindIndex(e, x => x > u), q = Array.FindLastIndex(e, x => x > u);
            if (p < 0) return a;
            int ini = Math.Max(0, p * fr - mar), fin = Math.Min(a.Length, (q + 1) * fr + mar);
            var b = new float[fin - ini];
            Array.Copy(a, ini, b, 0, b.Length);
            int f = Math.Min(fr, b.Length / 4);
            for (int i = 0; i < f; i++) { float g = f > 1 ? (float)i / (f - 1) : 0; b[i] *= g; b[b.Length - 1 - i] *= g; }
            return b;
        }
    }

    // Decodificador FLAC mínimo (https://www.rfc-editor.org/rfc/rfc9639). Mezcla los canales a mono.
    public static class Flac
    {
        class Bits
        {
            readonly byte[] b; public int Pos; int bit;
            public Bits(byte[] b, int pos) { this.b = b; Pos = pos; }
            public uint U(int n)
            {
                uint v = 0;
                while (n > 0)
                {
                    if (Pos >= b.Length) throw new Exception("FLAC incompleto");
                    int q = Math.Min(8 - bit, n);
                    v = v << q | (uint)(b[Pos] >> (8 - bit - q) & (1 << q) - 1);
                    bit += q; n -= q;
                    if (bit == 8) { bit = 0; Pos++; }
                }
                return v;
            }
            public int S(int n) { return n == 0 ? 0 : (int)(U(n) << (32 - n)) >> (32 - n); }
            public int Unario() { int c = 0; while (U(1) == 0) c++; return c; }
            public void Alinear() { if (bit > 0) { bit = 0; Pos++; } }
        }

        static readonly int[][] Fijos = { new int[0], new[] { 1 }, new[] { 2, -1 }, new[] { 3, -3, 1 }, new[] { 4, -6, 4, -1 } };

        public static float[] Leer(byte[] b, out int sr)
        {
            if (b.Length < 42 || b[0] != 'f' || b[1] != 'L' || b[2] != 'a' || b[3] != 'C') throw new Exception("no es un FLAC");
            int p = 4, can = 0, bps = 0; long total = 0; sr = 0;
            for (bool ultimo = false; !ultimo;)
            {
                if (p + 4 > b.Length) throw new Exception("FLAC incompleto");
                ultimo = (b[p] & 0x80) != 0;
                int tipo = b[p] & 0x7F, n = b[p + 1] << 16 | b[p + 2] << 8 | b[p + 3];
                p += 4;
                if (tipo == 0)
                {
                    var i = new Bits(b, p + 10);
                    sr = (int)i.U(20); can = (int)i.U(3) + 1; bps = (int)i.U(5) + 1;
                    total = (long)i.U(4) << 32 | i.U(32);
                }
                p += n;
            }
            if (bps < 8 || bps > 24 || sr == 0) throw new Exception("formato de FLAC no admitido");
            var o = new List<float>(total > 0 && total < 50000000 ? (int)total : 1 << 16);
            float esc = 1f / (1 << (bps - 1)) / can;
            var r = new Bits(b, p);
            while (r.Pos < b.Length && (total == 0 || o.Count < total))
            {
                if (r.U(14) != 0x3FFE) throw new Exception("FLAC dañado");
                r.U(2);
                int cb = (int)r.U(4), cs = (int)r.U(4), ca = (int)r.U(4); r.U(3); r.U(1);
                uint x = r.U(8);                                    // número de trama, codificado como UTF-8
                for (uint m = 0x40; x >= 0xC0 && (x & m) != 0; m >>= 1) r.U(8);
                int n = cb == 1 ? 192 : cb >= 2 && cb <= 5 ? 576 << (cb - 2) : cb == 6 ? (int)r.U(8) + 1 : cb == 7 ? (int)r.U(16) + 1 : cb >= 8 ? 256 << (cb - 8) : 0;
                if (n == 0) throw new Exception("FLAC dañado");
                if (cs == 12) r.U(8); else if (cs == 13 || cs == 14) r.U(16);
                r.U(8);                                             // CRC-8
                int nc = ca < 8 ? ca + 1 : 2;
                if (ca > 10 || nc != can) throw new Exception("FLAC dañado");
                var c = new int[nc][];
                for (int k = 0; k < nc; k++)
                    c[k] = Subtrama(r, n, bps + ((ca == 8 || ca == 10) && k == 1 || ca == 9 && k == 0 ? 1 : 0));
                r.Alinear(); r.U(16);                               // CRC-16
                for (int i = 0; i < n; i++)
                {
                    long s = 0;
                    if (ca == 8) s = 2L * c[0][i] - c[1][i];        // izquierda + diferencia
                    else if (ca == 9) s = c[0][i] + 2L * c[1][i];   // diferencia + derecha
                    else if (ca == 10) s = 2L * c[0][i] + (c[1][i] & 1);
                    else for (int k = 0; k < nc; k++) s += c[k][i];
                    o.Add(s * esc);
                }
            }
            if (total > 0 && o.Count != total) throw new Exception("FLAC incompleto");
            return o.ToArray();
        }

        static int[] Subtrama(Bits r, int n, int bps)
        {
            r.U(1);
            int tipo = (int)r.U(6), w = r.U(1) == 1 ? r.Unario() + 1 : 0;
            bps -= w;
            var s = new int[n];
            if (tipo == 0) { int v = r.S(bps); for (int i = 0; i < n; i++) s[i] = v; }
            else if (tipo == 1) for (int i = 0; i < n; i++) s[i] = r.S(bps);
            else
            {
                int ord, des = 0; int[] co;
                if (tipo >= 8 && tipo <= 12) { ord = tipo - 8; co = Fijos[ord]; }
                else if (tipo >= 32) { ord = tipo - 31; co = new int[ord]; }
                else throw new Exception("FLAC dañado");
                for (int i = 0; i < ord; i++) s[i] = r.S(bps);
                if (tipo >= 32) { int pr = (int)r.U(4) + 1; des = r.S(5); for (int i = 0; i < ord; i++) co[i] = r.S(pr); }
                int met = (int)r.U(2), po = (int)r.U(4), bp = met == 0 ? 4 : 5, k = ord;
                if (met > 1) throw new Exception("FLAC dañado");
                for (int q = 0; q < 1 << po; q++)
                {
                    int par = (int)r.U(bp), fin = (n >> po) * (q + 1), crudo = -1;
                    if (par == (1 << bp) - 1) crudo = (int)r.U(5);
                    for (; k < fin; k++)
                    {
                        if (crudo >= 0) { s[k] = r.S(crudo); continue; }
                        uint u = (uint)r.Unario() << par | r.U(par);
                        s[k] = (int)(u >> 1) ^ -(int)(u & 1);
                    }
                }
                for (int i = ord; i < n; i++)
                {
                    long v = 0;
                    for (int j = 0; j < ord; j++) v += (long)co[j] * s[i - 1 - j];
                    s[i] += (int)(v >> des);
                }
            }
            if (w > 0) for (int i = 0; i < n; i++) s[i] <<= w;
            return s;
        }
    }
}
