// LCK Car Maker - reads GTA V cars as they are: .yft models, .ytd pictures, open dlc.rpf archives and add-on folders.
// The layouts are the public ones the GTA V modding community documented; the steps follow Vehicle Forge (zexrox, GPL-3.0).
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace LckCarMaker
{
    /// A GTA V resource file, unpacked: a virtual and a physical part.
    class Rsc7
    {
        public byte[] V, G; public uint Version; public string File;
        static int Size(uint f)
        {
            long s = ((f >> 27) & 1) | ((f >> 26) & 1) << 1 | ((f >> 25) & 1) << 2 | ((f >> 24) & 1) << 3;
            s += (long)((f >> 17) & 0x7f) << 4; s += (long)((f >> 11) & 0x3f) << 5; s += (long)((f >> 7) & 0xf) << 6; s += (long)((f >> 5) & 3) << 7; s += (long)((f >> 4) & 1) << 8;
            return (int)(s * (0x200L << (int)(f & 0xf)));
        }
        public static bool Is(byte[] b) { return b.Length > 16 && b[0] == 'R' && b[1] == 'S' && b[2] == 'C' && b[3] == '7'; }
        public Rsc7(byte[] b, string file)
        {
            File = file; if (!Is(b)) throw new Oops(file + " is not a GTA V file this program can read" + (b.Length > 4 && b[0] == 'R' && b[1] == 'S' && b[2] == 'C' && b[3] == '8' ? " (it is a GTA VI one)." : ". It may be locked (encrypted) by its author."));
            Version = B.U32(b, 4); int v = Size(B.U32(b, 8)), g = Size(B.U32(b, 12)); var all = new byte[v + g]; int got = 0;
            try { using (var d = new DeflateStream(new MemoryStream(b, 16, b.Length - 16), CompressionMode.Decompress)) for (int n; got < all.Length && (n = d.Read(all, got, all.Length - got)) > 0; ) got += n; }
            catch (InvalidDataException) { throw new Oops(file + " could not be unpacked. It may be locked (encrypted) by its author, or damaged."); }
            if (got < v) throw new Oops(file + " is cut short. Download it again.");
            V = B.Sub(all, 0, v); G = B.Sub(all, v, g);
        }
        /// Where a pointer leads in the virtual part; -1 = nowhere.
        public int P(int o) { if (o < 0 || o + 8 > V.Length) return -1; ulong q = B.U64(V, o); return q < 0x50000000 || q >= 0x50000000 + (ulong)V.Length ? -1 : (int)(q - 0x50000000); }
        public byte[] Data(int o, out int at) { ulong q = B.U64(V, o); at = 0; if (q >= 0x60000000 && q < 0x60000000 + (ulong)G.Length) { at = (int)(q - 0x60000000); return G; } if (q >= 0x50000000 && q < 0x50000000 + (ulong)V.Length) { at = (int)(q - 0x50000000); return V; } return null; }
        public int U16(int o) { return B.U16(V, o); }
        public float F(int o) { return BitConverter.ToSingle(V, o); }
        public string Text(int a) { if (a < 0) return ""; int e = a; while (e < V.Length && V[e] != 0 && e - a < 200) e++; return Encoding.ASCII.GetString(V, a, e - a); }
    }

    /// The files of a mod, from a folder or from inside an open archive. Names are in small letters with '/'.
    class ModFiles
    {
        public readonly Dictionary<string, Func<byte[]>> All = new Dictionary<string, Func<byte[]>>(); public readonly List<string> Locked = new List<string>();
        static readonly string[] Wanted = { ".yft", ".ytd", ".meta", ".rpf", ".xml", ".gxt2" };

        public void AddFolder(string dir)
        {
            int n = 0; foreach (string f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                string e = Path.GetExtension(f).ToLowerInvariant(); if (!Wanted.Contains(e)) continue; if (++n > 20000) throw new Oops("that folder holds too many files. Pick the car's own folder.");
                AddFile(f, f.Substring(dir.TrimEnd('\\', '/').Length + 1));
            }
        }
        public void AddFile(string f, string name)
        {
            name = name.Replace('\\', '/').ToLowerInvariant();
            if (name.EndsWith(".rpf")) { using (var s = File.OpenRead(f)) { } AddRpf(name, new FileSource { File = f, Size = new FileInfo(f).Length }, 0); } else All[name] = () => File.ReadAllBytes(f);
        }

        class FileSource { public string File; public long Start, Size; public byte[] Read(long at, int n) { if (at < 0 || n < 0 || at + n > Size) throw new Oops("the archive " + Path.GetFileName(File) + " is damaged (it ends too early)."); var b = new byte[n]; using (var s = System.IO.File.OpenRead(File)) { s.Position = Start + at; int g = 0; while (g < n) { int k = s.Read(b, g, n - g); if (k <= 0) throw new Oops("the archive " + Path.GetFileName(File) + " is damaged."); g += k; } } return b; } }

        void AddRpf(string name, FileSource s, int depth)
        {
            if (depth > 6 || s.Size < 16) return; byte[] h = s.Read(0, 16); if (B.U32(h, 0) != 0x52504637) { Locked.Add(name); return; }
            int count = (int)B.U32(h, 4), names = (int)B.U32(h, 8); uint enc = B.U32(h, 12);
            if (enc != 0x4e45504f && enc != 0) { Locked.Add(name); return; }          // only OPEN archives: nothing is unlocked here
            if (count < 1 || count > 200000 || names < 0 || names > 1 << 26) throw new Oops("the archive " + name + " is damaged.");
            byte[] t = s.Read(16, count * 16 + names); int np = count * 16; Func<int, string> nm = o => { int a = np + o, e = a; while (e < t.Length && t[e] != 0) e++; return Encoding.UTF8.GetString(t, a, Math.Max(0, e - a)).ToLowerInvariant(); };
            var walk = new Stack<KeyValuePair<int, string>>(); walk.Push(new KeyValuePair<int, string>(0, name)); int seen = 0;
            while (walk.Count > 0)
            {
                var w = walk.Pop(); int at = w.Key * 16; if (++seen > count) throw new Oops("the archive " + name + " is damaged."); if (B.U32(t, at + 4) != 0x7fffff00) continue; int first = (int)B.U32(t, at + 8), k = (int)B.U32(t, at + 12); if (first < 0 || k < 0 || (long)first + k > count) throw new Oops("the archive " + name + " is damaged.");
                for (int i = first; i < first + k; i++)
                {
                    int o = i * 16; ulong q = B.U64(t, o); string path = w.Value + "/" + nm((int)(q & 0xffff)); uint x = B.U32(t, o + 4);
                    if (x == 0x7fffff00) { walk.Push(new KeyValuePair<int, string>(i, path)); continue; }
                    if (!Wanted.Contains(Path.GetExtension(path))) continue;
                    long packed = (long)((q >> 16) & 0xffffff), pos = (long)((q >> 40) & 0x7fffff) * 512; bool res = ((q >> 63) & 1) != 0; int real = (int)B.U32(t, o + 8); uint f2 = B.U32(t, o + 12);
                    if (res)
                    {
                        uint fv = B.U32(t, o + 8), fg = f2; long size = packed; FileSource src = s; if (size == 0xffffff) { byte[] y = s.Read(pos, 16); size = y[7] | y[14] << 8 | y[5] << 16 | y[2] << 24; }
                        All[path] = () => { byte[] b = src.Read(pos, (int)size); uint ver = (fv >> 28) << 4 | fg >> 28; b[0] = (byte)'R'; b[1] = (byte)'S'; b[2] = (byte)'C'; b[3] = (byte)'7'; B.P32(b, 4, ver); B.P32(b, 8, fv); B.P32(b, 12, fg); return b; };
                    }
                    else if (path.EndsWith(".rpf")) { if (packed != 0) { Locked.Add(path); continue; } AddRpf(path, new FileSource { File = s.File, Start = s.Start + pos, Size = (uint)real }, depth + 1); }
                    else if (f2 != 0) Locked.Add(path);
                    else { FileSource src = s; All[path] = () => { if (packed == 0) return src.Read(pos, real); byte[] b = src.Read(pos, (int)packed); var r = new byte[real]; int g = 0; using (var d = new DeflateStream(new MemoryStream(b), CompressionMode.Decompress)) for (int n; g < real && (n = d.Read(r, g, real - g)) > 0; ) g += n; return r; }; }
                }
            }
        }
        public byte[] Get(string k) { Func<byte[]> f; return All.TryGetValue(k, out f) ? f() : null; }
    }

    static class Gta5
    {
        /// The cars found: the model's key (without _hi) in the files.
        public static List<string> Cars(ModFiles m)
        {
            var r = new List<string>();
            foreach (string k in m.All.Keys.Where(k => k.EndsWith(".yft")).OrderBy(k => k)) { if (k.EndsWith("_hi.yft") && m.All.ContainsKey(k.Substring(0, k.Length - 7) + ".yft")) continue; r.Add(k); }
            return r;
        }

        static string Tag(string xml, string t) { var m = Regex.Match(xml, "<" + t + ">\\s*([^<]*?)\\s*</" + t + ">", RegexOptions.IgnoreCase); return m.Success ? m.Groups[1].Value : null; }

        public static Scene Load(ModFiles m, string key, IEnumerable<string> alsoPictures, Action<string> log)
        {
            string stem = key.Substring(0, key.Length - 4); if (stem.EndsWith("_hi")) stem = stem.Substring(0, stem.Length - 3); string name = stem.Substring(stem.LastIndexOf('/') + 1), dir = stem.Substring(0, stem.Length - name.Length);
            byte[] hi = m.Get(stem + "_hi.yft") ?? m.Get(key); var s = new Scene { Name = name };
            // vehicles.meta: the pictures' names, the car's own name and class
            var dicts = new List<string> { name }; string cut = key.Contains("dlc.rpf/") ? key.Substring(0, key.LastIndexOf("dlc.rpf/", StringComparison.Ordinal) + 8) : "";
            foreach (string k in m.All.Keys.Where(k => k.EndsWith("vehicles.meta") && k.StartsWith(cut)).ToList())
            {
                string x = Encoding.UTF8.GetString(m.Get(k));
                foreach (Match it in Regex.Matches(x, "<modelName>\\s*([^<]*?)\\s*</modelName>.*?(?=<modelName>|</InitDatas>)", RegexOptions.Singleline | RegexOptions.IgnoreCase))
                {
                    if (it.Groups[1].Value.ToLowerInvariant() != name) continue; string b = it.Value, v = Tag(b, "txdName"); if (!string.IsNullOrEmpty(v)) dicts.Insert(0, v.ToLowerInvariant());
                    string g = Tag(b, "gameName"), mk = Tag(b, "vehicleMakeName"); s.Title = ((mk ?? "") + " " + (g ?? "")).Trim(); if (s.Title.Length == 0) s.Title = null; s.Class = (Tag(b, "vehicleClass") ?? "").Replace("VC_", "");
                }
                for (int i = 0; i < 8; i++) { string last = dicts[0]; foreach (Match it in Regex.Matches(x, "<parent>\\s*([^<]*?)\\s*</parent>\\s*<child>\\s*([^<]*?)\\s*</child>", RegexOptions.IgnoreCase)) if (dicts.Contains(it.Groups[2].Value.ToLowerInvariant()) && !dicts.Contains(it.Groups[1].Value.ToLowerInvariant())) dicts.Add(it.Groups[1].Value.ToLowerInvariant()); if (last == dicts[0]) break; }
            }
            // the pictures: inside the model first, then its own files, then whatever else the mod brings
            var pics = new Dictionary<string, Pic>(); var model = new Rsc7(hi, Path.GetFileName(name) + ".yft"); Check(model, 162);
            int dr = model.P(0x30); if (dr < 0) throw new Oops(model.File + " has no model in it."); int sg = model.P(dr + 0x10); if (sg >= 0) Pictures(model, model.P(sg + 8), pics);
            var order = m.All.Keys.Where(k => k.EndsWith(".ytd") && k.StartsWith(cut)).OrderBy(k => { string n = k.Substring(k.LastIndexOf('/') + 1); n = n.Substring(0, n.Length - 4).Replace("+hi", "").Replace("_hi", ""); int i = dicts.IndexOf(n); return i < 0 ? 1000 : i; }).ThenBy(k => k.Contains("+hi") || k.EndsWith("_hi.ytd") ? 0 : 1).ToList();
            bool many = Cars(m).Count > 1;
            foreach (string k in order) { string n = k.Substring(k.LastIndexOf('/') + 1); n = n.Substring(0, n.Length - 4).Replace("+hi", "").Replace("_hi", ""); if (many && !dicts.Contains(n) && Cars(m).Any(c => c.EndsWith("/" + n + ".yft") || c == n + ".yft")) continue; byte[] b = m.Get(k); if (!Rsc7.Is(b)) { s.Notes.Add(k + " is locked, its pictures are left out"); continue; } var y = new Rsc7(b, n + ".ytd"); if (y.Version != 13) { s.Notes.Add(n + ".ytd is of the Enhanced edition, its pictures are left out"); continue; } Pictures(y, 0, pics); }
            log("  " + pics.Count + " pictures found");
            Model(model, s, pics, true);
            byte[] low = m.Get(stem + ".yft"); if (low != null) { var lo = new Rsc7(low, name + ".yft"); if (lo.Version == 162) Model(lo, s, pics, false); }
            var miss = s.Near.Select(p => p.M).Distinct().Where(q => q.Missing != null && q.Dif == null).Select(q => q.Missing).Distinct().ToList();
            if (miss.Count > 0) s.Notes.Add("pictures from GTA V itself that are not in the mod: " + string.Join(", ", miss.ToArray()) + " (those parts get a plain colour)");
            return s;
        }

        static void Check(Rsc7 r, uint want) { if (r.Version == 171) throw new Oops("this car is for GTA V Enhanced. Use its Legacy version: most mods offer both."); if (r.Version != want) throw new Oops(r.File + " is not a GTA V car model (version " + r.Version + ")."); }

        static void Pictures(Rsc7 r, int dict, Dictionary<string, Pic> into)
        {
            if (dict < 0) return; int list = r.P(dict + 0x30), n = r.U16(dict + 0x38); if (list < 0) return;
            for (int i = 0; i < n; i++)
            {
                int t = r.P(list + 8 * i); if (t < 0) continue; string name = r.Text(r.P(t + 0x28)).ToLowerInvariant(); if (name.Length == 0 || into.ContainsKey(name)) continue;
                int w = r.U16(t + 0x50), h = r.U16(t + 0x52), levels = r.V[t + 0x5d], stride = r.U16(t + 0x56), at; uint f = B.U32(r.V, t + 0x58); byte[] d = r.Data(t + 0x70, out at); if (d == null || w < 1 || h < 1) continue;
                int x; bool bgra = false; switch (f) { case 0x31545844: x = 71; break; case 0x33545844: x = 74; break; case 0x35545844: x = 77; break; case 0x31495441: x = 80; break; case 0x32495441: x = 83; break; case 0x20374342: x = 98; break; case 21: case 22: x = 87; bgra = true; break; case 32: x = 28; break; case 50: case 28: x = 61; break; case 25: x = 86; break; default: continue; }
                var p = new Pic { Name = name, W = w, H = h, Format = x };
                if (x == 61 || x == 86) { int k = x == 61 ? 1 : 2; if (at + w * h * k > d.Length) continue; var q = new byte[w * h * 4]; for (int j = 0; j < w * h; j++) { if (k == 1) { q[4 * j] = q[4 * j + 1] = q[4 * j + 2] = d[at + j]; q[4 * j + 3] = f == 28 ? d[at + j] : (byte)255; } else { int c = B.U16(d, at + 2 * j); q[4 * j] = (byte)((c & 31) * 255 / 31); q[4 * j + 1] = (byte)(((c >> 5) & 31) * 255 / 31); q[4 * j + 2] = (byte)(((c >> 10) & 31) * 255 / 31); q[4 * j + 3] = (byte)((c & 0x8000) != 0 ? 255 : 0); } } p.Format = 87; p.Levels.Add(q); }
                else for (int l = 0; l < Math.Max(1, levels); l++) { int z = p.LevelSize(l); if (at + z > d.Length) break; p.Levels.Add(B.Sub(d, at, z)); at += z; }
                if (f == 22) foreach (var l in p.Levels) for (int j = 3; j < l.Length; j += 4) l[j] = 255;
                if (p.Levels.Count > 0) into[name] = p;
            }
        }

        // ---- the model ----
        class Bone { public string Name; public int Parent, Tag; public float[] M; }     // M: 3 rows of 4, to the car's space
        static float[] Mul(float[] a, float[] b) { var r = new float[12]; for (int i = 0; i < 3; i++) for (int j = 0; j < 4; j++) r[4 * i + j] = a[4 * i] * b[j] + a[4 * i + 1] * b[4 + j] + a[4 * i + 2] * b[8 + j] + (j == 3 ? a[4 * i + 3] : 0); return r; }
        static readonly float[] One = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0 };

        static Mat[] Materials(Rsc7 r, int dr, Dictionary<string, Pic> pics)
        {
            int sg = r.P(dr + 0x10), list = sg < 0 ? -1 : r.P(sg + 0x10), n = list < 0 ? 0 : r.U16(sg + 0x18); var o = new Mat[n];
            for (int i = 0; i < n; i++)
            {
                int s = r.P(list + 8 * i), par = r.P(s), count = r.V[s + 0x10]; uint name = B.U32(r.V, s + 8), file = B.U32(r.V, s + 0x18); var m = o[i] = new Mat(); string sh = Shaders.Name(name); m.Shader = sh; m.Name = sh + " " + i;
                int size = 16 * count; for (int k = 0; k < count; k++) size += 16 * r.V[par + 16 * k]; var tex = new Dictionary<uint, string>(); var num = new Dictionary<uint, float[]>();
                for (int k = 0; k < count; k++)
                {
                    uint h = B.U32(r.V, par + size + 4 * k); int kind = r.V[par + 16 * k], p = r.P(par + 16 * k + 8); if (p < 0) continue;
                    if (kind == 0) tex[h] = r.Text(r.P(p + 0x28)).ToLowerInvariant(); else num[h] = new[] { r.F(p), r.F(p + 4), r.F(p + 8), r.F(p + 12) };
                }
                Func<string, string> t = q => { string v; return tex.TryGetValue(H.Joaat(q), out v) ? v : null; }; Func<string, Pic> pic = q => { Pic v; return !string.IsNullOrEmpty(q) && pics.TryGetValue(q, out v) ? v : null; };
                string dif = t("DiffuseSampler"); m.Dif = pic(dif); m.Bump = pic(t("BumpSampler")); if (m.Dif == null && !string.IsNullOrEmpty(dif)) m.Missing = dif; if (!string.IsNullOrEmpty(dif)) m.Name = sh + " " + dif;
                float[] c; if (num.TryGetValue(H.Joaat("matDiffuseColor"), out c) && c[0] >= 0 && c[0] <= 1 && c[1] >= 0 && c[1] <= 1 && c[2] >= 0 && c[2] <= 1 && c[0] + c[1] + c[2] > 0) m.Color = new[] { c[0], c[1], c[2], 1f };
                if (sh.Contains("licenseplate") || sh.Contains("shadow") || sh.Contains("dash_emissive_opaque_none")) m.Role = Role.Skip;
                else if (sh.Contains("vehglass")) m.Role = Role.Glass;
                else if (sh.Contains("lightsemissive")) m.Role = Role.Lamp;
                else if (sh.Contains("paint") || sh == "vehicle_generic") { m.Role = Role.Paint; m.Metal = 0.3f; m.Rough = 0.25f; string l = t("DiffuseSampler2") ?? t("LiverySampler"); Pic lp = pic(l); if (lp != null && lp.W >= 256) m.Dif = lp; }
                else if (sh.Contains("badges") || sh.Contains("decal") || sh.Contains("cutout") || sh.Contains("alpha")) m.Role = Role.Cutout;
                else m.Role = Role.Solid;
                if (sh.Contains("tire")) m.Rough = 0.9f; else if (sh.Contains("interior")) m.Rough = 0.75f; else if (sh.Contains("shuts") || sh.Contains("mesh")) m.Rough = 0.45f; if (sh.Contains("chrome")) { m.Metal = 1; m.Rough = 0.12f; }
            }
            return o;
        }

        static void Model(Rsc7 r, Scene s, Dictionary<string, Pic> pics, bool near)
        {
            int dr = r.P(0x30), sk = r.P(dr + 0x18); if (sk < 0) throw new Oops(r.File + " has no skeleton: it is not a whole car."); int n = r.U16(sk + 0x5e), bo = r.P(sk + 0x20); var bones = new Bone[n]; var tag = new Dictionary<int, int>();
            for (int i = 0; i < n; i++)
            {
                int b = bo + 80 * i; float x = r.F(b), y = r.F(b + 4), z = r.F(b + 8), w = r.F(b + 12); float[] t = { r.F(b + 16), r.F(b + 20), r.F(b + 24) }, c = { r.F(b + 32), r.F(b + 36), r.F(b + 40) };
                float[] m = { (1 - 2 * (y * y + z * z)) * c[0], 2 * (x * y - z * w) * c[1], 2 * (x * z + y * w) * c[2], t[0], 2 * (x * y + z * w) * c[0], (1 - 2 * (x * x + z * z)) * c[1], 2 * (y * z - x * w) * c[2], t[1], 2 * (x * z - y * w) * c[0], 2 * (y * z + x * w) * c[1], (1 - 2 * (x * x + y * y)) * c[2], t[2] };
                int p = (short)B.U16(r.V, b + 0x32); bones[i] = new Bone { Name = r.Text(r.P(b + 0x38)).ToLowerInvariant(), Parent = p, Tag = r.U16(b + 0x44), M = p >= 0 && p < i ? Mul(bones[p].M, m) : m }; tag[bones[i].Tag] = i;
                if (near && p >= 0 && p < i) s.Parent[bones[i].Name] = bones[p].Name; if (near) s.Pivot[bones[i].Name] = new[] { bones[i].M[3], bones[i].M[7], bones[i].M[11] };
            }
            Mat[] mats = Materials(r, dr, pics); var all = near ? s.Near : s.Far;
            // the body, all of it in the car's space
            Drawable(r, dr, mats, bones, -1, near ? 0 : 1, all);
            // the wheels lie apart in the file; they are not read: the car gets its donor's wheels
        }

        /// Reads one level of a drawable. `at` >= 0: it hangs on that bone, in the bone's space.
        static void Drawable(Rsc7 r, int dr, Mat[] mats, Bone[] bones, int at, int level, List<Piece> into)
        {
            int lv = -1; for (int l = level; l < 4 && lv < 0; l++) { int q = r.P(dr + 0x50 + 8 * l); if (q >= 0 && r.U16(q + 8) > 0) lv = q; } if (lv < 0 && level > 0) { int q = r.P(dr + 0x50); if (q >= 0 && r.U16(q + 8) > 0) lv = q; } if (lv < 0) return;
            for (int mi = 0; mi < r.U16(lv + 8); mi++)
            {
                int mo = r.P(r.P(lv) + 8 * mi), gs = r.P(mo + 8), n = r.U16(mo + 0x10), map = r.P(mo + 0x20); uint bind = B.U32(r.V, mo + 0x28); bool skin = ((bind >> 8) & 0xff) != 0; int bone = (int)(bind >> 24);
                for (int i = 0; i < n; i++)
                {
                    int g = r.P(gs + 8 * i), vb = r.P(g + 0x18), ib = r.P(g + 0x38), ma = map < 0 ? 0 : r.U16(map + 2 * i); if (vb < 0 || ib < 0 || ma >= mats.Length || mats[ma].Role == Role.Skip) continue; int stride = r.U16(vb + 8), count = (int)B.U32(r.V, vb + 0x18), inf = r.P(vb + 0x30), va, ia; byte[] vd = r.Data(vb + 0x10, out va), id = r.Data(ib + 0x10, out ia); int ni = (int)B.U32(r.V, ib + 8) / 3 * 3;
                    if (vd == null) vd = r.Data(vb + 0x20, out va); if (vd == null || id == null || inf < 0 || va + (long)stride * count > vd.Length || ia + 2L * ni > id.Length) throw new Oops(r.File + " is damaged (a part of the model ends too early).");
                    uint fl = B.U32(r.V, inf); ulong ty = B.U64(r.V, inf + 8); var off = new int[16]; var kind = new int[16]; int o = 0; for (int k = 0; k < 16; k++) { off[k] = -1; if ((fl >> k & 1) == 0) continue; int q = (int)(ty >> (4 * k)) & 15; off[k] = o; kind[k] = q; o += new[] { 0, 4, 4, 8, 4, 8, 12, 16, 4, 4, 4, 0, 0, 0, 8, 8 }[q]; }
                    if (off[0] < 0 || o > stride) throw new Oops(r.File + " has a part in a layout this program does not know.");
                    int pal = r.P(g + 0x68), pn = r.U16(g + 0x72); var whole = new Piece { M = mats[ma], P = new float[3 * count], N = off[3] >= 0 ? new float[3 * count] : null, UV = off[6] >= 0 ? new float[2 * count] : null }; var own = new int[count]; var lamp = new byte[count];
                    for (int v = 0; v < count; v++)
                    {
                        int a = va + v * stride, b = at >= 0 ? at : bone; if (at < 0 && skin && off[1] >= 0 && off[2] >= 0) { int best = 0; for (int k = 1; k < 4; k++) if (vd[a + off[1] + k] > vd[a + off[1] + best]) best = k; b = vd[a + off[2] + best]; if (pal >= 0 && b < pn) b = r.U16(pal + 2 * b); } if (b >= bones.Length) b = 0; own[v] = b;
                        float x, y, z; if (kind[0] == 3) { x = Half(vd, a); y = Half(vd, a + 2); z = Half(vd, a + 4); } else { x = BitConverter.ToSingle(vd, a); y = BitConverter.ToSingle(vd, a + 4); z = BitConverter.ToSingle(vd, a + 8); } float nx = 0, ny = 0, nz = 0;
                        if (off[3] >= 0) { int q = a + off[3]; if (kind[3] == 6 || kind[3] == 7) { nx = BitConverter.ToSingle(vd, q); ny = BitConverter.ToSingle(vd, q + 4); nz = BitConverter.ToSingle(vd, q + 8); } else if (kind[3] == 3) { nx = Half(vd, q); ny = Half(vd, q + 2); nz = Half(vd, q + 4); } else if (kind[3] == 10) { int w = (int)B.U32(vd, q); nx = (w << 22 >> 22) / 511f; ny = (w << 12 >> 22) / 511f; nz = (w << 2 >> 22) / 511f; } }
                        if (at >= 0 || !skin) { float[] m = bones[b].M; float X = m[0] * x + m[1] * y + m[2] * z + m[3], Y = m[4] * x + m[5] * y + m[6] * z + m[7], Z = m[8] * x + m[9] * y + m[10] * z + m[11]; x = X; y = Y; z = Z; X = m[0] * nx + m[1] * ny + m[2] * nz; Y = m[4] * nx + m[5] * ny + m[6] * nz; Z = m[8] * nx + m[9] * ny + m[10] * nz; nx = X; ny = Y; nz = Z; }
                        whole.P[3 * v] = x; whole.P[3 * v + 1] = y; whole.P[3 * v + 2] = z; if (whole.N != null) { whole.N[3 * v] = nx; whole.N[3 * v + 1] = ny; whole.N[3 * v + 2] = nz; }
                        if (whole.UV != null) { int q = a + off[6]; if (kind[6] == 1) { whole.UV[2 * v] = Half(vd, q); whole.UV[2 * v + 1] = Half(vd, q + 2); } else { whole.UV[2 * v] = BitConverter.ToSingle(vd, q); whole.UV[2 * v + 1] = BitConverter.ToSingle(vd, q + 4); } }
                        if (off[4] >= 0) lamp[v] = vd[a + off[4] + 3];
                    }
                    var by = new Dictionary<int, List<int>>(); bool lit = mats[ma].Role == Role.Lamp;
                    for (int t = 0; t < ni; t += 3)
                    {
                        int a = B.U16(id, ia + 2 * t), b = B.U16(id, ia + 2 * t + 2), c = B.U16(id, ia + 2 * t + 4); if (a >= count || b >= count || c >= count) throw new Oops(r.File + " is damaged (a triangle without points)."); if (a == b || b == c || a == c) continue;
                        int w = own[b] == own[c] ? own[b] : own[a], q = w * 256 + (lit && lamp[a] == lamp[b] && lamp[b] == lamp[c] ? lamp[a] : 0); List<int> l; if (!by.TryGetValue(q, out l)) by[q] = l = new List<int>(); l.Add(a); l.Add(b); l.Add(c);
                    }
                    bool flip = false; if (at >= 0) { float[] m = bones[at].M; flip = m[0] * (m[5] * m[10] - m[6] * m[9]) - m[1] * (m[4] * m[10] - m[6] * m[8]) + m[2] * (m[4] * m[9] - m[5] * m[8]) < 0; }
                    foreach (var q in by) { Piece p = V3.Pick(whole, q.Value); if (p == null) continue; p.Part = bones[q.Key / 256].Name; int id2 = q.Key % 256; if (lit) p.Lamp = LampOf(id2, p.Part); if (flip) for (int t = 0; t < p.T.Length; t += 3) { int x = p.T[t + 1]; p.T[t + 1] = p.T[t + 2]; p.T[t + 2] = x; } V3.Normals(p); into.Add(p); }
                }
            }
        }

        /// GTA V keeps a lamp's job in the vertex colour (the ids as in Vehicle Forge's vehicle_lighting).
        static string LampOf(int id, string bone)
        {
            switch (id) { case 1: case 2: return "headlight"; case 3: case 4: return "taillight"; case 5: case 6: case 7: case 8: return "indicator"; case 9: case 10: case 11: return "brakelight"; case 12: case 13: return "reversinglight"; case 14: case 15: return "drlight"; }
            foreach (string k in new[] { "headlight", "taillight", "indicator", "brakelight", "reversinglight" }) if (bone.StartsWith(k)) return k; return null;
        }

        public static float Half(byte[] b, int o) { int h = B.U16(b, o), e = h >> 10 & 31, m = h & 1023; double v = e == 0 ? m * Math.Pow(2, -24) : e == 31 ? 0 : (1 + m / 1024.0) * Math.Pow(2, e - 15); return (float)((h & 0x8000) != 0 ? -v : v); }
    }

    /// The names of GTA V's car shaders (the files only hold their hashes).
    static class Shaders
    {
        static readonly Dictionary<uint, string> names = new Dictionary<uint, string>();
        static Shaders()
        {
            foreach (string s in ("vehicle_badges vehicle_basic vehicle_blurredrotor vehicle_blurredrotor_emissive vehicle_cloth vehicle_cloth2 vehicle_cutout vehicle_dash_emissive vehicle_dash_emissive_opaque vehicle_decal vehicle_decal2 vehicle_detail vehicle_detail2 vehicle_emissive_alpha vehicle_emissive_opaque vehicle_generic vehicle_interior vehicle_interior2 vehicle_licenseplate vehicle_lights vehicle_lightsemissive vehicle_lightsemissive_siren vehicle_mesh vehicle_mesh2_enveff vehicle_mesh_enveff vehicle_nosplash vehicle_nowater vehicle_paint1 vehicle_paint1_enveff vehicle_paint2 vehicle_paint2_enveff vehicle_paint3 vehicle_paint3_enveff vehicle_paint3_lvr vehicle_paint4 vehicle_paint4_emissive vehicle_paint4_enveff vehicle_paint5_enveff vehicle_paint6 vehicle_paint6_enveff vehicle_paint7 vehicle_paint7_enveff vehicle_paint8 vehicle_paint9 vehicle_paint_carbon vehicle_paint_iridescent vehicle_shuts vehicle_tire vehicle_tire_emissive vehicle_track vehicle_track2 vehicle_track2_emissive vehicle_track_ammo vehicle_track_emissive vehicle_track_siren vehicle_vehglass vehicle_vehglass_inner vehicle_vehglass_crack vehicle_shadow default emissive emissivestrong emissivenight spec normal normal_spec normal_alpha normal_spec_alpha default_spec cutout alpha decal glass glass_env glass_pv spec_alpha reflect").Split(' ')) names[H.Joaat(s)] = s;
        }
        public static string Name(uint h) { string s; return names.TryGetValue(h, out s) ? s : "shader_" + h.ToString("x8"); }
    }
}
