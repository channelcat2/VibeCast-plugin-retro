using System.IO;
using System.Text;

namespace VibeCast.Retro;

/// <summary>
/// Windows has the instruments of a Sound Canvas in a file of its own, gm.dls, made by Roland. The emulator for DOS wants them as a sound font, which is
/// the same in another order. So it is made here on the PC where it is played, and nothing has to be brought along.
/// </summary>
internal static class Instruments
{
    public static string Windows => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "gm.dls");

    private sealed record Region(int LowKey, int HighKey, int LowSpeed, int HighSpeed, int Group, Tuned? Tuned, int Wave);
    private sealed record Tuned(int Root, int Fine, int Gain, (int From, int Length)? Loop);
    private sealed record Wave(int Rate, short[] Points, Tuned Tuned);
    private sealed record Link(int Source, int Control, int To, int Much);
    private sealed record Instrument(string Name, uint Bank, uint Number, List<Region> Regions, List<Link> Links);

    /// <summary>Makes the sound font. It is there whole or not at all.</summary>
    public static void Convert(string dls, string to)
    {
        var font = Make(File.ReadAllBytes(dls));
        File.WriteAllBytes(to + ".part", font);
        File.Move(to + ".part", to, true);
    }

    internal static byte[] Make(byte[] d)
    {
        if (d.Length < 12 || Four(d, 0) != "RIFF" || Four(d, 8) != "DLS ") throw new InvalidDataException("These are no instruments.");
        var (instruments, waves, places) = (new List<Instrument>(), new Dictionary<int, Wave>(), Array.Empty<int>());
        var pool = 0;
        foreach (var (id, at, size) in Pieces(d, 12, d.Length))
            if (id == "ptbl") places = [.. Enumerable.Range(0, Int(d, at + 4)).Select(i => Int(d, at + Int(d, at) + 4 * i))];
            else if (id == "lins") instruments.AddRange(Pieces(d, at, at + size).Where(p => p.Id == "ins ").Select(p => ReadInstrument(d, p.At, p.At + p.Size)));
            else if (id == "wvpl")
            {
                pool = at;
                foreach (var w in Pieces(d, at, at + size).Where(p => p.Id == "wave")) waves[w.At - 12 - at] = ReadWave(d, w.At, w.At + w.Size);
            }
        if (pool == 0 || instruments.Count == 0) throw new InvalidDataException("There are no instruments in it.");
        return Write(instruments, [.. places.Select(p => waves.GetValueOrDefault(p) ?? throw new InvalidDataException("A sound is missing."))]);
    }

    // ---- What is in there ----

    private static string Four(byte[] d, int at) => Encoding.ASCII.GetString(d, at, 4);
    private static int Int(byte[] d, int at) => BitConverter.ToInt32(d, at);
    private static int Two(byte[] d, int at) => BitConverter.ToUInt16(d, at);

    /// <summary>The pieces side by side. A list goes by its kind, and what is in it starts after that.</summary>
    private static IEnumerable<(string Id, int At, int Size)> Pieces(byte[] d, int at, int end)
    {
        while (at + 8 <= end)
        {
            var (id, size) = (Four(d, at), Int(d, at + 4));
            if (size < 0 || at + 8 + (long)size > end) yield break;
            yield return id == "LIST" && size >= 4 ? (Four(d, at + 8), at + 12, size - 4) : (id, at + 8, size);
            at += 8 + size + (size & 1);
        }
    }

    private static Instrument ReadInstrument(byte[] d, int at, int end)
    {
        var (name, bank, number, regions, links) = ("", 0u, 0u, new List<Region>(), new List<Link>());
        foreach (var p in Pieces(d, at, end))
            switch (p.Id)
            {
                case "insh": (bank, number) = ((uint)Int(d, p.At + 4), (uint)Int(d, p.At + 8)); break;
                case "INFO": foreach (var i in Pieces(d, p.At, p.At + p.Size)) if (i.Id == "INAM") name = Encoding.ASCII.GetString(d, i.At, i.Size).TrimEnd('\0', ' '); break;
                case "lart": foreach (var a in Pieces(d, p.At, p.At + p.Size)) if (a.Id == "art1") for (var (n, q) = (Int(d, a.At + 4), a.At + Int(d, a.At)); n > 0; n--, q += 12) links.Add(new(Two(d, q), Two(d, q + 2), Two(d, q + 4), Int(d, q + 8))); break;
                case "lrgn":
                    foreach (var r in Pieces(d, p.At, p.At + p.Size).Where(r => r.Id == "rgn "))
                    {
                        var (head, tuned, wave) = (0, (Tuned?)null, 0);
                        foreach (var q in Pieces(d, r.At, r.At + r.Size))
                            if (q.Id == "rgnh") head = q.At; else if (q.Id == "wsmp") tuned = ReadTuned(d, q.At); else if (q.Id == "wlnk") wave = Int(d, q.At + 8);
                        if (head > 0) regions.Add(new(Two(d, head), Two(d, head + 2), Two(d, head + 4), Two(d, head + 6), Two(d, head + 10), tuned, wave));
                    }
                    break;
            }
        return new(name, bank, number, regions, links);
    }

    private static Tuned ReadTuned(byte[] d, int at)
    {
        var loop = at + Int(d, at);
        return new(Two(d, at + 4), BitConverter.ToInt16(d, at + 6), Int(d, at + 8), Int(d, at + 16) > 0 ? (Int(d, loop + 8), Int(d, loop + 12)) : null);
    }

    private static Wave ReadWave(byte[] d, int at, int end)
    {
        var (rate, bits, points, tuned) = (22050, 16, Array.Empty<short>(), new Tuned(60, 0, 0, null));
        foreach (var p in Pieces(d, at, end))
            if (p.Id == "fmt ") (rate, bits) = (Int(d, p.At + 4), Two(d, p.At + 14));
            else if (p.Id == "wsmp") tuned = ReadTuned(d, p.At);
            else if (p.Id == "data")
            {
                points = new short[bits == 8 ? p.Size : p.Size / 2];
                if (bits == 8) for (var i = 0; i < points.Length; i++) points[i] = (short)((d[p.At + i] - 128) << 8);
                else Buffer.BlockCopy(d, p.At, points, 0, points.Length * 2);
            }
        return new(rate, points, tuned);
    }

    // ---- The sound font ----

    private const int Drums = 128, Silence = 46;

    private static byte[] Write(List<Instrument> all, Wave[] waves)
    {
        var sounds = new MemoryStream();
        var (heads, presets, bags, links, insts, ibags, igens) = (new MemoryStream(), new MemoryStream(), new MemoryStream(), new MemoryStream(), new MemoryStream(), new MemoryStream(), new MemoryStream());
        void Shorts(Stream s, params int[] v) { foreach (var i in v) { s.WriteByte((byte)i); s.WriteByte((byte)(i >> 8)); } }
        void Ints(Stream s, params int[] v) { foreach (var i in v) s.Write(BitConverter.GetBytes(i)); }
        void Name(Stream s, string name) { var b = new byte[20]; Encoding.ASCII.GetBytes(name.Length > 19 ? name[..19] : name, b); s.Write(b); }

        for (var i = 0; i < waves.Length; i++)
        {
            var (w, start) = (waves[i], (int)sounds.Length / 2);
            sounds.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(w.Points.AsSpan()));
            sounds.Write(new byte[Silence * 2]);
            var loop = w.Tuned.Loop ?? (0, w.Points.Length);
            Name(heads, $"Sound {i}");
            Ints(heads, start, start + w.Points.Length, start + loop.From, start + Math.Min(loop.From + loop.Length, w.Points.Length), w.Rate);
            heads.WriteByte((byte)Math.Min(w.Tuned.Root, 127));
            heads.WriteByte(0);
            Shorts(heads, 0, 1); // One channel.
        }
        Name(heads, "EOS");
        heads.Write(new byte[26]);

        foreach (var (n, i) in all.OrderBy(i => (i.Bank >> 31, i.Bank, i.Number)).Index())
        {
            Name(presets, i.Name);
            Shorts(presets, (int)i.Number, i.Bank >> 31 != 0 ? Drums : (int)(i.Bank >> 8 & 0x7F), n);
            Ints(presets, 0, 0, 0);
            Shorts(bags, n, 0);
            Shorts(links, 41, n); // This instrument.
            Name(insts, i.Name);
            Shorts(insts, (int)ibags.Length / 4);
            var shape = Shape(i.Links);
            foreach (var r in i.Regions.Where(r => r.Wave < waves.Length))
            {
                var (w, t) = (waves[r.Wave], r.Tuned ?? waves[r.Wave].Tuned);
                Shorts(ibags, (int)igens.Length / 4, 0);
                Shorts(igens, 43, r.LowKey | r.HighKey << 8, 44, r.LowSpeed | (r.HighSpeed == 0 ? 127 : r.HighSpeed) << 8);
                foreach (var (what, much) in shape) Shorts(igens, what, much);
                // Louder than it was recorded is not known here.
                if (t.Gain < 0) Shorts(igens, 48, Math.Min(1440, (int)Math.Round(-t.Gain / 65536.0)));
                if (t.Fine != 0) Shorts(igens, 51, Math.DivRem(t.Fine, 100, out var fine), 52, fine);
                if (t.Loop is { } l)
                {
                    Shorts(igens, 54, 1);
                    // Another part goes round than the sound itself says.
                    if (w.Tuned.Loop is var (from, length) && (from, length) != l || w.Tuned.Loop is null)
                    {
                        var own = w.Tuned.Loop ?? (0, w.Points.Length);
                        var (a, b) = (l.From - own.Item1, Math.Min(l.From + l.Length, w.Points.Length) - Math.Min(own.Item1 + own.Item2, w.Points.Length));
                        Shorts(igens, 2, a % 32768, 45, a / 32768, 3, b % 32768, 50, b / 32768);
                    }
                }
                if (r.Group != 0) Shorts(igens, 57, r.Group);
                Shorts(igens, 58, t.Root, 53, r.Wave);
            }
        }
        Name(presets, "EOP");
        Shorts(presets, 0, 0, all.Count);
        Ints(presets, 0, 0, 0);
        Shorts(bags, all.Count, 0);
        Shorts(links, 0, 0);
        Name(insts, "EOI");
        Shorts(insts, (int)ibags.Length / 4);
        Shorts(ibags, (int)igens.Length / 4, 0);
        Shorts(igens, 0, 0);

        static byte[] Piece(string id, params byte[][] of)
        {
            var body = of.SelectMany(b => b).ToArray();
            return [.. Encoding.ASCII.GetBytes(id), .. BitConverter.GetBytes(body.Length), .. body, .. new byte[body.Length & 1]];
        }
        static byte[] List(string id, params byte[][] of) => Piece("LIST", [Encoding.ASCII.GetBytes(id), .. of]);
        return Piece("RIFF", "sfbk"u8.ToArray(),
            List("INFO", Piece("ifil", [2, 0, 1, 0]), Piece("isng", "EMU8000\0"u8.ToArray()), Piece("INAM", "Instruments of Windows\0\0"u8.ToArray())),
            List("sdta", Piece("smpl", sounds.ToArray())),
            List("pdta", Piece("phdr", presets.ToArray()), Piece("pbag", bags.ToArray()), Piece("pmod", new byte[10]), Piece("pgen", links.ToArray()), Piece("inst", insts.ToArray()),
                Piece("ibag", ibags.ToArray()), Piece("imod", new byte[10]), Piece("igen", igens.ToArray()), Piece("shdr", heads.ToArray())));
    }

    /// <summary>How a tone swells, stays and fades, and how it trembles.</summary>
    private static List<(int What, int Much)> Shape(List<Link> links)
    {
        var all = new List<(int, int)>();
        // Higher keys fade sooner. Here that is told from the middle of the keyboard, there from its lowest key.
        double Keys(int to) => links.FirstOrDefault(l => (l.Source, l.Control, l.To) == (3, 0, to)) is { } k ? k.Much / 65536.0 / 128 : 0;
        void Set(int what, double much, int low, int high) => all.Add((what, (int)Math.Clamp(Math.Round(much), low, high)));
        foreach (var l in links)
        {
            var much = l.Much / 65536.0;
            switch (l.Source, l.Control, l.To)
            {
                case (0, 0, 0x004): Set(17, much, -500, 500); break; // In tenths of a percent on both sides.
                case (0, 0, 0x104): Set(24, much, -16000, 4500); break;
                case (0, 0, 0x105): Set(23, much, -12000, 5000); break;
                case (0, 0, 0x206): Set(34, much, -12000, 8000); break;
                case (0, 0, 0x207): Set(36, much + 60 * Keys(0x207), -12000, 8000); break;
                case (0, 0, 0x209): Set(38, much, -12000, 8000); break;
                case (0, 0, 0x20A): Set(37, (1000 - much) * 0.96, 0, 1440); break;
                case (0, 0, 0x30A): Set(26, much, -12000, 8000); break;
                case (0, 0, 0x30B): Set(28, much + 60 * Keys(0x30B), -12000, 8000); break;
                case (0, 0, 0x30D): Set(30, much, -12000, 8000); break;
                case (0, 0, 0x30E): Set(29, 1000 - much, 0, 1000); break;
                case (1, 0, 0x003): Set(6, much, -12000, 12000); break;
                case (5, 0, 0x003): Set(7, much, -12000, 12000); break;
                case (3, 0, 0x207): Set(40, -Keys(0x207), -1200, 1200); break;
                case (3, 0, 0x30B): Set(32, -Keys(0x30B), -1200, 1200); break;
            }
        }
        return all;
    }
}
