// The way from the game and the mod to the new file: look at the game, plan every change, build.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;

namespace RiivBuilder {

public class Job {
    public string Game, Out, NewId = "", NewName = ""; public ModXml Mod; public bool Split = true, Verify = true;
    public bool ForceStub, StubInBss;     // for tests
}

// the list of files on the disc (fst.bin), changed along with the plan
class DiscTree {
    public class Item { public string Path; public bool Dir; public long Size; }
    readonly Dictionary<string, Item> all = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, Item> byName = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
    public readonly HashSet<string> Twice = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public DiscTree(byte[] b) {
        Func<int, uint> u = i => (uint)(b[i] << 24 | b[i + 1] << 16 | b[i + 2] << 8 | b[i + 3]);
        try {
            int n = (int)u(8), names = 12 * n; if (n < 1 || names > b.Length) throw new IndexOutOfRangeException();
            var stack = new Stack<KeyValuePair<int, string>>(); stack.Push(new KeyValuePair<int, string>(n, ""));
            for (int i = 1; i < n; i++) {
                while (stack.Count > 1 && i >= stack.Peek().Key) stack.Pop();
                int p = names + (int)(u(12 * i) & 0xFFFFFF), e = p; while (b[e] != 0) e++;
                string name; try { name = new UTF8Encoding(false, true).GetString(b, p, e - p); } catch (DecoderFallbackException) { name = Encoding.GetEncoding(932).GetString(b, p, e - p); }
                var it = new Item { Path = stack.Peek().Value + "/" + name, Dir = b[12 * i] != 0, Size = u(12 * i + 8) }; Add(it);
                if (it.Dir) { stack.Push(new KeyValuePair<int, string>((int)it.Size, it.Path)); it.Size = 0; }
            }
        } catch (IndexOutOfRangeException) { throw new UserError(L.T("Die Dateiliste des Spiels ist beschädigt.", "The list of files of the game is damaged.")); }
    }
    void Add(Item i) {
        all[i.Path] = i; if (i.Dir) return; string n = i.Path.Substring(i.Path.LastIndexOf('/') + 1);
        if (byName.ContainsKey(n)) Twice.Add(n); else byName[n] = i;
    }
    public Item Get(string p) { Item i; return all.TryGetValue(p, out i) ? i : null; }
    public Item Named(string n) { Item i; return byName.TryGetValue(n, out i) ? i : null; }
    // null = something is in the way
    public Item Create(string p) {
        var parts = p.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries); string at = "";
        for (int i = 0; i < parts.Length; i++) {
            bool last = i == parts.Length - 1; var x = Get(at + "/" + parts[i]);
            if (x == null) { x = new Item { Path = at + "/" + parts[i], Dir = !last }; Add(x); } else if (x.Dir == last) return null;
            at = x.Path; if (last) return x;
        }
        return null;
    }
    public long Total { get { return all.Values.Sum(i => i.Size); } }
}

class FileOp { public string Disc, Src; public long Off, SrcOff, Len; public bool Resize; }

public class Plan {
    public List<Note> Notes = new List<Note>(); public GameInfo Game; public int Files, NewFiles, Mem; public long Size; public ModFiles Mod;
    internal List<FileOp> Ops = new List<FileOp>(); internal byte[] NewDol; public bool Stub; public uint StubAt, DetourAt; public string GamePath;
    public bool HasWarn { get { return Notes.Any(n => n.Level != Level.Info); } }
}

public class Baker : IDisposable {
    public string Wit; public Action<string> Log = s => { }; volatile bool stop; Process run; readonly object gate = new object();
    public const string WitPage = "https://wit.wiimm.de/download.html#os-cygwin64";
    readonly List<string> temps = new List<string>();

    // ---------- helper program ----------
    public static string AppDir { get { return AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'); } }

    static string Downloads() {
        try { dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); return sh.NameSpace("shell:Downloads").Self.Path; }
        catch { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"); }
    }
    static string In(string dir) {
        try { return Directory.Exists(dir) ? Directory.GetFiles(dir, "wit.exe", SearchOption.AllDirectories).FirstOrDefault() : null; } catch { return null; }
    }
    public static string UnpackWit(string zip) {
        foreach (var b in new[] { Path.Combine(AppDir, "wit"), Path.Combine(Path.GetTempPath(), "Riivolution-WBFS-Builder", "wit") }) {
            string to = Path.Combine(b, Guid.NewGuid().ToString("N").Substring(0, 6));
            try { Directory.CreateDirectory(to); } catch { continue; }
            try { ZipFile.ExtractToDirectory(zip, to); var f = In(to); if (f != null) return f; } catch { }
            try { Directory.Delete(to, true); } catch { }
        }
        return null;
    }
    public static string FindWit() {
        foreach (var p in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')) { try { var f = Path.Combine(p.Trim('"', ' '), "wit.exe"); if (p.Trim() != "" && File.Exists(f)) return f; } catch { } }
        string w = In(Path.Combine(AppDir, "wit")) ?? In(Path.Combine(Path.GetTempPath(), "Riivolution-WBFS-Builder", "wit")); if (w != null) return w;
        foreach (var d in new[] { AppDir, Downloads() }) {
            string[] z; try { z = Directory.GetFiles(d, "wit-*cygwin*.zip").OrderByDescending(File.GetLastWriteTime).ToArray(); } catch { continue; }
            foreach (var f in z) { w = UnpackWit(f); if (w != null) return w; }
        }
        return null;
    }
    // wit is a Cygwin program: F:\a\b is /cygdrive/f/a/b there
    static string Cyg(string p) {
        p = Path.GetFullPath(p); if (p.Length > 2 && p[1] == ':') return "/cygdrive/" + char.ToLowerInvariant(p[0]) + p.Substring(2).Replace('\\', '/');
        return p.Replace('\\', '/');
    }
    static string Quote(string a) { return "\"" + Regex.Replace(Regex.Replace(a, @"(\\*)""", "$1$1\\\""), @"(\\+)$", "$1$1") + "\""; }

    string RunWit(string cwd, params string[] args) {
        if (stop) throw new OperationCanceledException();
        var i = new ProcessStartInfo(Wit, string.Join(" ", args.Select(Quote))) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = cwd, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
        i.EnvironmentVariables["LC_ALL"] = "C.UTF-8"; i.EnvironmentVariables["CYGWIN"] = "noglob";   // without noglob, names with a space and an umlaut are not found
        var o = new StringBuilder(); var e = new StringBuilder();
        using (var p = new Process { StartInfo = i }) {
            p.OutputDataReceived += (s, x) => { if (x.Data != null) o.AppendLine(x.Data); }; p.ErrorDataReceived += (s, x) => { if (x.Data != null) e.AppendLine(x.Data); };
            p.Start(); lock (gate) run = p; p.BeginOutputReadLine(); p.BeginErrorReadLine(); if (stop) Cancel(); p.WaitForExit(); lock (gate) run = null;
            if (stop) throw new OperationCanceledException();
            if (p.ExitCode != 0) throw new UserError("wit " + args[0] + ", " + L.T("Fehler ", "error ") + p.ExitCode + "\n" + (e.ToString().Trim() + "\n" + o.ToString().Trim()).Trim());
        }
        return o.ToString();
    }
    public void Cancel() { stop = true; lock (gate) { try { if (run != null) run.Kill(); } catch { } } }
    void Check() { if (stop) throw new OperationCanceledException(); }

    string Temp(string parent) {
        string t = Path.Combine(parent, "riiv_tmp_" + Guid.NewGuid().ToString("N").Substring(0, 8)); Directory.CreateDirectory(t); temps.Add(t); return t;
    }
    void Drop(string t) {
        for (int i = 0; i < 5 && Directory.Exists(t); i++) { try { Directory.Delete(t, true); } catch { Thread.Sleep(300); } }
        if (!Directory.Exists(t)) temps.Remove(t); else Log(L.T("Dieser Zwischenordner ließ sich nicht löschen, bitte selbst löschen: ", "This temporary folder could not be deleted, please delete it yourself: ") + t);
    }
    public void Dispose() { foreach (var t in temps.ToArray()) Drop(t); }

    // ---------- the mod: XML file, folder or archive ----------
    public static bool IsArchive(string f) { return Regex.IsMatch(f, @"\.(zip|7z|rar)$", RegexOptions.IgnoreCase); }
    public List<string> FindXml(string path, List<string> broken) {
        if (File.Exists(path) && IsArchive(path)) {
            string t = Temp(Path.GetTempPath());
            try {
                if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) ZipFile.ExtractToDirectory(path, t);
                else {
                    var i = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "tar.exe"), "-xf " + Quote(path) + " -C " + Quote(t)) { UseShellExecute = false, CreateNoWindow = true };
                    using (var p = Process.Start(i)) { p.WaitForExit(); if (p.ExitCode != 0) throw new IOException(); }
                }
            } catch (Exception) { Drop(t); throw new UserError(L.T("Dieses Archiv ließ sich nicht entpacken. Bitte selbst entpacken und dann den Ordner oder die XML-Datei wählen.", "This archive could not be unpacked. Please unpack it yourself and choose the folder or the XML file.")); }
            path = t;
        }
        if (File.Exists(path)) return new List<string> { path };
        if (!Directory.Exists(path)) throw new UserError(L.T("Diesen Patch gibt es nicht: ", "There is no such patch: ") + path);
        var r = new List<string>();
        foreach (var f in Directory.EnumerateFiles(path, "*.xml", SearchOption.AllDirectories)) { try { if (ModXml.Load(f) != null) r.Add(f); } catch (UserError e) { broken.Add(e.Message); } }
        if (r.Count == 0) throw new UserError(broken.Count > 0 ? broken[0] : L.T("Darin ist keine Riivolution-XML-Datei.", "There is no Riivolution XML file in it."));
        return r;
    }

    // ---------- the game ----------
    public static GameInfo ReadGame(string f) {
        if (!File.Exists(f)) throw new UserError(L.T("Diese Datei gibt es nicht: ", "There is no such file: ") + f);
        var b = new byte[0x60];
        using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
            Fill(s, b); string m = Encoding.ASCII.GetString(b, 0, 4);
            if (m == "WBFS") { s.Position = 1L << b[8]; Fill(s, b); }
            else if (m == "CISO") { s.Position = 0x8000; Fill(s, b); }
            else if (m.StartsWith("RVZ") || m.StartsWith("WIA")) throw new UserError(L.T("RVZ- und WIA-Dateien bitte zuerst in Dolphin in eine ISO-Datei umwandeln (Rechtsklick auf das Spiel, \"Datei konvertieren\").", "Please convert RVZ and WIA files to ISO in Dolphin first (right click the game, \"Convert File\")."));
        }
        string id = Encoding.ASCII.GetString(b, 0, 6);
        if (b[0x1C] == 0xC2 && b[0x1D] == 0x33 && b[0x1E] == 0x9F && b[0x1F] == 0x3D) throw new UserError(L.T("Das ist ein GameCube-Spiel. Riivolution-Patches gibt es nur für Wii-Spiele.", "This is a GameCube game. Riivolution patches exist only for Wii games."));
        if (b[0x18] != 0x5D || b[0x19] != 0x1C || b[0x1A] != 0x9E || b[0x1B] != 0xA3 || !Regex.IsMatch(id, "^[A-Z0-9]{6}$")) throw new UserError(L.T("Das ist keine WBFS- oder ISO-Datei eines Wii-Spiels.", "This is not a WBFS or ISO file of a Wii game."));
        return new GameInfo { Id = id, Disc = b[6], Version = b[7], Title = Encoding.ASCII.GetString(b, 0x20, 0x40).Split('\0')[0].Trim() };
    }
    static void Fill(Stream s, byte[] b) { int n = 0, k; while (n < b.Length && (k = s.Read(b, n, b.Length - n)) > 0) n += k; }

    static string At(XmlElement e, string n) { return e.HasAttribute(n) ? e.GetAttribute(n) : ""; }

    // ---------- plan: everything is decided here, on the small part of the game that holds program and file list ----------
    public Plan MakePlan(Job j) {
        var p = new Plan { Game = ReadGame(j.Game), GamePath = Path.GetFullPath(j.Game) }; var g = p.Game;
        string no = j.Mod.WhyNot(g); if (no != "") throw new UserError(no);
        var act = j.Mod.Selected(g, p.Notes);
        if (act.Count == 0) throw new UserError(L.T("Es ist keine Option des Patches eingeschaltet. Bitte mindestens eine auswählen.", "No option of the patch is switched on. Please choose at least one."));
        var mod = p.Mod = ModFiles.Guess(j.Mod, g, act);
        Log(L.T("Lese Programm und Dateiliste des Spiels ...", "Reading program and file list of the game ..."));
        string t = Temp(Path.GetTempPath()); byte[] dol, fst;
        try {
            RunWit(t, "extract", Cyg(p.GamePath), "s", "--psel", "DATA", "--pmode", "none", "--files", "+/sys/*;-*", "-q");
            string dir = Path.GetDirectoryName(Directory.GetFiles(t, "main.dol", SearchOption.AllDirectories).First()); dol = File.ReadAllBytes(Path.Combine(dir, "main.dol")); fst = File.ReadAllBytes(Path.Combine(dir, "fst.bin"));
        } finally { Drop(t); }
        var disc = new DiscTree(fst); var dolOps = new List<FileOp>(); int noPlace = 0; var noPlaceNames = new List<string>(); int before = p.Notes.Count;
        foreach (var a in act) {
            Check();
            // Dolphin's order: the single files of a patch first, then its folders
            var kids = a.Node.ChildNodes.OfType<XmlElement>().ToList();
            foreach (var e in kids.Where(x => x.LocalName == "file")) {
                string ext = ModXml.Fill(At(e, "external"), a.Vars, g), to = ModXml.Fill(At(e, "disc"), a.Vars, g), src = mod.Find(a.Root, ext);
                if (src == null || !File.Exists(src)) { p.Notes.Add(new Note(Level.Warn, L.T("Im Mod fehlt eine Datei: ", "A file of the mod is missing: ") + ext)); continue; }
                var op = new FileOp { Src = src, Off = ModXml.Num(At(e, "offset"), 0) & ~3L, SrcOff = Math.Min(ModXml.Num(At(e, "fileoffset"), 0), new FileInfo(src).Length), Len = ModXml.Num(At(e, "length"), 0), Resize = ModXml.Bool(At(e, "resize"), true) };
                if (!Place(p, disc, dolOps, op, to, ModXml.Bool(At(e, "create"), false))) p.Notes.Add(new Note(Level.Warn, L.T("Diese Datei gibt es im Spiel nicht, der Ersatz dafür entfällt: ", "This file is not in the game, its replacement is left out: ") + to));
            }
            foreach (var e in kids.Where(x => x.LocalName == "folder")) {
                string ext = ModXml.Fill(At(e, "external"), a.Vars, g), to = ModXml.Fill(At(e, "disc"), a.Vars, g), src = mod.Find(a.Root, ext);
                if (src == null || !Directory.Exists(src)) { p.Notes.Add(new Note(Level.Warn, L.T("Im Mod fehlt ein Ordner: ", "A folder of the mod is missing: ") + (ext == "" ? "/" : ext))); continue; }
                bool create = ModXml.Bool(At(e, "create"), false), rec = ModXml.Bool(At(e, "recursive"), true), resize = ModXml.Bool(At(e, "resize"), true); long len = ModXml.Num(At(e, "length"), 0);
                if (to != "" && !to.StartsWith("/")) to = "/" + to;
                Walk(p, disc, dolOps, src, to, create, rec, resize, len, s => { noPlace++; if (noPlaceNames.Count < 5) noPlaceNames.Add(s); });
            }
            foreach (var e in kids) switch (e.LocalName) {
                case "file": case "folder": case "memory": case "param": break;
                case "savegame": p.Notes.Add(new Note(Level.Info, L.T("Der Patch leitet Spielstände auf die SD-Karte um. Das kann nur Riivolution selbst. Die neue Datei benutzt den normalen Spielstand auf der Konsole, denselben wie das Original. Wer das nicht will, gibt ihr unten eine eigene Spiel-ID.", "The patch redirects saved games to the SD card. Only Riivolution itself can do that. The new file uses the normal saved game on the console, the same as the original. If you do not want that, give it its own game ID below."))); break;
                default: p.Notes.Add(new Note(Level.Warn, L.T("Diese Art von Änderung lässt sich nicht fest einbauen und entfällt: ", "This kind of change cannot be built in and is left out: ") + "<" + e.LocalName + ">")); break;
            }
        }
        if (noPlace > 0) p.Notes.Add(new Note(p.Files == 0 && dolOps.Count == 0 ? Level.Warn : Level.Info, L.T(noPlace + " Dateien aus Ordnern des Mods haben kein Gegenstück im Spiel und entfallen (wie bei Riivolution), z. B. ", noPlace + " files in folders of the mod have no counterpart in the game and are left out (as with Riivolution), e.g. ") + string.Join(", ", noPlaceNames)));
        foreach (var o in dolOps) using (var m = new MemoryStream()) { m.Write(dol, 0, dol.Length); Apply(o, m); dol = m.ToArray(); }

        var pr = new Dol(dol, p.Notes);
        foreach (var a in act) foreach (var e in a.Node.ChildNodes.OfType<XmlElement>().Where(x => x.LocalName == "memory")) {
            Check(); byte[] v, o = ModXml.Hex(At(e, "original")); string f = ModXml.Fill(At(e, "valuefile"), a.Vars, g);
            if (f != "") { string s = mod.Find(a.Root, f); if (s == null || !File.Exists(s)) { p.Notes.Add(new Note(Level.Warn, L.T("Im Mod fehlt eine Datei: ", "A file of the mod is missing: ") + f)); continue; } v = File.ReadAllBytes(s); }
            else v = ModXml.Hex(At(e, "value"));
            if (v == null || o == null) { p.Notes.Add(new Note(Level.Warn, L.T("Ein Speicher-Patch ist unlesbar und entfällt: ", "A memory patch cannot be read and is left out: ") + At(e, "offset"))); continue; }
            uint at = unchecked((uint)ModXml.Num(At(e, "offset"), 0));
            if (ModXml.Bool(At(e, "ocarina"), false)) pr.Ocarina(at, v); else if (ModXml.Bool(At(e, "search"), false)) pr.Search(o, v, (uint)Math.Max(1, ModXml.Num(At(e, "align"), 1))); else pr.Memory(at, v, o);
        }
        p.Mem = pr.Done;
        if (p.Mem > 0 || dolOps.Count > 0) { p.NewDol = pr.Build(j.ForceStub, j.StubInBss); p.Stub = pr.UsesStub; p.StubAt = pr.StubAt; p.DetourAt = pr.DetourAt; }
        if (p.Files == 0 && p.NewDol == null) throw new UserError(L.T("Mit dieser Auswahl ändert der Patch nichts am Spiel.", "With this choice the patch does not change anything in the game.") + "\n" + string.Join("\n", p.Notes.Select(n => "- " + n.Text)));
        p.Size = disc.Total + dol.Length;
        if (p.Size > 4600000000L && new FileInfo(p.GamePath).Length < 4800000000L) p.Notes.Add(new Note(Level.Info, L.T("Das Spiel wird größer als eine normale Wii-Disc. Vom USB-Laufwerk ist das meist kein Problem.", "The game gets larger than a normal Wii disc. From a USB drive this is usually no problem.")));
        if (p.Stub) p.Notes.Add(new Note(Level.Info, L.T("Einige Speicher-Patches passen nicht direkt ins Programm. Ein kleiner Startcode setzt sie beim Start des Spiels ein.", "Some memory patches do not fit into the program directly. A small start code puts them in place when the game starts.")));
        return p;
    }

    void Walk(Plan p, DiscTree disc, List<FileOp> dolOps, string src, string to, bool create, bool rec, bool resize, long len, Action<string> none) {
        Check();
        foreach (var f in Directory.GetFiles(src).OrderBy(x => x, StringComparer.OrdinalIgnoreCase)) {
            string n = Path.GetFileName(f); if (n == "Thumbs.db" || n == "desktop.ini" || n == ".DS_Store" || n.StartsWith("._")) continue;
            string at = to == "" ? n : to.TrimEnd('/') + "/" + n;
            if (!Place(p, disc, dolOps, new FileOp { Src = f, Len = len, Resize = resize }, at, create)) none(at);
        }
        if (rec) foreach (var d in Directory.GetDirectories(src).OrderBy(x => x, StringComparer.OrdinalIgnoreCase)) {
            string n = Path.GetFileName(d); if (to == "") { int c = Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Count(); for (int i = 0; i < c; i++) none(n + "/..."); continue; }
            Walk(p, disc, dolOps, d, to.TrimEnd('/') + "/" + n, create, rec, resize, len, none);
        }
    }

    bool Place(Plan p, DiscTree disc, List<FileOp> dolOps, FileOp op, string to, bool create) {
        DiscTree.Item it; bool fresh = false;
        if (op.Off < 0 || op.SrcOff < 0 || op.Len < 0 || op.Off + op.Len > 9000000000L) return false;
        if (to.StartsWith("/")) {
            var parts = to.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries); if (parts.Length == 0) return false; to = "/" + string.Join("/", parts); it = disc.Get(to);
            if (it == null && create) {
                // names that Windows cannot hold, and ways out of the folder, are refused
                if (parts.Any(x => x.Trim('.', ' ') == "" || x.EndsWith(".") || x.EndsWith(" ") || x.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)) { p.Notes.Add(new Note(Level.Warn, L.T("Unzulässiger Dateiname im Patch: ", "File name in the patch is not allowed: ") + to)); return true; }
                // wit leaves such files out when it writes the game
                if (parts.Any(x => x.StartsWith("."))) { p.Notes.Add(new Note(Level.Info, L.T("Eine Datei, deren Name mit einem Punkt beginnt, entfällt: ", "A file whose name begins with a dot is left out: ") + to)); return true; }
                it = disc.Create(to); fresh = it != null;
            }
        } else if (to.Equals("main.dol", StringComparison.OrdinalIgnoreCase)) { dolOps.Add(op); return true; }
        else {
            it = disc.Named(to);
            if (it != null && disc.Twice.Contains(to)) p.Notes.Add(new Note(Level.Info, L.T("Der Name kommt im Spiel mehrmals vor, ersetzt wird die erste Datei: ", "This name exists several times in the game, the first file is replaced: ") + it.Path));
        }
        if (it == null || it.Dir) return false;
        op.Disc = it.Path; long end = op.Off + (op.Len > 0 ? op.Len : new FileInfo(op.Src).Length - op.SrcOff); it.Size = op.Resize ? end : Math.Max(it.Size, end);
        if (it.Size > uint.MaxValue) throw new UserError(L.T("Eine Datei wird größer als 4 GB, das kann die Wii nicht: ", "A file gets larger than 4 GB, the Wii cannot handle that: ") + it.Path);
        p.Ops.Add(op); p.Files++; if (fresh) p.NewFiles++; return true;
    }

    static void Apply(FileOp o, Stream t) {
        using (var s = new FileStream(o.Src, FileMode.Open, FileAccess.Read, FileShare.Read)) {
            long have = s.Length - o.SrcOff, size = o.Len > 0 ? o.Len : have, end = o.Off + size, old = t.Length;
            if (old < o.Off) t.SetLength(o.Off);                 // the gap is filled with zeros
            t.Position = o.Off; s.Position = o.SrcOff; long left = Math.Min(size, have); var b = new byte[1 << 20];
            while (left > 0) { int n = s.Read(b, 0, (int)Math.Min(b.Length, left)); if (n <= 0) throw new EndOfStreamException(); t.Write(b, 0, n); left -= n; }
            Array.Clear(b, 0, b.Length); long zero = size - Math.Min(size, have); while (zero > 0) { int n = (int)Math.Min(b.Length, zero); t.Write(b, 0, n); zero -= n; }
            t.SetLength(o.Resize ? end : Math.Max(old, end));
        }
    }

    // ---------- build ----------
    public static string Clean(string s) { return Regex.Replace(new string(s.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? ' ' : c).ToArray()), @"\s+", " ").Trim(' ', '.'); }
    public static IEnumerable<string> OutParts(string o) { yield return o; if (o.EndsWith(".wbfs", StringComparison.OrdinalIgnoreCase)) for (int i = 1; i < 10; i++) yield return Path.ChangeExtension(o, ".wbf" + i); }

    public List<string> Build(Job j, Plan p) {
        string to = Path.GetFullPath(j.Out), dir = Path.GetDirectoryName(to); bool iso = to.EndsWith(".iso", StringComparison.OrdinalIgnoreCase);
        if (!iso && !to.EndsWith(".wbfs", StringComparison.OrdinalIgnoreCase)) throw new UserError(L.T("Die neue Datei muss auf .wbfs oder .iso enden.", "The new file has to end with .wbfs or .iso."));
        if (to.Equals(p.GamePath, StringComparison.OrdinalIgnoreCase)) throw new UserError(L.T("Die neue Datei darf nicht das Original ersetzen. Bitte einen anderen Namen wählen.", "The new file must not replace the original. Please choose another name."));
        var there = OutParts(to).FirstOrDefault(File.Exists); if (there != null) throw new UserError(L.T("Diese Datei gibt es schon, sie wird nicht überschrieben: ", "This file is already there and will not be overwritten: ") + there);
        if (j.NewId != "" && !Regex.IsMatch(j.NewId, "^[A-Z0-9]{6}$")) throw new UserError(L.T("Eine Spiel-ID besteht aus genau 6 Großbuchstaben oder Ziffern.", "A game ID consists of exactly 6 capital letters or digits."));
        if (j.NewName.Length > 60 || j.NewName.Any(c => c < 32 || c > 126)) throw new UserError(L.T("Der Name im Spiel darf höchstens 60 Zeichen haben, ohne Umlaute.", "The name inside the game may have at most 60 characters, plain letters only."));
        Directory.CreateDirectory(dir);
        long need = 2 * Math.Max(p.Size, 0) + 300000000, free = -1; try { free = new DriveInfo(Path.GetPathRoot(to)).AvailableFreeSpace; } catch { }
        if (free >= 0 && free < need) throw new UserError(L.T("Auf dem Ziel-Laufwerk ist zu wenig Platz. Nötig sind etwa ", "There is not enough space on the target drive. Needed: about ") + (need / 1e9).ToString("0.0") + " GB, " + L.T("frei sind ", "free: ") + (free / 1e9).ToString("0.0") + " GB.");
        string t = Temp(dir);
        try {
            Log(L.T("1/4  Spiel entpacken ... (dauert ein paar Minuten)", "1/4  Unpacking the game ... (takes a few minutes)"));
            RunWit(t, "extract", Cyg(p.GamePath), "g", "--psel", "-UPDATE", "--pmode", "name", "-q");
            string data = Path.Combine(t, "g", "DATA"); if (!File.Exists(data + "\\sys\\main.dol")) throw new UserError(L.T("Das Spiel ließ sich nicht vollständig entpacken.", "The game could not be unpacked completely."));
            Log(L.T("2/4  Patch einsetzen ...", "2/4  Putting in the patch ..."));
            foreach (var o in p.Ops) {
                Check(); string f = data + "\\files" + o.Disc.Replace('/', '\\'); Directory.CreateDirectory(Path.GetDirectoryName(f));
                using (var s = new FileStream(f, FileMode.OpenOrCreate, FileAccess.ReadWrite)) Apply(o, s);
            }
            if (p.NewDol != null) File.WriteAllBytes(data + "\\sys\\main.dol", p.NewDol);
            Log(L.T("3/4  Neue Datei schreiben ...", "3/4  Writing the new file ..."));
            string o2 = iso ? "o.iso" : "o.wbfs"; var a = new List<string> { "copy", "g", o2, iso ? "--iso" : "--wbfs", "-q" };
            if (!iso && j.Split) a.Add("--split"); if (j.NewId != "") { a.Add("--id"); a.Add(j.NewId); a.Add("--modify"); a.Add("ALL"); } if (j.NewName != "") { a.Add("--name"); a.Add(j.NewName); if (j.NewId == "") { a.Add("--modify"); a.Add("ALL"); } }
            RunWit(t, a.ToArray()); Drop(Path.Combine(t, "g"));
            if (j.Verify) { Log(L.T("4/4  Neue Datei prüfen ...", "4/4  Checking the new file ...")); RunWit(t, "verify", o2, "-q"); }
            Check(); var made = new List<string>(); var from = OutParts(Path.Combine(t, o2)).ToList(); var goal = OutParts(to).ToList();
            for (int i = 0; i < from.Count; i++) if (File.Exists(from[i])) { File.Move(from[i], goal[i]); made.Add(goal[i]); }
            if (made.Count == 0) throw new UserError(L.T("Es ist keine Datei entstanden.", "No file was made."));
            return made;
        } finally { Drop(t); }
    }
}
}
