// LCK Car Maker - a car model on its way into the game: what every reader (GTA V, GLB, OBJ) makes, and what the builder takes.
// Space: metres, x to the right, y to the front, z up. Follows the way Vehicle Forge (zexrox, GPL-3.0) brings cars over.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LckCarMaker
{
    /// A picture: its levels, the biggest first, as plain rows of blocks (or of pixels) in a DXGI format.
    public class Pic
    {
        public string Name; public int W, H, Format; public List<byte[]> Levels = new List<byte[]>();
        public static int Bytes(int f) { return f >= 70 && f <= 72 || f >= 79 && f <= 81 ? 8 : f == 87 || f == 28 || f == 91 || f == 29 ? 4 : 16; }
        public static bool Blocks(int f) { return f >= 70 && f <= 84 || f >= 94 && f <= 99; }
        public int LevelSize(int l) { int w = Math.Max(1, W >> l), h = Math.Max(1, H >> l); return Blocks(Format) ? Math.Max(1, (w + 3) / 4) * Math.Max(1, (h + 3) / 4) * Bytes(Format) : w * h * Bytes(Format); }
    }

    public enum Role { Paint, Glass, Lamp, Solid, Cutout, Skip }

    public class Mat
    {
        public string Name = "", Shader = ""; public Role Role = Role.Solid; public Pic Dif, Bump; public string Missing;
        public float[] Color = { 1, 1, 1, 1 }; public float Metal = 0, Rough = 0.6f;
    }

    /// Some triangles of one material that move with one part of the car.
    public class Piece
    {
        public string Part = "chassis", Lamp; public Mat M; public float[] P, N, UV; public int[] T;
        public int Points { get { return P.Length / 3; } }
    }

    public class Scene
    {
        public string Name = "car", Title, Class; public bool Scaled = true;
        public List<Piece> Near = new List<Piece>(), Far = new List<Piece>();     // Far may be empty: it is then made from Near
        public Dictionary<string, float[]> Pivot = new Dictionary<string, float[]>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> Parent = new Dictionary<string, string>();
        public List<string> Notes = new List<string>();

        public static float[] Box(IEnumerable<Piece> ps)
        {
            var b = new[] { 1e9f, 1e9f, 1e9f, -1e9f, -1e9f, -1e9f };
            foreach (Piece p in ps) for (int i = 0; i < p.P.Length; i++) { int a = i % 3; if (p.P[i] < b[a]) b[a] = p.P[i]; if (p.P[i] > b[a + 3]) b[a + 3] = p.P[i]; }
            return b;
        }

        /// The four wheel centres (lf, rf, lr, rr), or null.
        public float[][] Wheels()
        {
            var r = new float[4][]; string[] n = { "wheel_lf", "wheel_rf", "wheel_lr", "wheel_rr" };
            for (int i = 0; i < 4; i++) if (!Pivot.TryGetValue(n[i], out r[i])) return null;
            return r;
        }
    }

    public static class V3
    {
        public static float[] Cross(float[] a, float[] b) { return new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] }; }
        public static float Dot(float[] a, float[] b) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }
        public static float Len(float[] a) { return (float)Math.Sqrt(Dot(a, a)); }

        /// Normals for points that have none (or a zero one), from the triangles around them.
        public static void Normals(Piece p)
        {
            int n = p.Points; if (p.N == null || p.N.Length != p.P.Length) p.N = new float[n * 3];
            var need = new bool[n]; bool any = false;
            for (int i = 0; i < n; i++) { float x = p.N[3 * i], y = p.N[3 * i + 1], z = p.N[3 * i + 2], l = (float)Math.Sqrt(x * x + y * y + z * z); if (!(l > 1e-6f) || float.IsInfinity(l)) { need[i] = any = true; p.N[3 * i] = p.N[3 * i + 1] = p.N[3 * i + 2] = 0; } else { p.N[3 * i] = x / l; p.N[3 * i + 1] = y / l; p.N[3 * i + 2] = z / l; } }
            if (!any) return;
            for (int t = 0; t + 2 < p.T.Length; t += 3)
            {
                float[] c = Face(p, t); for (int k = 0; k < 3; k++) { int i = p.T[t + k]; if (need[i]) { p.N[3 * i] += c[0]; p.N[3 * i + 1] += c[1]; p.N[3 * i + 2] += c[2]; } }
            }
            for (int i = 0; i < n; i++) if (need[i]) { float l = (float)Math.Sqrt(p.N[3 * i] * p.N[3 * i] + p.N[3 * i + 1] * p.N[3 * i + 1] + p.N[3 * i + 2] * p.N[3 * i + 2]); if (l > 1e-20f) for (int k = 0; k < 3; k++) p.N[3 * i + k] /= l; else { p.N[3 * i] = 0; p.N[3 * i + 1] = 0; p.N[3 * i + 2] = 1; } }
        }
        public static float[] Face(Piece p, int t)
        {
            int a = 3 * p.T[t], b = 3 * p.T[t + 1], c = 3 * p.T[t + 2];
            return Cross(new[] { p.P[b] - p.P[a], p.P[b + 1] - p.P[a + 1], p.P[b + 2] - p.P[a + 2] }, new[] { p.P[c] - p.P[a], p.P[c + 1] - p.P[a + 1], p.P[c + 2] - p.P[a + 2] });
        }

        /// The same triangles with only the points they use; faces without an area are left out. Null = nothing left.
        public static Piece Pick(Piece p, IList<int> tris)
        {
            var map = new Dictionary<int, int>(); var from = new List<int>(); var t = new List<int>(tris.Count);
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                int a = tris[i], b = tris[i + 1], c = tris[i + 2]; if (a == b || b == c || a == c) continue;
                foreach (int x in new[] { a, b, c }) { int y; if (!map.TryGetValue(x, out y)) { y = from.Count; map[x] = y; from.Add(x); } t.Add(y); }
            }
            if (t.Count == 0) return null;
            var r = new Piece { Part = p.Part, Lamp = p.Lamp, M = p.M, P = new float[from.Count * 3], N = p.N == null ? null : new float[from.Count * 3], UV = p.UV == null ? null : new float[from.Count * 2], T = t.ToArray() };
            for (int i = 0; i < from.Count; i++) { int s = from[i]; for (int k = 0; k < 3; k++) { r.P[3 * i + k] = p.P[3 * s + k]; if (r.N != null) r.N[3 * i + k] = p.N[3 * s + k]; } if (r.UV != null) { r.UV[2 * i] = p.UV[2 * s]; r.UV[2 * i + 1] = p.UV[2 * s + 1]; } }
            return r;
        }
    }
}
