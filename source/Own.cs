// LCK Car Maker - "Use my own model": opens what the user picked and finds the game's car that fits it best.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace LckCarMaker
{
    /// A car of the game that can carry another body: its wheels, size and doors (measured once, all of them test-built).
    public class DonorCar
    {
        public string Name, Kind; public int Doors; public float[] V;      // V: front-left wheel, rear-left wheel, box low, box high, wheel radius
        public static List<DonorCar> Load(string text)
        {
            var r = new List<DonorCar>(); foreach (string l in text.Split('\n')) { string[] w = l.Trim().Split('|'); if (w.Length < 4) continue; r.Add(new DonorCar { Name = w[0], Kind = w[1].Replace("vehicles_cars_", ""), Doors = int.Parse(w[2]), V = w[3].Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray() }); } return r;
        }
        public override string ToString() { return Name + "  (" + Kind + ", " + Doors + " doors)"; }

        /// 0 = the same proportions. Both cars are compared at the same wheelbase.
        public double Differs(Scene s)
        {
            float[] b = Scene.Box(s.Near.Where(p => !p.Part.StartsWith("wheel"))); float[][] w = s.Wheels(); double len = V[10] - V[7], r = 0; int doors = s.Near.Any(p => p.Part.StartsWith("door_dside_r") && p.Points > 60) || s.Near.Any(p => p.Part.StartsWith("door_pside_r") && p.Points > 60) ? 4 : 2; if (s.Near.Any(p => p.Part.StartsWith("door_"))) r += Doors == doors ? 0 : Doors < 2 ? 0.4 : 0.12;
            if (Kind == "convertible") r += 0.08; if (Kind == "off-road") r += 0.1; if (s.Class != null && s.Class.Length > 2 && Kind.StartsWith(s.Class.ToLowerInvariant().Substring(0, Math.Min(4, s.Class.Length)))) r -= 0.06;
            if (w == null) { double k = len / (b[4] - b[1]); return r + 2 * Math.Abs(Math.Log((V[9] - V[6]) / (k * (b[3] - b[0])))) + Math.Abs(Math.Log((V[11] - V[8]) / (k * (b[5] - b[2])))); }
            double bs = (w[0][1] + w[1][1] - w[2][1] - w[3][1]) / 2, q = (V[1] - V[4]) / bs, ts = (w[1][0] + w[3][0] - w[0][0] - w[2][0]) / 2, tt = -(V[0] + V[3]), fs = (b[4] - (w[0][1] + w[1][1]) / 2) * q, rs = ((w[2][1] + w[3][1]) / 2 - b[1]) * q, hs = (b[5] - (w[0][2] + w[2][2]) / 2) * q, ws = (b[3] - b[0]) * q;
            r += 3 * Math.Abs(Math.Log(tt / (ts * q))) + 0.5 * Math.Abs(V[10] - V[1] - fs) + 0.5 * Math.Abs(V[4] - V[7] - rs) + 0.8 * Math.Abs(V[11] - (V[2] + V[5]) / 2 - hs) + 0.4 * Math.Abs(V[9] - V[6] - ws); if (s.Scaled) r += 1.2 * Math.Abs(Math.Log(q)); return r;
        }
    }

    /// What the user picked, ready to be read (again).
    class OwnModel
    {
        public Func<bool, Action<string>, Scene> Read; public string Title; public bool CanTurn;

        /// `path`: a file or a folder. `choose`: asks which car when there are more.
        public static OwnModel Open(string path, Func<List<string>, string> choose)
        {
            string e = Path.GetExtension(path).ToLowerInvariant(); bool dir = Directory.Exists(path);
            if (!dir && (e == ".fbx" || e == ".blend" || e == ".dae" || e == ".3ds" || e == ".max" || e == ".dff" || e == ".zip" || e == ".rar" || e == ".7z" || e == ".oiv")) throw new Oops(e == ".zip" || e == ".rar" || e == ".7z" || e == ".oiv" ? "This is a packed download. Unpack it first (right click, Extract), then pick the folder." : e + " files cannot be opened here. Open it in Blender (free) and export it as .glb, then pick that.");
            string mesh = !dir && (e == ".glb" || e == ".gltf" || e == ".obj") ? path : null; var m = new ModFiles(); if (mesh == null)
            {
                if (dir) m.AddFolder(path); else if (e == ".rpf") m.AddFile(path, Path.GetFileName(path)); else if (e == ".yft" || e == ".ytd") { string at = Path.GetDirectoryName(Path.GetFullPath(path)); foreach (string f in Directory.GetFiles(at)) { string x = Path.GetExtension(f).ToLowerInvariant(); if (x == ".yft" || x == ".ytd" || x == ".meta") m.AddFile(f, Path.GetFileName(f)); } } else throw new Oops("Pick a GTA V car (.yft, dlc.rpf or its folder), or a .glb, .gltf or .obj model.");
                List<string> cars = Gta5.Cars(m); if (e == ".yft") { string n = Path.GetFileName(path).ToLowerInvariant(); if (n.EndsWith("_hi.yft") && cars.Contains(n.Substring(0, n.Length - 7) + ".yft")) n = n.Substring(0, n.Length - 7) + ".yft"; cars = cars.Where(c => c == n).ToList(); }
                if (cars.Count == 0 && dir) { var l = Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Where(f => { string x = Path.GetExtension(f).ToLowerInvariant(); return x == ".glb" || x == ".gltf" || x == ".obj"; }).Take(50).ToList(); if (l.Count > 0) mesh = l.Count == 1 ? l[0] : choose(l); if (l.Count > 0 && mesh == null) return null; }
                if (mesh == null) { if (cars.Count == 0) throw new Oops("No car model was found in there." + (m.Locked.Count > 0 ? " It holds locked (encrypted) files that this program does not open: " + string.Join(", ", m.Locked.Take(3).ToArray()) : "")); string car = cars.Count == 1 ? cars[0] : choose(cars); if (car == null) return null; string stem = car.Substring(car.LastIndexOf('/') + 1).Replace(".yft", ""); return new OwnModel { Title = cars.Count == 1 ? TitleFrom(path, stem) : stem, Read = (t, log) => { Scene s = Gta5.Load(m, car, new string[0], log); return s; } }; }
            }
            string file = mesh; return new OwnModel { Title = TitleFrom(file, Path.GetFileNameWithoutExtension(file)), CanTurn = true, Read = (t, log) => { Scene s = Open3d.Load(file, t, log); s.Scaled = false; return s; } };
        }

        static readonly Regex Noise = new Regex(@"\[[^\]]*\]|\([^)]*\)|\b(files?|mods?|gta ?(5|v|vi|6)?|gta5|gtav|add-?on|addon|replace(ment)?|final|update|source|model|scene|untitled|textures?|by \w+|v?\d+\.\d+(\.\d+)?|dlcpacks?|dlc|x64|vehicles?|stream|data|common|legacy|unlocked)\b", RegexOptions.IgnoreCase);
        /// A name for the menu: the name of the file or of the folder it lies in, whichever says something.
        static string TitleFrom(string path, string stem)
        {
            string e = Path.GetExtension(path).ToLowerInvariant(); var tries = new List<string>(); if (e == ".glb" || e == ".gltf" || e == ".obj") tries.Add(stem); string d = Directory.Exists(path) ? path : Path.GetDirectoryName(Path.GetFullPath(path)); for (int i = 0; i < 4 && d != null; i++) { string n = Path.GetFileName(d.TrimEnd('\\', '/')); if (n.Length == 0 || Regex.IsMatch(n, "^(downloads?|desktop|documents|users)$", RegexOptions.IgnoreCase)) break; tries.Add(n); d = Path.GetDirectoryName(d.TrimEnd('\\', '/')); } tries.Add(stem);
            foreach (string t in tries) { string x = Regex.Replace(Noise.Replace(t.Replace('_', ' '), " "), @"[\s\-]+", " ").Trim(' ', '-', '.'); if (x.Count(char.IsLetter) < 3) continue; if (x == x.ToUpperInvariant() || x == x.ToLowerInvariant()) x = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(x.ToLowerInvariant()); return x; } return stem;
        }
    }
}
