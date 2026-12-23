// LCK Car Maker - fewer triangles for the models seen from further away: what cannot be seen from outside goes, then the edges that matter least
// are folded away one by one (quadric error, Garland and Heckbert). The whole car is done as one, so no gaps open between its parts.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace LckCarMaker
{
    static class Slim
    {
        public static int Count(List<Piece> ps) { return ps.Sum(p => p.T.Length / 3); }

        /// Only the triangles seen from around and above (glass and grilles let the eye through).
        public static List<Piece> Seen(List<Piece> ps, Dictionary<Piece, string> bone)
        {
            float[] b = Scene.Box(ps); float cx = (b[0] + b[3]) / 2, cy = (b[1] + b[4]) / 2, cz = (b[2] + b[5]) / 2, ra = V3.Len(new[] { b[3] - cx, b[4] - cy, b[5] - cz }); const int S = 900; float k = S / 2f / ra; var see = ps.Select(p => new bool[p.T.Length / 3]).ToArray(); var dirs = new List<float[]>();
            for (int e = 0; e < 4; e++) for (int a = 0; a < (e == 3 ? 1 : 12); a++) { double v = new[] { -0.25, 0.15, 0.75, 1.57 }[e], h = a * Math.PI / 6 + e * 0.2; dirs.Add(new[] { (float)(Math.Cos(v) * Math.Cos(h)), (float)(Math.Cos(v) * Math.Sin(h)), (float)Math.Sin(v) }); }
            Parallel.ForEach(dirs, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, f =>
            {
                float[] r = V3.Cross(f, Math.Abs(f[2]) > .95f ? new float[] { 0, 1, 0 } : new float[] { 0, 0, 1 }); float l = V3.Len(r); for (int i = 0; i < 3; i++) r[i] /= l; float[] u = V3.Cross(r, f); var z = new float[S * S]; for (int i = 0; i < z.Length; i++) z[i] = -1e9f; var at = new float[ps.Count][];
                for (int q = 0; q < ps.Count; q++) { Piece p = ps[q]; var o = at[q] = new float[p.P.Length]; for (int i = 0; i < o.Length; i += 3) { float x = p.P[i] - cx, y = p.P[i + 1] - cy, w = p.P[i + 2] - cz; o[i] = S / 2 + k * (x * r[0] + y * r[1] + w * r[2]); o[i + 1] = S / 2 + k * (x * u[0] + y * u[1] + w * u[2]); o[i + 2] = x * f[0] + y * f[1] + w * f[2]; } if (p.M.Role == Role.Glass || p.M.Role == Role.Cutout) continue; for (int t = 0; t < p.T.Length; t += 3) Fill(z, S, o, 3 * p.T[t], 3 * p.T[t + 1], 3 * p.T[t + 2]); }
                for (int q = 0; q < ps.Count; q++) { Piece p = ps[q]; float[] o = at[q]; bool[] s = see[q]; for (int t = 0; t < s.Length; t++) { if (s[t]) continue; int a = 3 * p.T[3 * t], c = 3 * p.T[3 * t + 1], d = 3 * p.T[3 * t + 2]; for (int m = 0; m < 4; m++) { float wa = m == 0 ? 1f / 3 : m == 1 ? .8f : .1f, wc = m == 0 ? 1f / 3 : m == 2 ? .8f : .1f, wd = 1 - wa - wc; int x = (int)(o[a] * wa + o[c] * wc + o[d] * wd), y = (int)(o[a + 1] * wa + o[c + 1] * wc + o[d + 1] * wd); if (x < 0 || y < 0 || x >= S || y >= S) continue; if (o[a + 2] * wa + o[c + 2] * wc + o[d + 2] * wd >= z[y * S + x] - 0.006f) { s[t] = true; break; } } } }
            });
            var n = new List<Piece>(); for (int q = 0; q < ps.Count; q++) { var t = new List<int>(); for (int i = 0; i < see[q].Length; i++) if (see[q][i]) for (int j = 0; j < 3; j++) t.Add(ps[q].T[3 * i + j]); Piece p = V3.Pick(ps[q], t); if (p == null) continue; bone[p] = bone[ps[q]]; n.Add(p); } return n;
        }
        static void Fill(float[] z, int S, float[] o, int a, int b, int c)
        {
            float ar = (o[b] - o[a]) * (o[c + 1] - o[a + 1]) - (o[c] - o[a]) * (o[b + 1] - o[a + 1]); if (Math.Abs(ar) < 1e-6f) return; int x0 = Math.Max(0, (int)Math.Min(o[a], Math.Min(o[b], o[c]))), x1 = Math.Min(S - 1, (int)Math.Max(o[a], Math.Max(o[b], o[c])) + 1), y0 = Math.Max(0, (int)Math.Min(o[a + 1], Math.Min(o[b + 1], o[c + 1]))), y1 = Math.Min(S - 1, (int)Math.Max(o[a + 1], Math.Max(o[b + 1], o[c + 1])) + 1);
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) { float X = x + .5f, Y = y + .5f, w0 = ((o[b] - X) * (o[c + 1] - Y) - (o[c] - X) * (o[b + 1] - Y)) / ar, w1 = ((o[c] - X) * (o[a + 1] - Y) - (o[a] - X) * (o[c + 1] - Y)) / ar, w2 = 1 - w0 - w1; if (w0 < 0 || w1 < 0 || w2 < 0) continue; float d = w0 * o[a + 2] + w1 * o[b + 2] + w2 * o[c + 2]; if (d > z[y * S + x]) z[y * S + x] = d; }
        }

        /// Number pairs packed in one number need better mixing than .NET gives them.
        public class Mix : IEqualityComparer<long> { public bool Equals(long a, long b) { return a == b; } public int GetHashCode(long k) { ulong x = (ulong)k * 0x9e3779b97f4a7c15UL; return (int)(x >> 33); } }
        public static readonly Mix mix = new Mix();

        struct Item { public double Cost; public int U, V, Ver; }
        class Heap
        {
            Item[] a = new Item[1024]; public int N;
            public void Push(Item x) { if (N == a.Length) Array.Resize(ref a, N * 2); int i = N++; while (i > 0) { int p = (i - 1) / 2; if (a[p].Cost <= x.Cost) break; a[i] = a[p]; i = p; } a[i] = x; }
            public Item Pop() { Item r = a[0], x = a[--N]; int i = 0; while (true) { int c = 2 * i + 1; if (c >= N) break; if (c + 1 < N && a[c + 1].Cost < a[c].Cost) c++; if (a[c].Cost >= x.Cost) break; a[i] = a[c]; i = c; } a[i] = x; return r; }
        }

        public static List<Piece> Down(List<Piece> ps, Dictionary<Piece, string> bone, int target)
        {
            int nt = Count(ps); if (nt <= target) return ps; int nc = ps.Sum(p => p.Points);
            // corners (a point of a piece) and places (points at the same spot, over all pieces)
            var C = new float[nc * 3]; var N = new float[nc * 3]; var U = new float[nc * 2]; var T = new int[nt * 3]; var grp = new int[nt]; int o = 0, q = 0; for (int g = 0; g < ps.Count; g++) { Piece p = ps[g]; Array.Copy(p.P, 0, C, 3 * o, p.P.Length); Array.Copy(p.N, 0, N, 3 * o, p.N.Length); if (p.UV != null) Array.Copy(p.UV, 0, U, 2 * o, p.UV.Length); for (int i = 0; i < p.T.Length; i++) T[3 * q + i] = p.T[i] + o; for (int i = 0; i < p.T.Length / 3; i++) grp[q + i] = g; o += p.Points; q += p.T.Length / 3; }
            var place = new int[nc]; var at = new Dictionary<long, int>(nc, mix); var X = new List<double>(); for (int i = 0; i < nc; i++) { long k = (long)Math.Round(C[3 * i] * 8000) & 0x1fffff | ((long)Math.Round(C[3 * i + 1] * 8000) & 0x1fffff) << 21 | ((long)Math.Round(C[3 * i + 2] * 8000) & 0x1fffff) << 42; int v; if (!at.TryGetValue(k, out v)) { at[k] = v = X.Count / 3; X.Add(C[3 * i]); X.Add(C[3 * i + 1]); X.Add(C[3 * i + 2]); } place[i] = v; } double[] Pz = X.ToArray(); int np = Pz.Length / 3;
            var alive = new bool[nt]; int left = 0; var tris = new List<int>[np]; for (int t = 0; t < nt; t++) { int a = place[T[3 * t]], b = place[T[3 * t + 1]], c = place[T[3 * t + 2]]; if (a == b || b == c || a == c) continue; alive[t] = true; left++; foreach (int v in new[] { a, b, c }) (tris[v] ?? (tris[v] = new List<int>(6))).Add(t); }
            var Q = new double[np * 10]; Action<int, double, double, double, double, double> plane = (v, a, b, c, d, w) => { int i = 10 * v; Q[i] += w * a * a; Q[i + 1] += w * a * b; Q[i + 2] += w * a * c; Q[i + 3] += w * a * d; Q[i + 4] += w * b * b; Q[i + 5] += w * b * c; Q[i + 6] += w * b * d; Q[i + 7] += w * c * c; Q[i + 8] += w * c * d; Q[i + 9] += w * d * d; };
            var edge = new Dictionary<long, int>(nt * 2, mix);       // how many triangles, and of which piece (-1: more than one)
            var cnt = new Dictionary<long, int>(nt * 2, mix); Func<int, int, long> key = (a, b) => a < b ? (long)a << 32 | (uint)b : (long)b << 32 | (uint)a; Func<int, double> worth = t => { Role r = ps[grp[t]].M.Role; return r == Role.Paint ? 3 : r == Role.Glass || r == Role.Lamp ? 2 : 0.5; };
            for (int t = 0; t < nt; t++) if (alive[t]) for (int j = 0; j < 3; j++) { long k = key(place[T[3 * t + j]], place[T[3 * t + (j + 1) % 3]]); int g; if (edge.TryGetValue(k, out g)) { if (g != grp[t]) edge[k] = -1; cnt[k]++; } else { edge[k] = grp[t]; cnt[k] = 1; } }
            var nn = new double[3]; for (int t = 0; t < nt; t++)
            {
                if (!alive[t]) continue; int a = place[T[3 * t]], b = place[T[3 * t + 1]], c = place[T[3 * t + 2]]; double ar = Face(Pz, a, b, c, nn); if (ar < 1e-14) continue; double w = ar * worth(t), d = -(nn[0] * Pz[3 * a] + nn[1] * Pz[3 * a + 1] + nn[2] * Pz[3 * a + 2]); plane(a, nn[0], nn[1], nn[2], d, w); plane(b, nn[0], nn[1], nn[2], d, w); plane(c, nn[0], nn[1], nn[2], d, w);
                for (int j = 0; j < 3; j++) { int e = place[T[3 * t + j]], f = place[T[3 * t + (j + 1) % 3]]; long k = key(e, f); if (cnt[k] != 1 && edge[k] != -1) continue; double ex = Pz[3 * f] - Pz[3 * e], ey = Pz[3 * f + 1] - Pz[3 * e + 1], ez = Pz[3 * f + 2] - Pz[3 * e + 2], l2 = ex * ex + ey * ey + ez * ez, m0 = ey * nn[2] - ez * nn[1], m1 = ez * nn[0] - ex * nn[2], m2 = ex * nn[1] - ey * nn[0], ml = Math.Sqrt(m0 * m0 + m1 * m1 + m2 * m2); if (ml < 1e-12) continue; m0 /= ml; m1 /= ml; m2 /= ml; double dd = -(m0 * Pz[3 * e] + m1 * Pz[3 * e + 1] + m2 * Pz[3 * e + 2]), ww = l2 * 4 * worth(t); plane(e, m0, m1, m2, dd, ww); plane(f, m0, m1, m2, dd, ww); }
            }
            var ver = new int[np]; var heap = new Heap(); Func<int, int, double> cost = (u, v) => { int i = 10 * u, j = 10 * v; double x = Pz[3 * v], y = Pz[3 * v + 1], z = Pz[3 * v + 2], s = 0; for (int r = 0; r < 2; r++, i = j) s += Q[i] * x * x + 2 * Q[i + 1] * x * y + 2 * Q[i + 2] * x * z + 2 * Q[i + 3] * x + Q[i + 4] * y * y + 2 * Q[i + 5] * y * z + 2 * Q[i + 6] * y + Q[i + 7] * z * z + 2 * Q[i + 8] * z + Q[i + 9]; double dx = x - Pz[3 * u], dy = y - Pz[3 * u + 1], dz = z - Pz[3 * u + 2]; return Math.Max(0, s) + 1e-9 * (dx * dx + dy * dy + dz * dz); };
            Action<int, int> put = (a, b) => { double x = cost(a, b), y = cost(b, a); if (x <= y) heap.Push(new Item { Cost = x, U = a, V = b, Ver = ver[a] + ver[b] }); else heap.Push(new Item { Cost = y, U = b, V = a, Ver = ver[a] + ver[b] }); }; foreach (long k in edge.Keys) put((int)(k >> 32), (int)(k & 0xffffffff)); edge = null; cnt = null;
            var extra = new List<int>(); var corner = new Dictionary<int, int>(); var before = new double[3]; var after = new double[3]; var ring = new HashSet<int>();
            var Cx = new List<int>(); // corners made on the way: which corner they copy, and the place they stand on
            var Cp = new List<int>(); Func<int, int> pl = c => c < nc ? place[c] : Cp[c - nc];
            while (left > target && heap.N > 0)
            {
                Item it = heap.Pop(); int u = it.U, v = it.V; if (tris[u] == null || tris[v] == null || ver[u] + ver[v] != it.Ver) continue; bool ok = true, touch = false;
                foreach (int t in tris[u]) { if (!alive[t]) continue; int a = pl(T[3 * t]), b = pl(T[3 * t + 1]), c = pl(T[3 * t + 2]); if (a == v || b == v || c == v) { touch = true; continue; } double r0 = Face(Pz, a, b, c, before), r1 = Face(Pz, a == u ? v : a, b == u ? v : b, c == u ? v : c, after); if (r1 < 1e-12 && r0 > 1e-12 || before[0] * after[0] + before[1] * after[1] + before[2] * after[2] < 0.3 && r0 > 1e-10) { ok = false; break; } } if (!ok || !touch) continue;
                // which corner of v each corner of u becomes: the one across the same triangle, else one of the same piece, else a new one
                corner.Clear(); foreach (int t in tris[u]) { if (!alive[t]) continue; int cu = -1, cv = -1; for (int j = 0; j < 3; j++) { int c = T[3 * t + j]; if (pl(c) == u) cu = c; else if (pl(c) == v) cv = c; } if (cu >= 0 && cv >= 0) corner[cu] = cv; }
                foreach (int t in tris[u])
                {
                    if (!alive[t]) continue; bool has = false; for (int j = 0; j < 3; j++) if (pl(T[3 * t + j]) == v) has = true; if (has) { alive[t] = false; left--; continue; }
                    for (int j = 0; j < 3; j++) { int c = T[3 * t + j]; if (pl(c) != u) continue; int n; if (!corner.TryGetValue(c, out n)) { n = -1; double best = 1e9; int s0 = c < nc ? c : Cx[c - nc]; foreach (int s in tris[v]) if (alive[s] && grp[s] == grp[t]) for (int i = 0; i < 3; i++) { int e = T[3 * s + i]; if (pl(e) != v) continue; int e0 = e < nc ? e : Cx[e - nc]; double m = Math.Abs(U[2 * e0] - U[2 * s0]) + Math.Abs(U[2 * e0 + 1] - U[2 * s0 + 1]) + 1 - (N[3 * e0] * N[3 * s0] + N[3 * e0 + 1] * N[3 * s0 + 1] + N[3 * e0 + 2] * N[3 * s0 + 2]); if (m < best && m < 0.8) { best = m; n = e; } } if (n < 0) { n = nc + Cx.Count; Cx.Add(s0); Cp.Add(v); } corner[c] = n; } T[3 * t + j] = n; }
                    tris[v].Add(t);
                }
                tris[u] = null; tris[v].RemoveAll(t => !alive[t]); for (int i = 0; i < 10; i++) Q[10 * v + i] += Q[10 * u + i]; ver[v]++; ring.Clear(); foreach (int t in tris[v]) for (int j = 0; j < 3; j++) { int c = pl(T[3 * t + j]); if (c != v) ring.Add(c); } foreach (int c in ring) put(v, c);
            }
            var r2 = new List<Piece>(); var list = new List<int>[ps.Count]; for (int t = 0; t < nt; t++) if (alive[t]) { List<int> l = list[grp[t]] ?? (list[grp[t]] = new List<int>()); l.Add(T[3 * t]); l.Add(T[3 * t + 1]); l.Add(T[3 * t + 2]); }
            for (int g = 0; g < ps.Count; g++)
            {
                if (list[g] == null) continue; Piece p = ps[g]; var map = new Dictionary<int, int>(); var P = new List<float>(); var M = new List<float>(); var W = new List<float>(); var t2 = new int[list[g].Count]; for (int i = 0; i < t2.Length; i++) { int c = list[g][i], n; if (!map.TryGetValue(c, out n)) { map[c] = n = map.Count; int s = c < nc ? c : Cx[c - nc], v = pl(c); for (int k = 0; k < 3; k++) { P.Add((float)Pz[3 * v + k]); M.Add(N[3 * s + k]); } W.Add(U[2 * s]); W.Add(U[2 * s + 1]); } t2[i] = n; } var x = new Piece { Part = p.Part, Lamp = p.Lamp, M = p.M, P = P.ToArray(), N = M.ToArray(), UV = p.UV == null ? null : W.ToArray(), T = t2 }; bone[x] = bone[p]; r2.Add(x);
            }
            return r2;
        }
        static double Face(double[] p, int a, int b, int c, double[] n)
        {
            a *= 3; b *= 3; c *= 3; double x1 = p[b] - p[a], y1 = p[b + 1] - p[a + 1], z1 = p[b + 2] - p[a + 2], x2 = p[c] - p[a], y2 = p[c + 1] - p[a + 1], z2 = p[c + 2] - p[a + 2]; n[0] = y1 * z2 - z1 * y2; n[1] = z1 * x2 - x1 * z2; n[2] = x1 * y2 - y1 * x2; double l = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]); if (l > 1e-20) { n[0] /= l; n[1] /= l; n[2] /= l; } return l / 2;
        }
    }
}
