// LCK Car Maker - the window. Pick a real car (or your own finished model), press one button, get a NEW car in the game.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("LCK Car Maker")]
[assembly: AssemblyVersion("0.1.0.0")]

namespace LckCarMaker
{
    /// One car of the 157-car pack: where its three models lie in the pack's big file on GitHub.
    class PackCar
    {
        public string Donor, Real, Kind; public Dictionary<string, Part> Parts = new Dictionary<string, Part>();
        public class Part { public long At; public int Stored, Virt, Phys; public List<int[]> Chunks = new List<int[]>(); }
        public long Bytes { get { return Parts.Values.Sum(p => (long)p.Stored); } }
        const long First = 1790623080L;   // levels.o6tail.part1 ends here, part2 goes on
        const string Url = "https://github.com/Politohh/gta6-real-vehicles-pack/releases/download/v1.0.0-wip/levels.o6tail.part";

        public static List<PackCar> Load()
        {
            var r = new List<PackCar>();
            foreach (string line in Encoding.UTF8.GetString(App.Resource("pack-cars.txt")).Split('\n'))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                string[] f = line.Split('|'); var c = new PackCar { Donor = f[0], Real = f[1], Kind = f[2] };
                for (int i = 0; i < 3; i++)
                {
                    string[] x = f[3 + i].Split(','); var p = new Part { At = long.Parse(x[0]), Stored = int.Parse(x[1]), Virt = int.Parse(x[2]), Phys = int.Parse(x[3]) };
                    foreach (string k in x[4].Split(' ')) p.Chunks.Add(k.Split('/').Select(int.Parse).ToArray());
                    c.Parts[Maker.Suffixes[i]] = p;
                }
                r.Add(c);
            }
            return r.OrderBy(c => c.Real, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public Dictionary<string, Model> Fetch(string dir, Action<string> log, Action<int> progress)
        {
            Directory.CreateDirectory(dir); long all = Bytes, done = 0; var r = new Dictionary<string, Model>();
            foreach (var p in Parts)
            {
                string file = Path.Combine(dir, Donor + p.Key + ".part"); byte[] d = null;
                if (File.Exists(file) && new FileInfo(file).Length == p.Value.Stored) { d = File.ReadAllBytes(file); log("already downloaded: " + Donor + p.Key); }
                if (d == null)
                {
                    log("downloading " + Real + " (" + (p.Key == "_hi" ? "close-up" : p.Key == "_mid" ? "middle" : "far") + " model, " + (p.Value.Stored / 1048576.0).ToString("0.0") + " MB)...");
                    long before = done; d = Range(p.Value.At, p.Value.Stored, got => progress((int)((before + got) * 100 / all)));
                    File.WriteAllBytes(file + ".tmp", d); if (File.Exists(file)) File.Delete(file); File.Move(file + ".tmp", file);
                }
                done += p.Value.Stored; progress((int)(done * 100 / all));
                r[p.Key] = Open(p.Value, d, Donor + p.Key);
                if (r[p.Key].NameInside() != Donor) throw new Oops("the download is not the car it should be (" + Donor + "): was the pack changed on its page?");
            }
            return r;
        }

        static Model Open(Part p, byte[] d, string what)
        {
            int at = p.Stored - p.Chunks.Sum(c => c[0] + c[1]); var o = new MemoryStream();
            foreach (int[] c in p.Chunks)
            {
                if (at < 0 || at + c[0] > d.Length) throw new Oops(what + ": the download is cut short");
                long was = o.Length;
                if (c[3] == 3) using (var z = new DeflateStream(new MemoryStream(d, at + 2, c[0] - 2), CompressionMode.Decompress)) z.CopyTo(o); else o.Write(d, at, c[2]);
                if (o.Length - was != c[2]) throw new Oops(what + ": the download is damaged. Delete the LCKCarMaker-data\\models folder and try again.");
                at += c[0] + c[1];
            }
            if (o.Length != (long)p.Virt + p.Phys) throw new Oops(what + ": the download is damaged");
            return new Model { Bytes = o.ToArray(), Virt = p.Virt };
        }

        static byte[] Range(long at, int n, Action<long> got)
        {
            var r = new byte[n]; int have = 0;
            while (have < n)
            {
                long from = at + have; bool second = from >= First; int take = (int)Math.Min(n - have, second ? long.MaxValue : First - from);
                for (int attempt = 1; ; attempt++)
                {
                    try { Piece(Url + (second ? "2" : "1"), second ? from - First : from, take, r, have, x => got(x)); break; }
                    catch (Exception e) { if (attempt == 3 || !(e is WebException || e is IOException)) throw new Oops("the download failed: " + e.Message); Thread.Sleep(1500); }
                }
                have += take;
            }
            return r;
        }

        static void Piece(string url, long at, int n, byte[] into, int put, Action<long> got)
        {
            for (int hop = 0; hop < 6; hop++)
            {
                var q = (HttpWebRequest)WebRequest.Create(url); q.UserAgent = "LCKCarMaker"; q.AllowAutoRedirect = false; q.Timeout = 60000; q.ReadWriteTimeout = 60000; q.AddRange(at, at + n - 1);
                using (var a = (HttpWebResponse)q.GetResponse())
                {
                    int code = (int)a.StatusCode;
                    if (code >= 300 && code < 400) { url = new Uri(new Uri(url), a.Headers["Location"]).ToString(); if (!url.StartsWith("https://")) throw new Oops("the download page sent us somewhere unsafe"); continue; }
                    if (code != 206) throw new Oops("the download page did not give just this one car (answer " + code + ")");
                    using (var s = a.GetResponseStream())
                    {
                        int have = 0; long told = 0;
                        while (have < n) { int k = s.Read(into, put + have, Math.Min(1 << 16, n - have)); if (k <= 0) throw new IOException("the connection ended early"); have += k; if (have - told > 200000 || have == n) { told = have; got(put + have); } }
                    }
                    return;
                }
            }
            throw new Oops("the download page kept sending us on");
        }
    }

    static class App
    {
        public static byte[] Resource(string name)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) { var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); }
        }
        public static string Data { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "LCKCarMaker-data"); } }
        /// Adds a line to last-log.txt. A folder that cannot be written to must not stop the program.
        public static void Note(string s)
        {
            try { Directory.CreateDirectory(Data); File.AppendAllText(Path.Combine(Data, "last-log.txt"), DateTime.Now.ToString("HH:mm:ss ") + s + "\r\n"); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        [STAThread]
        static void Main(string[] args)
        {
            Note("---- started " + DateTime.Now.ToString("yyyy-MM-dd") + ", .NET " + Environment.Version + ", " + Environment.OSVersion);
            try { Start(); Note("closed"); }
            catch (Exception e)
            {
                Note("IT STOPPED: " + e);
                MessageBox.Show("LCK Car Maker had to stop:\n\n" + e.Message + "\n\nMore is in LCKCarMaker-data\\last-log.txt.", "LCK Car Maker", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Environment.ExitCode = 1;
            }
        }
        // apart from Main, so that a method missing on this computer is caught there too
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void Start()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch (NotSupportedException) { }
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Window());
        }
    }

    class Window : Form
    {
        static readonly Color Back = Color.FromArgb(18, 18, 20), Panel1 = Color.FromArgb(30, 30, 34), Gold = Color.FromArgb(222, 178, 62), Ink = Color.FromArgb(236, 236, 236), Dim = Color.FromArgb(165, 165, 170);
        readonly string home = AppDomain.CurrentDomain.BaseDirectory;
        readonly List<PackCar> pack = PackCar.Load();
        readonly List<DonorCar> donors = DonorCar.Load(System.Text.Encoding.ASCII.GetString(App.Resource("donors.txt")));
        string play, game; Dictionary<string, string> own; OwnModel mine3d; string ownDonor; bool busy, filling;
        ComboBox built; CheckBox turn;
        Label folders, picked, rule; TextBox search, name, title, log; ListView cars, mine; Button make, remove, ownButton, change; ProgressBar bar;

        string Data { get { return App.Data; } }
        string Mods { get { return Path.Combine(play, "mods"); } }
        string Tool { get { return Path.Combine(Mods, "s21carloader", "s21build.exe"); } }
        PackCar Car { get { return cars.SelectedItems.Count == 1 ? (PackCar)cars.SelectedItems[0].Tag : null; } }
        bool Own { get { return own != null || mine3d != null; } }
        string Donor { get { return Own ? ownDonor : Car == null ? null : Car.Donor; } }

        public Window()
        {
            Text = "LCK Car Maker 0.2"; Font = new Font("Segoe UI", 9.5f); BackColor = Back; ForeColor = Ink; ClientSize = new Size(1000, 690); MinimumSize = new Size(900, 640); StartPosition = FormStartPosition.CenterScreen;
            Say("LCK Car Maker", 20, 12, 400, 32, new Font("Segoe UI", 17f, FontStyle.Bold), Gold);
            Say("Real cars as NEW cars in the game. Nothing is replaced.", 22, 46, 500, 20, null, Dim);
            folders = Say("", 430, 16, 430, 46, new Font("Segoe UI", 8.5f), Dim); folders.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; folders.TextAlign = ContentAlignment.MiddleRight;
            change = Push("Change...", 870, 22, 110, 32, false); change.Anchor = AnchorStyles.Top | AnchorStyles.Right; change.Click += (s, e) => PickPlay();

            Say("1  Pick a car", 20, 80, 200, 24, new Font("Segoe UI", 11.5f, FontStyle.Bold), Ink);
            search = Box(20, 108, 340, false); search.TextChanged += (s, e) => Fill(); Tip(search, "Type to search: ferrari, bmw, 1970...");
            ownButton = Push("Use my own model...", 370, 106, 150, 28, false); ownButton.Click += (s, e) => ownMenu.Show(ownButton, new Point(0, ownButton.Height)); Tip(ownButton, "A GTA V car (.yft, dlc.rpf or a mod folder), or a .glb, .gltf or .obj model. You can also drop it on this window.");
            ownMenu.Items.Add("A file (.yft, dlc.rpf, .glb, .gltf, .obj)...", null, (s, e) => PickOwn()); ownMenu.Items.Add("A folder (GTA V mod or add-on car)...", null, (s, e) => PickOwnFolder());
            AllowDrop = true; DragEnter += (s, e) => e.Effect = !busy && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; DragDrop += (s, e) => { string[] f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (!busy && f != null && f.Length > 0) BeginInvoke((Action)(() => OpenOwn(f[0]))); };
            cars = List(20, 142, 500, 330, new[] { "Real car", "Built on", "MB" }, new[] { 300, 125, 50 }); cars.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left; cars.SelectedIndexChanged += (s, e) => { if (Car != null) { own = null; mine3d = null; Suggest(Car.Real); } Show2(); };

            Say("2  Name it", 545, 80, 200, 24, new Font("Segoe UI", 11.5f, FontStyle.Bold), Ink);
            picked = Say("", 545, 106, 435, 22, null, Gold); picked.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            built = new ComboBox { Location = new Point(745, 102), Size = new Size(235, 26), DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Panel1, ForeColor = Ink, FlatStyle = FlatStyle.Flat, Visible = false, Anchor = AnchorStyles.Top | AnchorStyles.Right }; Controls.Add(built); Tip(built, "The game's car it is built on: it gives the wheels, the driving and the sound. The best fit comes first."); built.SelectedIndexChanged += (s, e) => { if (filling || built.SelectedItem == null) return; ownDonor = ((DonorCar)built.SelectedItem).Name; Suggest(title.Text); Show2(); };
            turn = new CheckBox { Text = "Turn it round (if it drives backwards)", Location = new Point(740, 257), Size = new Size(240, 24), ForeColor = Dim, Visible = false, Anchor = AnchorStyles.Top | AnchorStyles.Right }; Controls.Add(turn);
            Say("Name in the menu", 545, 134, 160, 20, null, Dim); title = Box(545, 156, 435, true);
            Say("Short name (for the game)", 545, 190, 200, 20, null, Dim); name = Box(545, 212, 200, false); name.TextChanged += (s, e) => Show2();
            rule = Say("", 755, 206, 225, 40, new Font("Segoe UI", 8.5f), Dim); rule.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Say("3  Make it", 545, 256, 200, 24, new Font("Segoe UI", 11.5f, FontStyle.Bold), Ink);
            make = Push("MAKE THIS CAR", 545, 284, 435, 46, true); make.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; make.Click += (s, e) => Go();
            bar = new ProgressBar { Location = new Point(545, 338), Size = new Size(435, 10), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right }; Controls.Add(bar);
            log = new TextBox { Location = new Point(545, 358), Size = new Size(435, 312), Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Panel1, ForeColor = Ink, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Consolas", 8.5f), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right }; Controls.Add(log);

            Label m = Say("Cars you made", 20, 484, 200, 24, new Font("Segoe UI", 11.5f, FontStyle.Bold), Ink); m.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            mine = List(20, 512, 380, 158, new[] { "Car", "Short name", "Built on" }, new[] { 180, 95, 85 }); mine.Anchor = AnchorStyles.Bottom | AnchorStyles.Left; mine.SelectedIndexChanged += (s, e) => remove.Enabled = !busy && mine.SelectedItems.Count == 1;
            remove = Push("Remove", 410, 512, 110, 32, false); remove.Anchor = AnchorStyles.Bottom | AnchorStyles.Left; remove.Enabled = false; remove.Click += (s, e) => TakeOut();

            FindPlay(); Fill(); Mine(); Show2();
            Log("Pick a car on the left, check the short name, press MAKE THIS CAR.");
            Log("Close the game first. Each car is a download of about 20 to 30 MB, once.");
        }

        Label Say(string t, int x, int y, int w, int h, Font f, Color c) { var l = new Label { Text = t, Location = new Point(x, y), Size = new Size(w, h), ForeColor = c, BackColor = Color.Transparent, AutoEllipsis = true }; if (f != null) l.Font = f; Controls.Add(l); return l; }
        Button Push(string t, int x, int y, int w, int h, bool big) { var b = new Button { Text = t, Location = new Point(x, y), Size = new Size(w, h), FlatStyle = FlatStyle.Flat, BackColor = big ? Gold : Panel1, ForeColor = big ? Color.Black : Ink, UseVisualStyleBackColor = false }; b.FlatAppearance.BorderColor = big ? Gold : Color.FromArgb(80, 80, 86); if (big) b.Font = new Font("Segoe UI", 12f, FontStyle.Bold); Controls.Add(b); return b; }
        TextBox Box(int x, int y, int w, bool wide) { var t = new TextBox { Location = new Point(x, y), Size = new Size(w, 26), BackColor = Panel1, ForeColor = Ink, BorderStyle = BorderStyle.FixedSingle }; if (wide) t.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; Controls.Add(t); return t; }
        ListView List(int x, int y, int w, int h, string[] heads, int[] widths)
        {
            var l = new ListView { Location = new Point(x, y), Size = new Size(w, h), View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false, BackColor = Panel1, ForeColor = Ink, BorderStyle = BorderStyle.FixedSingle };
            for (int i = 0; i < heads.Length; i++) l.Columns.Add(heads[i], widths[i]); Controls.Add(l); return l;
        }
        readonly ToolTip tips = new ToolTip();
        void Tip(Control c, string t) { tips.SetToolTip(c, t); }
        void Log(string s) { if (InvokeRequired) { BeginInvoke((Action)(() => Log(s))); return; } log.AppendText(s + "\r\n"); App.Note(s); }
        void Progress(int p) { if (InvokeRequired) { BeginInvoke((Action)(() => Progress(p))); return; } bar.Value = Math.Max(0, Math.Min(100, p)); }

        void Fill()
        {
            string[] w = search.Text.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            cars.BeginUpdate(); cars.Items.Clear();
            foreach (PackCar c in pack) { string all = (c.Real + " " + c.Donor + " " + c.Kind).ToLowerInvariant(); if (w.All(all.Contains)) cars.Items.Add(new ListViewItem(new[] { c.Real, c.Donor, (c.Bytes / 1048576.0).ToString("0") }) { Tag = c }); }
            cars.EndUpdate(); Show2();
        }

        void Suggest(string real)
        {
            title.Text = real; string donor = Donor; if (donor == null) return;
            string s = real.ToLowerInvariant(); int p = s.IndexOf('('); if (p > 0) s = s.Substring(0, p);
            var words = s.Split(new[] { ' ', '-', '/', '.' }, StringSplitOptions.RemoveEmptyEntries).Select(x => new string(x.Where(Maker.NameChar).ToArray())).Where(x => x.Length > 0).ToList();
            if (words.Count > 1) words.RemoveAt(0);            // the make
            string n = string.Concat(words.ToArray()); if (n.Length == 0) n = "car"; if (n.Length > donor.Length) n = n.Substring(0, donor.Length); if (n.Length > 15) n = n.Substring(0, 15);
            string b = n; for (int i = 2; i < 100 && (n == donor || Taken(n)); i++) { string t = i.ToString(); n = b.Substring(0, Math.Min(b.Length, donor.Length - t.Length)) + t; }
            name.Text = n;
        }
        bool Taken(string n) { return play != null && (Directory.Exists(Path.Combine(Mods, n)) || File.Exists(Path.Combine(Mods, n + ".dll"))); }

        void Show2()
        {
            string d = Donor; bool ready = play != null && game != null && File.Exists(Tool);
            built.Visible = mine3d != null; built.Enabled = turn.Enabled = !busy; turn.Visible = mine3d != null && mine3d.CanTurn; picked.Width = mine3d != null ? 195 : ClientSize.Width - 20 - picked.Left; if (built.Visible) built.BringToFront();
            picked.Text = d == null ? "No car picked yet" : mine3d != null ? "Your own model, built on" : own != null ? "Your own model, built on " + d : Car.Real + ", built on " + d;
            string bad = d == null ? null : Maker.CheckName(name.Text, d); if (bad == null && d != null && Taken(name.Text)) bad = "There is already a car called " + name.Text + ".";
            rule.Text = d == null ? "" : bad ?? "Good. Up to " + Math.Min(15, d.Length) + " letters here."; rule.ForeColor = bad != null ? Color.FromArgb(255, 130, 110) : Dim;
            make.Enabled = !busy && ready && d != null && bad == null; make.BackColor = make.Enabled ? Gold : Color.FromArgb(70, 66, 54);
            folders.Text = play == null ? "MyDevKit-play folder not found: press Change" : "Play folder: " + play + "\nGame: " + (game ?? "not found (see s21carloader.ini)") + (File.Exists(Tool) ? "" : "\ns21carloader is missing from mods");
            folders.ForeColor = ready ? Dim : Color.FromArgb(255, 130, 110);
        }

        // ---- folders ----
        static bool IsPlay(string p) { return p != null && Directory.Exists(Path.Combine(p, "mods")) && Directory.Exists(Path.Combine(p, "bin")); }
        void FindPlay()
        {
            var tries = new List<string>(); string ini = Path.Combine(home, "LCKCarMaker.ini");
            if (File.Exists(ini)) tries.Add(File.ReadAllText(ini).Trim());
            tries.Add(home.TrimEnd('\\', '/')); tries.Add(Path.GetDirectoryName(home.TrimEnd('\\', '/')));
            foreach (string n in new[] { "MyDevKit-play", "larp-play" }) tries.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), n));
            play = tries.FirstOrDefault(IsPlay); FindGame();
        }
        void FindGame()
        {
            game = null; if (play == null) return; var tries = new List<string>();
            string ini = Path.Combine(Mods, "s21carloader", "s21carloader.ini");
            if (File.Exists(ini)) foreach (string l in File.ReadAllLines(ini)) if (l.Trim().ToLowerInvariant().StartsWith("game=")) tries.Add(l.Trim().Substring(5).Trim().Trim('"'));
            string gd = Path.Combine(play, "game-dir.txt"); if (File.Exists(gd)) tries.Add(File.ReadAllText(gd).Trim().Trim('"'));
            game = tries.FirstOrDefault(p => { try { return p.Length > 0 && File.Exists(Path.Combine(p, "game_scarlett_master.exe")); } catch (ArgumentException) { return false; } });
        }
        void PickPlay()
        {
            using (var d = new FolderBrowserDialog { Description = "Pick your MyDevKit-play folder (the one with mods and bin inside)" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                if (!IsPlay(d.SelectedPath)) { MessageBox.Show(this, "That folder has no mods and bin folders inside. Pick MyDevKit-play itself.", Text); return; }
                play = d.SelectedPath; File.WriteAllText(Path.Combine(home, "LCKCarMaker.ini"), play); FindGame(); Mine(); Show2();
            }
        }

        readonly ContextMenuStrip ownMenu = new ContextMenuStrip();
        void PickOwn() { using (var d = new OpenFileDialog { Title = "Pick the car", Filter = "Car models|*.yft;*.rpf;*.glb;*.gltf;*.obj;*_hi.zft|All files|*.*" }) if (d.ShowDialog(this) == DialogResult.OK) OpenOwn(d.FileName); }
        void PickOwnFolder() { using (var d = new FolderBrowserDialog { Description = "Pick the car's folder: the one with its .yft and .ytd files, or with dlc.rpf", ShowNewFolderButton = false }) if (d.ShowDialog(this) == DialogResult.OK) OpenOwn(d.SelectedPath); }

        /// Reads the picked model right away: that shows early if it can be used, and its size picks the donor.
        public void OpenOwn(string path)
        {
            if (path.EndsWith(".zft", StringComparison.OrdinalIgnoreCase)) { OpenFinished(path); return; }
            Busy(true); log.Clear(); Log("Opening " + Path.GetFileName(path.TrimEnd('\\', '/')) + "..."); turn.Checked = false;
            new Thread(() =>
            {
                string err = null; OwnModel m = null; List<DonorCar> fit = null; string t = null;
                try
                {
                    m = OwnModel.Open(path, l => (string)Invoke((Func<string>)(() => Choose(l)))); if (m != null)
                    {
                        Scene s = m.Read(false, Log); if (s.Near.Count == 0) throw new Oops("There is no car body in this model."); t = s.Title != null && !m.CanTurn ? s.Title : m.Title; if (t == t.ToUpperInvariant()) t = System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(t.ToLowerInvariant());
                        Log("  " + Slim.Count(s.Near).ToString("N0") + " triangles, " + s.Near.Select(p => p.M).Distinct().Count() + " materials"); foreach (string x in s.Notes) Log("Note: " + x + "."); fit = donors.OrderBy(d => d.Differs(s)).ToList();
                    }
                }
                catch (Exception e) { err = e is Oops ? e.Message : e.ToString(); }
                BeginInvoke((Action)(() =>
                {
                    if (err != null) { Log(""); Log("THIS MODEL CANNOT BE USED: " + err); } else if (m != null) { cars.SelectedItems.Clear(); own = null; mine3d = m; filling = true; built.Items.Clear(); foreach (DonorCar d in fit) built.Items.Add(d); built.SelectedIndex = 0; filling = false; ownDonor = fit[0].Name; Suggest(t); Log("Best fit: " + fit[0] + ". Check the names, then press MAKE THIS CAR."); }
                    Busy(false);
                }));
            }) { IsBackground = true }.Start();
        }

        string Choose(List<string> l)
        {
            using (var f = new Form { Text = "Which car?", ClientSize = new Size(460, 340), StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, BackColor = Back, ForeColor = Ink, Font = Font })
            {
                var b = new ListBox { Location = new Point(12, 12), Size = new Size(436, 280), BackColor = Panel1, ForeColor = Ink, BorderStyle = BorderStyle.FixedSingle }; foreach (string x in l) b.Items.Add(x); b.SelectedIndex = 0; var ok = new Button { Text = "Use this one", Location = new Point(328, 300), Size = new Size(120, 30), DialogResult = DialogResult.OK, FlatStyle = FlatStyle.Flat, BackColor = Gold, ForeColor = Color.Black }; b.DoubleClick += (s, e) => f.DialogResult = DialogResult.OK; f.Controls.Add(b); f.Controls.Add(ok); f.AcceptButton = ok; return f.ShowDialog(this) == DialogResult.OK ? (string)b.SelectedItem : null;
            }
        }

        /// A finished model (.zft) that another converter made.
        void OpenFinished(string file)
        {
            try
            {
                if (!file.EndsWith("_hi.zft", StringComparison.OrdinalIgnoreCase)) throw new Oops("Pick the one that ends in _hi.zft."); string b = file.Substring(0, file.Length - 7); var f = new Dictionary<string, string>();
                foreach (string s in Maker.Suffixes) { if (!File.Exists(b + s + ".zft")) throw new Oops("Next to it there should also be " + Path.GetFileName(b + s + ".zft") + "."); f[s] = b + s + ".zft"; }
                string donor = Model.Load(file).NameInside(); if (donor == null) throw new Oops("No car name was found inside the model.");
                cars.SelectedItems.Clear(); own = f; mine3d = null; ownDonor = donor; Suggest("My " + Path.GetFileName(b)); Show2();
                if (File.Exists(b + ".ctex")) Log("Note: this model has its pictures in " + Path.GetFileName(b) + ".ctex. Those come through Czft's carloader.dll: keep that file in mods\\carloader.");
            }
            catch (Exception e) { MessageBox.Show(this, e.Message, Text); }
        }

        // ---- the work ----
        static bool GameRuns() { return new[] { "mydevkit", "larp", "vodka", "game_scarlett_master" }.Any(n => Process.GetProcessesByName(n).Length > 0); }
        void Busy(bool b) { busy = b; UseWaitCursor = b; cars.Enabled = search.Enabled = ownButton.Enabled = change.Enabled = name.Enabled = title.Enabled = !b; remove.Enabled = !b && mine.SelectedItems.Count == 1; Show2(); }

        void Go()
        {
            if (GameRuns()) { MessageBox.Show(this, "Close the game first, then press the button again.", Text); return; }
            string donor = Donor, n = name.Text, t = title.Text.Trim().Replace("|", " ").Replace("#", " "); PackCar car = Own ? null : Car; var files = own; OwnModel raw = mine3d; bool round = turn.Checked; if (t.Length == 0) t = n;
            Busy(true); bar.Value = 0; log.Clear(); Log("Making " + t + " (" + n + "), built on " + donor);
            new Thread(() =>
            {
                string err = null; bool wrote = false;
                try
                {
                    var g = new S21Game(Tool, game, Path.Combine(Data, "cache"));
                    byte[] sheet; string cls = Maker.FindClass(g, donor, out sheet, Log);
                    var models = raw != null ? Convert3d(g, raw, round, donor, cls) : car != null ? car.Fetch(Path.Combine(Data, "models"), Log, Progress) : files.ToDictionary(f => f.Key, f => Model.Load(f.Value));
                    Maker.MakeAndProve(g, Mods, donor, n, t, models, sheet, cls, App.Resource("switch.dll"), Tool, game, Path.Combine(Data, "check"), raw != null ? new[] { 32, 16, 8 } : new[] { 128, 32, 16 }, Log); wrote = true;
                    MenuLine(n, t, true);
                    Progress(100); Log(""); Log("DONE. Start the game, open the menu:"); Log("Vehicle Spawner -> Add-on Cars -> " + t); Log("The first start takes about 10 seconds longer.");
                }
                catch (Exception e) { err = e is Oops ? e.Message : e.ToString(); if (wrote) try { Maker.Undo(Mods, n); } catch (IOException x) { err += "\r\n(could not take it out again: " + x.Message + ")"; } }
                BeginInvoke((Action)(() => { if (err != null) { Log(""); Log("IT DID NOT WORK: " + err); Log("Nothing was left in the mods folder. Send me LCKCarMaker-data\\last-log.txt."); } Busy(false); Mine(); Show2(); }));
            }) { IsBackground = true }.Start();
        }

        /// The user's own model on the donor's skeleton: the three files the game wants.
        Dictionary<string, Model> Convert3d(IGame g, OwnModel m, bool round, string donor, string cls)
        {
            Log("reading your model..."); Scene s = m.Read(round, Log); Progress(10); var d = new Dictionary<string, byte[]>(); ulong folder = H.Name64("levels/americas/vehicles/" + cls);
            foreach (string u in Maker.Suffixes) { d[u] = g.Get("levels.rpf", folder, H.Name64(donor + u), donor + u + "'s model"); Progress(15 + 10 * d.Count); } var r = Builder.Make(s, d, Log); Progress(80); return r;
        }

        /// The car's line on the menu's own vehicle list.
        void MenuLine(string n, string t, bool add)
        {
            string f = Path.Combine(play, "lckmodz-vehicles.txt"), key = "0x" + H.Hex(H.Name64(n)); if (!File.Exists(f)) return;
            string text = File.ReadAllText(f); bool has = text.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0;
            if (add && !has) File.AppendAllText(f, (text.Length == 0 || text.EndsWith("\n") ? "" : "\n") + "Add-on Cars | " + t + " (" + n + ") " + key + "\n", new UTF8Encoding(false));
            if (!add && has) File.WriteAllText(f, string.Concat(text.Split('\n').Where(l => l.IndexOf(key, StringComparison.OrdinalIgnoreCase) < 0).Select((l, i) => (i > 0 ? "\n" : "") + l).ToArray()), new UTF8Encoding(false));
        }

        void Mine()
        {
            mine.Items.Clear(); if (play == null) return;
            foreach (string d in Directory.GetDirectories(Mods))
            {
                string m = Path.Combine(d, Maker.Mark); if (!File.Exists(m)) continue;
                var v = File.ReadAllLines(m).Where(l => l.IndexOf('=') > 0).ToDictionary(l => l.Substring(0, l.IndexOf('=')), l => l.Substring(l.IndexOf('=') + 1));
                string t, o; v.TryGetValue("title", out t); v.TryGetValue("donor", out o);
                mine.Items.Add(new ListViewItem(new[] { t ?? Path.GetFileName(d), Path.GetFileName(d), o ?? "" }));
            }
            remove.Enabled = false;
        }

        void TakeOut()
        {
            string n = mine.SelectedItems[0].SubItems[1].Text, t = mine.SelectedItems[0].Text;
            if (GameRuns()) { MessageBox.Show(this, "Close the game first.", Text); return; }
            if (MessageBox.Show(this, "Take out " + t + "?\n\nIMPORTANT: if you own this car in your save (bought it, or it is parked in a garage), do not press Yes yet. Sell it in the game and save first, or that save will stop on a black screen.\n\n(If that ever happens, make the car again with the same short name and the save loads.)", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try { Maker.Undo(Mods, n); MenuLine(n, t, false); Log("Taken out: " + t + " (" + n + ")"); } catch (Exception e) { MessageBox.Show(this, "It could not be taken out: " + e.Message, Text); }
            Mine(); Show2();
        }
    }
}
