// The window, and the same thing for the command line.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Riivolution WBFS Builder")]
[assembly: AssemblyProduct("Riivolution WBFS Builder")]
[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyFileVersion("1.0.1.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.7.2")]

namespace RiivBuilder {

public class MainForm : Form {
    readonly TextBox game = Field(), patch = Field(), dest = Field(), id = new TextBox { Width = 90, MaxLength = 6, CharacterCasing = CharacterCasing.Upper }, name = Field();
    readonly ComboBox xml = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    readonly TableLayoutPanel opts = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Top };
    readonly Panel optBox = new Panel { AutoScroll = true, Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, BackColor = SystemColors.Window };
    readonly Label gameInfo = Hint(), patchInfo = Hint(), witInfo = Hint();
    readonly CheckBox split = new CheckBox { Text = L.T("Dateien über 4 GB teilen (für USB-Laufwerke mit FAT32)", "Split files above 4 GB (for USB drives with FAT32)"), Checked = true, AutoSize = true };
    readonly Button go = Btn(L.T("Neue Datei bauen", "Build the new file")), cancel = Btn(L.T("Abbrechen", "Cancel")), getWit = Btn(L.T("wit laden ...", "Get wit ..."));
    readonly ProgressBar bar = new ProgressBar { Dock = DockStyle.Fill, Height = 14 };
    readonly TextBox log = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, BackColor = SystemColors.Window };
    readonly List<Control> inputs = new List<Control>(); readonly Baker files = new Baker();
    string wit, autoOut = ""; GameInfo info; ModXml mod; List<string> xmls = new List<string>(); volatile Baker busy; bool closing, looking;

    static TextBox Field() { return new TextBox { Dock = DockStyle.Fill }; }
    static Label Hint() { return new Label { AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(3, 2, 3, 4), MaximumSize = new Size(640, 0) }; }
    static Button Btn(string t) { return new Button { Text = t, AutoSize = true, Padding = new Padding(8, 2, 8, 2) }; }
    static Label Lab(string t) { return new Label { Text = t, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 6, 3) }; }

    TableLayoutPanel Box(TableLayoutPanel top, string title, int row, SizeType st, float h) {
        var g = new GroupBox { Text = title, Dock = DockStyle.Fill, AutoSize = st == SizeType.AutoSize, Padding = new Padding(8, 4, 8, 6) };
        var t = new TableLayoutPanel { ColumnCount = 3, Dock = DockStyle.Fill, AutoSize = st == SizeType.AutoSize };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        g.Controls.Add(t); top.RowStyles.Add(new RowStyle(st, h)); top.Controls.Add(g, 0, row); inputs.Add(g); return t;
    }

    public MainForm(string[] start) {
        AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new SizeF(96, 96); Font = SystemFonts.MessageBoxFont; Text = "Riivolution WBFS Builder 1.0.1"; ClientSize = new Size(740, 740); MinimumSize = new Size(620, 660); StartPosition = FormStartPosition.CenterScreen; AllowDrop = true;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        var top = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(10) }; top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); Controls.Add(top);

        var a = Box(top, L.T("1. Dein Spiel (WBFS oder ISO, wird nur gelesen)", "1. Your game (WBFS or ISO, is only read)"), 0, SizeType.AutoSize, 0);
        var bg = Btn(L.T("Auswählen ...", "Choose ...")); a.Controls.Add(game, 0, 0); a.SetColumnSpan(game, 2); a.Controls.Add(bg, 2, 0); a.Controls.Add(gameInfo, 0, 1); a.SetColumnSpan(gameInfo, 3);

        var b = Box(top, L.T("2. Riivolution-Patch (ZIP, Ordner oder XML-Datei)", "2. Riivolution patch (ZIP, folder or XML file)"), 1, SizeType.Percent, 55);
        var bp = Btn(L.T("Datei ...", "File ...")); var bf = Btn(L.T("Ordner ...", "Folder ..."));
        var two = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty }; two.Controls.Add(bp); two.Controls.Add(bf);
        b.Controls.Add(patch, 0, 0); b.SetColumnSpan(patch, 2); b.Controls.Add(two, 2, 0); b.Controls.Add(xml, 0, 1); b.SetColumnSpan(xml, 3); b.Controls.Add(patchInfo, 0, 2); b.SetColumnSpan(patchInfo, 3);
        opts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45)); opts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55)); optBox.Controls.Add(opts); b.Controls.Add(optBox, 0, 3); b.SetColumnSpan(optBox, 3);
        for (int i = 0; i < 3; i++) b.RowStyles.Add(new RowStyle(SizeType.AutoSize)); b.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); xml.Visible = false;

        var c = Box(top, L.T("3. Die neue Datei", "3. The new file"), 2, SizeType.AutoSize, 0);
        var bo = Btn(L.T("Ort ...", "Place ...")); c.Controls.Add(Lab(L.T("Datei", "File")), 0, 0); c.Controls.Add(dest, 1, 0); c.Controls.Add(bo, 2, 0);
        c.Controls.Add(Lab(L.T("Eigene Spiel-ID", "Own game ID")), 0, 1); var idRow = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty, Dock = DockStyle.Fill };
        idRow.Controls.Add(id); idRow.Controls.Add(new Label { AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(3, 6, 3, 3), Text = L.T("leer = wie Original. Andere erste 4 Zeichen = eigener Spielstand.", "empty = as original. Other first 4 characters = own saved game.") }); c.Controls.Add(idRow, 1, 1); c.SetColumnSpan(idRow, 2);
        c.Controls.Add(Lab(L.T("Name im Spiel", "Name inside")), 0, 2); c.Controls.Add(name, 1, 2); c.SetColumnSpan(name, 2); c.Controls.Add(split, 1, 3); c.SetColumnSpan(split, 2);

        var w = Box(top, L.T("Hilfsprogramm \"wit\" (kostenlos, nur einmal nötig)", "Helper program \"wit\" (free, needed only once)"), 3, SizeType.AutoSize, 0);
        w.Controls.Add(witInfo, 0, 0); w.SetColumnSpan(witInfo, 2); w.Controls.Add(getWit, 2, 0);

        var line = new TableLayoutPanel { ColumnCount = 3, Dock = DockStyle.Fill, AutoSize = true }; line.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); line.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); line.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        go.Font = new Font(Font, FontStyle.Bold); bar.Anchor = AnchorStyles.Left | AnchorStyles.Right; bar.Dock = DockStyle.None; line.Controls.Add(go, 0, 0); line.Controls.Add(cancel, 1, 0); line.Controls.Add(bar, 2, 0); cancel.Enabled = false;
        top.RowStyles.Add(new RowStyle(SizeType.AutoSize)); top.Controls.Add(line, 0, 4); top.RowStyles.Add(new RowStyle(SizeType.Percent, 45)); top.Controls.Add(log, 0, 5);

        bg.Click += (s, e) => { using (var d = new OpenFileDialog { Filter = "Wii (*.wbfs;*.iso;*.ciso)|*.wbfs;*.iso;*.ciso" }) if (d.ShowDialog(this) == DialogResult.OK) SetGame(d.FileName); };
        bp.Click += (s, e) => { using (var d = new OpenFileDialog { Filter = "Riivolution (*.xml;*.zip;*.7z;*.rar)|*.xml;*.zip;*.7z;*.rar" }) if (d.ShowDialog(this) == DialogResult.OK) SetPatch(d.FileName); };
        bf.Click += (s, e) => { using (var d = new FolderBrowserDialog { ShowNewFolderButton = false }) if (d.ShowDialog(this) == DialogResult.OK) SetPatch(d.SelectedPath); };
        bo.Click += (s, e) => { using (var d = new SaveFileDialog { Filter = "WBFS (*.wbfs)|*.wbfs|ISO (*.iso)|*.iso", OverwritePrompt = false }) { try { d.InitialDirectory = Path.GetDirectoryName(dest.Text); d.FileName = Path.GetFileName(dest.Text); } catch { } if (d.ShowDialog(this) == DialogResult.OK) dest.Text = d.FileName; } };
        foreach (var x in new[] { game, patch }) { var t = x; t.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Take(t); } }; t.Leave += (s, e) => Take(t); }
        id.TextChanged += (s, e) => Suggest(); xml.SelectedIndexChanged += (s, e) => { if (xml.SelectedIndex >= 0) ShowXml(xmls[xml.SelectedIndex]); };
        DragEnter += (s, e) => { if (busy == null && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
        DragDrop += (s, e) => { foreach (var f in (string[])e.Data.GetData(DataFormats.FileDrop)) Drop(f); };
        go.Click += (s, e) => Start(); cancel.Click += (s, e) => { var k = busy; if (k != null) { cancel.Enabled = false; Line(L.T("Wird abgebrochen ...", "Cancelling ...")); k.Cancel(); } };
        getWit.Click += (s, e) => {
            MessageBox.Show(this, L.T("Gleich öffnet sich die Seite von wit im Browser.\n\nDort unter \"Cygwin/64-bit (Windows)\" die oberste ZIP-Datei laden und im Ordner \"Downloads\" lassen. Entpacken ist nicht nötig. Danach einfach hierher zurückkommen.", "The page of wit opens in your browser now.\n\nUnder \"Cygwin/64-bit (Windows)\" download the first ZIP file and leave it in \"Downloads\". You do not need to unpack it. Then just come back here."), Text);
            try { Process.Start(Baker.WitPage); } catch { Line(Baker.WitPage); }
        };
        Activated += (s, e) => LookWit();
        FormClosing += (s, e) => { var k = busy; if (k != null) { e.Cancel = true; if (MessageBox.Show(this, L.T("Es wird noch gebaut. Wirklich abbrechen?", "Still building. Really cancel?"), Text, MessageBoxButtons.YesNo) == DialogResult.Yes) { closing = true; k.Cancel(); } } };
        FormClosed += (s, e) => files.Dispose();
        Shown += (s, e) => { foreach (var f in start) Drop(f); };
        Say(gameInfo, L.T("Du kannst Spiel und Patch auch einfach mit der Maus in dieses Fenster ziehen.", "You can also drag game and patch into this window with the mouse."), false);
    }

    void Drop(string f) { if (File.Exists(f) && !Baker.IsArchive(f) && !f.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) SetGame(f); else SetPatch(f); }
    string lastGame, lastPatch;
    void Take(TextBox t) { string v = t.Text.Trim().Trim('"'); if (v == "") return; if (t == game) { if (v != lastGame) SetGame(v); } else if (v != lastPatch) SetPatch(v); }
    static void Say(Label l, string s, bool bad) { l.Text = s; l.ForeColor = bad ? Color.Firebrick : SystemColors.GrayText; }
    void Line(string s) { if (InvokeRequired) { BeginInvoke((Action)(() => Line(s))); return; } log.AppendText(s.Replace("\n", "\r\n") + "\r\n"); }

    void LookWit() {
        if (wit != null || looking) return; looking = true; if (witInfo.Text == "") Say(witInfo, L.T("wird gesucht ...", "looking for it ..."), false);
        ThreadPool.QueueUserWorkItem(_ => { var f = Baker.FindWit(); try { BeginInvoke((Action)(() => { looking = false; wit = f; getWit.Visible = f == null; Say(witInfo, f != null ? L.T("Gefunden: ", "Found: ") + f : L.T("Fehlt noch. Rechts klicken, dann öffnet sich die Seite zum Herunterladen.", "Still missing. Click on the right to open the download page."), f == null); })); } catch (InvalidOperationException) { } });
    }

    void SetGame(string f) {
        lastGame = game.Text = f; info = null;
        try { info = Baker.ReadGame(f); Say(gameInfo, info.Title + "  (" + info + ")", false); } catch (Exception e) { Say(gameInfo, e.Message, true); }
        Fit(); Suggest();
    }
    void SetPatch(string f) {
        lastPatch = patch.Text = f; mod = null; xmls.Clear(); xml.Items.Clear(); xml.Visible = false; ClearOpts(); Cursor = Cursors.WaitCursor;
        try {
            var broken = new List<string>(); xmls = files.FindXml(f, broken); foreach (var b in broken) Line(b);
            foreach (var x in xmls) { string w = ""; try { w = ModXml.Load(x).Wants(); } catch { } xml.Items.Add(Path.GetFileName(x) + (w != "" ? "   [" + w + "]" : "")); }
            xml.Visible = xmls.Count > 1; int best = 0;
            if (info != null) { int k = xmls.FindIndex(x => { try { return ModXml.Load(x).WhyNot(info) == ""; } catch { return false; } }); if (k > 0) best = k; }
            xml.SelectedIndex = best;
        } catch (Exception e) { Say(patchInfo, e.Message, true); } finally { Cursor = Cursors.Default; }
    }
    void ClearOpts() { while (opts.Controls.Count > 0) opts.Controls[0].Dispose(); opts.RowStyles.Clear(); opts.RowCount = 0; }
    void ShowXml(string f) {
        ClearOpts(); mod = null;
        try {
            mod = ModXml.Load(f); if (mod == null) throw new UserError(L.T("Das ist keine Riivolution-XML-Datei.", "This is not a Riivolution XML file."));
            // a patch with a single switch that is off by default would do nothing: the user has just chosen it, so switch it on
            if (mod.Options.All(o => o.Selected == 0) && mod.Options.Count == 1 && mod.Options[0].Choices.Count > 0) mod.Options[0].Selected = 1;
            string sec = null; int row = 0; opts.SuspendLayout();
            foreach (var o in mod.Options) {
                if (o.Section != sec) { sec = o.Section; var h = new Label { Text = sec, AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(3, 8, 3, 2), UseMnemonic = false }; opts.Controls.Add(h, 0, row); opts.SetColumnSpan(h, 2); row++; }
                var l = Lab(o.Name); l.UseMnemonic = false; opts.Controls.Add(l, 0, row); var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill }; box.Items.Add(L.T("(aus)", "(off)")); foreach (var c in o.Choices) box.Items.Add(c.Name);
                box.SelectedIndex = o.Selected; var oo = o; var bb = box; box.SelectedIndexChanged += (s, e) => oo.Selected = bb.SelectedIndex; box.MouseWheel += (s, e) => { if (!bb.DroppedDown) ((HandledMouseEventArgs)e).Handled = true; }; opts.Controls.Add(box, 1, row); row++;
            }
            opts.ResumeLayout(); Fit(); Suggest();
        } catch (Exception e) { Say(patchInfo, e.Message, true); }
    }
    void Fit() {
        if (mod == null) return; string w = info != null ? mod.WhyNot(info) : "";
        if (w != "") Say(patchInfo, w, true);
        else if (mod.Options.All(o => o.Selected == 0)) Say(patchInfo, L.T("Bitte unten mindestens eine Option einschalten.", "Please switch on at least one option below."), false);
        else Say(patchInfo, L.T("Optionen des Patches (schon so eingestellt, wie er es vorsieht):", "Options of the patch (already set the way it intends):"), false);
    }
    void Suggest() {
        if (info == null || (dest.Text != "" && dest.Text != autoOut)) return;
        string n = mod != null && mod.Options.Count > 0 ? (mod.Options.Count == 1 ? mod.Options[0].Name : mod.Options[0].Section) : ""; n = Baker.Clean(n); if (n.Length > 60) n = n.Substring(0, 60).Trim(); if (n == "") n = Baker.Clean(info.Title) + " Mod";
        try { dest.Text = autoOut = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(lastGame)), n + " [" + (id.Text.Length == 6 ? id.Text : info.Id) + "].wbfs"); } catch { }
    }

    void Start() {
        Take(game); Take(patch); string miss = null;
        if (info == null) miss = L.T("Bitte zuerst dein Spiel auswählen (Schritt 1).", "Please choose your game first (step 1).");
        else if (mod == null) miss = L.T("Bitte zuerst den Riivolution-Patch auswählen (Schritt 2).", "Please choose the Riivolution patch first (step 2).");
        else if (dest.Text.Trim() == "") miss = L.T("Bitte angeben, wohin die neue Datei soll (Schritt 3).", "Please say where the new file should go (step 3).");
        else if (wit == null) miss = L.T("Das Hilfsprogramm \"wit\" fehlt noch. Bitte auf \"wit laden\" klicken.", "The helper program \"wit\" is still missing. Please click \"Get wit\".");
        else { string there = null; try { there = Baker.OutParts(Path.GetFullPath(dest.Text.Trim().Trim('"'))).FirstOrDefault(File.Exists); } catch { } if (there != null) miss = L.T("Diese Datei gibt es schon, sie wird nicht überschrieben. Bitte in Schritt 3 einen anderen Namen wählen:\n", "This file is already there and will not be overwritten. Please choose another name in step 3:\n") + there; }
        if (miss != null) { MessageBox.Show(this, miss, Text); return; }
        var j = new Job { Game = lastGame, Mod = mod, Out = dest.Text.Trim().Trim('"'), NewId = id.Text.Trim(), NewName = name.Text.Trim(), Split = split.Checked };
        var k = new Baker { Wit = wit, Log = Line }; busy = k; log.Clear(); foreach (var g in inputs) g.Enabled = false; go.Enabled = false; cancel.Enabled = true; bar.Style = ProgressBarStyle.Marquee;
        new Thread(() => {
            string bad = null; List<string> made = null; Plan p = null; bool quit = false;
            try {
                p = k.MakePlan(j); Line(Program.Summary(p)); foreach (var n in p.Notes) Line(Program.Mark(n));
                if (p.HasWarn && !(bool)Invoke((Func<bool>)(() => MessageBox.Show(this, L.T("Nicht alles aus diesem Patch lässt sich einbauen:\n\n", "Not everything in this patch can be built in:\n\n") + Program.Warnings(p) + L.T("\n\nDas Spiel kann dadurch fehlerhaft sein. Trotzdem bauen?", "\n\nThe game may not work properly because of that. Build anyway?"), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes))) quit = true;
                else made = k.Build(j, p);
            } catch (OperationCanceledException) { quit = true; } catch (Exception e) { bad = Program.Say(e); }
            k.Dispose();
            BeginInvoke((Action)(() => {
                busy = null; foreach (var g in inputs) g.Enabled = true; go.Enabled = true; cancel.Enabled = false; bar.Style = ProgressBarStyle.Blocks; if (closing) { Close(); return; }
                if (quit) Line(L.T("Abgebrochen. Es wurde nichts geändert.", "Cancelled. Nothing was changed."));
                else if (bad != null) { Line("\n" + bad); MessageBox.Show(this, bad, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
                else {
                    Line("\n" + Program.Done(made));
                    if (MessageBox.Show(this, Program.Done(made) + L.T("\n\nOrdner öffnen?", "\n\nOpen the folder?"), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes) try { Process.Start("explorer.exe", "/select,\"" + made[0] + "\""); } catch { }
                }
            }));
        }) { IsBackground = true }.Start();
    }
}

static class Program {
    [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);

    public static string Mark(Note n) { return (n.Level == Level.Info ? L.T("Hinweis: ", "Note: ") : L.T("ACHTUNG: ", "WARNING: ")) + n.Text; }
    public static string Summary(Plan p) {
        return L.T("Geplant: ", "Planned: ") + p.Files + L.T(" Dateien", " files") + (p.NewFiles > 0 ? " (" + p.NewFiles + L.T(" davon neu)", " of them new)") : "") + ", " + p.Mem + L.T(" Speicher-Patches.", " memory patches.");
    }
    public static string Warnings(Plan p) { var w = p.Notes.Where(n => n.Level != Level.Info).Select(n => "- " + n.Text).Distinct().ToList(); return string.Join("\n", w.Take(12)) + (w.Count > 12 ? "\n- ... (" + (w.Count - 12) + L.T(" weitere)", " more)") : ""); }
    public static string Done(List<string> m) {
        return L.T("FERTIG. Deine neue Datei:\n", "DONE. Your new file:\n") + string.Join("\n", m) + L.T("\n\nKopiere sie auf dein USB-Laufwerk in den Ordner \"wbfs\". Sie enthält dein Spiel, bitte nicht weitergeben.", "\n\nCopy it to the folder \"wbfs\" on your USB drive. It contains your game, please do not share it.");
    }
    public static string Say(Exception e) { return e is UserError ? e.Message : e.GetType().Name + ": " + e.Message; }

    [STAThread] static int Main(string[] a) {
        for (int i = 0; i + 1 < a.Length; i++) if (a[i] == "-lang") L.German = a[i + 1] == "de";
        if (!a.Any(x => x.StartsWith("-") && x != "-lang")) {
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); var f = new List<string>(); for (int i = 0; i < a.Length; i++) if (a[i] == "-lang") i++; else f.Add(a[i]);
            Application.Run(new MainForm(f.ToArray())); return 0;
        }
        return Command(a);
    }

    const string Usage = @"Riivolution-WBFS-Builder.exe -game <WBFS/ISO> -patch <XML/ZIP/folder>
  -out <file.wbfs|file.iso>   new file (default: next to the game)
  -xml <name>                 which XML file, if the patch has several
  -option ""Name=Choice""       set an option (choice: name, number, or 0 = off); may be repeated
  -list                       only show the options and what would be done, build nothing
  -id <ABCD01>  -name <text>  own game ID / name inside the file
  -force                      build although parts of the patch cannot be built in
  -nosplit  -noverify  -wit <wit.exe>  -log <file>  -lang de|en
Exit code: 0 done, 1 error, 2 warnings (use -force)";

    static int Command(string[] a) {
        AttachConsole(-1); string logFile = null, xml = null, patch = null; var j = new Job(); bool list = false, force = false; var set = new List<string>(); string w = null;
        Action<string> say = s => { Console.WriteLine(s); if (logFile != null) File.AppendAllText(logFile, s + "\r\n", new UTF8Encoding(false)); };
        using (var k = new Baker { Log = s => say(s) }) try {
            for (int i = 0; i < a.Length; i++) {
                Func<string> next = () => { if (i + 1 >= a.Length) throw new UserError(Usage); return a[++i]; };
                switch (a[i]) {
                    case "-game": j.Game = next(); break; case "-patch": patch = next(); break; case "-out": j.Out = next(); break; case "-xml": xml = next(); break; case "-option": set.Add(next()); break; case "-list": list = true; break; case "-force": force = true; break;
                    case "-id": j.NewId = next(); break; case "-name": j.NewName = next(); break; case "-nosplit": j.Split = false; break; case "-noverify": j.Verify = false; break; case "-wit": w = next(); break; case "-log": logFile = next(); break; case "-lang": next(); break;
                    case "-teststub": j.ForceStub = true; break; case "-teststubbss": j.ForceStub = j.StubInBss = true; break;
                    default: throw new UserError(Usage);
                }
            }
            if (j.Game == null || patch == null) throw new UserError(Usage);
            k.Wit = w ?? Baker.FindWit(); if (k.Wit == null) throw new UserError(L.T("\"wit\" fehlt: ", "\"wit\" is missing: ") + Baker.WitPage);
            var info = Baker.ReadGame(j.Game); say(info.Title + "  (" + info + ")"); var broken = new List<string>(); var x = k.FindXml(patch, broken); foreach (var b in broken) say(b);
            if (xml != null) x = x.Where(f => Path.GetFileName(f).Equals(xml, StringComparison.OrdinalIgnoreCase)).ToList();
            var fit = x.Where(f => { var m = ModXml.Load(f); return m != null && m.WhyNot(info) == ""; }).ToList(); if (fit.Count > 0) x = fit;
            if (x.Count != 1) throw new UserError(L.T("Bitte mit -xml eine Datei auswählen: ", "Please choose a file with -xml: ") + string.Join(", ", x.Select(Path.GetFileName)));
            j.Mod = ModXml.Load(x[0]); if (j.Mod == null) throw new UserError(L.T("Das ist keine Riivolution-XML-Datei.", "This is not a Riivolution XML file."));
            foreach (var s in set) {
                int e = s.LastIndexOf('='); if (e < 1) throw new UserError(Usage); string n = s.Substring(0, e), c = s.Substring(e + 1); var o = j.Mod.Options.FirstOrDefault(q => q.Name.Equals(n, StringComparison.OrdinalIgnoreCase) || q.Id != "" && q.Id.Equals(n, StringComparison.OrdinalIgnoreCase)); if (o == null) throw new UserError(L.T("Diese Option gibt es nicht: ", "There is no such option: ") + n);
                int v = o.Choices.FindIndex(q => q.Name.Equals(c, StringComparison.OrdinalIgnoreCase)) + 1; if (v == 0 && (!int.TryParse(c, out v) || v < 0 || v > o.Choices.Count)) throw new UserError(L.T("Diese Auswahl gibt es nicht: ", "There is no such choice: ") + s); o.Selected = v;
            }
            foreach (var o in j.Mod.Options) say("  " + o.Section + " / " + o.Name + ": " + string.Join(" | ", new[] { L.T("aus", "off") }.Concat(o.Choices.Select(c => c.Name)).Select((c, n) => n == o.Selected ? "[" + c + "]" : c)));
            var p = k.MakePlan(j); say(Summary(p)); foreach (var n in p.Notes) say(Mark(n)); if (p.Stub) say("start code at 0x" + p.StubAt.ToString("X8")); if (p.DetourAt != 0) say("detour for 0x80001800 at 0x" + p.DetourAt.ToString("X8"));
            if (list) return p.HasWarn ? 2 : 0; if (p.HasWarn && !force) { say(L.T("Nicht gebaut. Mit -force trotzdem bauen.", "Not built. Use -force to build anyway.")); return 2; }
            if (j.Out == null) j.Out = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(j.Game)), Baker.Clean(j.Mod.Options.Count > 0 ? j.Mod.Options[0].Name : info.Title + " Mod") + " [" + (j.NewId != "" ? j.NewId : info.Id) + "].wbfs");
            say(Done(k.Build(j, p))); return 0;
        } catch (Exception e) { say(Say(e)); return 1; }
    }
}
}
