// LCK Car Maker - the engine: makes a stock car + a new 3D model into a NEW car (an add-on for s21carloader).
// Written for LCKMODZ. File formats worked out from the user's own files and from s21build / vicerpf-core
// (Parricidium / Ethan Aldrich, both MIT). No game data and no keys are in here: the game's own files are read
// through the s21build.exe that is already in the mods folder.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace LckCarMaker
{
    public class Oops : Exception { public Oops(string m) : base(m) { } }

    public static class H
    {
        static ulong Rot(ulong x, int r) { return (x << r) | (x >> (64 - r)); }
        static ulong Mix(ulong k) { k ^= k >> 33; k *= 0xff51afd7ed558ccdUL; k ^= k >> 33; k *= 0xc4ceb9fe1a85ec53UL; return k ^ (k >> 33); }
        /// The game's 64-bit name: low half of MurmurHash3 x64 128 of the lower-case text.
        public static ulong Name64(string s)
        {
            byte[] b = Encoding.ASCII.GetBytes(s.ToLowerInvariant());
            const ulong c1 = 0x87c37b91114253d5UL, c2 = 0x4cf5ad432745937fUL;
            ulong h1 = 0, h2 = 0; int n = b.Length / 16;
            for (int i = 0; i < n; i++)
            {
                ulong k1 = BitConverter.ToUInt64(b, i * 16), k2 = BitConverter.ToUInt64(b, i * 16 + 8);
                h1 ^= Rot(k1 * c1, 31) * c2; h1 = (Rot(h1, 27) + h2) * 5 + 0x52dce729;
                h2 ^= Rot(k2 * c2, 33) * c1; h2 = (Rot(h2, 31) + h1) * 5 + 0x38495ab5;
            }
            ulong t1 = 0, t2 = 0; int rest = b.Length - n * 16;
            for (int i = 0; i < rest; i++) { ulong v = b[n * 16 + i]; if (i < 8) t1 |= v << (8 * i); else t2 |= v << (8 * (i - 8)); }
            if (rest > 8) h2 ^= Rot(t2 * c2, 33) * c1;
            if (rest > 0) h1 ^= Rot(t1 * c1, 31) * c2;
            h1 ^= (ulong)b.Length; h2 ^= (ulong)b.Length; h1 += h2; h2 += h1; h1 = Mix(h1); h2 = Mix(h2);
            return h1 + h2;
        }
        public static uint Joaat(string s)
        {
            uint h = 0;
            foreach (byte c in Encoding.ASCII.GetBytes(s.ToLowerInvariant())) { h += c; h += h << 10; h ^= h >> 6; }
            h += h << 3; h ^= h >> 11; return h + (h << 15);
        }
        public static ulong Fnv(byte[] b) { ulong h = 0xcbf29ce484222325UL; for (int i = 0; i < b.Length; i++) { h ^= b[i]; h *= 0x100000001b3UL; } return h; }
        public static string Hex(ulong v) { return v.ToString("x16"); }
    }

    static class B
    {
        public static ushort U16(byte[] b, int o) { return BitConverter.ToUInt16(b, o); }
        public static uint U32(byte[] b, int o) { return BitConverter.ToUInt32(b, o); }
        public static ulong U64(byte[] b, int o) { return BitConverter.ToUInt64(b, o); }
        public static void P32(byte[] b, int o, uint v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); b[o + 3] = (byte)(v >> 24); }
        public static void P64(byte[] b, int o, ulong v) { P32(b, o, (uint)v); P32(b, o + 4, (uint)(v >> 32)); }
        public static void P32(List<byte> b, int o, uint v) { for (int i = 0; i < 4; i++) b[o + i] = (byte)(v >> (8 * i)); }
        public static void P64(List<byte> b, int o, ulong v) { for (int i = 0; i < 8; i++) b[o + i] = (byte)(v >> (8 * i)); }
        public static byte[] Sub(byte[] b, int o, int n) { if (o < 0 || n < 0 || (long)o + n > b.Length) throw new Oops("a game file is not laid out as expected (cut short)"); var r = new byte[n]; Buffer.BlockCopy(b, o, r, 0, n); return r; }
        public static bool Same(byte[] a, byte[] b) { if (a.Length != b.Length) return false; for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false; return true; }
        public static void Add32(List<byte> l, params uint[] v) { foreach (uint x in v) l.AddRange(BitConverter.GetBytes(x)); }
        public static void Add32(List<byte> l, params int[] v) { foreach (int x in v) l.AddRange(BitConverter.GetBytes(x)); }
    }

    /// One field of a structure, as the game's file describes it.
    class Field { public uint Hash, Kind, Extra; public int At; public int K { get { return (int)(Kind & 0xff); } } }
    /// A field that points at something: where, how, and what its elements are (the outermost element last).
    class Ptr { public int At, K; public List<Field> Elem; }
    class Rec { public uint Type; public int At; public uint Name; }

    /// A register file: a car's vehicleinfo, or the game's merged register of every car. It carries its own structure tables.
    class Reg
    {
        public const uint RootType = 0xd25ffb01, NameField = 0xe6e17f14, CarType = 0xe59aa857;
        const ulong Base = 0x50000000;
        public readonly byte[] D;
        public struct Block { public uint Type; public int Size, At; }
        public readonly List<Block> Blocks = new List<Block>();
        public readonly Dictionary<uint, int> SizeOf = new Dictionary<uint, int>();
        public readonly Dictionary<uint, List<Field>> Fields = new Dictionary<uint, List<Field>>();
        public readonly List<Rec> Recs = new List<Rec>();
        readonly Dictionary<uint, List<Ptr>> ptrs = new Dictionary<uint, List<Ptr>>();
        readonly Dictionary<uint, List<int[]>> hashFields = new Dictionary<uint, List<int[]>>();
        readonly Dictionary<uint, int> nameAt = new Dictionary<uint, int>();

        int Off(ulong q) { if (q < Base || q - Base >= (ulong)D.Length) throw new Oops("a register is not laid out as expected"); return (int)(q - Base); }

        public Reg(byte[] d)
        {
            D = d;
            if (d.Length < 0x60) throw new Oops("a register is too short");
            int t = Off(B.U64(d, 0x38));
            for (int k = 0; k < B.U16(d, 0x4c); k++) Blocks.Add(new Block { Type = B.U32(d, t + 16 * k), Size = (int)B.U32(d, t + 16 * k + 4), At = Off(B.U64(d, t + 16 * k + 8)) });
            t = Off(B.U64(d, 0x28));
            for (int k = 0; k < B.U16(d, 0x48); k++)
            {
                int a = t + 32 * k; uint h = B.U32(d, a); int p = Off(B.U64(d, a + 16)), n = (int)(B.U32(d, a + 28) >> 16);
                SizeOf[h] = (int)B.U32(d, a + 24);
                var l = new List<Field>();
                for (int i = 0; i < n; i++) l.Add(new Field { Hash = B.U32(d, p + 16 * i), At = (int)B.U32(d, p + 16 * i + 4), Kind = B.U32(d, p + 16 * i + 8), Extra = B.U32(d, p + 16 * i + 12) });
                Fields[h] = l;
            }
            int root = Blocks.First(x => x.Type == RootType).At, count = (int)B.U32(d, root + 0x28);
            uint ty; int at = Loc(B.U64(d, root + 0x30), out ty);
            for (int i = 0; i < count; i++) { uint rt; int ro = Loc(B.U64(d, at + 8 * i), out rt); Recs.Add(new Rec { Type = rt, At = ro, Name = NameOf(rt, ro) }); }
        }

        public int Loc(ulong v, out uint type)
        {
            int i = (int)(v & 0xfffff) - 1, o = (int)(v >> 20);
            if (i < 0 || i >= Blocks.Count || o >= Math.Max(Blocks[i].Size, 1)) throw new Oops("a register points outside itself");
            type = Blocks[i].Type; return Blocks[i].At + o;
        }

        uint NameOf(uint t, int o)
        {
            int at;
            if (!nameAt.TryGetValue(t, out at))
            {
                List<Field> fs; at = -1;
                if (Fields.TryGetValue(t, out fs)) { var f = fs.FirstOrDefault(x => x.Hash == NameField); if (f != null) at = f.At; }
                nameAt[t] = at;
            }
            return at < 0 ? 0 : B.U32(D, o + at);
        }
        public int NameAt(uint t) { NameOf2(t); return nameAt[t]; }
        void NameOf2(uint t) { if (!nameAt.ContainsKey(t)) { var f = Fields[t].FirstOrDefault(x => x.Hash == NameField); nameAt[t] = f == null ? -1 : f.At; } }

        public static int ScalarSize(int k)
        {
            switch (k)
            {
                case 0x01: case 0x10: case 0x11: return 1;
                case 0x12: case 0x13: case 0x20: case 0x60: return 2;
                case 0x14: case 0x15: case 0x21: case 0x4a: case 0x4d: case 0x62: return 4;
                case 0x16: case 0x17: case 0x4f: return 8;
                case 0x33: case 0x34: case 0x35: case 0x44: return 16;
            }
            throw new Oops("a list of a kind this program does not know (" + k.ToString("x") + ")");
        }

        /// The pointing fields of a structure (those of structures inside it too).
        public List<Ptr> Ptrs(uint t)
        {
            List<Ptr> r;
            if (ptrs.TryGetValue(t, out r)) return r;
            r = new List<Ptr>(); var pend = new List<Field>();
            foreach (Field f in Fields[t])
            {
                if (f.Hash == 0x100) { pend.Add(f); continue; }
                if (f.K == 5) foreach (Ptr p in Ptrs(f.Extra)) r.Add(new Ptr { At = f.At + p.At, K = p.K, Elem = p.Elem });
                else if (f.K == 0x5c || f.K == 0x50 || f.K == 0x52) r.Add(new Ptr { At = f.At, K = f.K, Elem = pend });
                else if (f.K == 0x42 || f.K == 7) r.Add(new Ptr { At = f.At, K = f.K, Elem = new List<Field> { f } });
                pend = new List<Field>();
            }
            ptrs[t] = r; return r;
        }

        /// Offsets of the hash fields of a structure: { offset, 4 or 8 }.
        public List<int[]> HashFields(uint t)
        {
            List<int[]> r;
            if (hashFields.TryGetValue(t, out r)) return r;
            r = new List<int[]>();
            foreach (Field f in Fields[t])
            {
                if (f.Hash == 0x100) continue;
                if (f.K == 5) foreach (var p in HashFields(f.Extra)) r.Add(new[] { f.At + p[0], p[1] });
                else if (f.K == 0x4a) r.Add(new[] { f.At, 4 });
                else if (f.K == 0x4f) r.Add(new[] { f.At, 8 });
            }
            hashFields[t] = r; return r;
        }

        public static int PtrWidth(int k) { return k == 0x5c ? 16 : k == 0x50 || k == 0x52 ? 12 : 8; }
        public static int PtrOff(int k) { return k == 0x5c ? 8 : 0; }
        /// How many elements a pointing field has, and where (0 = none).
        public int Target(int o, int k, out uint type, out int at)
        {
            int n; ulong v = B.U64(D, o + PtrOff(k));
            if (k == 0x5c) n = (int)B.U32(D, o); else if (k == 0x50 || k == 0x52) n = B.U16(D, o + 8); else n = 1;
            type = 0; at = 0;
            if (n == 0 || v == 0) return 0;
            at = Loc(v, out type); return n;
        }

        /// Everything a structure holds, the pointed-at parts written out in place: two structures say the same when this is equal.
        public void Write(uint t, int o, MemoryStream m)
        {
            byte[] d = B.Sub(D, o, SizeOf[t]);
            var ps = Ptrs(t);
            foreach (Ptr p in ps) Array.Clear(d, p.At, PtrWidth(p.K));
            m.Write(d, 0, d.Length);
            foreach (Ptr p in ps)
            {
                uint tt; int at, n = Target(o + p.At, p.K, out tt, out at);
                m.Write(BitConverter.GetBytes(n), 0, 4);
                if (n == 0) continue;
                if (p.K == 0x42) { int e = Array.IndexOf(D, (byte)0, at); m.Write(D, at, e - at + 1); }
                else if (p.K == 7) { m.Write(BitConverter.GetBytes(tt), 0, 4); Write(tt, at, m); }
                else WriteList(at, n, p.Elem, p.Elem.Count - 1, m);
            }
        }
        void WriteList(int at, int n, List<Field> e, int level, MemoryStream m)
        {
            if (level < 0) throw new Oops("a list without its element's kind");
            Field f = e[level];
            if (f.K == 5) { for (int i = 0; i < n; i++) Write(f.Extra, at + i * SizeOf[f.Extra], m); return; }
            if (f.K == 0x5c)
            {
                for (int i = 0; i < n; i++) { uint tt; int a, c = Target(at + 16 * i, 0x5c, out tt, out a); m.Write(BitConverter.GetBytes(c), 0, 4); if (c > 0) WriteList(a, c, e, level - 1, m); }
                return;
            }
            m.Write(D, at, n * ScalarSize(f.K));
        }

        /// Calls `see(offset, 4 or 8)` for every hash a structure holds, in its lists too.
        public void EachHash(uint t, int o, Action<int, int> see)
        {
            foreach (var h in HashFields(t)) see(o + h[0], h[1]);
            foreach (Ptr p in Ptrs(t))
            {
                uint tt; int at, n = Target(o + p.At, p.K, out tt, out at);
                if (n == 0 || p.K == 0x42) continue;
                if (p.K == 7) EachHash(tt, at, see); else HashList(at, n, p.Elem, p.Elem.Count - 1, see);
            }
        }
        void HashList(int at, int n, List<Field> e, int level, Action<int, int> see)
        {
            Field f = e[level];
            if (f.K == 5) for (int i = 0; i < n; i++) EachHash(f.Extra, at + i * SizeOf[f.Extra], see);
            else if (f.K == 0x5c) for (int i = 0; i < n; i++) { uint tt; int a, c = Target(at + 16 * i, 0x5c, out tt, out a); if (c > 0) HashList(a, c, e, level - 1, see); }
            else if (f.K == 0x4a) for (int i = 0; i < n; i++) see(at + 4 * i, 4);
            else if (f.K == 0x4f) for (int i = 0; i < n; i++) see(at + 8 * i, 8);
        }
    }

    /// The records of a register copied out as an S21REG01 piece.
    class RegPiece
    {
        readonly Reg r; readonly List<uint> types = new List<uint>(); readonly List<List<byte>> data = new List<List<byte>>();
        readonly List<int[]> recs = new List<int[]>(), fix = new List<int[]>();
        readonly Dictionary<string, int[]> done = new Dictionary<string, int[]>();
        public RegPiece(Reg reg) { r = reg; }
        public int Records { get { return recs.Count; } }

        int Block(uint t) { int i = types.IndexOf(t); if (i < 0) { i = types.Count; types.Add(t); data.Add(new List<byte>()); } return i; }
        int[] Struct(uint t, int o, int n)
        {
            string key = t + ":" + o + ":" + n; int[] at;
            if (done.TryGetValue(key, out at)) return at;
            int b = Block(t), size = r.SizeOf[t]; at = new[] { b, data[b].Count }; done[key] = at;
            data[b].AddRange(B.Sub(r.D, o, size * n));
            for (int i = 0; i < n; i++)
                foreach (Ptr p in r.Ptrs(t))
                {
                    uint tt; int a, c = r.Target(o + i * size + p.At, p.K, out tt, out a), here = at[1] + i * size + p.At + Reg.PtrOff(p.K);
                    if (c == 0) { B.P64(data[b], here, 0); continue; }
                    int[] to = p.K == 0x42 ? Text(tt, a) : p.K == 7 ? Struct(tt, a, 1) : List(tt, a, c, p.Elem, p.Elem.Count - 1);
                    Point(b, here, to);
                }
            return at;
        }
        void Point(int b, int at, int[] to) { B.P64(data[b], at, (ulong)(to[0] + 1) | (ulong)to[1] << 20); fix.Add(new[] { b, at }); }
        int[] Text(uint t, int o) { int e = Array.IndexOf(r.D, (byte)0, o); return Raw(t, o, e - o + 1); }
        int[] Raw(uint t, int o, int bytes)
        {
            string key = t + ":" + o + "#" + bytes; int[] at;
            if (done.TryGetValue(key, out at)) return at;
            int b = Block(t); while (data[b].Count % 16 != 0) data[b].Add(0);
            at = new[] { b, data[b].Count }; done[key] = at; data[b].AddRange(B.Sub(r.D, o, bytes)); return at;
        }
        int[] List(uint t, int o, int n, List<Field> e, int level)
        {
            Field f = e[level];
            if (f.K == 5) { if (t != f.Extra) throw new Oops("a list in a block of another kind"); return Struct(t, o, n); }
            if (f.K == 0x5c)
            {
                string key = t + ":" + o + "@" + n; int[] at;
                if (done.TryGetValue(key, out at)) return at;
                int b = Block(t); while (data[b].Count % 16 != 0) data[b].Add(0);
                at = new[] { b, data[b].Count }; done[key] = at; data[b].AddRange(B.Sub(r.D, o, 16 * n));
                for (int i = 0; i < n; i++)
                {
                    uint tt; int a, c = r.Target(o + 16 * i, 0x5c, out tt, out a), here = at[1] + 16 * i + 8;
                    if (c == 0) B.P64(data[b], here, 0); else Point(b, here, List(tt, a, c, e, level - 1));
                }
                return at;
            }
            return Raw(t, o, n * Reg.ScalarSize(f.K));
        }
        public void Add(Rec x) { recs.Add(Struct(x.Type, x.At, 1)); }
        public byte[] Bytes()
        {
            var o = new List<byte>(Encoding.ASCII.GetBytes("S21REG01"));
            B.Add32(o, types.Count, recs.Count, fix.Count, 0);
            for (int i = 0; i < types.Count; i++) { B.Add32(o, types[i], (uint)data[i].Count); o.AddRange(data[i]); o.AddRange(new byte[(16 - data[i].Count % 16) % 16]); }
            foreach (var x in recs) B.Add32(o, x); foreach (var x in fix) B.Add32(o, x);
            return o.ToArray();
        }
    }

    /// Gives a car's vehicleinfo a new identity, and works out which of its records only it has.
    class Identity
    {
        public byte[] Info, Register; public int Own, Shared;
        /// The new name of each of the car's own records (as text), by the game's old short name.
        public readonly Dictionary<uint, string> Renamed = new Dictionary<uint, string>();

        public Identity(byte[] info, Reg stock, string donor, string name, Action<string> log)
        {
            var d = (byte[])info.Clone();
            var v = new Reg(d);
            uint dj = H.Joaat(donor), nj = H.Joaat(name); ulong d64 = H.Name64(donor), n64 = H.Name64(name);
            var index = new Dictionary<ulong, Rec>(); var used = new HashSet<uint>();
            foreach (Rec x in stock.Recs) { index[(ulong)x.Type << 32 | x.Name] = x; used.Add(x.Name); }
            // 1. records that differ from the game's (a pack's own changes), the car itself, and all that name the car
            var own = new HashSet<Rec>();
            foreach (Rec x in v.Recs)
            {
                if (x.Type == Reg.CarType) { own.Add(x); continue; }
                Rec s;
                if (!index.TryGetValue((ulong)x.Type << 32 | x.Name, out s) || !Equal(v, x, stock, s)) { own.Add(x); continue; }
                bool me = false;
                v.EachHash(x.Type, x.At, (o, n) => { if (n == 4 ? B.U32(d, o) == dj : B.U64(d, o) == d64) me = true; });
                if (me) own.Add(x);
            }
            if (!own.Any(x => x.Type == Reg.CarType)) throw new Oops("the donor's info file has no car in it");
            // 2. and what refers to one of those by name
            for (bool more = true; more; )
            {
                more = false;
                var names = new HashSet<uint>(own.Select(x => x.Name).Where(x => x != 0));
                foreach (Rec x in v.Recs)
                {
                    if (own.Contains(x)) continue;
                    int nameAt = v.NameAt(x.Type) < 0 ? -1 : x.At + v.NameAt(x.Type); bool hit = false;
                    v.EachHash(x.Type, x.At, (o, n) => { if (n == 4 && o != nameAt && names.Contains(B.U32(d, o))) hit = true; });
                    if (hit) { own.Add(x); more = true; }
                }
            }
            // 3. each of them gets a name no other car has
            // The donor's short (32-bit) name stays: those fields point at the donor's handling, which is in another file and has no
            // entry for the new car. The game does not check, and crashes when it finds nothing. Only the 64-bit names are the car itself.
            if (own.Any(x => x.Name == dj)) throw new Oops("a record of the donor has the donor's own name: pick another donor");
            var to = new Dictionary<uint, uint>();
            if (used.Contains(nj)) throw new Oops("the name " + name + " is already used by something in the game: pick another");
            foreach (uint h in own.Select(x => x.Name).Where(x => x != 0).Distinct())
            {
                if (to.ContainsKey(h)) continue;
                string t = name + "_" + h.ToString("x8"); uint k = H.Joaat(t); int i = 2;
                while (used.Contains(k) || k == 0 || to.ContainsValue(k)) { t = name + "_" + h.ToString("x8") + "_" + i++; k = H.Joaat(t); }
                to[h] = k; Renamed[h] = t;
            }
            // The car's own record lists the info files the game loads with it, by the hash of "car/file". They have to be the new car's: with the
            // donor's in the list the new ones are never loaded, the game does not find the detailed body and draws the far model only.
            var loads = new Dictionary<uint, uint>(); var loaded = new HashSet<uint>();
            foreach (string k in new[] { "vehicleinfo", "vehicleinfostr", "hullinfo", "handlinginfo", "lights" }) loads[H.Joaat(donor + "/" + k)] = H.Joaat(name + "/" + k);
            var seen = new HashSet<int>(); int changed = 0;
            foreach (Rec x in v.Recs)
            {
                if (!own.Contains(x)) continue;
                v.EachHash(x.Type, x.At, (o, n) =>
                {
                    if (!seen.Add(o)) return;
                    uint k;
                    if (n == 4) { uint was = B.U32(d, o); if (to.TryGetValue(was, out k)) { B.P32(d, o, k); changed++; } else if (x.Type == Reg.CarType && loads.TryGetValue(was, out k)) { B.P32(d, o, k); loaded.Add(was); changed++; } }
                    else if (B.U64(d, o) == d64) { B.P64(d, o, n64); changed++; }
                });
                if (x.Type == Reg.CarType)
                    foreach (Ptr p in v.Ptrs(x.Type))
                    {
                        uint tt; int at;
                        if (p.K != 0x42 || v.Target(x.At + p.At, p.K, out tt, out at) == 0 || !seen.Add(-1 - at)) continue;
                        int e = Array.IndexOf(d, (byte)0, at);
                        if (!string.Equals(Encoding.ASCII.GetString(d, at, e - at), donor, StringComparison.OrdinalIgnoreCase)) continue;
                        if (name.Length > e - at) throw new Oops("the new name is longer than the donor's");
                        Array.Clear(d, at, e - at); Encoding.ASCII.GetBytes(name).CopyTo(d, at); changed++;
                    }
            }
            foreach (string k in new[] { "vehicleinfostr", "hullinfo", "handlinginfo" }) if (!loaded.Contains(H.Joaat(donor + "/" + k))) throw new Oops("the donor's record does not load its own " + k + ": pick another donor");
            // 4. checks: nothing of ours has a name the game already has; the rest is still the game's own
            var after = new Reg(d); var piece = new RegPiece(after);
            for (int i = 0; i < v.Recs.Count; i++)
            {
                Rec x = after.Recs[i]; bool mine = own.Contains(v.Recs[i]); Rec s;
                bool there = index.TryGetValue((ulong)x.Type << 32 | x.Name, out s);
                if (mine) { if (there && x.Type != Reg.CarType) throw new Oops("a record of the new car still has the game's name"); piece.Add(x); Own++; }
                else { if (!there || !Equal(after, x, stock, s)) throw new Oops("a record the new car shares with the donor was changed by mistake"); Shared++; }
            }
            Info = d; Register = piece.Bytes();
            log("identity: " + Own + " records of its own, " + Shared + " shared with " + donor + ", " + changed + " names changed");
        }
        static bool Equal(Reg a, Rec x, Reg b, Rec y)
        {
            if (!a.SizeOf.ContainsKey(x.Type) || !b.SizeOf.ContainsKey(y.Type) || a.SizeOf[x.Type] != b.SizeOf[y.Type]) return false;
            var m = new MemoryStream(); var n = new MemoryStream(); a.Write(x.Type, x.At, m); b.Write(y.Type, y.At, n);
            return B.Same(m.ToArray(), n.ToArray());
        }
    }

    /// The sheet of a vehicle class (a PSIN file), read only.
    class Sheet
    {
        public readonly List<uint> Types = new List<uint>(); public readonly List<byte[]> Blocks = new List<byte[]>();
        public Sheet(byte[] d)
        {
            if (d.Length < 32 || Encoding.ASCII.GetString(d, 0, 4) != "PSIN") throw new Oops("a class sheet is not the expected kind of file");
            int at = 8; var sizes = new List<int>();
            while (true)
            {
                Types.Add(B.U32(d, at)); sizes.Add((int)B.U32(d, at + 4)); ulong pad = B.U64(d, at + 8); at += 16;
                if (B.U64(d, at) == 0x7070707070707070UL || pad != 0xAAAAAAAAAAAAAAAAUL) break;
            }
            foreach (int s in sizes) { int o = (at + 15) / 16 * 16; Blocks.Add(B.Sub(d, o, s)); at = o + s; }
        }
        public int Of(uint type) { int i = Types.IndexOf(type); if (i < 0 || Types.LastIndexOf(type) != i) throw new Oops("a class sheet has no single part " + type.ToString("x8")); return i; }
        const uint Car = 0x06b510a2, Model = 0x35113883;
        static int Row(byte[] b, int size, ulong name) { for (int o = 0; o + size <= b.Length; o += size) if (B.U64(b, o + 8) == name) return o; return -1; }
        /// Whether one of this sheet's own cars has this list number, and the number of one of them.
        public bool Lists(uint id) { byte[] b = Blocks[Of(Car)]; for (int o = 0; o + 0x38 <= b.Length; o += 0x38) if (B.U32(b, o + 0x34) == id) return true; return false; }
        public uint ListId(string car) { byte[] b = Blocks[Of(Car)]; int o = Row(b, 0x38, H.Name64(car)); if (o < 0) throw new Oops(car + " is not in the compact class's sheet"); return B.U32(b, o + 0x34); }
        public bool Has(string car) { return Row(Blocks[Of(Model)], 0xb0, H.Name64(car)) >= 0; }

        /// The car's light points (x, y, z, place on the strip) to 1/128 (under 4 millimetres off) or coarser: all add-on cars share the little room s21build has there.
        static byte[] Rounded(byte[] b, int grain) { for (int o = 0; o < b.Length; o += 4) BitConverter.GetBytes((float)(Math.Round(BitConverter.ToSingle(b, o) * grain) / (double)grain)).CopyTo(b, o); return b; }

        /// The donor's rows under the new name, as an S21PSIN1 piece for `into` (the compact class's sheet, where s21build puts them).
        public byte[] Piece(Sheet into, string donor, string name, int grain)
        {
            var names = new Dictionary<ulong, ulong>(); foreach (string s in Maker.Suffixes) names[H.Name64(donor + s)] = H.Name64(name + s);
            var part = new SortedDictionary<int, List<byte>>(); var fix = new List<int[]>();
            Func<uint, byte[], int[]> put = (type, bytes) => { int b = into.Of(type); if (!part.ContainsKey(b)) part[b] = new List<byte>(); int at = part[b].Count; part[b].AddRange(bytes); return new[] { b, at }; };
            Func<byte[], int, int, uint, byte[]> take = (row, ptr, bytes, type) =>
            {
                ulong q = B.U64(row, ptr); int b = (int)(q & 0xfffff) - 1;
                if (b < 0 || b >= Blocks.Count || Types[b] != type) throw new Oops("the donor's row in its class sheet is not as expected");
                return B.Sub(Blocks[b], (int)(q >> 20), bytes);
            };
            Action<int[], int, int[]> point = (row, off, to) => fix.Add(new[] { row[0], row[1] + off, to[0], to[1] });
            var items = new List<int[]>();
            byte[] cars = Blocks[Of(Car)], models = Blocks[Of(Model)];
            int c = Row(cars, 0x38, H.Name64(donor)), m = Row(models, 0xb0, H.Name64(donor));
            if (m < 0) throw new Oops(donor + " is not in this class sheet");
            if (c >= 0)
            {
                byte[] r = B.Sub(cars, c, 0x38); int n1 = (int)B.U32(r, 0x10), n2 = (int)B.U32(r, 0x20);
                byte[] a1 = n1 > 0 ? take(r, 0x18, n1 * 0x1c, 0xfa7cf588) : null, a2 = n2 > 0 ? take(r, 0x28, n2 * 2, 0x13) : null;
                B.P64(r, 8, H.Name64(name)); B.P64(r, 0x18, 0); B.P64(r, 0x28, 0);
                // The row's last number names an entry in the list of the class folder the sheet lies in. A row with the switch (0x30) on and a number that
                // folder does not list shows as the coarsest shell only: such a car takes the Blista Compact's, as the add-on cars that look right do.
                if (B.U32(r, 0x30) != 0 && !into.Lists(B.U32(r, 0x34))) B.P32(r, 0x34, into.ListId("blista2"));
                int[] me = put(Car, r); items.Add(me);
                if (a1 != null) point(me, 0x18, put(0xfa7cf588, a1)); if (a2 != null) point(me, 0x28, put(0x13, a2));
            }
            {
                byte[] r = B.Sub(models, m, 0xb0);
                foreach (int z in new[] { 0x40, 0x80, 0x90 }) if (B.U64(r, z + 8) != 0) throw new Oops("the donor's model row has a part this program does not know: pick another donor");
                int lods = (int)B.U32(r, 0x10), n1 = (int)B.U32(r, 0x20), n2 = (int)B.U32(r, 0x30), n3 = (int)B.U32(r, 0xa0), n4 = (int)B.U32(r, 0x70);
                byte[] lod = take(r, 0x18, lods * 0x18, 0xa73568b2), a1 = take(r, 0x28, n1, 0x11), a2 = take(r, 0x38, n2 * 16, 0x5c), a3 = n3 > 0 ? take(r, 0xa8, n3 * 0x110, 0x101) : null, a4 = n4 > 0 ? take(r, 0x78, n4 * 16, 0x34) : null;
                B.P64(r, 8, H.Name64(name));
                foreach (int z in new[] { 0x18, 0x28, 0x38, 0x78, 0xa8 }) B.P64(r, z, 0);   // 0x70 (a count, twice) stays: the game crashes when a car comes without that list
                int[] me = put(Model, r); items.Add(me);
                var lodKeys = new List<byte[]>();
                for (int i = 0; i < lods; i++)
                {
                    int n = (int)B.U32(lod, i * 0x18 + 8); byte[] k = take(lod, i * 0x18 + 0x10, n * 8, 0x4f);
                    for (int j = 0; j < n; j++) { ulong x; if (!names.TryGetValue(B.U64(k, 8 * j), out x)) throw new Oops("the donor uses more model files than the usual three: pick another donor"); B.P64(k, 8 * j, x); }
                    B.P64(lod, i * 0x18 + 0x10, 0); lodKeys.Add(k);
                }
                int[] l = put(0xa73568b2, lod); point(me, 0x18, l);
                for (int i = 0; i < lods; i++) point(l, i * 0x18 + 0x10, put(0x4f, lodKeys[i]));
                point(me, 0x28, put(0x11, a1));
                var sub = new List<byte[]>();
                for (int i = 0; i < n2; i++) { sub.Add(take(a2, 16 * i + 8, (int)B.U32(a2, 16 * i), 1)); B.P64(a2, 16 * i + 8, 0); }
                int[] s = put(0x5c, a2); point(me, 0x38, s);
                for (int i = 0; i < n2; i++) point(s, 16 * i + 8, put(1, sub[i]));
                if (a3 != null) point(me, 0xa8, put(0x101, a3)); if (a4 != null) point(me, 0x78, put(0x34, Rounded(a4, grain)));
            }
            var o = new List<byte>(Encoding.ASCII.GetBytes("S21PSIN1"));
            B.Add32(o, part.Count, fix.Count, 1, 0);
            foreach (var p in part) { B.Add32(o, p.Key, p.Value.Count); o.AddRange(p.Value); }
            foreach (var f in fix) B.Add32(o, f);
            B.Add32(o, into.Of(0x70a06c31), 0x28, 8, items.Count); o.AddRange(new byte[8 * items.Count]);
            foreach (var i in items) B.Add32(o, 1, 0, i[0], i[1]);
            return o.ToArray();
        }
    }

    /// One of a car's three model files: the game's bytes and how many of them come first ("virtual").
    public class Model
    {
        public byte[] Bytes; public int Virt;
        /// A loose .zft (Czft and other tools write these): "RSC8", flags, two sizes, then the bytes.
        public static Model Load(string file)
        {
            byte[] d = File.ReadAllBytes(file);
            if (d.Length < 32 || Encoding.ASCII.GetString(d, 0, 4) != "RSC8") throw new Oops(Path.GetFileName(file) + " is not a finished game model (.zft with an RSC8 start)");
            int virt = (int)(B.U32(d, 8) & 0x7ffffff0);
            uint phys = B.U32(d, 12) & 0xfffffff0;
            var m = new Model { Bytes = B.Sub(d, 16, d.Length - 16), Virt = virt };
            if (virt <= 0 || (long)virt + phys != m.Bytes.Length) throw new Oops(Path.GetFileName(file) + ": its sizes do not add up");
            return m;
        }
        /// The short name written inside: CAR, CAR_hi or CAR_mid (without the ending).
        public string NameInside()
        {
            byte[] w = Encoding.ASCII.GetBytes(".#ft\0");
            for (int i = 1; i + w.Length < Virt; i++)
            {
                if (Bytes[i] != w[0] || !At(i, w)) continue;
                int s = i; while (s > 0 && Maker.NameChar((char)Bytes[s - 1])) s--;
                string n = Encoding.ASCII.GetString(Bytes, s, i - s);
                foreach (string x in new[] { "_hi", "_mid" }) if (n.EndsWith(x)) return n.Substring(0, n.Length - x.Length);
                return n;
            }
            return null;
        }
        bool At(int o, byte[] v) { for (int i = 0; i < v.Length; i++) if (Bytes[o + i] != v[i]) return false; return true; }
        /// Does anything in the model point at this place?
        bool Pointed(int at) { for (int o = 0; o + 8 <= Virt; o += 8) if (B.U64(Bytes, o) == 0x50000000UL + (ulong)at) return true; return false; }
        /// How far away (in metres) the next model takes over: 15 for the close-up one and 30 for the middle one in all of the game's cars.
        /// Converted models come with 9998 (never) in all three.
        void Distance(byte[] d, string suffix)
        {
            float far = suffix == "_hi" ? 15f : suffix == "_mid" ? 30f : 0f; if (far == 0f) return;
            ulong q = B.U64(d, 0x18); if (q < 0x50000000UL || q - 0x50000000UL + 0x80 > (ulong)Virt) throw new Oops("the model is not laid out as expected");
            int draw = (int)(q - 0x50000000UL); if (B.U64(d, draw + 0x50) == 0) throw new Oops("the model has no first detail level");
            float now = BitConverter.ToSingle(d, draw + 0x70);
            if (now > 9000f && now < 10000f) BitConverter.GetBytes(far).CopyTo(d, draw + 0x70);
            else if (!(now > 0f && now < 1000f)) throw new Oops("the model's switch distance is not as expected");
        }
        int Ptr(byte[] d, int o)
        {
            if (o < 0 || o + 8 > Virt) return -1;
            ulong q = B.U64(d, o); return q < 0x50000000UL || q - 0x50000000UL >= (ulong)Virt ? -1 : (int)(q - 0x50000000UL);
        }
        /// Every section of a model has a list of the bones it moves with (144 bytes, one bit a bone). In all of the game's own cars it names every
        /// bone the section's points hang on; converted models keep the donor's lists although other shapes are in the sections now (an RS 3's doors
        /// were in a section that listed none). Adds what is missing, takes nothing away, and returns how many entries it added.
        int Listed(byte[] d)
        {
            int added = 0, draw = Ptr(d, 0x18), bones = Ptr(d, draw + 24); if (draw < 0 || bones < 0 || bones + 110 > Virt) return 0;
            int count = B.U16(d, bones + 108); if (count == 0 || count > 144 * 8) return 0;
            for (int l = 0; l < 4; l++)
            {
                int level = Ptr(d, draw + 80 + 8 * l); if (level < 0 || level + 10 > Virt) continue;
                int models = Ptr(d, level); if (models < 0) continue;
                for (int i = 0, n = B.U16(d, level + 8); i < n; i++)
                {
                    int m = Ptr(d, models + 8 * i); if (m < 0 || m + 64 > Virt || (d[m + 49] & 0x30) != 0x30) continue;   // other kinds keep their lists in another way
                    int table = Ptr(d, m + 8), mask = Ptr(d, m + 40), sections = B.U16(d, m + 16); if (table < 0 || mask < 0 || mask + 144L * sections > Virt) continue;
                    for (int s = 0; s < sections; s++)
                    {
                        int geo = Ptr(d, table + 8 * s), buf = geo < 0 ? -1 : Ptr(d, geo + 8), decl = buf < 0 ? -1 : Ptr(d, buf + 64); if (decl < 0 || decl + 320 > Virt) continue;
                        int width = d[decl + 208 + 20]; if (width != 1 && width != 2 && width != 4 && width != 8) continue;      // 1 or 2: one bone a point; 4 or 8: four
                        long points = (long)(B.U64(d, decl + 312) >> 10), at = (long)B.U64(d, buf + 24) - 0x60000000L + Virt + B.U32(d, decl + 80);
                        if (at < Virt || at + points * width > d.Length) continue;
                        int size = width == 1 || width == 4 ? 1 : 2; var used = new bool[count]; bool good = true;
                        for (long k = at; k < at + points * width && good; k += size) { int b = size == 1 ? d[k] : B.U16(d, (int)k); if (b < count) used[b] = true; else good = false; }
                        for (int b = 0; b < count && good; b++) if (used[b] && (d[mask + 144 * s + b / 8] >> (b % 8) & 1) == 0) { d[mask + 144 * s + b / 8] |= (byte)(1 << (b % 8)); added++; }
                    }
                }
            }
            return added;
        }
        /// The same model under another name (no longer than the old one).
        public byte[] Renamed(string from, string to, string suffix)
        {
            var d = (byte[])Bytes.Clone(); int hits = 0;
            foreach (string end in new[] { "\0", ".#ft\0" })
            {
                byte[] a = Encoding.ASCII.GetBytes(from + suffix + end), b = Encoding.ASCII.GetBytes(to + suffix + end);
                for (int i = 1; i + a.Length <= Virt; i++)
                {
                    if (d[i] != a[0] || d[i - 1] != 0 && i % 16 != 0) continue;
                    bool same = true; for (int k = 1; k < a.Length && same; k++) same = d[i + k] == a[k];
                    if (!same || d[i - 1] != 0 && !Pointed(i)) continue;
                    Array.Clear(d, i, a.Length); b.CopyTo(d, i); hits++; i += a.Length - 1;
                }
            }
            if (hits < 2) throw new Oops("the model does not carry the name " + from + suffix + ": was it made for this donor?");
            Distance(d, suffix);
            Listed(d);
            return d;
        }
    }

    /// Where the game's own files come from.
    public interface IGame { byte[] Get(string file, ulong archive, ulong entry, string what); }

    /// Asks the s21build.exe in the mods folder ("--get"), and keeps the answers.
    public class S21Game : IGame
    {
        public readonly string Tool, Game, Cache;
        public S21Game(string tool, string game, string cache) { Tool = tool; Game = game; Cache = cache; Directory.CreateDirectory(cache); }
        public byte[] Get(string file, ulong archive, ulong entry, string what)
        {
            string to = Path.Combine(Cache, file.Replace('/', '_') + "_" + H.Hex(archive) + "_" + H.Hex(entry) + ".bin");
            if (File.Exists(to) && new FileInfo(to).Length > 0) return File.ReadAllBytes(to);
            string tmp = to + ".tmp", said; if (File.Exists(tmp)) File.Delete(tmp);
            int code = Maker.Run(Tool, "--get " + Maker.Q(Game) + " " + file + " " + H.Hex(archive) + " " + H.Hex(entry) + " " + Maker.Q(tmp), 300000, out said);
            if (code != 0 || !File.Exists(tmp)) throw new Oops("could not read " + what + " from the game: " + said.Trim());
            File.Move(tmp, to); return File.ReadAllBytes(to);
        }
    }

    public static class Maker
    {
        public static readonly string[] Suffixes = { "_hi", "_mid", "" };
        static readonly int[] RtVirt = { 352, 544, 208 };                 // the same for every four-wheeled car seen (Blista, Futo, Vitello)
        const ulong Sheets = 0x323df7ea46ec4c21UL, Merged = 0x6c515f365f7bdf08UL;
        public const string Mark = "lckcar.txt";
        // the game's own names for its classes (they are in its car list), four-wheeled ones, the likeliest first
        static readonly string[] Classes = { "cars_super", "cars_sport", "cars_hyper", "cars_coupe", "cars_sedan", "cars_compact", "cars_muscle", "cars_suv", "cars_pickup", "cars_classic", "cars_sport-classic", "cars_convertible", "cars_luxury", "cars_electric", "cars_custom", "cars_off-road", "cars_race", "cars_limo", "cars_hearse", "vans", "taxi", "police", "security", "trucks", "utility", "wyman", "no_category" };

        public static bool NameChar(char c) { return (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_'; }
        public static string Q(string s) { return "\"" + s.TrimEnd('\\') + "\""; }
        public static int Run(string exe, string args, int ms, out string said)
        {
            var i = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            var sb = new StringBuilder();
            using (var p = new Process { StartInfo = i })
            {
                DataReceivedEventHandler h = (s, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                p.OutputDataReceived += h; p.ErrorDataReceived += h; p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
                if (!p.WaitForExit(ms)) { try { p.Kill(); } catch { } said = "it did not finish in time"; return -1; }
                p.WaitForExit(); said = sb.ToString(); return p.ExitCode;
            }
        }

        public static string CheckName(string name, string donor)
        {
            if (string.IsNullOrEmpty(name) || !(name[0] >= 'a' && name[0] <= 'z') && !(name[0] >= '0' && name[0] <= '9')) return "The short name needs small letters and numbers, like golfgti.";
            if (!name.All(NameChar)) return "The short name can only have small letters, numbers and _ (no spaces).";
            if (name.Length > donor.Length) return "The short name can be at most " + donor.Length + " long here (as long as the donor's: " + donor + ").";
            if (name.Length > 15) return "The short name can be at most 15 long.";
            if (name == donor) return "The short name must not be the donor's own.";
            return null;
        }

        /// The class a donor belongs to: its folder in levels.rpf and its sheet.
        public static string FindClass(IGame g, string donor, out byte[] sheet, Action<string> log)
        {
            string why = null; int read = 0;
            log("looking up " + donor + "'s class (the first time this takes a minute)...");
            foreach (string c in Classes.Select(x => "vehicles_" + x))
            {
                try { sheet = g.Get("levels.rpf", H.Name64("levels/americas/vehicles/" + c), H.Name64(c), "the class sheet " + c); read++; } catch (Oops e) { if (why == null) why = e.Message; continue; }
                if (new Sheet(sheet).Has(donor)) { log("donor " + donor + " is in the class " + c); return c; }
            }
            if (read == 0) throw new Oops("the game's files could not be read. " + why);
            throw new Oops("the class of " + donor + " was not found: pick another donor (bikes, boats and planes are not supported yet)");
        }

        static byte[] Diff(byte[] old, byte[] now)
        {
            var o = new List<byte>(Encoding.ASCII.GetBytes("S21DIFF1")); o.AddRange(BitConverter.GetBytes((ulong)old.Length)); o.AddRange(BitConverter.GetBytes(H.Fnv(old)));
            var c = new List<byte>(); int n = 0;
            for (int i = 0; i < old.Length; )
            {
                if (old[i] == now[i]) { i++; continue; }
                int e = i, last = i; while (e < old.Length && e - last < 8) { if (old[e] != now[e]) last = e; e++; }
                int len = last - i + 1; B.Add32(c, i, len); c.AddRange(B.Sub(now, i, len)); n++; i = last + 1;
            }
            B.Add32(o, n, 0); o.AddRange(c); return o.ToArray();
        }

        static byte[] Walk(byte[] list, string donor, string name)
        {
            byte[] k = BitConverter.GetBytes(H.Name64(donor));
            for (int i = 0; i + 16 <= list.Length; i += 16)
            {
                bool same = true; for (int j = 0; j < 8 && same; j++) same = list[i + j] == k[j];
                if (!same) continue;
                byte[] r = B.Sub(list, i, 16); B.P64(r, 0, H.Name64(name)); return r;
            }
            return null;
        }

        /// The car's paint and material recipes: the donor's entry in the game's list, under the new name. Its own styles got new names
        /// in the info file, so they get the same ones here. Every add-on car that is known to look right has an entry.
        public static byte[] Tints(string list, string donor, string name, Dictionary<uint, string> renamed)
        {
            const string Start = "<recipeCombinations>", End = "</tints>";
            int at = list.IndexOf("<vehicleName>" + donor + "</vehicleName>", StringComparison.OrdinalIgnoreCase); if (at < 0) return null;
            int s = list.LastIndexOf(Start, at, StringComparison.Ordinal); if (s >= 0) s = list.LastIndexOf("<Item>", s, StringComparison.Ordinal);
            int e = list.IndexOf(End, at, StringComparison.Ordinal); if (e >= 0) e = list.IndexOf("</Item>", e, StringComparison.Ordinal);
            if (s < 0 || e < 0) throw new Oops("the game's recipe list is not laid out as expected");
            var o = new StringBuilder(); int cars = 0;
            foreach (string l in list.Substring(s, e + 7 - s).Split('\n'))
            {
                string x = l.Trim(); if (x.Length == 0) continue;
                if (x.StartsWith("<vehicleName>"))
                {
                    if (!x.Equals("<vehicleName>" + donor + "</vehicleName>", StringComparison.OrdinalIgnoreCase)) throw new Oops(donor + " shares its recipes with another car: pick another donor");
                    x = "<vehicleName>" + name + "</vehicleName>"; cars++;
                }
                else if (x.StartsWith("<Item>") && x.EndsWith("</Item>") && x.Length > 13)
                {
                    string to; if (renamed.TryGetValue(H.Joaat(x.Substring(6, x.Length - 13)), out to)) x = "<Item>" + to + "</Item>";
                }
                o.Append(x).Append("\r\n");
            }
            if (cars == 0) throw new Oops("the game's recipe list is not laid out as expected");
            return Encoding.ASCII.GetBytes(o.ToString());
        }

        class Graft { public string File, Path; public ulong Archive, Name, Like; public int Type, Virt; public uint H32; public bool Short; }

        /// Makes the car's folder in `mods`. `models`: by ending ("", "_hi", "_mid"). `info`: the pack's own info file for the donor, or null.
        public static void Make(IGame g, string mods, string donor, string name, string title, Dictionary<string, Model> models, byte[] sheet, string cls, byte[] switchDll, Action<string> log, int grain = 128)
        {
            string bad = CheckName(name, donor); if (bad != null) throw new Oops(bad);
            string dir = System.IO.Path.Combine(mods, name), dll = System.IO.Path.Combine(mods, name + ".dll");
            if (Directory.Exists(dir) || File.Exists(dll)) throw new Oops("there is already a car (or a mod) called " + name + " in the mods folder: pick another short name");
            if (cls == null) cls = FindClass(g, donor, out sheet, log);
            ulong folder = H.Name64("levels/americas/vehicles/" + cls), shapes = H.Name64("levels/americas/vehicles/" + cls + "_bvh");
            var files = new Dictionary<string, byte[]>(); var grafts = new List<Graft>();

            log("reading " + donor + "'s own files from the game...");
            var stock = new Dictionary<string, byte[]>();
            foreach (string k in new[] { "vehicleinfo", "handlinginfo", "lights", "hullinfo", "vehicleinfostr" })
                stock[k] = g.Get("packs.rpf", Sheets, H.Name64(donor + "/" + k), donor + "/" + k);
            byte[] merged = g.Get("packs.rpf", Sheets, Merged, "the game's register of cars");

            // the models
            foreach (string s in Suffixes)
            {
                Model m; if (!models.TryGetValue(s, out m)) throw new Oops("the model file " + donor + s + ".zft is missing");
                files[name + s + ".zft"] = m.Renamed(donor, name, s);
                grafts.Add(new Graft { File = "levels.rpf", Archive = folder, Name = H.Name64(name + s), Type = 3, Like = H.Name64(donor + s), H32 = H.Joaat(name + s), Virt = m.Virt, Path = name + s + ".zft" });
            }
            // the info files
            var id = new Identity(stock["vehicleinfo"], new Reg(merged), donor, name, log);
            files[name + ".s21reg"] = id.Register;
            byte[] was = BitConverter.GetBytes(H.Name64(donor)), now = BitConverter.GetBytes(H.Name64(name));
            foreach (var k in stock)
            {
                byte[] d = k.Key == "vehicleinfo" ? id.Info : (byte[])k.Value.Clone(); int hits = 0;
                if (k.Key != "vehicleinfo") for (int i = 0; i + 8 <= d.Length; i += 4) { bool same = true; for (int j = 0; j < 8 && same; j++) same = d[i + j] == was[j]; if (same) { now.CopyTo(d, i); hits++; i += 4; } }
                if (hits == 0 && k.Key != "vehicleinfo" && k.Key != "lights") throw new Oops(donor + "/" + k.Key + " does not name its car: pick another donor");
                files[k.Key + ".s21diff"] = Diff(k.Value, d);
                grafts.Add(new Graft { File = "packs.rpf", Archive = Sheets, Name = H.Name64(name + "/" + k.Key), Type = 11, Like = H.Name64(donor + "/" + k.Key), H32 = H.Joaat(name + "/" + k.Key), Virt = d.Length, Path = k.Key + ".s21diff" });
            }
            // its shape for reflections: the donor's, as it is
            for (int i = 0; i < 3; i++)
            {
                byte[] rt = g.Get("pack/core_bvh4/core_bvh4.rpf", shapes, H.Name64(donor + Suffixes[i]), donor + Suffixes[i] + "'s reflection shape");
                for (int o = 0; o + 8 <= Math.Min(RtVirt[i], rt.Length); o += 8) { ulong v = B.U64(rt, o); if (v >= 0x50000000 && v < 0x60000000 && v - 0x50000000 >= (ulong)RtVirt[i]) throw new Oops(donor + "'s reflection shape is of another kind: pick another donor"); }
                string p = "rt_" + H.Hex(H.Name64(name + Suffixes[i])) + ".s21diff"; files[p] = Diff(rt, rt);
                grafts.Add(new Graft { File = "pack/core_bvh4/core_bvh4.rpf", Archive = shapes, Name = H.Name64(name + Suffixes[i]), Type = 17, Like = H.Name64(donor + Suffixes[i]), Virt = RtVirt[i], Short = true, Path = p });
            }
            // the shared lists
            byte[] compact = g.Get("levels.rpf", H.Name64("levels/americas/vehicles/vehicles_cars_compact"), H.Name64("vehicles_cars_compact"), "the compact class's sheet");
            files[name + ".s21models"] = new Sheet(sheet).Piece(new Sheet(compact), donor, name, grain);
            byte[] walk = Walk(g.Get("navmeshes.rpf", 0xf657f29853e656afUL, 0x9cb6b7b081fcd2d2UL, "the walk list"), donor, name);
            if (walk != null) files[name + ".s21walk"] = walk;

            byte[] tints = Tints(Encoding.UTF8.GetString(g.Get("common.rpf", 0, 0x247939e0c7e03c72UL, "the game's list of paint recipes")), donor, name, id.Renamed);
            // a donor without any (the Wyman kit car): the Blista Compact's, which name no style of its own; three add-on cars use them as they are
            if (tints == null) { tints = Tints(Encoding.UTF8.GetString(g.Get("common.rpf", 0, 0x247939e0c7e03c72UL, "the game's list of paint recipes")), "blista2", name, id.Renamed); log("note: " + donor + " has no paint recipes in the game, so this car gets plain ones"); }
            if (tints == null) throw new Oops("the game's recipe list is not laid out as expected");
            files[name + ".s21tints"] = tints;

            var j2 = new StringBuilder("{\n \"name\": \"" + name + "\",\n \"grafts\": [");
            for (int i = 0; i < grafts.Count; i++)
            {
                Graft x = grafts[i];
                j2.Append((i > 0 ? "," : "") + "\n  {\"file\": \"" + x.File + "\", \"archive\": \"" + H.Hex(x.Archive) + "\", \"name\": \"" + H.Hex(x.Name) + "\", \"ty\": " + x.Type + ", \"like\": \"" + H.Hex(x.Like) + "\", " + (x.Short ? "" : "\"h32\": " + x.H32 + ", ") + "\"virt\": " + x.Virt + ", \"path\": \"" + x.Path + "\"}");
            }
            j2.Append("\n ],\n \"register\": \"" + name + ".s21reg\",\n \"parts\": [\n  {\"kind\": \"models\", \"path\": \"" + name + ".s21models\"}" + (walk != null ? ",\n  {\"kind\": \"walk\", \"path\": \"" + name + ".s21walk\"}" : "") + ",\n  {\"kind\": \"tints\", \"path\": \"" + name + ".s21tints\"}" + "\n ]\n}\n");
            files["s21car.json"] = Encoding.UTF8.GetBytes(j2.ToString());
            files[Mark] = Encoding.UTF8.GetBytes("made by LCK Car Maker\r\ntitle=" + title + "\r\ndonor=" + donor + "\r\nname=" + name + "\r\nkey=0x" + H.Hex(H.Name64(name)) + "\r\n");

            Directory.CreateDirectory(dir);
            try { foreach (var f in files) File.WriteAllBytes(System.IO.Path.Combine(dir, f.Key), f.Value); File.WriteAllBytes(dll, switchDll); }
            catch { Undo(mods, name); throw; }
            log("written: mods\\" + name + " (" + files.Sum(x => (long)x.Value.Length) / 1000000 + " MB) and mods\\" + name + ".dll");
        }

        /// s21build builds everything once into a folder of its own: says now, not at the game's start, whether the car is good.
        public class Full : Oops { public Full(string s) : base(s) { } }

        /// Make + Prove. When the sheet all add-on cars share is full, the car's list of light points is written coarser and tried again.
        public static void MakeAndProve(IGame g, string mods, string donor, string name, string title, Dictionary<string, Model> models, byte[] sheet, string cls, byte[] switchDll, string tool, string game, string temp, int[] grains, Action<string> log)
        {
            for (int i = 0; ; i++)
            {
                Make(g, mods, donor, name, title, models, sheet, cls, switchDll, log, grains[i]);
                try { Prove(tool, mods, game, temp, log); return; }
                catch (Full) { Undo(mods, name); if (i + 1 == grains.Length) throw; log("the list all add-on cars share is full: trying again with a shorter list of light points for this car..."); }
                catch { Undo(mods, name); throw; }
            }
        }

        public static void Prove(string tool, string mods, string game, string temp, Action<string> log)
        {
            log("checking it with s21build (10 seconds to a minute, more with many cars)...");
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            string said; int code = Run(tool, "--force --out " + Q(temp) + " " + Q(mods) + " " + Q(game), 900000, out said);
            try { if (Directory.Exists(temp)) Directory.Delete(temp, true); if (Directory.Exists(temp + ".new")) Directory.Delete(temp + ".new", true); } catch (IOException) { }
            foreach (string l in said.Split('\n')) if (l.Trim().Length > 0) log("  " + l.Trim());
            if (code != 0 && said.Contains("would run past the archive")) throw new Full("there is no room left for this car next to the add-on cars you already have. Remove a car you made (sell it in the game first if you own it), then make this one again.");
            if (code != 0) throw new Oops("s21build did not accept the car (see the lines above). It was taken out again.");
        }

        public static void Undo(string mods, string name)
        {
            string dir = System.IO.Path.Combine(mods, name), dll = System.IO.Path.Combine(mods, name + ".dll");
            if (File.Exists(dll)) File.Delete(dll);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
