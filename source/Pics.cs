// LCK Car Maker - pictures: opens the usual block formats, makes smaller levels, packs them, and lays them out the way the game keeps them
// (4 KB tiles, the smallest levels first; worked out from cars that already look right in the game).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace LckCarMaker
{
    static class Pics
    {
        static bool Pow2(int x) { return x > 0 && (x & (x - 1)) == 0; }

        /// Level `l` as B,G,R,A bytes; null when the format can only be passed on as it is (BC7).
        public static byte[] Open(Pic p, int l)
        {
            int w = Math.Max(1, p.W >> l), h = Math.Max(1, p.H >> l), f = p.Format; byte[] s = p.Levels[l], o = new byte[w * h * 4]; if (f >= 97 && f <= 99 || f >= 94 && f <= 96) return null;
            if (!Pic.Blocks(f)) { Buffer.BlockCopy(s, 0, o, 0, o.Length); if (f == 28 || f == 29) for (int i = 0; i < o.Length; i += 4) { byte t = o[i]; o[i] = o[i + 2]; o[i + 2] = t; } return o; }
            int bw = Math.Max(1, (w + 3) / 4), bh = Math.Max(1, (h + 3) / 4), n = Pic.Bytes(f); var c = new int[4, 4]; var al = new int[8]; var a2 = new int[8];
            for (int by = 0; by < bh; by++) for (int bx = 0; bx < bw; bx++)
            {
                int at = (by * bw + bx) * n; bool bc1 = f <= 72, two = f >= 82 && f <= 84, one = f >= 79 && f <= 81; ulong ia = 0, ib = 0; if (!bc1) { if (f < 76) ia = B.U64(s, at); else { Ramp(s[at], s[at + 1], al); ia = B.U64(s, at) >> 16; } } if (two) { Ramp(s[at + 8], s[at + 9], a2); ib = B.U64(s, at + 8) >> 16; }
                uint ix = 0; if (!two && !one) { int q = bc1 ? at : at + 8, c0 = B.U16(s, q), c1 = B.U16(s, q + 2); ix = B.U32(s, q + 4); Col(c, 0, c0); Col(c, 1, c1); for (int k = 0; k < 3; k++) if (c0 > c1 || !bc1) { c[2, k] = (2 * c[0, k] + c[1, k]) / 3; c[3, k] = (c[0, k] + 2 * c[1, k]) / 3; } else { c[2, k] = (c[0, k] + c[1, k]) / 2; c[3, k] = 0; } c[0, 3] = c[1, 3] = c[2, 3] = 255; c[3, 3] = c0 > c1 || !bc1 ? 255 : 0; }
                for (int i = 0; i < 16; i++)
                {
                    int x = bx * 4 + i % 4, y = by * 4 + i / 4; if (x >= w || y >= h) continue; int d = (y * w + x) * 4;
                    if (one) { int v = al[(int)(ia >> (3 * i)) & 7]; o[d] = o[d + 1] = o[d + 2] = (byte)v; o[d + 3] = 255; continue; }
                    if (two) { int r = al[(int)(ia >> (3 * i)) & 7], g = a2[(int)(ib >> (3 * i)) & 7]; double nx = r / 127.5 - 1, ny = g / 127.5 - 1; o[d + 2] = (byte)r; o[d + 1] = (byte)g; o[d] = (byte)(127.5 + 127.5 * Math.Sqrt(Math.Max(0, 1 - nx * nx - ny * ny))); o[d + 3] = 255; continue; }
                    int e = (int)(ix >> (2 * i)) & 3; o[d] = (byte)c[e, 2]; o[d + 1] = (byte)c[e, 1]; o[d + 2] = (byte)c[e, 0]; o[d + 3] = (byte)(bc1 ? c[e, 3] : f < 76 ? (int)(ia >> (4 * i) & 15) * 17 : al[(int)(ia >> (3 * i)) & 7]);
                }
            }
            return o;
        }
        static void Ramp(int a, int b, int[] r) { r[0] = a; r[1] = b; if (a > b) for (int i = 1; i < 7; i++) r[i + 1] = ((7 - i) * a + i * b) / 7; else { for (int i = 1; i < 5; i++) r[i + 1] = ((5 - i) * a + i * b) / 5; r[6] = 0; r[7] = 255; } }
        static void Col(int[,] c, int i, int v) { c[i, 0] = (v >> 11) * 255 / 31; c[i, 1] = (v >> 5 & 63) * 255 / 63; c[i, 2] = (v & 31) * 255 / 31; }

        /// From B,G,R,A pixels: every level down to 4x4, packed as BC1, or as BC3 when it has see-through parts.
        public static Pic Pack(string name, byte[] px, int w, int h, int most, bool keepAlpha)
        {
            int nw = 4, nh = 4; while (nw * 1.4 < w && nw < most) nw *= 2; while (nh * 1.4 < h && nh < most) nh *= 2; if (nw != w || nh != h) { px = Size(px, w, h, nw, nh); w = nw; h = nh; }
            bool alpha = false; if (keepAlpha) for (int i = 3; i < px.Length && !alpha; i += 4) alpha = px[i] < 250;
            var p = new Pic { Name = name, W = w, H = h, Format = alpha ? 77 : 71 };
            while (true) { p.Levels.Add(Squeeze(px, w, h, alpha)); if (Math.Min(w, h) <= 4) break; px = Size(px, w, h, w / 2, h / 2); w /= 2; h /= 2; }
            return p;
        }

        public static byte[] Size(byte[] s, int w, int h, int nw, int nh)
        {
            var o = new byte[nw * nh * 4]; double sx = (double)w / nw, sy = (double)h / nh;
            Parallel.For(0, nh, y =>
            {
                int y0 = (int)(y * sy), y1 = Math.Max(y0 + 1, Math.Min(h, (int)Math.Ceiling((y + 1) * sy))); for (int x = 0; x < nw; x++)
                {
                    int x0 = (int)(x * sx), x1 = Math.Max(x0 + 1, Math.Min(w, (int)Math.Ceiling((x + 1) * sx))); long b = 0, g = 0, r = 0, a = 0, n = 0; for (int v = y0; v < y1; v++) for (int u = x0; u < x1; u++) { int i = (v * w + u) * 4; b += s[i]; g += s[i + 1]; r += s[i + 2]; a += s[i + 3]; n++; }
                    int d = (y * nw + x) * 4; o[d] = (byte)(b / n); o[d + 1] = (byte)(g / n); o[d + 2] = (byte)(r / n); o[d + 3] = (byte)(a / n);
                }
            }); return o;
        }

        static byte[] Squeeze(byte[] s, int w, int h, bool alpha)
        {
            int bw = Math.Max(1, (w + 3) / 4), bh = Math.Max(1, (h + 3) / 4), n = alpha ? 16 : 8; var o = new byte[bw * bh * n];
            Parallel.For(0, bh, by =>
            {
                var q = new int[64]; for (int bx = 0; bx < bw; bx++)
                {
                    for (int i = 0; i < 16; i++) { int x = Math.Min(w - 1, bx * 4 + i % 4), y = Math.Min(h - 1, by * 4 + i / 4), d = (y * w + x) * 4; for (int k = 0; k < 4; k++) q[4 * i + k] = s[d + k]; }
                    int at = (by * bw + bx) * n; if (alpha) { int hi = 0, lo = 255; for (int i = 0; i < 16; i++) { hi = Math.Max(hi, q[4 * i + 3]); lo = Math.Min(lo, q[4 * i + 3]); } o[at] = (byte)hi; o[at + 1] = (byte)lo; ulong bits = 0; if (hi > lo) for (int i = 0; i < 16; i++) { int t = (int)Math.Round((hi - q[4 * i + 3]) * 7.0 / (hi - lo)); bits |= (ulong)(t == 0 ? 0 : t == 7 ? 1 : t + 1) << (3 * i); } for (int k = 0; k < 6; k++) o[at + 2 + k] = (byte)(bits >> (8 * k)); at += 8; }
                    // the line through the colours: the axis of the widest spread
                    double mb = 0, mg = 0, mr = 0; for (int i = 0; i < 16; i++) { mb += q[4 * i]; mg += q[4 * i + 1]; mr += q[4 * i + 2]; } mb /= 16; mg /= 16; mr /= 16; double bb = 0, bg = 0, br = 0, gg = 0, gr = 0, rr = 0; for (int i = 0; i < 16; i++) { double b = q[4 * i] - mb, g = q[4 * i + 1] - mg, r = q[4 * i + 2] - mr; bb += b * b; bg += b * g; br += b * r; gg += g * g; gr += g * r; rr += r * r; }
                    double vx = 1, vy = 1, vz = 1; for (int k = 0; k < 6; k++) { double a = bb * vx + bg * vy + br * vz, b = bg * vx + gg * vy + gr * vz, c = br * vx + gr * vy + rr * vz, m = Math.Max(Math.Abs(a), Math.Max(Math.Abs(b), Math.Abs(c))); if (m < 1e-9) break; vx = a / m; vy = b / m; vz = c / m; }
                    double l2 = vx * vx + vy * vy + vz * vz, t0 = 1e9, t1 = -1e9; for (int i = 0; i < 16; i++) { double t = ((q[4 * i] - mb) * vx + (q[4 * i + 1] - mg) * vy + (q[4 * i + 2] - mr) * vz) / l2; t0 = Math.Min(t0, t); t1 = Math.Max(t1, t); }
                    int c0 = To565(mr + vz * t1, mg + vy * t1, mb + vx * t1), c1 = To565(mr + vz * t0, mg + vy * t0, mb + vx * t0); if (c0 < c1) { int z = c0; c0 = c1; c1 = z; } uint ix = 0;
                    if (c0 != c1) { int r0 = (c0 >> 11) * 255 / 31, g0 = (c0 >> 5 & 63) * 255 / 63, b0 = (c0 & 31) * 255 / 31, dr = (c1 >> 11) * 255 / 31 - r0, dg = (c1 >> 5 & 63) * 255 / 63 - g0, db = (c1 & 31) * 255 / 31 - b0; double z = dr * dr + dg * dg + db * db; for (int i = 0; i < 16; i++) { double t = ((q[4 * i + 2] - r0) * dr + (q[4 * i + 1] - g0) * dg + (q[4 * i] - b0) * db) / z; int e = t < 1.0 / 6 ? 0 : t < 0.5 ? 2 : t < 5.0 / 6 ? 3 : 1; ix |= (uint)e << (2 * i); } }
                    o[at] = (byte)c0; o[at + 1] = (byte)(c0 >> 8); o[at + 2] = (byte)c1; o[at + 3] = (byte)(c1 >> 8); B.P32(o, at + 4, ix);
                }
            }); return o;
        }
        static int To565(double r, double g, double b) { Func<double, int, int> q = (v, m) => Math.Max(0, Math.Min(m, (int)Math.Round(v * m / 255))); return q(r, 31) << 11 | q(g, 63) << 5 | q(b, 31); }

        /// Ready for the game: square, sides that are powers of two, not over `most`, with all its smaller levels. Good ones are passed on untouched.
        public static Pic Ready(Pic p, int most, bool alpha)
        {
            if (Pic.Blocks(p.Format) && Pow2(p.W) && p.W == p.H && p.W >= 16)
            {
                var r = new Pic { Name = p.Name, W = p.W, H = p.H, Format = p.Format }; r.Levels.AddRange(p.Levels); while (r.Levels.Count > 1 && Math.Max(r.W, r.H) > most) { r.Levels.RemoveAt(0); r.W /= 2; r.H /= 2; }
                int full = 1; for (int m = Math.Min(r.W, r.H); m > 4; m /= 2) full++; if (r.Levels.Count > full) r.Levels.RemoveRange(full, r.Levels.Count - full);
                if (r.Levels.Count >= Math.Max(1, full - 2) || p.Format >= 94) return r;
            }
            byte[] x = Open(p, 0); if (x == null) return Pow2(p.W) && Pow2(p.H) ? p : null;
            if (Math.Max(p.W, p.H) < 16) { x = Size(x, p.W, p.H, 1, 1); return Flat(p.Name, x[0], x[1], x[2], 255, 91, 4); }
            // always square: that is the only shape seen in cars that work, and the picture's own coordinates stretch with it
            int side = 16; while (side * 1.4 < Math.Max(p.W, p.H) && side < most) side *= 2; if (p.W != side || p.H != side) x = Size(x, p.W, p.H, side, side); return Pack(p.Name, x, side, side, side, alpha);
        }
        public static Pic Flat(string name, byte b, byte g, byte r, byte a, int format, int side) { var d = new byte[side * side * 4]; for (int i = 0; i < d.Length; i += 4) { d[i] = b; d[i + 1] = g; d[i + 2] = r; d[i + 3] = a; } return new Pic { Name = name, W = side, H = side, Format = format, Levels = new List<byte[]> { d } }; }
        public static Pic FromFile(string name, byte[] file)
        {
            if (file.Length > 128 && file[0] == 'D' && file[1] == 'D' && file[2] == 'S') return Dds(name, file);
            try { using (var b = new Bitmap(new MemoryStream(file))) using (var c = new Bitmap(b.Width, b.Height, PixelFormat.Format32bppArgb)) { using (var g = Graphics.FromImage(c)) { g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy; g.DrawImage(b, new Rectangle(0, 0, b.Width, b.Height)); } var l = c.LockBits(new Rectangle(0, 0, c.Width, c.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb); var d = new byte[c.Width * c.Height * 4]; Marshal.Copy(l.Scan0, d, 0, d.Length); c.UnlockBits(l); return new Pic { Name = name, W = c.Width, H = c.Height, Format = 87, Levels = new List<byte[]> { d } }; } }
            catch (ArgumentException) { return null; }
        }
        static Pic Dds(string name, byte[] f)
        {
            int h = (int)B.U32(f, 12), w = (int)B.U32(f, 16), n = Math.Max(1, (int)B.U32(f, 28)), at = 128, x = 0; string c = System.Text.Encoding.ASCII.GetString(f, 84, 4); if (w < 1 || h < 1 || w > 16384 || h > 16384) return null;
            if (c == "DXT1") x = 71; else if (c == "DXT3") x = 74; else if (c == "DXT5") x = 77; else if (c == "ATI2" || c == "BC5U") x = 83; else if (c == "ATI1" || c == "BC4U") x = 80; else if (c == "DX10" && f.Length > 148) { x = (int)B.U32(f, 128); at = 148; } else if (B.U32(f, 88) == 32) x = B.U32(f, 92) == 0xff ? 28 : 87; if (!Pic.Blocks(x) && x != 87 && x != 28) return null;
            var p = new Pic { Name = name, W = w, H = h, Format = x }; for (int l = 0; l < n; l++) { int z = p.LevelSize(l); if (at + z > f.Length) break; p.Levels.Add(B.Sub(f, at, z)); at += z; } return p.Levels.Count > 0 ? p : null;
        }

        // ---- the game's layout: bits of a block's place in its 4 KB tile, lowest first ----
        static string Pattern(int bytes) { return bytes == 8 ? "XYYXXYXYX" : bytes == 16 ? "YYXXYXYX" : "XXYYXYXYXY"; }
        static readonly int[] TailAt = { 2048, 1536, 1280, 1024, 768, 512, 256, 0 };
        public static byte[] Tile(Pic p)
        {
            int n = Pic.Bytes(p.Format); string pat = Pattern(n); int bx = pat.Count(c => c == 'X'), by = pat.Length - bx, tw = 1 << bx, th = 1 << by; bool lastX = pat[pat.Length - 1] == 'X'; int mw = lastX ? tw / 2 : tw, mh = lastX ? th : th / 2; bool blk = Pic.Blocks(p.Format);
            var inner = new int[tw * th]; for (int y = 0; y < th; y++) for (int x = 0; x < tw; x++) { int r = 0, a = 0, b = 0; for (int i = 0; i < pat.Length; i++) if (pat[i] == 'X') r |= (x >> a++ & 1) << i; else r |= (y >> b++ & 1) << i; inner[y * tw + x] = r * n; }
            var place = new long[p.Levels.Count]; var pitch = new int[p.Levels.Count]; Func<int, int> W = l => blk ? Math.Max(1, (Math.Max(1, p.W >> l) + 3) / 4) : Math.Max(1, p.W >> l), Hh = l => blk ? Math.Max(1, (Math.Max(1, p.H >> l) + 3) / 4) : Math.Max(1, p.H >> l);
            int tail = p.Levels.Count; for (int l = 0; l < p.Levels.Count; l++) if (W(l) <= mw && Hh(l) <= mh) { tail = l; break; } long at = tail < p.Levels.Count ? 4096 : 0; if (p.Levels.Count == 1) { tail = 1; at = 0; }
            for (int l = tail - 1; l >= 0; l--) { pitch[l] = (W(l) + tw - 1) / tw; place[l] = at; at += (long)pitch[l] * ((Hh(l) + th - 1) / th) * 4096; }
            var o = new byte[at]; for (int l = 0; l < p.Levels.Count; l++)
            {
                byte[] s = p.Levels[l]; int w = W(l), h = Hh(l), ox = 0, oy = 0; if (l >= tail) { int z = TailAt[Math.Min(7, l - tail)] / n; for (int y = 0; y < th; y++) for (int x = 0; x < tw; x++) if (inner[y * tw + x] == z * n) { ox = x; oy = y; } }
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { long d = l >= tail ? inner[(y + oy) * tw + x + ox] : place[l] + (long)(y / th * pitch[l] + x / tw) * 4096 + inner[y % th * tw + x % tw]; Buffer.BlockCopy(s, (y * w + x) * n, o, (int)d, n); }
            }
            return o;
        }
    }
}
