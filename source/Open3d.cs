// LCK Car Maker - reads ordinary 3D cars: .glb / .gltf and .obj. Those files do not say what is a door or a wheel, so the names of the
// parts and materials are read first, and where they are in the file decides the rest (left or right, front or back).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace LckCarMaker
{
    static class Open3d
    {
        class Raw { public string Node, Mat; public Mat M; public bool Clear, Cut; public Piece P; }
        static bool Has(string s, string re) { return Regex.IsMatch(s ?? "", re, RegexOptions.IgnoreCase); }
        const string Wheel = "wheel|tire|tyre|(^|[^a-z])rims?([^a-z]|$)|hub ?cap|brake.?(disc|disk|rotor|pad|cal)|caliper|rotor|spokes", NotWheel = "steer|arch|well|house|housing|fender|spare|cover.?trunk";

        public static Scene Load(string file, bool turn, Action<string> log)
        {
            string e = Path.GetExtension(file).ToLowerInvariant(); List<Raw> raw; var notes = new List<string>(); if (e == ".obj") raw = Obj(file, notes); else raw = Gltf(file, notes); if (raw.Count == 0) throw new Oops(Path.GetFileName(file) + " has no triangles in it.");
            string name = Path.GetFileNameWithoutExtension(file); if (Has(name, "^(scene|model|untitled|source)$")) name = Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(file))); return Sort(raw, name, turn, notes, log);
        }

        // ---- .glb and .gltf ----
        class J { public object O; public J(object o) { O = o; } public J this[string k] { get { var d = O as Dictionary<string, object>; object v; return new J(d != null && d.TryGetValue(k, out v) ? v : null); } } public J this[int i] { get { var a = O as IList; return new J(a != null && i >= 0 && i < a.Count ? a[i] : null); } } public int N { get { var a = O as IList; return a == null ? 0 : a.Count; } } public bool Is { get { return O != null; } } public int I(int d) { return O == null ? d : Convert.ToInt32(O, CultureInfo.InvariantCulture); } public float F(float d) { return O == null ? d : Convert.ToSingle(O, CultureInfo.InvariantCulture); } public string S { get { return O as string ?? ""; } } public float[] A(params float[] d) { if (N != d.Length) return d; var r = new float[N]; for (int i = 0; i < N; i++) r[i] = this[i].F(0); return r; } }

        static List<Raw> Gltf(string file, List<string> notes)
        {
            byte[] b = File.ReadAllBytes(file), bin = null; string text; if (b.Length > 20 && B.U32(b, 0) == 0x46546c67) { int n = (int)B.U32(b, 12); if (n < 0 || 20L + n > b.Length) throw new Oops(Path.GetFileName(file) + " is damaged."); text = Encoding.UTF8.GetString(b, 20, n); int o = 20 + n; if (o + 8 <= b.Length) { int m = (int)B.U32(b, o); if (m < 0 || o + 8L + m > b.Length) throw new Oops(Path.GetFileName(file) + " is cut short. Download it again."); bin = B.Sub(b, o + 8, m); } } else text = Encoding.UTF8.GetString(b);
            J j; try { j = new J(new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 200 }.DeserializeObject(text)); } catch (ArgumentException) { throw new Oops(Path.GetFileName(file) + " is not a glTF model."); }
            for (int i = 0; i < j["extensionsRequired"].N; i++) { string x = j["extensionsRequired"][i].S; if (x.Contains("draco") || x.Contains("meshopt")) throw new Oops("this model is packed with " + x + ", which this program cannot open. Open it in Blender and export it again as .glb with Compression off."); }
            string dir = Path.GetDirectoryName(Path.GetFullPath(file)); Func<string, byte[]> uri = u => { if (u.StartsWith("data:")) return Convert.FromBase64String(u.Substring(u.IndexOf(',') + 1)); string p = Path.GetFullPath(Path.Combine(dir, Uri.UnescapeDataString(u))); if (!p.StartsWith(dir, StringComparison.OrdinalIgnoreCase)) throw new Oops("the model points at a file outside its own folder: " + u); if (!File.Exists(p)) return null; return File.ReadAllBytes(p); };
            var bufs = new byte[j["buffers"].N][]; for (int i = 0; i < bufs.Length; i++) { string u = j["buffers"][i]["uri"].S; bufs[i] = u.Length == 0 ? bin : uri(u); if (bufs[i] == null) throw new Oops("a file that belongs to this model is missing: " + (u.Length > 80 ? "its data" : u)); }
            Func<int, int, float[]> read = (ai, want) =>
            {
                J a = j["accessors"][ai]; if (!a.Is) return null; int count = a["count"].I(0), ct = a["componentType"].I(0), have = a["type"].S == "SCALAR" ? 1 : a["type"].S == "VEC2" ? 2 : a["type"].S == "VEC3" ? 3 : 4, z = ct == 5120 || ct == 5121 ? 1 : ct == 5122 || ct == 5123 ? 2 : 4; bool norm = a["normalized"].Is && (bool)a["normalized"].O; var r = new float[count * want]; if (!a["bufferView"].Is) return r; J v = j["bufferViews"][a["bufferView"].I(0)]; byte[] d = bufs[v["buffer"].I(0)]; int at = v["byteOffset"].I(0) + a["byteOffset"].I(0), st = v["byteStride"].I(have * z); if (count > 0 && at + (long)st * (count - 1) + have * z > d.Length) throw new Oops("the model is damaged (it points past its end).");
                for (int i = 0; i < count; i++) for (int k = 0; k < Math.Min(want, have); k++) { int o = at + i * st + k * z; float x; switch (ct) { case 5120: x = (sbyte)d[o]; if (norm) x = Math.Max(-1, x / 127); break; case 5121: x = d[o]; if (norm) x /= 255; break; case 5122: x = (short)B.U16(d, o); if (norm) x = Math.Max(-1, x / 32767); break; case 5123: x = B.U16(d, o); if (norm) x /= 65535; break; case 5125: x = B.U32(d, o); break; default: x = BitConverter.ToSingle(d, o); break; } r[i * want + k] = x; } return r;
            };
            Func<int, int[]> idx = ai => { J a = j["accessors"][ai], v = j["bufferViews"][a["bufferView"].I(0)]; int n = a["count"].I(0), ct = a["componentType"].I(0), z = ct == 5121 ? 1 : ct == 5123 ? 2 : 4, at = v["byteOffset"].I(0) + a["byteOffset"].I(0); byte[] d = bufs[v["buffer"].I(0)]; if (at + (long)n * z > d.Length) throw new Oops("the model is damaged (it points past its end)."); var r = new int[n]; for (int i = 0; i < n; i++) r[i] = z == 1 ? d[at + i] : z == 2 ? B.U16(d, at + 2 * i) : (int)B.U32(d, at + 4 * i); return r; };
            var pics = new Dictionary<int, Pic>(); Func<J, Pic> pic = t => { if (!t.Is) return null; J tx = j["textures"][t["index"].I(-1)]; int im = tx["source"].I(-1); if (im < 0) { im = tx["extensions"]["EXT_texture_webp"]["source"].I(-1); } if (im < 0) return null; Pic p; if (pics.TryGetValue(im, out p)) return p; J g = j["images"][im]; byte[] d = null; if (g["bufferView"].Is) { J v = j["bufferViews"][g["bufferView"].I(0)]; d = B.Sub(bufs[v["buffer"].I(0)], v["byteOffset"].I(0), v["byteLength"].I(0)); } else if (g["uri"].Is) d = uri(g["uri"].S); p = d == null ? null : Pics.FromFile("image" + im, d); if (p == null) notes.Add("picture " + im + " could not be opened, its parts get a plain colour"); return pics[im] = p; };
            var mats = new Dictionary<int, Raw>(); Func<int, Raw> mat = i => { Raw r; if (mats.TryGetValue(i, out r)) return r; J m = j["materials"][i], pb = m["pbrMetallicRoughness"], sg = m["extensions"]["KHR_materials_pbrSpecularGlossiness"]; float[] c = sg.Is ? sg["diffuseFactor"].A(1, 1, 1, 1) : pb["baseColorFactor"].A(1, 1, 1, 1); var q = new Mat { Name = m["name"].S, Dif = pic(sg.Is ? sg["diffuseTexture"] : pb["baseColorTexture"]), Bump = pic(m["normalTexture"]), Metal = sg.Is ? 0 : pb["metallicFactor"].F(1) * (pb["metallicRoughnessTexture"].Is ? 0.3f : 1), Rough = sg.Is ? 1 - sg["glossinessFactor"].F(1) : pb["roughnessFactor"].F(1) * (pb["metallicRoughnessTexture"].Is ? 0.6f : 1) }; for (int k = 0; k < 3; k++) q.Color[k] = Srgb(c[k]); q.Color[3] = c[3]; q.Dif = Tint(q.Dif, q.Color); string am = m["alphaMode"].S; r = new Raw { Mat = q.Name, M = q, Clear = am == "BLEND" || m["extensions"]["KHR_materials_transmission"]["transmissionFactor"].F(0) > 0.3f, Cut = am == "MASK" }; return mats[i] = r; };
            var o2 = new List<Raw>(); Action<int, double[], string, int> walk = null; walk = (ni, up, path, deep) =>
            {
                if (deep > 100) return; J n = j["nodes"][ni]; double[] m = Mul(up, Local(n)); string nm = path + "/" + n["name"].S; if (n["mesh"].Is)
                {
                    J me = j["meshes"][n["mesh"].I(0)]; for (int i = 0; i < me["primitives"].N; i++)
                    {
                        J p = me["primitives"][i]; if (p["mode"].I(4) != 4 || !p["attributes"]["POSITION"].Is) continue; if (p["extensions"]["KHR_draco_mesh_compression"].Is) throw new Oops("this model is packed with Draco, which this program cannot open. Open it in Blender and export it again as .glb with Compression off."); float[] P = read(p["attributes"]["POSITION"].I(-1), 3), N = p["attributes"]["NORMAL"].Is ? read(p["attributes"]["NORMAL"].I(-1), 3) : null; int mi = p["material"].I(-1); int uvn = 0; J bt = j["materials"][mi]["pbrMetallicRoughness"]["baseColorTexture"]; uvn = bt["texCoord"].I(0); J ua = p["attributes"]["TEXCOORD_" + uvn]; float[] U = ua.Is ? read(ua.I(-1), 2) : null; J tt = bt["extensions"]["KHR_texture_transform"]; if (tt.Is && U != null) { float[] of = tt["offset"].A(0, 0), sc = tt["scale"].A(1, 1); double ro = tt["rotation"].F(0), cs = Math.Cos(ro), sn = Math.Sin(ro); U = (float[])U.Clone(); for (int k = 0; k < U.Length; k += 2) { double x = U[k] * sc[0], y = U[k + 1] * sc[1]; U[k] = (float)(x * cs + y * sn + of[0]); U[k + 1] = (float)(-x * sn + y * cs + of[1]); } }
                        int cnt = P.Length / 3; int[] T = p["indices"].Is ? idx(p["indices"].I(-1)) : Enumerable.Range(0, cnt / 3 * 3).ToArray(); if (T.Any(x => x < 0 || x >= cnt)) throw new Oops("the model is damaged (a triangle without points)."); var q = new Piece { P = new float[P.Length], N = N == null ? null : new float[P.Length], UV = U, T = T.Length % 3 == 0 ? T : T.Take(T.Length / 3 * 3).ToArray() };
                        for (int k = 0; k < cnt; k++) { double x = P[3 * k], y = P[3 * k + 1], z = P[3 * k + 2]; double X = m[0] * x + m[1] * y + m[2] * z + m[3], Y = m[4] * x + m[5] * y + m[6] * z + m[7], Z = m[8] * x + m[9] * y + m[10] * z + m[11]; q.P[3 * k] = (float)X; q.P[3 * k + 1] = (float)-Z; q.P[3 * k + 2] = (float)Y; if (N == null) continue; x = N[3 * k]; y = N[3 * k + 1]; z = N[3 * k + 2]; double[] c = Cof(m); X = c[0] * x + c[1] * y + c[2] * z; Y = c[3] * x + c[4] * y + c[5] * z; Z = c[6] * x + c[7] * y + c[8] * z; q.N[3 * k] = (float)X; q.N[3 * k + 1] = (float)-Z; q.N[3 * k + 2] = (float)Y; }
                        Raw ma = mi >= 0 ? mat(mi) : new Raw { Mat = "", M = new Mat() }; o2.Add(new Raw { Node = nm + "/" + me["name"].S, Mat = ma.Mat, M = ma.M, Clear = ma.Clear, Cut = ma.Cut, P = q });
                    }
                }
                for (int i = 0; i < n["children"].N; i++) walk(n["children"][i].I(-1), m, nm, deep + 1);
            };
            J sc0 = j["scenes"][j["scene"].I(0)]; double[] one = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0 }; for (int i = 0; i < sc0["nodes"].N; i++) walk(sc0["nodes"][i].I(-1), one, "", 0); return o2;
        }
        static double[] Cof(double[] m) { double s = Math.Sign(m[0] * (m[5] * m[10] - m[6] * m[9]) - m[1] * (m[4] * m[10] - m[6] * m[8]) + m[2] * (m[4] * m[9] - m[5] * m[8])); if (s == 0) s = 1; return new[] { s * (m[5] * m[10] - m[6] * m[9]), s * (m[6] * m[8] - m[4] * m[10]), s * (m[4] * m[9] - m[5] * m[8]), s * (m[2] * m[9] - m[1] * m[10]), s * (m[0] * m[10] - m[2] * m[8]), s * (m[1] * m[8] - m[0] * m[9]), s * (m[1] * m[6] - m[2] * m[5]), s * (m[2] * m[4] - m[0] * m[6]), s * (m[0] * m[5] - m[1] * m[4]) }; }
        static double[] Mul(double[] a, double[] b) { var r = new double[12]; for (int i = 0; i < 3; i++) for (int k = 0; k < 4; k++) r[4 * i + k] = a[4 * i] * b[k] + a[4 * i + 1] * b[4 + k] + a[4 * i + 2] * b[8 + k] + (k == 3 ? a[4 * i + 3] : 0); return r; }
        static double[] Local(J n) { if (n["matrix"].N == 16) { var r = new double[12]; for (int i = 0; i < 3; i++) for (int k = 0; k < 4; k++) r[4 * i + k] = n["matrix"][4 * k + i].F(0); return r; } float[] t = n["translation"].A(0, 0, 0), q = n["rotation"].A(0, 0, 0, 1), s = n["scale"].A(1, 1, 1); double x = q[0], y = q[1], z = q[2], w = q[3]; return new[] { (1 - 2 * (y * y + z * z)) * s[0], 2 * (x * y - z * w) * s[1], 2 * (x * z + y * w) * s[2], t[0], 2 * (x * y + z * w) * s[0], (1 - 2 * (x * x + z * z)) * s[1], 2 * (y * z - x * w) * s[2], t[1], 2 * (x * z - y * w) * s[0], 2 * (y * z + x * w) * s[1], (1 - 2 * (x * x + y * y)) * s[2], t[2] }; }
        static float Srgb(float v) { v = Math.Max(0, Math.Min(1, v)); return v <= 0.0031308f ? v * 12.92f : (float)(1.055 * Math.Pow(v, 1 / 2.4) - 0.055); }
        static Pic Tint(Pic p, float[] c) { if (p == null || p.Format != 87 || c[0] > .98 && c[1] > .98 && c[2] > .98) return p; byte[] d = (byte[])p.Levels[0].Clone(); for (int i = 0; i < d.Length; i += 4) { d[i] = (byte)(d[i] * c[2]); d[i + 1] = (byte)(d[i + 1] * c[1]); d[i + 2] = (byte)(d[i + 2] * c[0]); } return new Pic { Name = p.Name + "_" + (int)(c[0] * 255) + "_" + (int)(c[1] * 255) + "_" + (int)(c[2] * 255), W = p.W, H = p.H, Format = 87, Levels = new List<byte[]> { d } }; }

        // ---- .obj ----
        static List<Raw> Obj(string file, List<string> notes)
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(file)); var V = new List<float>(); var N = new List<float>(); var U = new List<float>(); var lib = new Dictionary<string, Raw>(); string node = "", mat = ""; var sets = new Dictionary<string, Build>(); Build cur = null; var none = new Raw { Mat = "", M = new Mat() }; Func<string, float> f = s => { float x; return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out x) ? x : 0; }; var sp = new[] { ' ', '\t' };
            foreach (string line in File.ReadLines(file))
            {
                if (line.Length < 2) continue; string[] w = line.Split(sp, StringSplitOptions.RemoveEmptyEntries); if (w.Length < 2) continue; switch (w[0])
                {
                    case "v": if (w.Length > 3) { V.Add(f(w[1])); V.Add(f(w[2])); V.Add(f(w[3])); } break;
                    case "vn": if (w.Length > 3) { N.Add(f(w[1])); N.Add(f(w[2])); N.Add(f(w[3])); } break;
                    case "vt": if (w.Length > 2) { U.Add(f(w[1])); U.Add(1 - f(w[2])); } break;
                    case "o": case "g": node = line.Substring(2).Trim(); cur = null; break;
                    case "usemtl": mat = line.Substring(7).Trim(); cur = null; break;
                    case "mtllib": Mtl(Path.Combine(dir, Path.GetFileName(line.Substring(7).Trim().Replace('\\', '/'))), dir, lib, notes, f); break;
                    case "f":
                        if (cur == null) { string k = node + "\n" + mat; if (!sets.TryGetValue(k, out cur)) { Raw m; if (!lib.TryGetValue(mat, out m)) m = new Raw { Mat = mat, M = new Mat { Name = mat, Color = new float[] { .6f, .6f, .6f, 1 } } }; sets[k] = cur = new Build { R = new Raw { Node = node, Mat = mat, M = m.M, Clear = m.Clear, Cut = m.Cut } }; if (!lib.ContainsKey(mat)) lib[mat] = m; } }
                        var at = new int[w.Length - 1]; for (int i = 1; i < w.Length; i++) { string[] q = w[i].Split('/'); int a, b = 0, c = 0; int.TryParse(q[0], out a); if (q.Length > 1) int.TryParse(q[1], out b); if (q.Length > 2) int.TryParse(q[2], out c); a = a < 0 ? V.Count / 3 + a : a - 1; b = b < 0 ? U.Count / 2 + b : b - 1; c = c < 0 ? N.Count / 3 + c : c - 1; if (a < 0 || 3 * a + 2 >= V.Count) throw new Oops("the .obj is damaged (a triangle without points)."); var key = Tuple.Create(a, b, c); int n; if (!cur.Map.TryGetValue(key, out n)) { cur.Map[key] = n = cur.Map.Count; for (int k = 0; k < 3; k++) { cur.P.Add(V[3 * a + k]); cur.N.Add(c >= 0 && 3 * c + 2 < N.Count ? N[3 * c + k] : 0); } bool uv = b >= 0 && 2 * b + 1 < U.Count; cur.U.Add(uv ? U[2 * b] : 0); cur.U.Add(uv ? U[2 * b + 1] : 0); } at[i - 1] = n; }
                        for (int i = 2; i < at.Length; i++) { cur.T.Add(at[0]); cur.T.Add(at[i - 1]); cur.T.Add(at[i]); } break;
                }
            }
            var r = new List<Raw>(); foreach (Build b in sets.Values) { b.R.P = new Piece { P = b.P.ToArray(), N = b.N.ToArray(), UV = b.U.ToArray(), T = b.T.ToArray() }; r.Add(b.R); }
            // which way is up: a car is lower than it is wide
            float[] box = Scene.Box(r.Select(x => x.P)); if (r.Count > 0 && box[4] - box[1] < box[5] - box[2]) foreach (Raw x in r) for (int i = 0; i < x.P.P.Length; i += 3) { float y = x.P.P[i + 1]; x.P.P[i + 1] = -x.P.P[i + 2]; x.P.P[i + 2] = y; y = x.P.N[i + 1]; x.P.N[i + 1] = -x.P.N[i + 2]; x.P.N[i + 2] = y; } return r;
        }
        class Build { public Raw R; public Dictionary<Tuple<int, int, int>, int> Map = new Dictionary<Tuple<int, int, int>, int>(); public List<float> P = new List<float>(), N = new List<float>(), U = new List<float>(); public List<int> T = new List<int>(); }
        static void Mtl(string file, string dir, Dictionary<string, Raw> lib, List<string> notes, Func<string, float> f)
        {
            if (!File.Exists(file)) { notes.Add(Path.GetFileName(file) + " is missing, so the parts have no pictures"); return; } Raw c = null; var pics = new Dictionary<string, Pic>(); Dictionary<string, string> all = null; Func<string, Pic> pic = s => { s = Path.GetFileName(s.Trim().Replace('\\', '/')).ToLowerInvariant(); Pic p; if (pics.TryGetValue(s, out p)) return p; if (all == null) { all = new Dictionary<string, string>(); foreach (string x in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Take(20000)) all[Path.GetFileName(x).ToLowerInvariant()] = x; } string q; if (!all.TryGetValue(s, out q)) { int sp = s.LastIndexOf(' '); if (sp < 0 || !all.TryGetValue(s.Substring(sp + 1), out q)) { notes.Add("picture " + s + " is missing"); return pics[s] = null; } } p = Pics.FromFile(s, File.ReadAllBytes(q)); if (p == null) notes.Add("picture " + s + " could not be opened"); return pics[s] = p; };
            foreach (string l0 in File.ReadLines(file)) { string l = l0.Trim(); int s = l.IndexOfAny(new[] { ' ', '\t' }); if (s < 0) continue; string k = l.Substring(0, s).ToLowerInvariant(), v = l.Substring(s + 1).Trim(); if (k == "newmtl") { lib[v] = c = new Raw { Mat = v, M = new Mat { Name = v } }; continue; } if (c == null) continue; string[] w = v.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries); if (k == "kd" && w.Length > 2) for (int i = 0; i < 3; i++) c.M.Color[i] = Math.Max(0, Math.Min(1, f(w[i]))); else if (k == "d") c.Clear |= f(w[w.Length - 1]) < 0.95f; else if (k == "tr") c.Clear |= f(w[w.Length - 1]) > 0.05f && f(w[w.Length - 1]) < 1; else if (k == "ns") c.M.Rough = (float)Math.Max(0.1, Math.Min(0.9, 1 - Math.Sqrt(f(v)) / 32)); else if (k == "map_kd") { c.M.Dif = pic(v); c.M.Color = new float[] { 1, 1, 1, 1 }; } else if (k == "map_d") c.Cut = true; else if (k == "norm") c.M.Bump = pic(v); }
        }

        // ---- what is what ----
        static Scene Sort(List<Raw> raw, string name, bool turn, List<string> notes, Action<string> log)
        {
            var s = new Scene { Name = name, Title = name, Notes = notes };
            foreach (Raw r in raw) { Piece p = r.P; bool n = p.N != null; if (n) V3.Normals(p); if (n) for (int t = 0; t < p.T.Length; t += 3) { float[] f = V3.Face(p, t); float d = 0; for (int k = 0; k < 3; k++) { int a = 3 * p.T[t + k]; d += f[0] * p.N[a] + f[1] * p.N[a + 1] + f[2] * p.N[a + 2]; } if (d < 0) { int x = p.T[t + 1]; p.T[t + 1] = p.T[t + 2]; p.T[t + 2] = x; } } else V3.Normals(p); }
            // lengthways, 4.5 long, the middle at zero
            Func<string, string, bool> any = (n, re) => Has(n, re); float[] b = Scene.Box(raw.Select(r => r.P)); if (b[3] - b[0] > b[4] - b[1]) Turn(raw, (x, y) => new[] { -y, x }); b = Scene.Box(raw.Select(r => r.P)); float k0 = 4.5f / Math.Max(1e-9f, b[4] - b[1]); foreach (Raw r in raw) for (int i = 0; i < r.P.P.Length; i += 3) { r.P.P[i] = (r.P.P[i] - (b[0] + b[3]) / 2) * k0; r.P.P[i + 1] = (r.P.P[i + 1] - (b[1] + b[4]) / 2) * k0; r.P.P[i + 2] = (r.P.P[i + 2] - b[2]) * k0; }
            // which end is the front: every part whose name tells has a vote
            float vote = 0; foreach (Raw r in raw) { string n = r.Node.Substring(r.Node.LastIndexOf('/') + 1) + " " + r.Node + " " + r.Mat; float[] q = Scene.Box(new[] { r.P }); float y = (q[1] + q[4]) / 2; if (Math.Abs(y) < 0.3f && !any(n, "windshield|windscreen")) continue; float v = any(n, "head.?(light|lamp)|hood|bonnet|grill|windshield|windscreen|front") ? 1 : 0; if (any(n, "tail.?(light|lamp)|trunk|boot(?!h)|exhaust|muffler|rear|back|revers|brake.?light")) v -= 1; vote += v * Math.Sign(y); }
            if (vote < 0) Turn(raw, (x, y) => new[] { -x, -y }); if (vote == 0) notes.Add("nothing in the file tells which end is the front: if the car drives backwards, make it again with \"Turn it round\""); if (turn) Turn(raw, (x, y) => new[] { -x, -y });
            Wheels(raw, s, log);
            // roles and parts
            var kept = new Dictionary<string, Mat>(); Func<Raw, Role, Mat> of = (r, role) => { string key = role + "|" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(r.M); Mat m; if (kept.TryGetValue(key, out m)) return m; m = new Mat { Name = r.M.Name, Role = role, Dif = r.M.Dif, Bump = r.M.Bump, Color = r.M.Color, Metal = r.M.Metal, Rough = r.M.Rough, Shader = "" }; return kept[key] = m; };
            string body = "paint|body|carosser|carrocer|karosser|lack|exterior|car.?colou?r|^main"; bool named = raw.Any(r => r.P != null && any(r.Mat, body) && r.M.Dif == null && !r.Clear); Mat biggest = null; if (!named && !raw.Any(r => r.P != null && r.M.Dif != null && any(r.Mat + r.Node, body))) { double top = 0; foreach (var g in raw.Where(r => r.P != null && r.M.Dif == null && !r.Clear && !any(r.Mat, "glass|rubber|tire|tyre|interior|chrome|black|plastic|leather|metal")).GroupBy(r => r.M)) { double a = g.Sum(r => Area(r.P)); if (a > top) { top = a; biggest = g.Key; } } }
            var glass = new List<Piece>(); foreach (Raw r in raw)
            {
                if (r.P == null) continue; string leaf = Leaf(r.Node), n = leaf + " " + r.Mat; bool clear = r.Clear && r.M.Color[3] < 0.97f || r.Clear && any(n, "glass|window|wind.?(shield|screen)") || any(r.Mat, "glass|window|wind.?(shield|screen)") && r.M.Dif == null; string lamp = any(n, "head.?(light|lamp)") ? "headlight" : any(n, "revers|back.?up.?l") ? "reversinglight" : any(n, "blink|indicator|turn.?sig|winker") ? "indicator" : any(n, "brake.?(light|lamp)|stop.?(light|lamp)") ? "brakelight" : any(n, "tail.?(light|lamp)|rear.?(light|lamp)|back.?(light|lamp)") ? "taillight" : any(n, "drl|day.?(light|time)|fog.?(light|lamp)|front.?(light|lamp)") ? "drlight" : null; if (lamp != null && any(n, "hous|case|frame|bezel|base|cover.?black")) lamp = null;
                Role role = clear ? Role.Glass : lamp != null ? Role.Lamp : r.Clear || r.Cut ? Role.Cutout : (named && any(r.Mat, body) && r.M.Dif == null) || r.M == biggest ? Role.Paint : Role.Solid; Mat m = of(r, role); if (role == Role.Paint) { m.Metal = 0.3f; m.Rough = 0.25f; }
                string part = any(leaf, "door") && !any(leaf, "trunk|boot|outdoor|hatch|tail") ? "door" : any(leaf, "mirror|door.?handle") && !any(leaf, "inter|inside|centre|center") ? "door?" : any(leaf, "bonnet|(^|[^a-z])hood") ? "bonnet" : any(leaf, "trunk|tail.?gate|hatch|boot(?!h)|deck.?lid") && !any(leaf, "floor|inner.?carpet") ? "boot" : any(leaf, "bumper") ? "bumper" : any(leaf, "steering|steer.?wheel") && !any(leaf, "column|rack") ? "steeringwheel" : null;
                foreach (Piece p in lamp != null || part == "door" || part == "door?" ? Sides(r.P) : new List<Piece> { r.P })
                {
                    p.M = m; p.Lamp = role == Role.Lamp ? lamp : null; float[] q = Scene.Box(new[] { p }); float x = (q[0] + q[3]) / 2, y = (q[1] + q[4]) / 2; string side = x < 0 ? "d" : "p"; p.Part = lamp != null && role != Role.Solid ? lamp + (x < 0 ? "_l" : "_r") : part == "door" || part == "door?" ? part + side + (y > -0.25f ? "f" : "r") : part == "bumper" ? (y > 0 ? "bumper_f" : "bumper_r") : part ?? "bodyshell"; if (role == Role.Glass && p.Part == "bodyshell") glass.Add(p); s.Near.Add(p);
                }
            }
            // doors that are really there, what hangs on them, and their hinges
            foreach (string d in new[] { "df", "pf", "dr", "pr" })
            {
                var ps = s.Near.Where(p => p.Part == "door" + d).ToList(); string bone = "door_" + (d[0] == 'd' ? "dside_" : "pside_") + d[1], win = "window_" + (d[0] == 'd' ? "l" : "r") + d[1]; float[] q = Scene.Box(ps); bool ok = ps.Count > 0 && q[4] - q[1] > 0.5f && q[4] - q[1] < 2f; foreach (Piece p in ps) p.Part = ok ? bone : "bodyshell"; foreach (Piece p in s.Near.Where(p => p.Part == "door?" + d)) p.Part = ok ? bone : "bodyshell"; if (!ok) continue; s.Parent[win] = bone; s.Pivot[bone] = new[] { d[0] == 'd' ? q[0] + 0.06f : q[3] - 0.06f, q[4], (q[2] + q[5]) / 2 };
                foreach (Piece p in glass) { float[] g = Scene.Box(new[] { p }); if (g[3] - g[0] < 0.6f && ((g[0] + g[3]) / 2 < 0) == (d[0] == 'd') && Math.Min(g[4], q[4] + 0.1f) - Math.Max(g[1], q[1] - 0.1f) > 0.7f * (g[4] - g[1])) p.Part = win; }
            }
            foreach (Piece p in glass) if (p.Part == "bodyshell") { float[] g = Scene.Box(new[] { p }); float y = (g[1] + g[4]) / 2; if (g[3] - g[0] > 0.7f && g[4] - g[1] < 1.6f) p.Part = y > 0 ? "windscreen" : "windscreen_r"; }
            foreach (string l in new[] { "bonnet", "boot" }) { var ps = s.Near.Where(p => p.Part == l).ToList(); if (ps.Count == 0) continue; float[] q = Scene.Box(ps); bool front = (q[1] + q[4]) / 2 > 0; s.Pivot[l] = new[] { (q[0] + q[3]) / 2, front ? q[1] : q[4], q[5] }; } { var ps = s.Near.Where(p => p.Part == "steeringwheel").ToList(); if (ps.Count > 0) { float[] q = Scene.Box(ps); s.Pivot["steeringwheel"] = new[] { (q[0] + q[3]) / 2, (q[1] + q[4]) / 2, (q[2] + q[5]) / 2 }; } }
            if (!s.Near.Any(p => p.M.Role == Role.Paint)) notes.Add("the body has its colours in its pictures, so it keeps those: respraying it will not change it"); if (!s.Near.Any(p => p.Part.StartsWith("door_"))) notes.Add("the doors are not separate parts in this model, so they will not open"); return s;
        }
        static string Leaf(string n) { string[] w = n.Split('/'); string r = ""; foreach (string x in w) if (x.Length > 0 && !Has(x, "^(object_|sketchfab|rootnode|root$|scene|mesh_?\\d*$|node_?\\d*$|.*\\.(fbx|obj|gles|gltf|dae))")) r = r.Length > 0 && w[w.Length - 1] != x && r.Contains(x) ? r : r + " " + x; var p = r.Trim().Split(' '); return p.Length > 3 ? string.Join(" ", p.Skip(p.Length - 3).ToArray()) : r; }
        static double Area(Piece p) { double a = 0; for (int t = 0; t < p.T.Length; t += 3) a += V3.Len(V3.Face(p, t)) / 2; return a; }
        static void Turn(List<Raw> raw, Func<float, float, float[]> f) { foreach (Raw r in raw) foreach (float[] a in new[] { r.P.P, r.P.N }) for (int i = 0; i < a.Length; i += 3) { float[] q = f(a[i], a[i + 1]); a[i] = q[0]; a[i + 1] = q[1]; } }
        static List<Piece> Sides(Piece p) { float[] b = Scene.Box(new[] { p }); if (b[0] > -0.1f || b[3] < 0.1f) return new List<Piece> { p }; return Cut(p, t => Mid(p, t, 0) < 0 ? 0 : 1).Values.ToList(); }
        static float Mid(Piece p, int t, int axis) { return (p.P[3 * p.T[t] + axis] + p.P[3 * p.T[t + 1] + axis] + p.P[3 * p.T[t + 2] + axis]) / 3; }
        static Dictionary<int, Piece> Cut(Piece p, Func<int, int> which) { var l = new Dictionary<int, List<int>>(); for (int t = 0; t < p.T.Length; t += 3) { int w = which(t); List<int> q; if (!l.TryGetValue(w, out q)) l[w] = q = new List<int>(); q.Add(p.T[t]); q.Add(p.T[t + 1]); q.Add(p.T[t + 2]); } var r = new Dictionary<int, Piece>(); foreach (var x in l) { Piece q = V3.Pick(p, x.Value); if (q != null) r[x.Key] = q; } return r; }

        /// Finds the four wheels (by name, else by shape) and takes them out: the game puts the donor's wheels there.
        static void Wheels(List<Raw> raw, Scene s, Action<string> log)
        {
            string[] nm = { "wheel_lf", "wheel_rf", "wheel_lr", "wheel_rr" }; var byName = raw.Where(r => Has(Leaf(r.Node) + " " + r.Mat, Wheel) && !Has(Leaf(r.Node), NotWheel) && !Has(Leaf(r.Node), "light|lamp")).ToList(); float[][] box = null; if (byName.Count > 0) box = Four(byName.Select(r => r.P)); string how = "by name";
            // islands: triangles that hang together
            var isl = new List<Tuple<Raw, List<int>, float[]>>(); foreach (Raw r in raw) foreach (var l in Islands(r.P)) { var b = new[] { 1e9f, 1e9f, 1e9f, -1e9f, -1e9f, -1e9f }; foreach (int i in l) for (int k = 0; k < 3; k++) { b[k] = Math.Min(b[k], r.P.P[3 * i + k]); b[k + 3] = Math.Max(b[k + 3], r.P.P[3 * i + k]); } isl.Add(Tuple.Create(r, l, b)); }
            if (box == null) { how = "by shape"; var round = isl.Where(i => { float h = i.Item3[5] - i.Item3[2], d = i.Item3[4] - i.Item3[1], w = i.Item3[3] - i.Item3[0]; return h > 0.45f && h < 1f && Math.Abs(h - d) < 0.1f * h && w < 0.75f * h && w > 0.08f && i.Item3[2] < 0.25f && Math.Abs(i.Item3[0] + i.Item3[3]) / 2 > 0.4f; }).ToList(); if (round.Count >= 4) box = Four(round.Select(i => V3.Pick(i.Item1.P, i.Item2)).Where(p => p != null)); }
            if (box == null) { s.Notes.Add("no wheels were found in the model: it is sized by its length instead. If it has wheels, they will sit next to the donor's"); return; }
            for (int i = 0; i < 4; i++) s.Pivot[nm[i]] = new[] { (box[i][0] + box[i][3]) / 2, (box[i][1] + box[i][4]) / 2, (box[i][2] + box[i][5]) / 2 }; log("wheels found " + how); var gone = new HashSet<Raw>(how == "by name" ? byName : new List<Raw>());
            var keep = new Dictionary<Raw, List<int>>(); foreach (var i in isl) { if (gone.Contains(i.Item1)) continue; float[] q = i.Item3; bool inside = box.Any(w => { float r = Math.Max(w[4] - w[1], w[5] - w[2]) / 2 * 1.03f, cy = (w[1] + w[4]) / 2, cz = (w[2] + w[5]) / 2; return q[0] > w[0] - 0.06f && q[3] < w[3] + 0.06f && q[1] > cy - r && q[4] < cy + r && q[2] > cz - r && q[5] < cz + r; }); if (inside) continue; List<int> l; if (!keep.TryGetValue(i.Item1, out l)) keep[i.Item1] = l = new List<int>(); l.AddRange(i.Item2); }
            foreach (Raw r in raw) { List<int> l; r.P = keep.TryGetValue(r, out l) ? V3.Pick(r.P, l) : null; }
        }
        static float[][] Four(IEnumerable<Piece> ps)
        {
            var l = ps.ToList(); float[] b = Scene.Box(l); float my = (b[1] + b[4]) / 2; var r = new float[4][]; for (int i = 0; i < 4; i++) r[i] = new[] { 1e9f, 1e9f, 1e9f, -1e9f, -1e9f, -1e9f }; foreach (Piece p in l) for (int t = 0; t < p.T.Length; t += 3) { float[] q = r[(Mid(p, t, 0) < 0 ? 0 : 1) + (Mid(p, t, 1) > my ? 0 : 2)]; for (int j = 0; j < 3; j++) for (int k = 0; k < 3; k++) { float v = p.P[3 * p.T[t + j] + k]; q[k] = Math.Min(q[k], v); q[k + 3] = Math.Max(q[k + 3], v); } }
            foreach (float[] q in r) { float h = q[5] - q[2], d = q[4] - q[1]; if (h < 0.35f || h > 1.3f || Math.Abs(h - d) > 0.3f * h || q[3] - q[0] > 1.1f * h) return null; } if (r[0][1] - r[2][4] < 0.3f) return null; return r;
        }
        static List<List<int>> Islands(Piece p)
        {
            var spot = new Dictionary<long, int>(Slim.mix); int n = p.Points; var up = new int[n]; for (int i = 0; i < n; i++) { long k = (long)Math.Round(p.P[3 * i] * 5000) & 0x1fffff | ((long)Math.Round(p.P[3 * i + 1] * 5000) & 0x1fffff) << 21 | ((long)Math.Round(p.P[3 * i + 2] * 5000) & 0x1fffff) << 42; int f; if (!spot.TryGetValue(k, out f)) spot[k] = f = i; up[i] = f; } Func<int, int> top = i => { while (up[i] != i) { up[i] = up[up[i]]; i = up[i]; } return i; };
            for (int t = 0; t < p.T.Length; t += 3) { int a = top(p.T[t]), b = top(p.T[t + 1]); if (a != b) up[b] = a; int c = top(p.T[t + 2]); if (c != a) up[c] = a; } var r = new Dictionary<int, List<int>>(); for (int t = 0; t < p.T.Length; t += 3) { int a = top(p.T[t]); List<int> l; if (!r.TryGetValue(a, out l)) r[a] = l = new List<int>(); l.Add(p.T[t]); l.Add(p.T[t + 1]); l.Add(p.T[t + 2]); } return r.Values.ToList();
        }
    }
}
