// Reads Riivolution XML files: options, choices, placeholders, and the patches behind them.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace RiivBuilder {

public static class L {
    public static bool German = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de";
    public static string T(string de, string en) { return German ? de : en; }
}

public class UserError : Exception { public UserError(string s) : base(s) { } }

public enum Level { Info, Warn, Error }
public class Note {
    public Level Level; public string Text;
    public Note(Level l, string t) { Level = l; Text = t; }
}

public class Vars : Dictionary<string, string> {
    public Vars() { }
    public Vars(Vars o) : base(o) { }
}

public class PatchRef { public string Id; public Vars Vars; }
public class Choice { public string Name; public List<PatchRef> Patches = new List<PatchRef>(); }
public class Option {
    public string Section, Name, Id; public int Default;
    public List<Choice> Choices = new List<Choice>();
    public int Selected;                 // 0 = off, 1.. = choice
}

public class GameInfo {
    public string Id, Title; public int Disc, Version;
    public override string ToString() { return Id + ", Version " + Version + (Disc > 0 ? ", Disc " + (Disc + 1) : ""); }
}

// one selected patch: its XML node plus the values of the placeholders
public class Active { public XmlElement Node; public Vars Vars; public string Root; }

public class ModXml {
    public string File, Dir, Root = "";
    public List<Option> Options = new List<Option>();
    XmlElement top;

    static string At(XmlElement e, string n) { return e.HasAttribute(n) ? e.GetAttribute(n) : ""; }
    static IEnumerable<XmlElement> Kids(XmlNode e, string n) { return e.ChildNodes.OfType<XmlElement>().Where(x => x.LocalName == n); }

    public static long Num(string s, long def) {
        s = (s ?? "").Trim(); if (s == "") return def;
        long v; bool neg = s.StartsWith("-"); if (neg) s = s.Substring(1);
        bool ok = s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? long.TryParse(s.Substring(2), System.Globalization.NumberStyles.AllowHexSpecifier, null, out v)
            : long.TryParse(s, System.Globalization.NumberStyles.None, null, out v);
        if (!ok) throw new UserError(L.T("Der Patch enthält eine unlesbare Zahl: ", "The patch contains a number that cannot be read: ") + s);
        return neg ? -v : v;
    }
    public static bool Bool(string s, bool def) {
        s = (s ?? "").Trim(); if (s == "") return def;
        return "1tTyY".IndexOf(s[0]) >= 0;
    }
    public static byte[] Hex(string s) {     // null = not valid
        s = Regex.Replace(s ?? "", @"\s", "");
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s.Substring(2);
        if (s.Length % 2 != 0 || !Regex.IsMatch(s, "^[0-9a-fA-F]*$")) return null;
        var b = new byte[s.Length / 2];
        for (int i = 0; i < b.Length; i++) b[i] = Convert.ToByte(s.Substring(2 * i, 2), 16);
        return b;
    }

    static string ReadText(string f) {
        byte[] b = System.IO.File.ReadAllBytes(f);
        if (b.Length > 50000000) throw new UserError(L.T("Diese XML-Datei ist viel zu groß.", "This XML file is far too large."));
        if (b.Length > 2 && (b[0] == 0xFF && b[1] == 0xFE || b[0] == 0xFE && b[1] == 0xFF)) return (b[0] == 0xFF ? Encoding.Unicode : Encoding.BigEndianUnicode).GetString(b, 2, b.Length - 2);
        try { return new UTF8Encoding(false, true).GetString(b).TrimStart('\uFEFF'); } catch (DecoderFallbackException) { return Encoding.GetEncoding(1252).GetString(b); }
    }

    // null = not a Riivolution file
    public static ModXml Load(string file) {
        string t = ReadText(file);
        if (t.IndexOf("<wiidisc", StringComparison.Ordinal) < 0) return null;
        // hand-written files often have "--" in comments or a bare "&"; Riivolution accepts both
        t = Regex.Replace(t, "<!--.*?-->", "", RegexOptions.Singleline).Trim();
        t = Regex.Replace(t, @"&(?!(#\d+|#x[0-9a-fA-F]+|amp|lt|gt|quot|apos);)", "&amp;");
        var d = new XmlDocument(); d.XmlResolver = null;
        try {
            var s = new XmlReaderSettings(); s.DtdProcessing = DtdProcessing.Ignore; s.XmlResolver = null;
            using (var r = XmlReader.Create(new StringReader(t), s)) d.Load(r);
        } catch (XmlException e) {
            throw new UserError(L.T("Die XML-Datei des Patches ist fehlerhaft: ", "The XML file of the patch is broken: ") + Path.GetFileName(file) + "\n" + e.Message);
        }
        var m = new ModXml(); m.top = d.DocumentElement; m.File = Path.GetFullPath(file); m.Dir = Path.GetDirectoryName(m.File);
        if (m.top.LocalName != "wiidisc") return null;
        if (At(m.top, "version").Trim() != "1") throw new UserError(L.T("Unbekannte Version des Riivolution-Formats (erwartet: 1).", "Unknown version of the Riivolution format (expected: 1)."));
        m.Root = At(m.top, "root"); m.ReadOptions(); return m;
    }

    static Vars Params(XmlElement e, Vars up) {
        var v = new Vars(up); foreach (var p in Kids(e, "param")) v[At(p, "name")] = At(p, "value"); return v;
    }

    Option ReadOption(XmlElement o, string section, string name, Vars over) {
        var r = new Option { Section = section, Id = At(o, "id"), Name = name ?? At(o, "name"), Default = (int)Num(At(o, "default"), 0) };
        var v = Params(o, new Vars()); if (over != null) foreach (var p in over) v[p.Key] = p.Value;
        foreach (var c in Kids(o, "choice")) {
            var cv = Params(c, v); var ch = new Choice { Name = At(c, "name") };
            foreach (var p in Kids(c, "patch")) ch.Patches.Add(new PatchRef { Id = At(p, "id"), Vars = Params(p, cv) });
            r.Choices.Add(ch);
        }
        r.Selected = r.Default >= 1 && r.Default <= r.Choices.Count ? r.Default : 0;
        return r;
    }

    void ReadOptions() {
        foreach (var opts in Kids(top, "options")) {
            var macros = Kids(opts, "macro").Concat(Kids(opts, "macros")).ToList();
            foreach (var s in Kids(opts, "section")) {
                foreach (var o in Kids(s, "option")) {
                    Options.Add(ReadOption(o, At(s, "name"), null, null));
                    foreach (var m in macros.Concat(Kids(s, "macro")).Where(x => At(x, "id") != "" && At(x, "id") == At(o, "id"))) {
                        var c = ReadOption(o, At(s, "name"), At(m, "name"), Params(m, new Vars())); c.Id = c.Id + "/" + c.Name; Options.Add(c);
                    }
                }
            }
        }
    }

    // '' = fits, otherwise the reason
    public string WhyNot(GameInfo g) {
        foreach (var id in Kids(top, "id")) {
            string game = At(id, "game"), dev = At(id, "developer"), disc = At(id, "disc"), ver = At(id, "version");
            var reg = Kids(id, "region").Select(x => At(x, "type")).ToList(); var no = new List<string>();
            if (!g.Id.StartsWith(game, StringComparison.Ordinal)) no.Add(L.T("Spiel ", "game ") + game);
            if (dev != "" && g.Id.Substring(4) != dev) no.Add(L.T("Hersteller ", "maker ") + dev);
            if (disc != "" && Num(disc, 0) != g.Disc) no.Add("Disc " + (Num(disc, 0) + 1));
            if (ver != "" && Num(ver, 0) != g.Version) no.Add("Version " + ver);
            if (reg.Count > 0 && !reg.Contains(g.Id.Substring(3, 1))) no.Add(L.T("Region ", "region ") + string.Join("/", reg));
            if (no.Count > 0) return L.T("Der Patch ist für eine andere Fassung: er verlangt ", "The patch is for another version: it needs ") + string.Join(", ", no) + L.T(". Dein Spiel ist ", ". Your game is ") + g + ".";
        }
        return "";
    }

    // for showing which game the patch is made for
    public string Wants() {
        var id = Kids(top, "id").FirstOrDefault(); if (id == null) return "";
        var reg = string.Join("/", Kids(id, "region").Select(x => At(x, "type")));
        return (At(id, "game") + (reg != "" ? "(" + reg + ")" : "") + At(id, "developer")).Trim();
    }

    public static string Fill(string s, Vars v, GameInfo g) {
        if (string.IsNullOrEmpty(s) || s.IndexOf('$') < 0) return s ?? "";
        s = s.Replace("{$__gameid}", g.Id.Substring(0, 3)).Replace("{$__region}", g.Id.Substring(3, 1)).Replace("{$__maker}", g.Id.Substring(4));
        foreach (var p in v) s = s.Replace("{$" + p.Key + "}", p.Value).Replace("${" + p.Key + "}", p.Value);
        return Regex.Replace(s, @"\{\$[^}]*\}|\$\{[^}]*\}", "");      // a name that is not set counts as empty
    }

    public List<Active> Selected(GameInfo g, List<Note> notes) {
        var r = new List<Active>();
        foreach (var o in Options) {
            if (o.Selected < 1 || o.Selected > o.Choices.Count) continue;
            foreach (var p in o.Choices[o.Selected - 1].Patches) {
                var n = Kids(top, "patch").FirstOrDefault(x => At(x, "id") == p.Id);
                if (n == null) { notes.Add(new Note(Level.Warn, L.T("Der Patch verweist auf einen Teil, den es in der XML-Datei nicht gibt: ", "The patch refers to a part that is not in the XML file: ") + p.Id)); continue; }
                var a = new Active { Node = n, Vars = Params(n, new Vars()) };
                foreach (var x in p.Vars) a.Vars[x.Key] = x.Value;
                a.Root = Fill(At(n, "root") != "" ? At(n, "root") : Root, a.Vars, g); r.Add(a);
            }
        }
        return r;
    }
}

// Finds the files of the mod. "/..." starts at the top of the SD card, everything else at the root of the patch.
public class ModFiles {
    readonly string sd, xmlDir;
    public ModFiles(string sdRoot, string dir) { sd = sdRoot; xmlDir = dir; }
    public string Sd { get { return sd; } }

    static string Walk(string baseDir, string path) {
        if (path.IndexOf('\\') >= 0 || path.IndexOf(':') >= 0) return null;
        var parts = new List<string>();
        foreach (var p in path.Split('/')) {
            if (p == "" || p == ".") continue;
            if (p == "..") { if (parts.Count == 0) return null; parts.RemoveAt(parts.Count - 1); continue; }
            if (p.Trim('.', ' ') == "" || p.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
            parts.Add(p);
        }
        var r = baseDir; foreach (var p in parts) r = Path.Combine(r, p); return r;
    }
    public string RootOf(string root) {
        if (root == "") return xmlDir;
        return Walk(root.StartsWith("/") ? sd : xmlDir, root) ?? xmlDir;
    }
    // null = path not allowed
    public string Find(string root, string external) { return Walk(external.StartsWith("/") ? sd : RootOf(root), external); }

    // which folder plays the SD card: the one in which most of the named files are found
    public static ModFiles Guess(ModXml m, GameInfo g, List<Active> act) {
        var refs = new List<string[]>();
        foreach (var a in act) foreach (var e in a.Node.ChildNodes.OfType<XmlElement>())
            foreach (var n in new[] { "external", "valuefile" }) if (e.LocalName != "savegame" && e.HasAttribute(n)) refs.Add(new[] { a.Root, ModXml.Fill(e.GetAttribute(n), a.Vars, g) });
        var dirs = new List<string>(); var up = Path.GetFileName(m.Dir).Equals("riivolution", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(m.Dir) : null;
        if (up != null) dirs.Add(up);
        int n2 = 0; for (var d = m.Dir; d != null && n2 < 5; d = Path.GetDirectoryName(d), n2++) if (!dirs.Contains(d)) dirs.Add(d);
        ModFiles best = null; int most = -1;
        foreach (var d in dirs) {
            var f = new ModFiles(d, m.Dir); int c = refs.Count(x => { var p = f.Find(x[0], x[1]); return p != null && (File.Exists(p) || Directory.Exists(p)); });
            if (c > most) { most = c; best = f; }
        }
        return best;
    }
}
}
