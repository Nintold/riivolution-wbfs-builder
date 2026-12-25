// The program of the game (main.dol) and the memory patches put into it.
using System;
using System.Collections.Generic;
using System.Linq;

namespace RiivBuilder {

public class Seg { public uint At; public byte[] Data; public uint End { get { return At + (uint)Data.Length; } } }

public class Dol {
    // src/stub.s, assembled. Two words each for the table and the entry point are filled in.
    const string StubHex = "3D801234618C5678816C0000814C0004812C0008398C000C280B0000418200CC4CC63182280900004182003C7D2903A67D685B787D8763788808000088C700003908000138E700017C003040418200084CC632424200FFE4392900035529003A7D8C4A147D876378380A00035400003A7D8C02144186FF947D685B787D495378280900044180001C800700009008000038E70004390800043929FFFC4BFFFFE4280900004182001C880700009808000038E70001390800013929FFFF4BFFFFE4556900347C00486C7C0004AC7C004FAC392900207C0940404180FFEC7C0004AC4C00012C4BFFFF243D801234618C56787D8903A64E800420";
    const uint Limit = 0x80700000;       // the game's own loader refuses sections above this
    const uint LowFree = 0x80003F00;     // below: vectors and values of the system, and loaders (also Dolphin) put things of their own there after the program is loaded

    class Sec { public int Slot; public uint At, Len, Off; }
    class Late { public uint At; public byte[] Value, Cond; }

    byte[] d; readonly List<Sec> secs = new List<Sec>(); readonly List<Seg> extra = new List<Seg>(); readonly List<Late> late = new List<Late>();
    readonly List<Note> notes; readonly uint bss, bssEnd, entry;
    readonly HashSet<uint> written = new HashSet<uint>();     // words the patch has touched
    public int Done, Skipped;
    public uint DetourAt { get; private set; }
    public bool UsesStub { get; private set; }
    public int NewSections { get; private set; }
    public uint StubAt { get; private set; }

    uint U(int i) { return (uint)(d[i] << 24 | d[i + 1] << 16 | d[i + 2] << 8 | d[i + 3]); }
    static void Put(byte[] b, int i, uint v) { b[i] = (byte)(v >> 24); b[i + 1] = (byte)(v >> 16); b[i + 2] = (byte)(v >> 8); b[i + 3] = (byte)v; }

    public Dol(byte[] data, List<Note> n) {
        d = (byte[])data.Clone(); notes = n;
        if (d.Length < 0x100) throw Broken();
        for (int i = 0; i < 18; i++) {
            var s = new Sec { Slot = i, Off = U(4 * i), At = U(0x48 + 4 * i), Len = U(0x90 + 4 * i) };
            if (s.Len == 0) continue;
            if (s.Off < 0x100 || (ulong)s.Off + s.Len > (ulong)d.Length || s.At < 0x80000000 || (ulong)s.At + s.Len > 0xFFFFFFFF) throw Broken();
            secs.Add(s);
        }
        if (secs.Count == 0) throw Broken();
        bss = U(0xD8); bssEnd = bss + U(0xDC); entry = U(0xE0);
    }
    static UserError Broken() { return new UserError(L.T("Das Programm des Spiels (main.dol) ist beschädigt oder hat ein unbekanntes Format.", "The program of the game (main.dol) is damaged or has an unknown format.")); }

    static bool Meet(uint a, uint aEnd, uint b, uint bEnd) { return a < bEnd && b < aEnd; }

    // memory whose contents are known, joined to runs without gaps
    List<Seg> Runs() {
        var all = secs.Select(s => { var b = new byte[s.Len]; Array.Copy(d, s.Off, b, 0, s.Len); return new Seg { At = s.At, Data = b }; }).Concat(extra).OrderBy(x => x.At).ToList();
        var r = new List<Seg>();
        for (int i = 0; i < all.Count; ) {
            int j = i + 1; uint end = all[i].End; while (j < all.Count && all[j].At == end) { end = all[j].End; j++; }
            if (j == i + 1) r.Add(all[i]);
            else { var b = new byte[end - all[i].At]; for (int k = i; k < j; k++) all[k].Data.CopyTo(b, (int)(all[k].At - all[i].At)); r.Add(new Seg { At = all[i].At, Data = b }); }
            i = j;
        }
        return r;
    }
    byte? Known(uint a) {
        foreach (var l in late) if (a >= l.At && a < l.At + l.Value.Length) return null;
        foreach (var s in secs) if (a >= s.At && a - s.At < s.Len) return d[s.Off + (a - s.At)];
        foreach (var x in extra) if (a >= x.At && a < x.End) return x.Data[a - x.At];
        return null;
    }

    void WriteOut(uint at, byte[] v) {      // memory that is not part of a section
        bool toLate = at < LowFree || at >= Limit || at + v.Length > Limit || Meet(at, at + (uint)v.Length, bss, bssEnd)
            || late.Any(l => Meet(at, at + (uint)v.Length, l.At, l.At + (uint)l.Value.Length));
        if (toLate) { late.Add(new Late { At = at, Value = v, Cond = new byte[0] }); return; }
        var hit = extra.Where(x => x.At <= at + v.Length && at <= x.End).ToList();      // overlapping or touching
        uint a = Math.Min(at, hit.Count > 0 ? hit.Min(x => x.At) : at), e = Math.Max(at + (uint)v.Length, hit.Count > 0 ? hit.Max(x => x.End) : 0);
        var n = new byte[e - a]; foreach (var h in hit) { h.Data.CopyTo(n, (int)(h.At - a)); extra.Remove(h); }
        v.CopyTo(n, (int)(at - a)); extra.Add(new Seg { At = a, Data = n });
    }
    void Write(uint at, byte[] v) {
        for (uint w = at & ~3u; w < at + v.Length; w += 4) written.Add(w);
        int i = 0;
        while (i < v.Length) {
            uint a = at + (uint)i; int left = v.Length - i;
            var s = secs.FirstOrDefault(x => a >= x.At && a - x.At < x.Len);
            if (s != null) { int n = (int)Math.Min((uint)left, s.At + s.Len - a); Array.Copy(v, i, d, s.Off + (a - s.At), n); i += n; }
            else {
                var next = secs.Where(x => x.At > a).Select(x => x.At).DefaultIfEmpty(uint.MaxValue).Min();
                int n = (int)Math.Min((uint)left, next - a); var p = new byte[n]; Array.Copy(v, i, p, 0, n); WriteOut(a, p); i += n;
            }
        }
    }

    static string H(uint a) { return "0x" + a.ToString("X8"); }
    void Skip(Level l, string de, string en) { Skipped++; notes.Add(new Note(l, L.T(de, en))); }

    public void Memory(uint offset, byte[] value, byte[] orig) {
        uint at = offset | 0x80000000;
        if (value.Length == 0 || offset == 0) { Skip(Level.Warn, "Ein Speicher-Patch ohne Adresse oder Inhalt wurde übersprungen.", "A memory patch without address or contents was skipped."); return; }
        if ((ulong)at + (ulong)value.Length > 0xFFFFFFFF) { Skip(Level.Warn, "Speicher-Patch außerhalb des Speichers: " + H(at), "Memory patch outside of the memory: " + H(at)); return; }
        if (orig.Length > 0) {
            var now = Enumerable.Range(0, orig.Length).Select(i => Known(at + (uint)i)).ToArray();
            if (now.Where((b, i) => b.HasValue && b.Value != orig[i]).Any()) { Skip(Level.Info, "Speicher-Patch bei " + H(at) + " gehört nicht zu dieser Fassung des Spiels (Bedingung nicht erfüllt).", "Memory patch at " + H(at) + " is not for this version of the game (condition not met)."); return; }
            if (now.Any(b => !b.HasValue)) {
                bool touched = late.Any(l => Meet(at, at + (uint)orig.Length, l.At, l.At + (uint)l.Value.Length));
                if (!touched && at >= LowFree && orig.Any(b => b != 0)) { Skip(Level.Info, "Speicher-Patch bei " + H(at) + " verlangt einen Inhalt, den es beim Start des Spiels dort nicht gibt.", "Memory patch at " + H(at) + " asks for contents that are not there when the game starts."); return; }
                if (secs.Any(s => Meet(at, at + (uint)value.Length, s.At, s.At + s.Len))) { Skip(Level.Warn, "Speicher-Patch bei " + H(at) + " hat eine Bedingung, die sich nicht prüfen lässt. Übersprungen.", "Memory patch at " + H(at) + " has a condition that cannot be checked. Skipped."); return; }
                late.Add(new Late { At = at, Value = value, Cond = orig }); Done++; return;
            }
        }
        Write(at, value); Done++;
    }

    static int Find(byte[] b, byte[] p, int from, int step) {
        for (int i = from; i <= b.Length - p.Length; i += step) { int k = 0; while (k < p.Length && b[i + k] == p[k]) k++; if (k == p.Length) return i; }
        return -1;
    }
    static int First(uint at, uint step) { return (int)((step - (at - 0x80000000) % step) % step); }

    public void Search(byte[] orig, byte[] value, uint align) {
        if (orig.Length == 0 || value.Length == 0) { Skip(Level.Warn, "Ein Such-Patch ohne Muster oder Inhalt wurde übersprungen.", "A search patch without pattern or contents was skipped."); return; }
        if (align < 1 || align > 0x10000) align = 1;
        foreach (var r in Runs()) { int i = Find(r.Data, orig, First(r.At, align), (int)align); if (i >= 0) { Write(r.At + (uint)i, value); Done++; return; } }
        Skip(Level.Warn, "Ein gesuchtes Muster kommt im Spiel nicht vor: " + Short(orig), "A pattern to search for is not in the game: " + Short(orig));
    }
    static string Short(byte[] b) { return BitConverter.ToString(b, 0, Math.Min(12, b.Length)).Replace("-", "") + (b.Length > 12 ? "..." : ""); }

    public void Ocarina(uint offset, byte[] value) {
        if (value.Length == 0 || offset == 0) { Skip(Level.Warn, "Ein Ocarina-Patch ohne Adresse oder Muster wurde übersprungen.", "An Ocarina patch without address or pattern was skipped."); return; }
        uint to = offset | 0x80000000; bool seen = false;
        foreach (var r in Runs()) {
            int i = seen ? First(r.At, 4) : Find(r.Data, value, First(r.At, 4), 4); if (i < 0) continue;
            seen = true; int k = Find(r.Data, new byte[] { 0x4E, 0x80, 0x00, 0x20 }, i, 4); if (k < 0) continue;
            uint from = r.At + (uint)k; int far = unchecked((int)(to - from));
            if (far >= 0x2000000 || far < -0x2000000) { Skip(Level.Warn, "Der Sprung des Ocarina-Patches nach " + H(to) + " ist zu weit.", "The jump of the Ocarina patch to " + H(to) + " is too far."); return; }
            var b = new byte[4]; Put(b, 0, (uint)far & 0x03FFFFFC | 0x48000000); Write(from, b); Done++; return;
        }
        Skip(Level.Warn, "Die Stelle für den Ocarina-Patch kommt im Spiel nicht vor: " + Short(value), "The place for the Ocarina patch is not in the game: " + Short(value));
    }

    // Dolphin (cheats off) ends the emulation as soon as the instruction at exactly 0x80001800 is run: there it expects the way back
    // to the Homebrew Channel. Its own Riivolution support lifts that, a finished image cannot. Many patches put their loader there.
    // So everything in the patch that leads to 0x80001800 goes to a copy of the first instruction, followed by a jump to 0x80001804.
    const uint HomebrewStub = 0x80001800;
    void Detour() {
        var home = late.LastOrDefault(l => l.At <= HomebrewStub && HomebrewStub + 4 <= l.At + l.Value.Length && l.Cond.Length == 0); if (home == null) return;
        uint first = Word(home.Value, (int)(HomebrewStub - home.At)), op = first >> 26; if (first == 0 || op == 16) return;
        var refs = new List<Action<uint>>();
        foreach (var s in secs) for (uint a = (s.At + 3) & ~3u; a + 4 <= s.At + s.Len; a += 4) if (written.Contains(a)) Ref(refs, d, (int)(s.Off + (a - s.At)), a);
        foreach (var x in extra) for (uint a = (x.At + 3) & ~3u; a + 4 <= x.End; a += 4) Ref(refs, x.Data, (int)(a - x.At), a);
        foreach (var l in late) for (uint a = (l.At + 3) & ~3u; a + 4 <= l.At + l.Value.Length; a += 4) Ref(refs, l.Value, (int)(a - l.At), a);
        if (refs.Count == 0) return;
        // room: the zeros that fill up the end of a code section, otherwise the end of the area for loaders
        uint at = 0;
        foreach (var s in secs.Where(s => s.Slot < 7 && s.Len >= 64 && s.At % 4 == 0 && s.Len % 4 == 0).OrderByDescending(s => s.Len))
            if (at == 0 && Enumerable.Range(1, 12).All(i => d[s.Off + s.Len - i] == 0)) at = s.At + s.Len - 8;
        if (at == 0) { at = 0x80002FF8; if (late.Any(l => Meet(at, at + 8, l.At, l.At + (uint)l.Value.Length))) return; }
        if (op == 18 && (first & 2) == 0) first = Jump(at, Target(first, HomebrewStub), first & 1);
        var b = new byte[8]; Put(b, 0, first); Put(b, 4, Jump(at + 4, HomebrewStub + 4, 0)); Write(at, b);
        foreach (var r in refs) r(at); DetourAt = at;
    }
    static uint Word(byte[] b, int i) { return (uint)(b[i] << 24 | b[i + 1] << 16 | b[i + 2] << 8 | b[i + 3]); }
    static uint Jump(uint from, uint to, uint link) { return unchecked(to - from) & 0x03FFFFFC | 0x48000000 | link; }
    static uint Target(uint jump, uint at) { return unchecked(at + (uint)((int)(jump << 6) >> 6 & ~3)); }
    static void Ref(List<Action<uint>> refs, byte[] b, int i, uint at) {
        uint w = Word(b, i);
        if (w == HomebrewStub) refs.Add(to => Put(b, i, to));
        else if (w >> 26 == 18 && (w & 2) == 0 && Target(w, at) == HomebrewStub) refs.Add(to => Put(b, i, Jump(at, to, w & 1)));
    }

    // the finished file. forceStub/inBss: for tests
    public byte[] Build(bool forceStub, bool inBss) {
        Detour();
        if (forceStub) { foreach (var x in extra.OrderBy(x => x.At)) late.Insert(0, new Late { At = x.At, Value = x.Data, Cond = new byte[0] }); extra.Clear(); }
        var free = Enumerable.Range(0, 18).Where(i => secs.All(s => s.Slot != i)).ToList();
        // the loader of the game reads sections in lines of 32 bytes
        var groups = new List<Seg>();
        foreach (var x in extra.OrderBy(x => x.At)) {
            uint a = x.At & ~31u, e = (x.End + 31) & ~31u;
            if (secs.Any(s => Meet(a, e, s.At, s.At + s.Len)) || a < bssEnd && bss < e) { late.Insert(0, new Late { At = x.At, Value = x.Data, Cond = new byte[0] }); continue; }
            var g = groups.LastOrDefault();
            if (g != null && a <= g.End + 256 && !secs.Any(s => Meet(g.At, e, s.At, s.At + s.Len)) && !(g.At < bssEnd && bss < e)
                && !late.Any(l => Meet(g.End, a, l.At, l.At + (uint)l.Value.Length))) {
                var n = new byte[e - g.At]; g.Data.CopyTo(n, 0); x.Data.CopyTo(n, (int)(x.At - g.At)); g.Data = n;
            } else { var n = new byte[e - a]; x.Data.CopyTo(n, (int)(x.At - a)); groups.Add(new Seg { At = a, Data = n }); }
        }
        if (groups.Count > free.Count - (late.Count > 0 ? 1 : 0)) {
            groups = groups.OrderByDescending(g => g.Data.Length).ToList();
            foreach (var g in groups.Skip(Math.Max(0, free.Count - 1))) late.Insert(0, new Late { At = g.At, Value = g.Data, Cond = new byte[0] });
            groups = groups.Take(Math.Max(0, free.Count - 1)).ToList();
        }
        if (late.Count > 0) {
            if (free.Count == 0) throw new UserError(L.T("Das Programm des Spiels hat keinen Platz mehr für die Speicher-Patches. Dieser Patch lässt sich nicht fest einbauen.", "The program of the game has no room left for the memory patches. This patch cannot be built in."));
            var stub = ModXml.Hex(StubHex); var t = new List<byte>(); Action<uint> word = v => { var b = new byte[4]; Put(b, 0, v); t.AddRange(b); };
            Action<byte[]> bytes = v => { t.AddRange(v); while (t.Count % 4 != 0) t.Add(0); };
            foreach (var l in late) { word(l.At); word((uint)l.Value.Length); word((uint)l.Cond.Length); bytes(l.Cond); bytes(l.Value); }
            word(0); uint size = (uint)(stub.Length + t.Count + 31) & ~31u; uint at = Place(size, groups, inBss);
            uint table = at + (uint)stub.Length; var all = new byte[size]; stub.CopyTo(all, 0); t.CopyTo(all, stub.Length);
            Half(all, 0, table); Half(all, stub.Length - 16, entry); groups.Add(new Seg { At = at, Data = all }); Put(d, 0xE0, at); UsesStub = true; StubAt = at;
        }
        foreach (var g in groups) {
            int slot = free[0]; free.RemoveAt(0); int off = (d.Length + 31) & ~31; var n = new byte[off + g.Data.Length];
            d.CopyTo(n, 0); g.Data.CopyTo(n, off); d = n; Put(d, 4 * slot, (uint)off); Put(d, 0x48 + 4 * slot, g.At); Put(d, 0x90 + 4 * slot, (uint)g.Data.Length); NewSections++;
        }
        return d;
    }
    static void Half(byte[] b, int i, uint v) { b[i + 2] = (byte)(v >> 24); b[i + 3] = (byte)(v >> 16); b[i + 6] = (byte)(v >> 8); b[i + 7] = (byte)v; }

    // room for the start code: behind everything the game brings, otherwise in memory it clears itself after the start
    uint Place(uint size, List<Seg> groups, bool inBss) {
        var used = secs.Select(s => new Seg2(s.At, s.At + s.Len)).Concat(groups.Select(g => new Seg2(g.At, g.End))).Concat(late.Select(l => new Seg2(l.At, l.At + (uint)l.Value.Length))).ToList();
        uint a = (Math.Max(bssEnd, secs.Max(s => s.At < Limit ? s.At + s.Len : 0)) + 31) & ~31u;
        while (!inBss) {
            if (a < LowFree || a + size > Limit) break;
            var hit = used.FirstOrDefault(u => Meet(a, a + size, u.A, u.B)); if (hit == null) return a; a = (hit.B + 31) & ~31u;
        }
        uint best = 0, room = 0; a = (bss + 31) & ~31u;
        while (a >= LowFree && a < bssEnd && a < Limit) {
            var over = used.FirstOrDefault(u => a >= u.A && a < u.B); if (over != null) { a = (over.B + 31) & ~31u; continue; }
            uint e = Math.Min(Math.Min(bssEnd, Limit), used.Where(u => u.A >= a).Select(u => u.A).DefaultIfEmpty(uint.MaxValue).Min());
            if (e - a > room) { room = e - a; best = a; } a = (e + 32) & ~31u;
        }
        if (room >= size) return best;
        throw new UserError(L.T("Im Speicher des Spiels ist kein Platz für die Speicher-Patches. Dieser Patch lässt sich nicht fest einbauen.", "There is no room in the memory of the game for the memory patches. This patch cannot be built in."));
    }
    class Seg2 { public uint A, B; public Seg2(uint a, uint b) { A = a; B = b; } }
}
}
