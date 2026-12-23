// LCK Car Maker - puts a car model onto one of the game's own cars: its skeleton, wheels, suspension and driving stay, the body becomes the new one.
// The steps and the packed formats follow Vehicle Forge's compiler (zexrox, GPL-3.0; its triangle groups from OpenRage, MIT), written anew here in C#
// and checked against cars that already look right in the game.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace LckCarMaker
{
    /// One of the game's three model files, opened to be rebuilt.
    class Shell
    {
        public List<byte> V; public byte[] D, G; public MemoryStream Out = new MemoryStream(); public int Virt;
        public string[] Bone; public int[] Parent; public Dictionary<string, int> Id = new Dictionary<string, int>(); public int Dr, Sk, Group; public List<Sec>[] Level = new List<Sec>[4];
        public class Sec { public int Mat, Geo, Vb, Decl, Count, At; public uint Family; public byte Bucket; public int[] Chan = new int[52]; public uint[] Head = new uint[20]; public int[] Bones; public float[] Pos; }

        public Shell(byte[] raw)
        {
            D = raw; Virt = FindVirt(raw); if (Virt < 0) throw new Oops("this car's own model is laid out in a way this program does not know: pick another donor"); G = B.Sub(raw, Virt, raw.Length - Virt); D = B.Sub(raw, 0, Virt); V = new List<byte>(D);
            Dr = P(24); Sk = P(Dr + 24); Group = P(Dr + 16); int n = B.U16(D, Sk + 108), b = P(Sk + 40); Bone = new string[n]; Parent = new int[n]; for (int i = 0; i < n; i++) { Bone[i] = Text(P(b + 80 * i + 48)); Parent[i] = B.U16(D, b + 80 * i + 70); if (Parent[i] == 65535) Parent[i] = -1; Id[Bone[i]] = i; }
            for (int l = 0; l < 4; l++) { int lv = P(Dr + 80 + 8 * l); if (lv < 0) continue; Level[l] = new List<Sec>(); for (int m = 0; m < B.U16(D, lv + 8); m++) { int mo = P(P(lv) + 8 * m), c = B.U16(D, mo + 16); for (int i = 0; i < c; i++) Level[l].Add(Read(P(P(mo + 8) + 8 * i), B.U16(D, P(mo + 32) + 2 * i))); } }
        }
        public int P(int o) { if (o < 0 || o + 8 > D.Length) return -1; ulong q = B.U64(D, o); return q < 0x50000000 || q - 0x50000000 >= (ulong)D.Length ? -1 : (int)(q - 0x50000000); }
        string Text(int a) { if (a < 0) return "?"; int e = a; while (e < D.Length && D[e] != 0) e++; return Encoding.ASCII.GetString(D, a, e - a); }
        /// The size of the first part is not in the file: it is where the first vertex data shows the header its description promises.
        static int FindVirt(byte[] v)
        {
            Func<int, int> p = o => { if (o < 0 || o + 8 > v.Length) return -1; ulong q = B.U64(v, o); return q < 0x50000000 || q - 0x50000000 >= (ulong)v.Length ? -1 : (int)(q - 0x50000000); };
            var at = new List<long>(); var want = new List<uint[]>(); int dr = p(24), far = 0;
            for (int l = 0; l < 4; l++) { int lv = p(dr + 80 + 8 * l); if (lv < 0) continue; for (int m = 0; m < B.U16(v, lv + 8); m++) { int mo = p(p(lv) + 8 * m); for (int i = 0; i < B.U16(v, mo + 16); i++) { int vb = p(p(p(mo + 8) + 8 * i) + 8), de = p(vb + 64); if (de < 0) return -1; far = Math.Max(far, de + 320); var w = new List<uint>(); for (int c = 0; c < 52; c++) if (v[de + 208 + c] != 0) w.Add(B.U32(v, de + 4 * c)); at.Add((long)B.U64(v, vb + 24) - 0x60000000); want.Add(w.ToArray()); } } }
            if (at.Count == 0) return -1; long top = at.Max(); for (long x = (far + 15) & ~15; x + top + 128 <= v.Length; x += 16) { bool all = true; for (int s = 0; s < at.Count && all; s++) foreach (uint o in want[s]) { bool one = false; for (int k = 0; k < 20 && !one; k++) one = (B.U32(v, (int)(x + at[s]) + 4 * k) >> 8) * 2 == o; if (!one) { all = false; break; } } if (all) return (int)x; } return -1;
        }
        Sec Read(int g, int mat)
        {
            var s = new Sec { Geo = g, Mat = mat, Vb = P(g + 8) }; s.Decl = P(s.Vb + 64); s.At = (int)((long)B.U64(D, s.Vb + 24) - 0x60000000); s.Count = (int)(B.U64(D, s.Decl + 312) >> 10); int r = Record(mat); s.Family = B.U32(D, r); s.Bucket = D[r + 57];
            for (int k = 0; k < 20; k++) s.Head[k] = B.U32(G, s.At + 4 * k); for (int c = 0; c < 52; c++) { s.Chan[c] = -1; if (D[s.Decl + 208 + c] == 0) continue; uint o = B.U32(D, s.Decl + 4 * c); for (int k = 0; k < 20; k++) if (s.Head[k] != 0 && (s.Head[k] >> 8) * 2 == o) s.Chan[c] = k; } return s;
        }
        public int Record(int mat) { return P(P(Group + 16) + 8 * mat); }
        public int Materials { get { return B.U16(D, Group + 24); } }
        public int Width(Sec s, int c) { return D[s.Decl + 208 + c]; }
        public int Where(Sec s, int c, int i) { return s.At + (int)B.U32(D, s.Decl + 4 * c) + i * Width(s, c); }

        /// The strongest bone of each point.
        public int[] BonesOf(Sec s)
        {
            if (s.Bones != null) return s.Bones; var r = new int[s.Count]; int w = Width(s, 20); if (w == 0) return s.Bones = r;
            for (int i = 0; i < s.Count; i++) { int a = Where(s, 20, i); if (w == 1) r[i] = G[a]; else if (w == 2) r[i] = B.U16(G, a); else { int best = 0, q = Width(s, 16) == 4 ? Where(s, 16, i) : -1; if (q >= 0) for (int k = 1; k < 4; k++) if (G[q + k] > G[q + best]) best = k; r[i] = w == 4 ? G[a + best] : B.U16(G, a + 2 * best); } } return s.Bones = r;
        }
        static readonly int[][] Axes = { new[] { 2, 1, 0 }, new[] { 2, 0, 1 }, new[] { 0, 1, 2 } };
        public float[] PointsOf(Sec s)
        {
            if (s.Pos != null) return s.Pos; var r = new float[3 * s.Count]; int q = s.At + 96; if (Width(s, 0) == 12) { for (int i = 0; i < r.Length; i++) r[i] = BitConverter.ToSingle(G, Where(s, 0, i / 3) + 4 * (i % 3)); return s.Pos = r; } if (Width(s, 0) != 8 || B.U32(G, q + 12) > 2) return s.Pos = r; int[] ax = Axes[B.U32(G, q + 12)]; float[] o = new float[3], st = new float[3]; for (int k = 0; k < 3; k++) { o[k] = BitConverter.ToSingle(G, q + 4 * k); st[k] = BitConverter.ToSingle(G, q + 16 + 4 * k); }
            for (int i = 0; i < s.Count; i++) { int a = Where(s, 0, i); uint x = B.U32(G, a), y = B.U32(G, a + 4); r[3 * i + ax[0]] = o[0] + (x >> 8) * st[0]; r[3 * i + ax[1]] = o[1] + ((y & 65535) << 8 | x & 255) * st[1]; r[3 * i + ax[2]] = o[2] + (y >> 16) * st[2]; } return s.Pos = r;
        }
        public int[] TrisOf(Sec s)
        {
            int h = P(s.Geo + 64), ib = P(h), a = (int)((long)B.U64(D, ib + 24) - 0x60000000), n = B.U16(G, a), f = (int)B.U32(G, a + 4), t = a + 12 + 16 * n, v = t + 4 * f; var r = new int[3 * f];
            for (int i = 0; i < f; i++) { uint x = B.U32(G, t + 4 * i); int g = (int)(x >> 21) & 0x7ff, e = B.U16(G, a + 12 + 16 * g + 4); r[3 * i] = B.U16(G, v + 2 * (e + (int)(x & 127))); r[3 * i + 1] = B.U16(G, v + 2 * (e + (int)(x >> 7 & 127))); r[3 * i + 2] = B.U16(G, v + 2 * (e + (int)(x >> 14 & 127))); } return r;
        }

        // ---- writing ----
        public int Add(byte[] b) { return Add(b, 16); }
        public int Add(byte[] b, int align) { while (V.Count % align != 0) V.Add(0); int a = V.Count; V.AddRange(b); return a; }
        public int Clone(int o, int n) { var b = new byte[n]; for (int i = 0; i < n; i++) b[i] = V[o + i]; return Add(b); }
        public void Link(int at, int to) { B.P64(V, at, 0x50000000UL + (uint)to); }
        public uint AddG(byte[] b, int align) { while (Out.Length % align != 0) Out.WriteByte(0); uint a = (uint)Out.Length; Out.Write(b, 0, b.Length); return a; }

        // ---- the skeleton ----
        float F(int o) { return BitConverter.ToSingle(D, o); }
        public float[] Inv(int bone) { int a = P(Sk + 48) + 64 * bone; var r = new float[12]; for (int i = 0; i < 4; i++) for (int k = 0; k < 3; k++) r[3 * i + k] = F(a + 16 * i + 4 * k); return r; }
        public float[] World(int bone)
        {
            float[] m = Inv(bone); float a = m[0], b = m[1], c = m[2], d = m[3], e = m[4], f = m[5], g = m[6], h = m[7], i = m[8], t = a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g); if (Math.Abs(t) < 1e-9) return new float[3];
            float[] n = { (e * i - f * h) / t, (c * h - b * i) / t, (b * f - c * e) / t, (f * g - d * i) / t, (a * i - c * g) / t, (c * d - a * f) / t, (d * h - e * g) / t, (b * g - a * h) / t, (a * e - b * d) / t };
            return new[] { -(m[9] * n[0] + m[10] * n[3] + m[11] * n[6]), -(m[9] * n[1] + m[10] * n[4] + m[11] * n[7]), -(m[9] * n[2] + m[10] * n[5] + m[11] * n[8]) };
        }
        void Shift(int at, float[] by) { for (int k = 0; k < 3; k++) B.P32(V, at + 4 * k, BitConverter.ToUInt32(BitConverter.GetBytes(Now(at + 4 * k) + by[k]), 0)); }
        float Now(int o) { return BitConverter.ToSingle(new[] { V[o], V[o + 1], V[o + 2], V[o + 3] }, 0); }
        static float[] Row(float[] d, float[] m) { return new[] { d[0] * m[0] + d[1] * m[3] + d[2] * m[6], d[0] * m[1] + d[1] * m[4] + d[2] * m[7], d[0] * m[2] + d[1] * m[5] + d[2] * m[8] }; }
        /// Moves a bone, and all that hangs on it, to another place at rest.
        public void Move(int bone, float[] by)
        {
            int de = P(Sk + 40), inv = P(Sk + 48), loc = P(Sk + 56), w = P(160); w = w < 0 ? -1 : P(w + 32); float[] l = Parent[bone] < 0 ? by : Row(by, Inv(Parent[bone])); Shift(de + 80 * bone + 16, l); Shift(loc + 64 * bone + 48, l);
            for (int i = bone; i < Bone.Length; i++) { int q = i; while (q > bone) q = Parent[q]; if (q != bone) continue; float[] m = Inv(i), d = Row(by, m); for (int k = 0; k < 3; k++) d[k] = -d[k]; Shift(inv + 64 * i + 48, d); if (w >= 0) Shift(w + 48 * i + 16, by); }
        }
        public bool Under(int i, int top) { for (int k = 0; i >= 0 && k < 200; k++) { if (i == top) return true; i = Parent[i]; } return false; }
    }

    static class Builder
    {
        const uint Body = 0x4aa38282, FarBody = 0x476ac73a, Picture = 0x5a693bbe, Cut = 0x412da645, Pane = 0xfa9cc069, Lens = 0x389206d1, DiffuseTex = 0xc8e8c282, SpecTex = 0xc6f46e79, BumpTex = 0x1e77bf4c, GlowTex = 0x8e0d63ee;

        public class Fit { public float[] Scale, Move; public float[] At(float x, float y, float z) { return new[] { x * Scale[0] + Move[0], y * Scale[1] + Move[1], z * Scale[2] + Move[2] }; } }

        /// How the car has to be sized and placed so its axles sit on the donor's.
        public static Fit Place(Scene s, float[][] to, float[] donorBox)
        {
            float[][] w = s.Wheels(); var f = new Fit(); if (w == null) { float[] b = Scene.Box(s.Near.Where(p => p.M.Role == Role.Paint).DefaultIfEmpty(s.Near[0])); b = Scene.Box(s.Near); float k = (donorBox[4] - donorBox[1]) / Math.Max(1e-6f, b[4] - b[1]); f.Scale = new[] { k, k, k }; f.Move = new[] { -k * (b[0] + b[3]) / 2, (donorBox[1] + donorBox[4]) / 2 - k * (b[1] + b[4]) / 2, donorBox[2] - k * b[2] }; return f; }
            float bs = (w[0][1] + w[1][1] - w[2][1] - w[3][1]) / 2, bt = (to[0][1] + to[1][1] - to[2][1] - to[3][1]) / 2, ts = (w[1][0] + w[3][0] - w[0][0] - w[2][0]) / 2, tt = (to[1][0] + to[3][0] - to[0][0] - to[2][0]) / 2; if (bs < 1e-4 || ts < 1e-4) throw new Oops("the wheels of this model are not where a car's wheels are. Is it turned the wrong way?");
            float sy = bt / bs, sx = Math.Max(sy * 0.92f, Math.Min(sy * 1.08f, tt / ts)); f.Scale = new[] { sx, sy, sy }; f.Move = new float[3]; for (int k = 0; k < 3; k++) f.Move[k] = to.Average(p => p[k]) - w.Average(p => p[k]) * f.Scale[k]; return f;
        }

        public static float[][] WheelsOf(Shell d) { var r = new float[4][]; string[] n = { "wheel_lf", "wheel_rf", "wheel_lr", "wheel_rr" }; for (int i = 0; i < 4; i++) { int b; if (!d.Id.TryGetValue(n[i], out b)) throw new Oops("this donor has no four ordinary wheels: pick another donor"); r[i] = d.World(b); } return r; }

        class Out { public int Mat; public Shell.Sec Like; public byte[][] Fix = new byte[52][]; public List<Piece> P = new List<Piece>(); public List<int> Bone = new List<int>(); public bool Pictured; }

        // ---- the whole job ----
        public static Dictionary<string, Model> Make(Scene s, Dictionary<string, byte[]> donor, Action<string> log)
        {
            var r = new Dictionary<string, Model>(); Plan plan = null; var pics = new Dictionary<string, Pic>();
            foreach (string suf in Maker.Suffixes)
            {
                var d = new Shell(donor[suf]); if (plan == null) plan = new Plan(s, d, log); log("building the " + (suf == "_hi" ? "close-up" : suf == "_mid" ? "middle" : "far") + " model..."); r[suf] = new One(s, d, plan, suf, log).Go(); Loads(r[suf]);
            }
            return r;
        }

        /// Goes through the finished model's pictures and materials the way the game does when it loads it: every address is turned once, and only once.
        public static void Loads(Model m)
        {
            byte[] b = m.Bytes; int v = m.Virt; var done = new HashSet<int>();
            Func<int, int> to = o => { ulong q = B.U64(b, o) & ~7UL; if (q == 0) return -1; if (q < 0x50000000 || q - 0x50000000 >= (ulong)v) throw new Oops("the finished model has a bad address in it (" + o.ToString("x") + "). The game would crash, so it was not installed."); return (int)(q - 0x50000000); };
            Func<int, int> turn = o => { int q = to(o); if (q >= 0 && !done.Add(o)) throw new Oops("the finished model uses one record twice (" + o.ToString("x") + "). The game would crash, so it was not installed."); return q; };
            int pages = to(8); if (v % 65536 != 0 || (b.Length - v) % 65536 != 0 || pages < 0 || b[pages + 8] != 1 || b[pages + 9] != 1) throw new Oops("the finished model is not in whole blocks. The game would crash, so it was not installed.");
            int g = to(to(24) + 16), td = to(g + 8);
            if (td >= 0) { int ts = to(td + 48); for (int i = 0; i < B.U16(b, td + 56); i++) for (int q = turn(to(ts + 8 * i) + 48); q >= 0; q = turn(q)) { } }
            int ms = to(g + 16); for (int i = 0; i < B.U16(b, g + 24); i++)
            {
                int r = to(ms + 8 * i), sl = to(r + 16), inf = to(r + 32); if (sl < 0) continue;
                for (int k = 0; k < b[inf + 1]; k++)
                {
                    int t = turn(sl + 8 * k); if (t < 0 || (B.U16(b, t + 16) & 0x1f80) != 0x980 || B.U32(b, t + 8) != 0) continue;
                    for (int q = to(t + 48); q >= 0; q = to(q)) if (done.Contains(q)) throw new Oops("a material and its picture share a name record (" + q.ToString("x") + "). The game would crash, so it was not installed.");
                }
            }
        }

        /// What goes where: worked out once, from the close-up model, and the same for all three.
        class Plan
        {
            public Fit F; public Dictionary<string, float[]> Moves = new Dictionary<string, float[]>(); public Dictionary<Piece, string> Bone = new Dictionary<Piece, string>(); public List<Piece> Near;
            readonly Shell d; readonly Scene s; bool swap;
            static string Side(float x) { return x < 0 ? "l" : "r"; }

            public Plan(Scene sc, Shell shell, Action<string> log)
            {
                d = shell; s = sc; float[] box = { 1e9f, 1e9f, 1e9f, -1e9f, -1e9f, -1e9f }; foreach (var q in d.Level[0]) { float[] p = d.PointsOf(q); for (int i = 0; i < p.Length; i++) { box[i % 3] = Math.Min(box[i % 3], p[i]); box[i % 3 + 3] = Math.Max(box[i % 3 + 3], p[i]); } }
                F = Place(s, WheelsOf(d), box); log("size: " + F.Scale[1].ToString("0.000") + " along, " + F.Scale[0].ToString("0.000") + " across, to sit on the donor's wheels");
                Near = Fitted(s.Near);
                // the front lid and the back lid: by place, not by name (on a mid-engined car the names are the other way round)
                float bs = Mid(Near.Where(p => Up(p.Part, "bonnet") == "bonnet"), 1), bd = MidOf("bonnet"), ts = Mid(Near.Where(p => Up(p.Part, "boot") == "boot"), 1), td = MidOf("boot"); swap = !float.IsNaN(bs) && !float.IsNaN(bd) && bs * bd < 0 || float.IsNaN(bs) && !float.IsNaN(ts) && !float.IsNaN(td) && ts * td < 0; if (swap) log("bonnet and boot change places (the donor has its engine at the other end)");
                foreach (Piece p in Near) Bone[p] = Target(p);
                // the hinges
                foreach (string k in new[] { "door_dside_f", "door_pside_f", "door_dside_r", "door_pside_r", "bonnet", "boot" }) { string t = k; if (swap) t = k == "bonnet" ? "boot" : k == "boot" ? "bonnet" : k; if (!Near.Any(p => Bone[p] == t)) continue; float[] v; if (!s.Pivot.TryGetValue(k, out v)) continue; string top = t.StartsWith("door_") && d.Id.ContainsKey("door_droop" + t.Substring(4)) ? "door_droop" + t.Substring(4) : t; Shift(top, F.At(v[0], v[1], v[2]), 0.9f); if (Moves.ContainsKey(top) && (t == "bonnet" || t == "boot") && d.Id.ContainsKey(t + "_lock") && d.Parent[d.Id[t + "_lock"]] == d.Parent[d.Id[t]]) Moves[t + "_lock"] = Moves[top]; }
                foreach (string k in new[] { "exhaust", "exhaust_2" }) { float[] v; if (s.Pivot.TryGetValue(k, out v)) Shift(k, F.At(v[0], v[1], v[2]), 0.8f); }
                // the lamps shine from where the new car has them
                foreach (var g in Near.Where(p => Bone[p].Contains("_glass")).GroupBy(p => Bone[p].Replace("_glass", ""))) { float[] b = Scene.Box(g); Shift(g.Key, new[] { (b[0] + b[3]) / 2, (b[1] + b[4]) / 2, (b[2] + b[5]) / 2 }, 0.7f); }
                // the steering wheel turns around the donor's column
                var st = Near.Where(p => Bone[p] == "steeringwheel").ToList(); float[] pv; if (st.Count > 0 && s.Pivot.TryGetValue("steeringwheel", out pv)) { float[] a = F.At(pv[0], pv[1], pv[2]), b = d.World(d.Id["steeringwheel"]), m = { b[0] - a[0], b[1] - a[1], b[2] - a[2] }; if (V3.Len(m) < 0.35f) foreach (Piece p in st) for (int i = 0; i < p.P.Length; i++) p.P[i] += m[i % 3]; else foreach (Piece p in st) Bone[p] = Base(); }
                log("parts that move: " + string.Join(", ", Near.Select(p => Bone[p]).Distinct().Where(b => b != Base()).OrderBy(b => b).ToArray()));
            }
            readonly List<Piece>[] step = new List<Piece>[4];
            /// 0 close-up, 1 middle, 2 middle further off, 3 far: each made from the one before.
            public List<Piece> At(int i) { if (step[i] != null) return step[i]; List<Piece> p = i == 0 ? Near : At(i - 1); if (i == 2) p = Slim.Seen(p, Bone); return step[i] = Slim.Down(p, Bone, new[] { 360000, 130000, 30000, 9000 }[i]); }

            string Base() { return d.Id.ContainsKey("bodyshell") ? "bodyshell" : "chassis"; }
            void Shift(string bone, float[] to, float most) { int b; if (!d.Id.TryGetValue(bone, out b)) return; float[] a = d.World(b), m = { to[0] - a[0], to[1] - a[1], to[2] - a[2] }; if (V3.Len(m) <= most) Moves[bone] = m; }
            static float Mid(IEnumerable<Piece> ps, int axis) { float[] b = Scene.Box(ps); return b[axis] > b[axis + 3] ? float.NaN : (b[axis] + b[axis + 3]) / 2; }
            float MidOf(string bone) { int t; if (!d.Id.TryGetValue(bone, out t)) return float.NaN; double a = 0; int n = 0; foreach (var q in d.Level[0]) { int[] b = d.BonesOf(q); float[] p = d.PointsOf(q); for (int i = 0; i < b.Length; i++) if (d.Under(b[i], t)) { a += p[3 * i + 1]; n++; } } return n == 0 ? float.NaN : (float)(a / n); }

            public List<Piece> Fitted(List<Piece> from)
            {
                var r = new List<Piece>(); foreach (Piece p in from)
                {
                    if (p.M.Role == Role.Skip || System.Text.RegularExpressions.Regex.IsMatch(p.Part, "^(wheel|hub_|brake(disc|pad|caliper)|caliper|suspension|transmission|neon_)")) continue; var q = new Piece { Part = p.Part, Lamp = p.Lamp, M = p.M, T = p.T, UV = p.UV, P = new float[p.P.Length], N = new float[p.N.Length] };
                    for (int i = 0; i < p.P.Length; i += 3) { for (int k = 0; k < 3; k++) q.P[i + k] = p.P[i + k] * F.Scale[k] + F.Move[k]; float x = p.N[i] / F.Scale[0], y = p.N[i + 1] / F.Scale[1], z = p.N[i + 2] / F.Scale[2], l = (float)Math.Sqrt(x * x + y * y + z * z); q.N[i] = x / l; q.N[i + 1] = y / l; q.N[i + 2] = z / l; } r.Add(q);
                }
                return r;
            }
            /// Goes up the car's own skeleton to the first part that means something.
            string Up(string part, params string[] any) { for (int i = 0; part != null && i < 60; i++) { if (any.Contains(part)) return part; string up; part = s.Parent.TryGetValue(part, out up) ? up : null; } return null; }

            public string Target(Piece p)
            {
                float[] b = Scene.Box(new[] { p }); float x = (b[0] + b[3]) / 2, y = (b[1] + b[4]) / 2; bool lampGlass = p.M.Role == Role.Glass && System.Text.RegularExpressions.Regex.IsMatch(p.Part, "^(headlight|taillight|indicator|brakelight|reversinglight)"); string lamp = p.Lamp ?? (lampGlass ? p.Part.Split('_')[0] : null);
                if (lamp != null && (p.M.Role == Role.Lamp || lampGlass)) { string l = LampBone(lamp, x, y); if (l != null) return l; }
                if (p.M.Role == Role.Glass) { foreach (string k in new[] { "window_lf", "window_rf", "window_lr", "window_rr", "windscreen", "windscreen_r" }) if (p.Part == k && d.Id.ContainsKey(k) && !(k == "windscreen_r" && y > 0) && !(k.StartsWith("window_") && Up(p.Part, "door_dside_f", "door_pside_f", "door_dside_r", "door_pside_r") == null)) return k; }
                string door = Up(p.Part, "door_dside_f", "door_pside_f", "door_dside_r", "door_pside_r", "bonnet", "boot", "bumper_f", "bumper_r", "steeringwheel"); if (door == null) return Base(); if (swap) door = door == "bonnet" ? "boot" : door == "boot" ? "bonnet" : door;
                if (door.StartsWith("door_") && d.Id.ContainsKey(door)) return door; if ((door == "bonnet" || door == "boot") && d.Id.ContainsKey(door)) return door; return d.Id.ContainsKey(door) ? door : Base();
            }
            public string LampBone(string lamp, float x, float y)
            {
                string s1 = Side(x), f = y > 0 ? "f" : "r"; var t = new List<string>(); if (Math.Abs(x) < 0.12 && (lamp == "brakelight" || lamp == "taillight")) t.AddRange(new[] { "brakelight_m", "taillight_m" }); switch (lamp) { case "indicator": t.AddRange(new[] { "indicator_" + s1 + f, "indicator_" + s1 + "m", y > 0 ? "drlight_" + s1 + "f" : "taillight_" + s1, "headlight_" + s1 }); break; case "brakelight": t.AddRange(new[] { "brakelight_" + s1, "taillight_" + s1 }); break; case "taillight": t.AddRange(new[] { "taillight_" + s1, "brakelight_" + s1 }); break; case "reversinglight": t.AddRange(new[] { "reversinglight_" + s1, "taillight_" + s1 }); break; case "drlight": t.AddRange(new[] { "drlight_" + s1 + "f", "headlight_" + s1 }); break; default: t.AddRange(new[] { "headlight_" + s1, "headlight_" + s1 + "f" }); break; }
                foreach (string k in t) { if (d.Id.ContainsKey(k + "_glass")) return k + "_glass"; int i = k.LastIndexOf('_'); string o = k.Substring(0, i) + "_glass" + k.Substring(i); if (d.Id.ContainsKey(o)) return o; } return null;
            }
        }

        // ---- one of the three files ----
        class One
        {
            readonly Shell d; readonly Plan plan; readonly Scene s; readonly string suf; readonly Action<string> log; readonly List<int> added = new List<int>(); readonly Dictionary<string, int> record = new Dictionary<string, int>(); readonly SortedDictionary<uint, int> dict = new SortedDictionary<uint, int>(); readonly Dictionary<Mat, int> made = new Dictionary<Mat, int>(); int digest = 1; readonly HashSet<int> keep = new HashSet<int>(); readonly int most;
            readonly Dictionary<Mat, Mat> same = new Dictionary<Mat, Mat>();

            public One(Scene sc, Shell sh, Plan p, string suffix, Action<string> l) { s = sc; d = sh; plan = p; suf = suffix; log = l; most = suf == "_hi" ? 2048 : 1024; }

            public Model Go()
            {
                foreach (string w in new[] { "wheel_lf", "wheel_rf", "wheel_lr", "wheel_rr" }) { int b = d.Id[w]; while (d.Parent[b] > 0 && d.Parent[d.Parent[b]] >= 0) b = d.Parent[b]; for (int i = 0; i < d.Bone.Length; i++) if (d.Under(i, b)) keep.Add(i); }
                foreach (var m in plan.Moves) if (d.Id.ContainsKey(m.Key)) d.Move(d.Id[m.Key], m.Value);
                var lod = new List<Lvl>(); for (int l = 0; l < 4; l++) if (d.Level[l] != null) lod.Add(Level(l)); Tables(lod);
                foreach (var q in d.Level) if (q != null) foreach (var x in q) { B.P64(d.V, x.Vb + 24, 0x60000000); B.P64(d.V, d.P(d.P(x.Geo + 64)) + 24, 0x60000000); }      // the old ones are not used any more
                // Whole blocks of 64 KB: the game loads what is left over after them into another place, and a record cut in two there crashes it.
                while (d.V.Count % 65536 != 0) d.V.Add(0); while (d.Out.Length % 65536 != 0) d.Out.WriteByte(0);
                int map = d.P(8); if (map < 0) throw new Oops("this donor's file has no block list: pick another donor"); d.V[map + 8] = 1; d.V[map + 9] = 1; byte[] g = d.Out.ToArray(), all = new byte[d.V.Count + g.Length]; d.V.CopyTo(all); Buffer.BlockCopy(g, 0, all, d.V.Count, g.Length); log("  " + lod.Sum(x => x.Points) + " points, " + dict.Count + " pictures, " + (all.Length / 1048576.0).ToString("0.0") + " MB"); return new Model { Bytes = all, Virt = d.V.Count };
            }

            class Lvl { public List<int> Geo = new List<int>(), Mat = new List<int>(); public List<float[]> Box = new List<float[]>(); public List<byte[]> Bones = new List<byte[]>(); public int Points; }

            Shell.Sec Best(IEnumerable<Shell.Sec> all, Func<Shell.Sec, bool> ok, string[] on) { Shell.Sec best = null; double top = -1; foreach (var q in all) { if (d.Width(q, 20) == 0 || d.Width(q, 0) != 8 || q.Count < 3 || !ok(q)) continue; int[] b = d.BonesOf(q); double v = b.Count(i => on.Contains(d.Bone[i])) + b.Length * 0.01 + (d.Width(q, 20) <= 2 ? 0.5 : 0); if (v > top) { top = v; best = q; } } return best; }

            /// The part of the donor that carries the most of its first colour (the top byte of the first vertex colour picks the paint: 0 = the first, 0b = dark plastic).
            Shell.Sec PaintOf(IEnumerable<Shell.Sec> all, string[] on)
            {
                Shell.Sec best = null; int top = -1; foreach (var q in all) { if (q.Family != Body && q.Family != FarBody || q.Bucket != 0 || d.Width(q, 20) == 0 || d.Width(q, 24) != 4 || d.Width(q, 25) != 4) continue; int[] b = d.BonesOf(q); int n = 0; for (int i = 0; i < b.Length; i++) if (B.U32(d.G, d.Where(q, 24, i)) == 0 && on.Contains(d.Bone[b[i]])) n++; if (n > top) { top = n; best = q; } } return best;
            }

            Lvl Level(int l)
            {
                bool far = suf == "" || l > 0; var secs = d.Level[l]; var all = secs.Concat(d.Level.Where(x => x != null).SelectMany(x => x)); var o = new Lvl(); string[] body = { "bodyshell", "chassis", "door_dside_f", "door_pside_f", "bonnet", "boot", "bonnet_mesh", "boot_mesh", "bumper_f", "bumper_r" };
                var paint = PaintOf(secs, body) ?? PaintOf(all, body); if (paint == null) throw new Oops("this donor's paint is of a kind this program does not know: pick another donor");
                var glass = Best(secs, q => q.Family == Pane, new[] { "windscreen", "window_lf", "window_rf", "windscreen_r" }) ?? Best(all, q => q.Family == Pane, new[] { "windscreen", "window_lf", "window_rf" });
                // the pieces of this level, no more triangles than it should have
                List<Piece> ps = plan.At(suf == "_hi" ? 0 : suf == "_mid" ? 1 + Math.Min(1, l) : 3); var bone = plan.Bone;
                var outs = new Dictionary<string, Out>(); Func<string, int, Shell.Sec, bool, Out> at = (k, mat, like, pic) => { Out x; if (!outs.TryGetValue(k, out x)) outs[k] = x = new Out { Mat = mat, Like = like, Pictured = pic }; return x; };
                foreach (Piece p in ps)
                {
                    string b = bone[p]; int id; if (!d.Id.TryGetValue(b, out id)) id = d.Id.ContainsKey("bodyshell") ? d.Id["bodyshell"] : 0; Mat m = p.M; bool lens = b.Contains("_glass"); Out x;
                    if (m.Role == Role.Paint && (m.Dif == null || far)) { x = at("paint", paint.Mat, paint, false); x.Fix[24] = new byte[] { 0, 0, 0, 0 }; x.Fix[25] = new byte[] { 0x40, 0x80, 0x80, 0x3f }; x.Fix[26] = With(paint, 0); x.P.Add(p); x.Bone.Add(id); continue; }
                    if (m.Role == Role.Glass && !lens && glass == null && !far) continue; if (m.Role == Role.Glass && !lens && glass != null) { x = at("0glass " + b, glass.Mat, glass, false); if (x.P.Count == 0) Sample(x, glass, b); x.P.Add(p); x.Bone.Add(id); continue; }
                    if (lens) { Shell.Sec q = LensOf(secs, id) ?? LensOf(all, id); bool other = q == null; if (other) q = secs.FirstOrDefault(k => k.Family == Lens && d.Width(k, 20) > 0); if (q != null) { Piece c = m.Role == Role.Lamp ? Puff(p, 0.0015f) : p; x = at("9lens " + b + (p.Lamp == "brakelight" ? "!" : ""), q.Mat, q, false); if (x.P.Count == 0) { Sample(x, q, b); if (other) { bool h = b.StartsWith("head") || b.StartsWith("drl"), i = b.StartsWith("indic"), v = b.StartsWith("rev"); x.Fix[24] = new byte[] { 0x3f, 255, (byte)(h ? 4 : i ? 7 : v ? 255 : 5), 255 }; x.Fix[25] = new byte[] { (byte)(h || v ? 2 : i ? 10 : 14), 0, 0, 0 }; } } x.P.Add(c); x.Bone.Add(id); } if (m.Role != Role.Lamp) continue; id = d.Parent[id]; }
                    if (far) { x = at("dark", paint.Mat, paint, false); x.Fix[24] = new byte[] { 0, 0, 0, 0x0b }; x.Fix[25] = new byte[] { 0, 0x80, 0x80, 0x3f }; x.Fix[26] = With(paint, 0x0b000000); x.P.Add(p); x.Bone.Add(id); continue; }
                    int mi = MaterialOf(m); x = at("pic " + mi, mi, Like(m, all), true); x.Fix[24] = x.Fix[25] = new byte[] { 255, 255, 255, 255 }; x.P.Add(p); x.Bone.Add(id);
                }
                // panes first: the game's list of breakable windows points at one part of the model
                foreach (var g in outs.Where(k => k.Key.StartsWith("0glass")).Select(k => k.Value).ToList().Take(1)) { var rest = outs.Where(k => k.Key.StartsWith("0glass")).ToList(); Write(o, rest.Select(k => k.Value).ToList()); foreach (var k in rest) outs.Remove(k.Key); }
                foreach (var g in outs.Where(k => !k.Key.StartsWith("9lens")).OrderBy(k => k.Key, StringComparer.Ordinal)) Write(o, new List<Out> { g.Value });
                foreach (var g in outs.Where(k => k.Key.StartsWith("9lens")).GroupBy(k => k.Value.Mat)) Write(o, g.Select(k => k.Value).ToList());
                foreach (var q in secs) Wheels(o, q); return o;
            }

            /// The third colour that goes with a paint, where the donor's part has one.
            byte[] With(Shell.Sec q, uint first) { if (d.Width(q, 26) != 4) return null; var on = Enumerable.Range(0, q.Count).Where(i => B.U32(d.G, d.Where(q, 24, i)) == first).GroupBy(i => B.U32(d.G, d.Where(q, 26, i))).OrderByDescending(g => g.Count()).FirstOrDefault(); return on == null ? null : BitConverter.GetBytes(on.Key); }

            Shell.Sec LensOf(IEnumerable<Shell.Sec> all, int bone) { return all.FirstOrDefault(q => q.Family == Lens && d.Width(q, 20) > 0 && d.BonesOf(q).Contains(bone)); }
            /// The commonest value of every channel on that part of the donor.
            void Sample(Out x, Shell.Sec q, string bone)
            {
                int id; d.Id.TryGetValue(bone, out id); int[] b = d.BonesOf(q); var on = Enumerable.Range(0, b.Length).Where(i => b[i] == id).ToList(); if (on.Count == 0) on = Enumerable.Range(0, b.Length).ToList(); foreach (int c in new[] { 24, 25, 26, 27 }) { int w = d.Width(q, c); if (w == 0) continue; var n = on.GroupBy(i => BitConverter.ToString(d.G, d.Where(q, c, i), w)).OrderByDescending(g => g.Count()).First().First(); x.Fix[c] = B.Sub(d.G, d.Where(q, c, n), w); }
            }
            static Piece Puff(Piece p, float by) { var q = new Piece { Part = p.Part, Lamp = p.Lamp, M = p.M, N = p.N, UV = p.UV, T = p.T, P = (float[])p.P.Clone() }; for (int i = 0; i < q.P.Length; i++) q.P[i] += q.N[i] * by; return q; }

            // ---- materials and pictures ----
            Shell.Sec Like(Mat m, IEnumerable<Shell.Sec> all) { uint f = B.U32(d.V.GetRange(RecordOf(made[m]), 4).ToArray(), 0); return Best(all, q => q.Family == f, new[] { "bodyshell", "interior" }) ?? Best(all, q => (q.Family == Picture || q.Family == Cut) && d.Width(q, 9) > 0, new string[0]) ?? Best(all, q => q.Family == Picture || q.Family == Cut || q.Family == Body, new string[0]); }
            int RecordOf(int mat) { return mat < d.Materials ? d.Record(mat) : added[mat - d.Materials]; }
            int Find(uint family, byte bucket) { for (int i = 0; i < d.Materials; i++) { int r = d.Record(i); if (r >= 0 && B.U32(d.D, r) == family && d.D[r + 57] == bucket) return i; } return -1; }

            int MaterialOf(Mat m)
            {
                int i; if (made.TryGetValue(m, out i)) return i; bool cut = m.Role == Role.Cutout; int from = cut ? Find(Cut, 3) : Find(Picture, 0); if (from < 0) from = cut ? Find(Picture, 3) : Find(Cut, 0); if (from < 0) from = Find(Picture, 3); if (from < 0) from = Find(Cut, 3); if (from < 0) throw new Oops("this donor has no material that can show a picture: pick another donor");
                int old = d.Record(from), r = d.Clone(old, 64), inf = d.P(old + 32), blk = d.P(old + 8), sl = d.P(old + 16), slots = d.D[inf + 1], span = sl - blk, bufs = d.D[inf]; if (span < 0) throw new Oops("this donor's materials are laid out in a way this program does not know: pick another donor");
                int nb = d.Clone(blk, span + 8 * slots); d.Link(r + 8, nb); d.Link(r + 16, nb + span); for (int k = 0; k < bufs; k++) d.Link(nb + 8 * k, nb + d.P(blk + 8 * k) - blk); d.Link(r + 32, d.Clone(inf, 8 + 8 * d.D[inf + 4]));
                Pic dif = m.Dif == null ? null : Pics.Ready(m.Dif, most, cut), bump = m.Bump == null ? null : Pics.Ready(m.Bump, most / 2, true); if (dif == null) { Func<float, byte> c = v => (byte)Math.Max(0, Math.Min(255, v * 255)); float[] q = m.Missing == null ? m.Color : m.Missing.Contains("black") ? new[] { .05f, .05f, .05f, 1 } : new[] { .16f, .16f, .17f, 1 }; dif = Pics.Flat("flat_" + c(q[0]) + "_" + c(q[1]) + "_" + c(q[2]), c(q[2]), c(q[1]), c(q[0]), 255, 91, 4); }
                byte rough = (byte)(m.Rough * 255), metal = (byte)(m.Metal * 255); Bind(old, nb + span, DiffuseTex, dif, true); Bind(old, nb + span, SpecTex, Pics.Flat("spec_" + rough + "_" + metal, 255, rough, metal, 255, 87, 4), false); Bind(old, nb + span, GlowTex, m.Shader.Contains("dash_emissive") || m.Shader.Contains("emissive_opaque") ? dif : Pics.Flat("noglow", 0, 0, 0, 255, 91, 16), true); if (bump != null) Bind(old, nb + span, BumpTex, bump, false);
                added.Add(r); return made[m] = d.Materials + added.Count - 1;
            }

            void Bind(int oldRecord, int slots, uint key, Pic p, bool srgb)
            {
                int inf = d.P(oldRecord + 32), sl = d.P(oldRecord + 16); for (int k = 0; k < d.D[inf + 4]; k++)
                {
                    uint x = B.U32(d.D, inf + 12 + 8 * k); if (B.U32(d.D, inf + 8 + 8 * k) != key || (x & 3) != 0 || (x >> 2) >= d.D[inf + 1]) continue; int n = (int)(x >> 2), stub = d.P(sl + 8 * n); if (stub < 0) return;
                    int name = Texture(p, srgb), c = d.Clone(stub, 80);
                    // Its own copy of the name chain: the game turns the picture's chain into addresses first, and stops when a material leads it there again.
                    int own = d.Clone(name - 16, 32); d.Link(own + 16, own + 5); d.Link(c + 48, own + 16); d.Link(slots + 8 * n, c); return;
                }
            }

            /// Stores a picture (once) and gives the place of its name record.
            int Texture(Pic p, bool srgb)
            {
                int f = p.Format; switch (f) { case 71: case 72: f = srgb ? 72 : 71; break; case 74: case 75: f = srgb ? 75 : 74; break; case 77: case 78: f = srgb ? 78 : 77; break; case 98: case 99: f = srgb ? 99 : 98; break; case 87: case 91: f = srgb ? 91 : 87; break; }
                string key = "lck_" + H.Name64(p.Name + "|" + p.W + "x" + p.H + "|" + f + "|" + s.Name + "|" + p.Levels[0].Length + "|" + H.Fnv(p.Levels[p.Levels.Count - 1])).ToString("x16"); int at; if (record.TryGetValue(key, out at)) return at;
                byte[] g = Pics.Tile(new Pic { W = p.W, H = p.H, Format = f, Levels = p.Levels }); uint ph = d.AddG(g, 4096); uint h32 = H.Joaat(key); while (dict.ContainsKey(h32)) { key += "x"; h32 = H.Joaat(key); } int n = Pic.Bytes(f);
                var b = new byte[16 + 16 + 112]; B.P64(b, 0, 6); B.P32(b, 8, h32); B.P64(b, 24, H.Name64(key)); int t = 32; B.P32(b, t + 8, (uint)(g.Length / n)); b[t + 12] = (byte)n; b[t + 14] = 8; B.P32(b, t + 16, 0x980); B.P64(b, t + 24, 0x60000000UL + ph); b[t + 56] = (byte)p.W; b[t + 57] = (byte)(p.W >> 8); b[t + 58] = (byte)p.H; b[t + 59] = (byte)(p.H >> 8); b[t + 60] = 1; b[t + 62] = 1; b[t + 63] = (byte)f; b[t + 64] = 5; b[t + 66] = (byte)p.Levels.Count; b[t + 70] = 1; b[t + 76] = 2; b[t + 96] = 0x41; b[t + 97] = 2; for (int i = 98; i < 104; i++) b[t + i] = 255;
                at = d.Add(b); d.Link(at + 16, at + 5); d.Link(at + 32 + 40, at + 32 + 80); d.Link(at + 32 + 48, at + 16); dict[h32] = at + 32; record[p.Name == null ? key : key] = at + 16; return at + 16;
            }

            // ---- geometry ----
            static int Q10(float v) { return Math.Max(0, Math.Min(1023, (int)Math.Round((v + 1) * 511.5))); }
            static uint NormalWord(float x, float y, float z) { float s = Math.Abs(x) + Math.Abs(y) + Math.Abs(z); x /= s; y /= s; if (z < 0) { float a = (1 - Math.Abs(y)) * (x < 0 ? -1 : 1), b = (1 - Math.Abs(x)) * (y < 0 ? -1 : 1); x = a; y = b; } return 0x80000000u | (uint)Q10(y) << 10 | (uint)Q10(x); }

            void Write(Lvl o, List<Out> xs)
            {
                xs = xs.Where(x => x.P.Count > 0).ToList(); if (xs.Count == 0) return; var P = new List<float>(); var N = new List<float>(); var U = new List<float>(); var bo = new List<int>(); var of = new List<Out>(); var T = new List<int>(); int start = 0; Action flush = () => { if (T.Count > 0) Section(o, xs[0], P.ToArray(), N.ToArray(), U.ToArray(), bo.ToArray(), of.ToArray(), T.ToArray()); P.Clear(); N.Clear(); U.Clear(); bo.Clear(); of.Clear(); T.Clear(); start = 0; };
                foreach (Out x in xs) for (int i = 0; i < x.P.Count; i++)
                {
                    foreach (Piece p in Parts(x.P[i])) { if (start + p.Points > 45000 || (T.Count + p.T.Length) / 3 > 48000) flush(); P.AddRange(p.P); N.AddRange(p.N); if (x.Pictured && p.UV != null) U.AddRange(p.UV); else for (int k = 0; k < p.Points; k++) { U.Add(0.003f); U.Add(0.995f); } for (int k = 0; k < p.Points; k++) { bo.Add(x.Bone[i]); of.Add(x); } foreach (int t in p.T) T.Add(t + start); start += p.Points; }
                }
                flush();
            }
            static IEnumerable<Piece> Parts(Piece p) { if (p.Points <= 45000 && p.T.Length / 3 <= 40000) { yield return p; yield break; } for (int i = 0; i < p.T.Length; i += 90000) { var l = new List<int>(); for (int k = i; k < Math.Min(p.T.Length, i + 90000); k++) l.Add(p.T[k]); Piece q = V3.Pick(p, l); if (q != null) yield return q; } }

            void Section(Lvl o, Out x, float[] P, float[] N, float[] U, int[] bo, Out[] of, int[] T)
            {
                Shell.Sec q = x.Like; int n = bo.Length; var ch = new byte[52][]; float[] box; byte[] rec, pos = Positions(P, out rec, out box); ch[0] = pos; float[] tan = Tangents(P, N, U, T); bool big = bo.Any(b => b > 255), wide = false; if (d.Width(q, 28) == 4) for (int i = 0; i < U.Length && !wide; i++) wide = Math.Abs(U[i]) >= 3.99f;
                var nm = new byte[4 * n]; var tg = new byte[4 * n]; for (int i = 0; i < n; i++) { B.P32(nm, 4 * i, NormalWord(N[3 * i], N[3 * i + 1], N[3 * i + 2])); B.P32(tg, 4 * i, (uint)Q10(tan[4 * i]) | (uint)Q10(tan[4 * i + 1]) << 10 | (uint)Q10(tan[4 * i + 2]) << 20 | (tan[4 * i + 3] < 0 ? 0xc0000000u : 0)); } if (d.Width(q, 4) == 4) ch[4] = nm; if (d.Width(q, 9) == 4) ch[9] = tg;
                int bw = d.Width(q, 20); if (bw == 0) throw new Oops("this donor has a part without bones where one is needed: pick another donor"); if (bw == 1 && big) bw = 2; if (bw == 4 && big) bw = 8; var bb = new byte[bw * n]; for (int i = 0; i < n; i++) { bb[bw * i] = (byte)bo[i]; if (bw == 2 || bw == 8) bb[bw * i + 1] = (byte)(bo[i] >> 8); } ch[20] = bb; if (d.Width(q, 16) > 0) { int w = d.Width(q, 16); ch[16] = new byte[w * n]; for (int i = 0; i < n; i++) if (w == 4) ch[16][4 * i] = 255; else { ch[16][w * i] = 255; ch[16][w * i + 1] = 255; } }
                int uw = d.Width(q, 28); if (uw > 0) { if (wide) uw = 8; bool fl = uw == 8; ch[28] = new byte[uw * n]; for (int i = 0; i < n; i++) if (fl) { Buffer.BlockCopy(U, 8 * i, ch[28], 8 * i, 8); } else for (int k = 0; k < 2; k++) { int v = Math.Max(-32768, Math.Min(32767, (int)Math.Round(U[2 * i + k] * 8192))); ch[28][4 * i + 2 * k] = (byte)v; ch[28][4 * i + 2 * k + 1] = (byte)(v >> 8); } }
                for (int c = 0; c < 52; c++)
                {
                    int w = d.Width(q, c); if (w == 0 || ch[c] != null) continue; ch[c] = new byte[w * n]; if (c == 33) { Damage(q, P, bo, ch[c]); continue; }
                    byte[] any = B.Sub(d.G, d.Where(q, c, 0), w); byte[] mode = Mode(q, c, w); for (int i = 0; i < n; i++) { byte[] v = of[i].Fix[c]; if (v == null || v.Length != w) v = mode; Buffer.BlockCopy(v, 0, ch[c], w * i, w); }
                }
                Store(o, x.Mat, q, ch, n, rec, box, T, P, bo, wide, bw);
            }
            readonly Dictionary<string, byte[]> modes = new Dictionary<string, byte[]>();
            byte[] Mode(Shell.Sec q, int c, int w) { string k = q.Geo + ":" + c; byte[] r; if (modes.TryGetValue(k, out r)) return r; int a = Enumerable.Range(0, q.Count).GroupBy(i => BitConverter.ToString(d.G, d.Where(q, c, i), w)).OrderByDescending(g => g.Count()).First().First(); return modes[k] = B.Sub(d.G, d.Where(q, c, a), w); }

            // how a point gives way in a crash: as the nearest point of the donor's body does
            Dictionary<long, List<int[]>> near; List<Shell.Sec> nearSecs; const float Cell = 0.12f; static long Key(int x, int y, int z) { return (long)(x + 512) | (long)(y + 512) << 12 | (long)(z + 512) << 24; }
            void Damage(Shell.Sec q, float[] P, int[] bo, byte[] into)
            {
                if (near == null) { near = new Dictionary<long, List<int[]>>(Slim.mix); nearSecs = d.Level.First(x => x != null).Where(x => d.Width(x, 33) == 8 && x.Family != Pane && x.Family != Lens).ToList(); for (int k = 0; k < nearSecs.Count; k++) { float[] p = d.PointsOf(nearSecs[k]); int[] b = d.BonesOf(nearSecs[k]); for (int i = 0; i < b.Length; i += 1 + b.Length / 12000) { if (keep.Contains(b[i])) continue; long c = Key((int)Math.Floor(p[3 * i] / Cell), (int)Math.Floor(p[3 * i + 1] / Cell), (int)Math.Floor(p[3 * i + 2] / Cell)); List<int[]> l; if (!near.TryGetValue(c, out l)) near[c] = l = new List<int[]>(); if (l.Count < 24) l.Add(new[] { k, i }); } } }
                byte[] last = Mode(q, 33, 8); var cache = new Dictionary<long, byte[]>(Slim.mix); for (int i = 0; i < bo.Length; i++)
                {
                    float x = P[3 * i], y = P[3 * i + 1], z = P[3 * i + 2]; long fine = Key((int)Math.Floor(x * 40), (int)Math.Floor(y * 40), (int)Math.Floor(z * 40)) ^ (long)bo[i] << 40; byte[] v; if (!cache.TryGetValue(fine, out v))
                    {
                        int cx = (int)Math.Floor(x / Cell), cy = (int)Math.Floor(y / Cell), cz = (int)Math.Floor(z / Cell); double best = 1e9; int[] w = null; int side = Panel(bo[i]); for (int r = 1; r <= 3 && w == null; r++) for (int a = -r; a <= r; a++) for (int b = -r; b <= r; b++) for (int c = -r; c <= r; c++) { List<int[]> l; if (!near.TryGetValue(Key(cx + a, cy + b, cz + c), out l)) continue; foreach (int[] e in l) { float[] p = nearSecs[e[0]].Pos; float dx = p[3 * e[1]] - x, dy = p[3 * e[1] + 1] - y, dz = p[3 * e[1] + 2] - z; double m = dx * dx + dy * dy + dz * dz + (Panel(nearSecs[e[0]].Bones[e[1]]) == side ? 0 : 1); if (m < best) { best = m; w = e; } } } v = w == null ? last : B.Sub(d.G, d.Where(nearSecs[w[0]], 33, w[1]), 8); cache[fine] = v;
                    }
                    Buffer.BlockCopy(v, 0, into, 8 * i, 8);
                }
            }
            readonly Dictionary<int, int> panel = new Dictionary<int, int>(); int Panel(int b) { int r; if (panel.TryGetValue(b, out r)) return r; r = 0; foreach (string k in new[] { "door_dside_f", "door_pside_f", "door_dside_r", "door_pside_r", "bonnet", "boot" }) { int t; if (d.Id.TryGetValue(k, out t) && d.Under(b, t)) r = t; } return panel[b] = r; }

            static byte[] Positions(float[] P, out byte[] rec, out float[] box)
            {
                box = new[] { 1e9f, 1e9f, 1e9f, -1e9f, -1e9f, -1e9f }; for (int i = 0; i < P.Length; i++) { int a = i % 3; if (P[i] < box[a]) box[a] = P[i]; if (P[i] > box[a + 3]) box[a + 3] = P[i]; } float[] ex = { box[3] - box[0], box[4] - box[1], box[5] - box[2] }; int ax = ex[0] <= ex[1] && ex[0] <= ex[2] ? 0 : ex[1] <= ex[2] ? 1 : 2; int[] or = new[] { new[] { 2, 1, 0 }, new[] { 2, 0, 1 }, new[] { 0, 1, 2 } }[ax]; int[] mx = { 0xffffff, 0xffffff, 0xffff }; var st = new float[3]; rec = new byte[32]; for (int k = 0; k < 3; k++) { st[k] = Math.Max(ex[or[k]], 1e-12f) * (float)(1.0 / mx[k]); Buffer.BlockCopy(BitConverter.GetBytes(box[or[k]]), 0, rec, 4 * k, 4); Buffer.BlockCopy(BitConverter.GetBytes(st[k]), 0, rec, 16 + 4 * k, 4); } B.P32(rec, 12, (uint)ax); B.P32(rec, 28, 0x40800000);
                var o = new byte[P.Length / 3 * 8]; for (int i = 0; i < P.Length / 3; i++) { var v = new uint[3]; for (int k = 0; k < 3; k++) v[k] = (uint)Math.Min(mx[k], Math.Max(0, Math.Floor(((double)P[3 * i + or[k]] - box[or[k]]) / st[k] + 0.5))); B.P32(o, 8 * i, v[0] << 8 | v[1] & 255); B.P32(o, 8 * i + 4, v[2] << 16 | v[1] >> 8); } return o;
            }
            static float[] Tangents(float[] P, float[] N, float[] U, int[] T)
            {
                int n = P.Length / 3; var t = new float[3 * n]; var b = new float[3 * n]; for (int i = 0; i < T.Length; i += 3) { int a = T[i], c = T[i + 1], e = T[i + 2]; float u = U[2 * c] - U[2 * a], v = U[2 * c + 1] - U[2 * a + 1], s = U[2 * e] - U[2 * a], w = U[2 * e + 1] - U[2 * a + 1], q = u * w - v * s; if (Math.Abs(q) < 1e-12) continue; for (int k = 0; k < 3; k++) { float x = P[3 * c + k] - P[3 * a + k], y = P[3 * e + k] - P[3 * a + k], tt = (w * x - v * y) / q, bb = (u * y - s * x) / q; foreach (int z in new[] { a, c, e }) { t[3 * z + k] += tt; b[3 * z + k] += bb; } } }
                var o = new float[4 * n]; for (int i = 0; i < n; i++) { float[] m = { N[3 * i], N[3 * i + 1], N[3 * i + 2] }, x = { t[3 * i], t[3 * i + 1], t[3 * i + 2] }; float dt = V3.Dot(m, x); for (int k = 0; k < 3; k++) x[k] -= dt * m[k]; float l = V3.Len(x); if (!(l > 1e-9f) || float.IsInfinity(l)) { x = V3.Cross(Math.Abs(m[2]) < .9f ? new float[] { 0, 0, 1 } : new float[] { 1, 0, 0 }, m); l = V3.Len(x); } for (int k = 0; k < 3; k++) o[4 * i + k] = x[k] / l; o[4 * i + 3] = V3.Dot(V3.Cross(m, x), new[] { b[3 * i], b[3 * i + 1], b[3 * i + 2] }) < 0 ? -1 : 1; } return o;
            }

            /// The donor's own wheels and suspension, as they are.
            void Wheels(Lvl o, Shell.Sec q)
            {
                if (d.Width(q, 0) != 8) return; int[] b = d.BonesOf(q); if (!b.Any(keep.Contains)) return; int[] t = d.TrisOf(q); var map = new int[q.Count]; for (int i = 0; i < map.Length; i++) map[i] = -1; var from = new List<int>(); var T = new List<int>(); for (int i = 0; i < t.Length; i += 3) { if (!keep.Contains(b[t[i]]) || !keep.Contains(b[t[i + 1]]) || !keep.Contains(b[t[i + 2]])) continue; if (t[i] == t[i + 1] || t[i + 1] == t[i + 2] || t[i] == t[i + 2]) continue; for (int k = 0; k < 3; k++) { int v = t[i + k]; if (map[v] < 0) { map[v] = from.Count; from.Add(v); } T.Add(map[v]); } } if (T.Count == 0) return;
                var ch = new byte[52][]; for (int c = 0; c < 52; c++) { int w = d.Width(q, c); if (w == 0) continue; ch[c] = new byte[w * from.Count]; for (int i = 0; i < from.Count; i++) Buffer.BlockCopy(d.G, d.Where(q, c, from[i]), ch[c], w * i, w); } float[] p = d.PointsOf(q); var P = new float[3 * from.Count]; for (int i = 0; i < from.Count; i++) for (int k = 0; k < 3; k++) P[3 * i + k] = p[3 * from[i] + k]; byte[] rec; float[] box; Positions(P, out rec, out box);
                Store(o, q.Mat, q, ch, from.Count, B.Sub(d.G, q.At + 96, 32), box, T.ToArray(), P, null, false, d.Width(q, 20));
            }

            void Store(Lvl o, int mat, Shell.Sec q, byte[][] ch, int n, byte[] rec, float[] box, int[] T, float[] P, int[] bones, bool wide, int bw)
            {
                var v = new MemoryStream(); byte[] head = B.Sub(d.G, q.At, 128); Buffer.BlockCopy(rec, 0, head, 96, 32); v.Write(head, 0, 128); int de = d.Clone(q.Decl, 320), stride = 0; var words = new Dictionary<int, uint>();
                for (int c = 0; c < 52; c++)
                {
                    if (ch[c] == null) continue; if (q.Chan[c] < 0) throw new Oops("this donor has a part laid out in a way this program does not know: pick another donor"); int w = ch[c].Length / n; stride += w; while (v.Length % 4 != 0) v.WriteByte(0); uint at = (uint)v.Length; v.Write(ch[c], 0, ch[c].Length); uint f = q.Head[q.Chan[c]] & 255; if (c == 28 && wide) { f = 0x42; d.V[de + 208 + c] = 8; d.V[de + 260 + c] = 16; } if (c == 20 && bw != d.Width(q, 20)) { d.V[de + 208 + c] = (byte)bw; d.V[de + 260 + c] = (byte)(bw == 2 ? 57 : 12); f = bw == 8 ? 0x4au : f; } B.P32(d.V, de + 4 * c, at); words[q.Chan[c]] = at / 2 << 8 | f;
                }
                while (v.Length % 4 != 0) v.WriteByte(0); byte[] vb = v.ToArray(); foreach (var w in words) B.P32(vb, 4 * w.Key, w.Value); B.P64(d.V, de + 312, (ulong)n << 10 | (uint)(stride << 2) | B.U64(d.D, q.Decl + 312) & 3);
                byte[] ib = Groups(P, T); int g = d.Clone(q.Geo, 80), nv = Buf(q.Vb, vb), oh = d.P(q.Geo + 64), nh = d.Clone(oh, 16), ni = Buf(d.P(oh), ib); d.Link(nv + 64, de); d.Link(g + 8, nv); d.Link(g + 64, nh); d.Link(nh, ni); int groups = B.U16(ib, 0); uint faces = B.U32(ib, 4), entries = B.U32(ib, 8); d.V[nh + 8] = (byte)groups; d.V[nh + 9] = (byte)(groups >> 8); d.V[nh + 10] = (byte)faces; d.V[nh + 11] = (byte)(faces >> 8); B.P32(d.V, nh + 12, entries << 8 | 0x80);
                B.P64(d.V, g + 48, H.Fnv(vb) ^ (ulong)digest++ * 0x9e3779b97f4a7c15UL); o.Geo.Add(g); o.Mat.Add(mat); o.Box.Add(box); o.Points += n;
                var mask = new byte[144]; mask[0] = 1; Action<int> on = k => { if (k < 1152) mask[k >> 3] |= (byte)(1 << (k & 7)); }; if (bones != null) foreach (int k in bones) on(k); else { int w = ch[20].Length / n, ww = ch[16] == null ? 0 : ch[16].Length / n; for (int i = 0; i < n; i++) if (w <= 2) on(w == 1 ? ch[20][i] : B.U16(ch[20], 2 * i)); else for (int k = 0; k < 4; k++) if (ww != 4 || ch[16][4 * i + k] > 0) on(w == 4 ? ch[20][4 * i + k] : B.U16(ch[20], 8 * i + 2 * k)); } o.Bones.Add(mask);
            }
            int Buf(int like, byte[] data) { int b = d.Clone(like, 80), x = d.P(like + 40); if (x >= 0) d.Link(b + 40, d.Clone(x, 32)); B.P32(d.V, b + 8, (uint)(data.Length / 4)); B.P64(d.V, b + 24, 0x60000000UL + d.AddG(data, 16)); return b; }

            /// Triangles in groups of at most 128 with at most 128 points (after OpenRage's MIT-licensed writer).
            static byte[] Groups(float[] P, int[] T)
            {
                var gs = new List<byte[]>(); var words = new MemoryStream(); var ids = new MemoryStream(); var map = new Dictionary<int, int>(); var order = new List<int>(); var tri = new List<int>(); int nw = 0, ne = 0; Action end = () =>
                {
                    if (tri.Count == 0) return; float[] b = { 1e9f, 1e9f, 1e9f, -1e9f, -1e9f, -1e9f }; foreach (int i in order) for (int k = 0; k < 3; k++) { b[k] = Math.Min(b[k], P[3 * i + k]); b[k + 3] = Math.Max(b[k + 3], P[3 * i + k]); } double step = 0; var f = new int[3]; int ex = 0; for (; ex < 16; ex++) { step = Math.Pow(2, ex - 4); bool ok = true; for (int k = 0; k < 3; k++) { f[k] = 2048 + (int)Math.Floor((b[k] + b[k + 3]) / 2.0 / step); ok &= f[k] >= 0 && f[k] < 4096; } if (ok) break; }
                    if (ex == 16) throw new Oops("the model is far too big"); double r = 0; foreach (int i in order) { double x = P[3 * i] - (f[0] - 2048) * step, y = P[3 * i + 1] - (f[1] - 2048) * step, z = P[3 * i + 2] - (f[2] - 2048) * step; r = Math.Max(r, Math.Sqrt(x * x + y * y + z * z)); } var h = new byte[16]; B.P32(h, 0, (uint)(order.Count - 1) | (uint)(tri.Count / 3 - 1) << 7 | (uint)HalfUp(r) << 16); h[4] = (byte)ne; h[5] = (byte)(ne >> 8); h[6] = (byte)nw; h[7] = (byte)(nw >> 8); B.P32(h, 8, (uint)f[0] | (uint)f[1] << 12 | (uint)ex << 28); B.P32(h, 12, (uint)f[2]);
                    for (int i = 0; i < tri.Count; i += 3) words.Write(BitConverter.GetBytes((uint)gs.Count << 21 | (uint)tri[i + 2] << 14 | (uint)tri[i + 1] << 7 | (uint)tri[i]), 0, 4); foreach (int i in order) { ids.WriteByte((byte)i); ids.WriteByte((byte)(i >> 8)); } nw += tri.Count / 3; ne += order.Count; gs.Add(h); map.Clear(); order.Clear(); tri.Clear();
                };
                for (int i = 0; i < T.Length; i += 3) { int add = 0; for (int k = 0; k < 3; k++) if (!map.ContainsKey(T[i + k])) add++; if (tri.Count == 384 || order.Count + add > 128) end(); for (int k = 0; k < 3; k++) { int m; if (!map.TryGetValue(T[i + k], out m)) { m = order.Count; map[T[i + k]] = m; order.Add(T[i + k]); } tri.Add(m); } } end();
                if (ne > 65535 || gs.Count > 2048 || T.Length / 3 > 65535) throw new Oops("a part of the model is too fine for the game (" + ne + " entries)"); var o = new MemoryStream(); o.Write(BitConverter.GetBytes(0x80000000u | (uint)gs.Count), 0, 4); o.Write(BitConverter.GetBytes(T.Length / 3), 0, 4); o.Write(BitConverter.GetBytes(ne), 0, 4); foreach (var g in gs) o.Write(g, 0, 16); words.WriteTo(o); ids.WriteTo(o); while (o.Length % 16 != 0) o.WriteByte(0); return o.ToArray();
            }
            static int HalfUp(double r) { if (r <= 0) return 0; int e = (int)Math.Floor(Math.Log(r, 2)); if (e < -14) e = -14; int m = (int)Math.Ceiling((r / Math.Pow(2, e) - 1) * 1024); if (m >= 1024) { m = 0; e++; } if (m < 0) m = 0; return (e + 15) << 10 | m; }

            // ---- the tables ----
            void Tables(List<Lvl> lod)
            {
                int first = d.P(d.P(d.P(d.Dr + 80))), k = 0; for (int l = 0; l < 4; l++)
                {
                    if (d.Level[l] == null) continue; Lvl o = lod[k++]; int n = o.Geo.Count, m = d.Clone(d.P(d.P(d.P(d.Dr + 80 + 8 * l))), 64); var a = new List<byte>(); foreach (int g in o.Geo) a.AddRange(BitConverter.GetBytes(0x50000000UL + (uint)g)); d.Link(m + 8, d.Add(a.ToArray())); a.Clear(); foreach (int x in o.Mat) a.AddRange(BitConverter.GetBytes((ushort)x)); d.Link(m + 32, d.Add(a.ToArray())); a.Clear(); float[] w = Whole(o.Box); foreach (float[] b in new[] { w }.Concat(o.Box)) Eight(a, b); d.Link(m + 24, d.Add(a.ToArray())); a.Clear(); foreach (var x in o.Bones) a.AddRange(x); d.Link(m + 40, d.Add(a.ToArray()));
                    foreach (int at in new[] { 16, 18, 54 }) { d.V[m + at] = (byte)n; d.V[m + at + 1] = (byte)(n >> 8); } int t = d.Add(BitConverter.GetBytes(0x50000000UL + (uint)m)); var lv = new byte[16]; B.P64(lv, 0, 0x50000000UL + (uint)t); lv[8] = lv[10] = 1; d.Link(d.Dr + 80 + 8 * l, d.Add(lv));
                }
                // materials and pictures
                int c = d.Materials, tab = d.P(d.Group + 16); var all = new List<byte>(B.Sub(d.D, tab, 8 * c)); foreach (int r in added) all.AddRange(BitConverter.GetBytes(0x50000000UL + (uint)r)); d.Link(d.Group + 16, d.Add(all.ToArray())); c += added.Count; foreach (int at in new[] { 24, 26 }) { d.V[d.Group + at] = (byte)c; d.V[d.Group + at + 1] = (byte)(c >> 8); }
                if (dict.Count > 0) { int di = d.P(d.Group + 8); if (di >= 0 && B.U16(d.D, di + 56) > 0) { int hs = d.P(di + 32), ts = d.P(di + 48); for (int i = 0; i < B.U16(d.D, di + 56); i++) dict[B.U32(d.D, hs + 4 * i)] = d.P(ts + 8 * i); throw new Oops("this donor has pictures of its own inside: pick another donor"); } var h = new List<byte>(); var p = new List<byte>(); foreach (var x in dict) { h.AddRange(BitConverter.GetBytes(x.Key)); p.AddRange(BitConverter.GetBytes(0x50000000UL + (uint)x.Value)); } int n = d.Add(new byte[64]); d.V[n + 24] = 1; d.Link(n + 32, d.Add(h.ToArray())); d.Link(n + 48, d.Add(p.ToArray())); foreach (int at in new[] { 40, 42, 56, 58 }) { d.V[n + at] = (byte)dict.Count; d.V[n + at + 1] = (byte)(dict.Count >> 8); } d.Link(d.Group + 8, n); }
                // breakable windows: all on the first part of the model, the panes
                int gl = d.P(0xf0); if (gl >= 0 && d.D[gl] == 'H') for (int i = 0; i < B.U16(d.D, gl + 6); i++) { int e = gl + (int)B.U32(d.D, gl + 12 + 8 * i + 4); d.V[e + 0x46] = 0; d.V[e + 0x47] = 0; }
                // sizes
                float[] z = Whole(lod.SelectMany(x => x.Box)); float[] mid = { (z[0] + z[3]) / 2, (z[1] + z[4]) / 2, (z[2] + z[5]) / 2 }; float ra = V3.Len(new[] { z[3] - mid[0], z[4] - mid[1], z[5] - mid[2] }); Put(d.Dr + 32, mid[0], mid[1], mid[2], ra); Put(d.Dr + 48, z[0], z[1], z[2]); Put(d.Dr + 64, z[3], z[4], z[5]);
                // what is on screen how big: tells the game which pictures to load
                int st = d.P(d.Dr + 176); if (d.D[d.Dr + 184] != 3 || st < 0) throw new Oops("this donor's picture table is of another kind: pick another donor"); int tot = lod.Sum(x => x.Geo.Count); byte[] den = B.Sub(d.D, d.P(st), 16); var r0 = new List<byte>(); for (int i = 0; i < tot; i++) r0.AddRange(den); var r4 = new List<byte>(); foreach (float[] b in lod.SelectMany(x => x.Box)) { Eight(r4, b); foreach (float f in new float[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0 }) r4.AddRange(BitConverter.GetBytes(f)); } var r2 = new List<int>(); int sum = 0; foreach (Lvl o in lod) { r2.Add(sum); sum += o.Geo.Count; r2.Add(sum); }
                Func<IEnumerable<int>, byte[]> pack = x => x.SelectMany(v => BitConverter.GetBytes((ushort)v)).ToArray(); Row(st, 0, r0.ToArray(), 4 * tot); Row(st, 1, pack(Enumerable.Range(0, lod.Count).SelectMany(i => new[] { i, i + 1 })), lod.Count); Row(st, 2, pack(r2), lod.Count); Row(st, 3, pack(Enumerable.Range(0, tot).SelectMany(i => new[] { i, i + 1 })), tot); Row(st, 4, r4.ToArray(), tot);
            }
            void Row(int st, int i, byte[] b, int n) { int f = st + 16 * i; d.Link(f, d.Add(b)); foreach (int at in new[] { 8, 10 }) { d.V[f + at] = (byte)n; d.V[f + at + 1] = (byte)(n >> 8); } B.P32(d.V, f + 12, 0); }
            void Put(int at, params float[] v) { for (int i = 0; i < v.Length; i++) B.P32(d.V, at + 4 * i, BitConverter.ToUInt32(BitConverter.GetBytes(v[i]), 0)); }
            static void Eight(List<byte> a, float[] b) { foreach (float f in new[] { b[0], b[1], b[2], 0, b[3], b[4], b[5], 0 }) a.AddRange(BitConverter.GetBytes(f)); }
            static float[] Whole(IEnumerable<float[]> x) { var r = new[] { 1e9f, 1e9f, 1e9f, -1e9f, -1e9f, -1e9f }; foreach (float[] b in x) for (int k = 0; k < 3; k++) { r[k] = Math.Min(r[k], b[k]); r[k + 3] = Math.Max(r[k + 3], b[k + 3]); } return r; }
        }
    }
}
