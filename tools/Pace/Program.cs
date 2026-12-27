using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Retro;

// How evenly games run, without VibeCast and without a window: Pace <folder for results> <game> [more games] [name=value ...]
//
//   seconds=60      of the console
//   real=1          at the pace of the console, as in VibeCast. Without it, as fast as it goes. With 2, only from 3 seconds before first= on.
//   play="..."      what is pressed: the second, a button of Button or a stick (X-1, Y0.5, the right one U and V), and how long, such as "5 Start 0.2; 9 B 20; 9 X-0.5 3".
//                   R2:0.4 presses a trigger only that far. B@3 is the button of the third player, and =name:value another setting from then on. T0.5,0.8 touches the screen there, in parts of the whole picture.
//                   Without it, Start and the lower button in turn, and then the lower button held with the stick moving.
//   set:<option>=<value>     another setting of the emulator
//   saves=folder    what the games keep, such as the shaders they made. Without it, each run is the first one.
//   see=1           how much each picture differs from the one before, in the .csv: shows how soon a press is seen
//   state=file      goes to a saved place first
//   again=5         saves after 5 seconds, or first= seconds, and goes back there every 5 seconds from then on. With write=file that place is kept.
//   cores=8         only so many threads of the processor
//   collect=1       memory is cleaned up a thousand times a second, which finds emulators that can not take it
//   shots=6         pictures of the run
//   whole=1         those as large as they were drawn, in .png
//   blind=1         no pictures are fetched: what the emulator alone needs. With 2 they are, but nothing is done with them here
//   sound=gm        the sound card of a PC, as in SoundCard. For gm, system= is the folder where its instruments are made
//   seats=2         so many players have a controller. All of them press the same. Only the PlayStation 3 is told who is there.
//   card=1          pictures stay on the graphics card, as in VibeCast while nobody else looks at them
//   system=folder   where the emulator finds the console's own files, such as pcsx2/bios
//   lag="B X-1"     after how many pictures each of these presses is seen: goes back to one place again and again, once with and once without the press. first= seconds in
//   late=5          with lag=: the press only comes so many ms after the first picture was begun, to see how late the game still takes it
//   live=1          what is held is told again and again while a picture is worked out, as VibeCast does for the GameCube
//   sums=1          a checksum of every picture, to compare what two settings show
//   row=40          at first= seconds, each of the next 40 pictures as it came, in its own size, to look for flicker
//
// For each game one line with how long a picture took, how much sound came, and what the sound buffer of VibeCast would have done with it.
unsafe
{
    var folder = Path.GetFullPath(args[0]);
    Directory.CreateDirectory(folder);
    var games = args.Skip(1).Where(a => !a.Contains('=') || File.Exists(a)).ToList();
    var given = args.Skip(1).Except(games).Select(a => a.Split('=', 2)).ToDictionary(a => a[0], a => a[1]);
    var seconds = double.Parse(given.GetValueOrDefault("seconds", "60"));
    var real = given.GetValueOrDefault("real") == "1";
    var whole = given.GetValueOrDefault("whole") == "1";
    var shots = int.Parse(given.GetValueOrDefault("shots", "6"));
    if (given.TryGetValue("cores", out var some)) Process.GetCurrentProcess().ProcessorAffinity = (nint)((1L << int.Parse(some)) - 1);
    if (given.GetValueOrDefault("collect") == "1") new Thread(() => { while (true) { GC.KeepAlive(new byte[2000]); GC.Collect(0); Thread.Sleep(1); } }) { IsBackground = true }.Start();
    Core.OnTrouble = s => Console.WriteLine("    " + s);
    foreach (var rom in games.Select(Path.GetFullPath))
    {
        // Each on a thread of its own, as in VibeCast.
        var thread = new Thread(() => { try { One(rom); } catch (Exception e) { Console.WriteLine($"{Path.GetFileName(rom)}: {e}"); } });
        thread.Start();
        thread.Join();
    }

    void One(string rom)
    {
        var name = Path.GetFileNameWithoutExtension(rom);
        var game = Game.Of(rom, null, 0, 0, of: rom.EndsWith(".pkg", StringComparison.OrdinalIgnoreCase) ? GameSystem.Of("ps3") : DiscFile.Look(rom) is ({ } c, _) ? GameSystem.Of(c) : null);
        var dos = rom.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? Dos.Zip(rom) : null;
        if (dos is not null) game = Game.Of(rom, null, dos.Sum, dos.Length, null, null, GameSystem.Of(Dos.Id), Path.GetFileNameWithoutExtension(rom)) with { Programs = dos.Programs, Cards = dos.Cards };
        var saves = given.TryGetValue("saves", out var keep) ? Directory.CreateDirectory(Path.Combine(Path.GetFullPath(keep), name)).FullName : Directory.CreateTempSubdirectory("pace").FullName;
        if (dos is not null) rom = Dos.Prepare(game, folder, saves, new() { Card = given.GetValueOrDefault("sound") });
        var options = Fit.Options(game, new() { Card = given.GetValueOrDefault("sound") });
        if (given.TryGetValue("sound", out var sc) && given.TryGetValue("system", out var there0)) SoundCard.Prepare(sc, Path.GetFullPath(there0), Console.WriteLine);
        foreach (var (k, v) in given) if (k.StartsWith("set:")) options[k[4..]] = v;
        if (dos is not null) Console.WriteLine($"    asks for: {string.Join(", ", dos.Cards)}");
        Core.Patience = 60;
        var core = Core.Load(Path.Combine(AppContext.BaseDirectory, game.Console.Library), rom, saves, given.TryGetValue("system", out var own) ? Path.GetFullPath(own) : AppContext.BaseDirectory, options, Fit.First(game, new()), Fit.Second(game, new(), 1));
        if (core is null) { Console.WriteLine($"{name}: does not start"); return; }
        byte[] picture = [];
        var (w, h, seen, last) = (0, 0, 0, 0UL);
        var changes = new List<int>(); // Pictures that differ from the one before, by the run they came in.
        var came = 0;
        var see = given.GetValueOrDefault("see") == "1";
        byte[] before = [];
        var other = new Dictionary<int, double>(); // How much a picture differs from the one before.
        var i = 0;
        core.OnPicture = (data, wide, high, pitch) =>
        {
            came++;
            if (picture.Length != wide * high * 4) picture = new byte[wide * high * 4];
            (w, h) = (wide, high);
            for (var y = 0; y < high; y++) Marshal.Copy(data + y * pitch, picture, y * wide * 4, wide * 4);
            if (see)
            {
                var part = new byte[picture.Length / 401];
                for (var n = 0; n < part.Length; n++) part[n] = picture[n * 401];
                if (part.Length == before.Length) other[i] = part.Zip(before, (a, b) => Math.Abs(a - b)).Average();
                before = part;
            }
            var sum = System.IO.Hashing.XxHash3.HashToUInt64(picture);
            if (sum != last) { last = sum; seen++; changes.Add(i); }
        };
        if (given.TryGetValue("seats", out var seats)) core.Plugged = (1 << int.Parse(seats)) - 1;
        if (given.GetValueOrDefault("blind") == "1") core.OnPicture = null; else if (given.GetValueOrDefault("blind") == "2") core.OnPicture = (_, _, _, _) => { };
        if (given.GetValueOrDefault("card") == "1") core.OnCard = (_, wide, high) => { came++; (w, h) = (wide, high); };
        var sound = new List<short>();
        var got = 0;
        core.OnSound = (data, frames) => { got += frames; for (var n = 0; n < frames * 2; n++) sound.Add(data[n]); };
        var wide = new List<short>();
        core.OnWide = (data, frames) => { for (var n = 0; n < frames * 6; n++) wide.Add(data[n]); };
        if (given.TryGetValue("state", out var place))
        {
            using var z = new System.IO.Compression.ZLibStream(File.OpenRead(place), System.IO.Compression.CompressionMode.Decompress);
            using var all = new MemoryStream();
            z.CopyTo(all);
            var there = false;
            for (var t = 0; t < 120 && !(there = core.Restore(all.ToArray())); t++) core.Run();
            Console.WriteLine($"    the saved place {(there ? "was read" : "could not be read")}");
            sound.Clear();
        }
        if (given.TryGetValue("lag", out var presses)) { Lag(core, name, presses.Split(' '), (int)(double.Parse(given.GetValueOrDefault("first", "2")) * 60), () => (byte[])picture.Clone(), double.Parse(given.GetValueOrDefault("late", "-1"))); core.Close(); return; }
        var runs = (int)(seconds * 60);
        var again = int.Parse(given.GetValueOrDefault("again", "0"));
        var first = int.Parse(given.GetValueOrDefault("first", again.ToString()));
        byte[]? mine = null;
        var took = new double[runs];
        var heard = new int[runs];
        var card = new double[runs];
        var play = given.TryGetValue("play", out var p) ? p.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(s => s.Split(' ')).Select(s => (From: double.Parse(s[0]), What: s[1], For: double.Parse(s[2]))).ToList() : null;
        var sums = given.ContainsKey("sums") ? new List<string>() : null;
        var clock = Stopwatch.StartNew();
        var timer = Runner.Timer();
        var due = clock.Elapsed.TotalSeconds;
        var fps0 = core.Fps;
        for (; i < runs && !core.Ended; i++)
        {
            Press(core, i / 60.0, play);
            if (game.Console.Id == Remote.Id)
            {
                core.Points[0] = Remote.Aim(core.Points[0], core.Sticks[0].OtherX, core.Sticks[0].OtherY, core.Held[0], Turns.Now.GetValueOrDefault(Remote.Kind, options[Remote.Kind]), Turns.Now.GetValueOrDefault(Remote.Stick, options[Remote.Stick]), core.Fps);
                core.Held[0] = Remote.Wire(core.Held[0], Turns.Now.GetValueOrDefault(Remote.Kind, options[Remote.Kind]));
            }
            if (real || given.GetValueOrDefault("real") == "2" && i >= (first - 3) * 60)
            {
                var wait = due - clock.Elapsed.TotalSeconds;
                if (wait > 0) Runner.Sleep(timer, wait); else if (wait < -0.05) due -= wait;
                due += 1 / core.Fps;
            }
            if (again > 0 && i > 0 && i >= first * 60 && (i - first * 60) % (again * 60) == 0)
            {
                if (mine is null)
                {
                    mine = core.Save();
                    if (given.TryGetValue("write", out var to)) { using var z = new System.IO.Compression.ZLibStream(File.Create(to), System.IO.Compression.CompressionLevel.Fastest); z.Write(mine); }
                }
                else
                {
                    var tries = 1;
                    for (; tries < 60 && !core.Restore(mine); tries++) core.Run();
                    Console.WriteLine($"    back at {i / 60} s, sample {sound.Count / 2}: {tries < 60} after {tries} tries");
                }
            }
            got = 0;
            var from = Stopwatch.GetTimestamp();
            if (given.ContainsKey("live")) { var at = i / 60.0; core.Live = () => Press(core, at, play); }
            core.Run();
            took[i] = Stopwatch.GetElapsedTime(from).TotalMilliseconds;
            heard[i] = got;
            card[i] = core.CardTime * 1000;
            if (sums is not null && w > 0) { core.Fetch(); sums.Add($"{i},{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(picture))[..12]}"); }
            if (w > 0 && (given.ContainsKey("row") || shots > 0 && (i + 1) % (runs / shots) == 0)) core.Fetch();
            if (given.TryGetValue("row", out var row) && i >= first * 60 && i < first * 60 + int.Parse(row)) Whole(Path.Combine(folder, $"{name}-row{i - first * 60:000}.png"), picture, w, h);
            if (shots > 0 && w > 0 && (i + 1) % (runs / shots) == 0) Shot(Path.Combine(folder, $"{name}-{(i + 1) / 60:000}.{(whole ? "png" : "jpg")}"), picture, w, h);
        }
        var n = i;
        if (n == 0) return;
        // The first seconds are the start of the emulator.
        var skip = Math.Min(n / 4, 300);
        var part = took.Skip(skip).Take(n - skip).ToArray();
        var sorted = part.Order().ToArray();
        double At(double q) => sorted[Math.Min(sorted.Length - 1, (int)(q * sorted.Length))];
        var limit = 1000 / core.Fps;
        var wanted = core.SampleRate / core.Fps;
        var after = heard.Skip(skip).Take(n - skip).ToArray();
        var (dry, dropped, low, high2) = Buffer(took, heard, n, core.Fps, core.SampleRate, skip);
        var gaps = Gaps(sound, skip * (int)wanted, core.SampleRate);
        // How many pictures of the game there were each second, in the middle half.
        var steps = changes.Where(c => c >= skip).Zip(changes.Where(c => c >= skip).Skip(1), (a, b) => b - a).GroupBy(s => Math.Min(s, 9)).OrderByDescending(g => g.Count()).Take(4).Select(g => $"{g.Key}:{g.Count()}");
        Console.WriteLine($"{name}{(core.Ended ? " ENDED" : "")} | {w}x{h} shown as {core.Aspect:0.00} at {core.Fps:0.000}{(core.Fps != fps0 ? $" (said {fps0:0.000})" : "")} | ms: mid {At(0.5):0.0}, 99% {At(0.99):0.0}, most {sorted[^1]:0.0}, over {part.Count(t => t > limit)} of {part.Length}, card {card.Skip(skip).Take(n - skip).Average():0.0} | sound {after.Average():0.0} of {wanted:0.0} each, from {after.Min()} to {after.Max()} | buffer ran dry {dry}, thrown away {dropped}, from {low * 1000:0} to {high2 * 1000:0} ms | gaps {gaps} | steps {string.Join(' ', steps)}");
        var news = changes.ToHashSet();
        File.WriteAllLines(Path.Combine(folder, name + ".csv"), Enumerable.Range(0, n).Select(k => $"{k},{took[k]:0.00},{heard[k]},{(news.Contains(k) ? 1 : 0)}{(see ? $",{other.GetValueOrDefault(k):0.00}" : "")}"));
        if (sums is not null) File.WriteAllLines(Path.Combine(folder, name + ".sums"), sums);
        Wave(Path.Combine(folder, name + ".wav"), sound, core.SampleRate);
        Surround(name, sound, wide, core.SampleRate);
        if (wide.Count > 0) File.WriteAllBytes(Path.Combine(folder, name + ".six"), MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(wide)).ToArray()); // Bare numbers: left, right, center, bass, left and right behind.
        core.Close();
        if (keep is null) try { Directory.Delete(saves, true); } catch (IOException) { }
    }

    // Whether the game has surround: for each half second with sound, how much of it comes from behind, and how loud each of six channels is.
    void Surround(string name, List<short> stereo, List<short> wide, int rate)
    {
        var ear = new Unmatrix(rate);
        var parts = new List<int>();
        for (var at = 0; at + rate <= stereo.Count; at += rate)
        {
            ear.Listen([.. stereo.Skip(at).Take(rate).Select(v => v / 32768f)]);
            parts.Add(ear.Loud ? (int)(100 * ear.Behind / ear.All) : -1);
            ear.Forget();
        }
        Console.WriteLine($"{name}: % behind for each half second: {string.Join(" ", parts.Select(v => v < 0 ? "-" : v.ToString()))}; over the limit {parts.Count(v => v >= 12) / 2.0} s of {parts.Count(v => v >= 0) / 2.0} s");
        if (wide.Count == 0) return;
        Console.WriteLine($"{name}: six channels, {wide.Count / 6.0 / rate:0.0} s, dB: " + string.Join(" ", Enumerable.Range(0, 6).Select(c => { var sum = 0.0; for (var k = c; k < wide.Count; k += 6) sum += (double)wide[k] * wide[k]; return (10 * Math.Log10(sum / (wide.Count / 6) / 1073741824 + 1e-12)).ToString("0"); })));
    }

    // How many pictures pass until one is different because of a press. Some emulators never do the same twice, so the difference without a press is told as well.
    void Lag(Core core, string name, string[] presses, int first, Func<byte[]> picture, double late)
    {
        const int most = 14;
        var told = "";
        for (var n = 0; n < first; n++) { Press(core, 0, []); core.Run(); }
        for (var round = 0; round < 6; round++)
        {
            var place = core.Save();
            List<byte[]> Go(string? what)
            {
                if (!core.Restore(place)) throw new("it can't go back");
                var all = new List<byte[]>();
                for (var n = 0; n < most; n++)
                {
                    List<(double, string, double)> press = what is null ? [] : [(0, what, 1)];
                    // With late= it is only pressed so many ms after the first picture was begun.
                    var from = Stopwatch.GetTimestamp();
                    if (late >= 0) core.Live = () => { if (n > 0 || Stopwatch.GetElapsedTime(from).TotalMilliseconds >= late) Press(core, 0, press); };
                    Press(core, 0, late > 0 && n == 0 ? [] : press);
                    core.Run();
                    if (n == 0 && what is not null) told += $" {Stopwatch.GetElapsedTime(from).TotalMilliseconds:0.0}/{(core.Read == 0 ? 0 : Stopwatch.GetElapsedTime(from, core.Read).TotalMilliseconds):0.0}";
                    core.Live = null;
                    core.Fetch();
                    all.Add(picture());
                }
                return all;
            }
            static double Other(byte[] a, byte[] b) { if (a.Length != b.Length) return 255; long sum = 0; for (var k = 0; k < a.Length; k += 7) sum += Math.Abs(a[k] - b[k]); return sum / (a.Length / 7.0); }
            var (plain, same) = (Go(null), Go(null));
            Console.WriteLine($"{name} round {round}, nothing: {string.Join(' ', plain.Zip(same, Other).Select(d => d.ToString("0.000")))}");
            foreach (var p in presses) Console.WriteLine($"{name} round {round}, {p}: {string.Join(' ', plain.Zip(Go(p), Other).Select(d => d.ToString("0.000")))}");
            core.Restore(place);
            for (var n = 0; n < 37; n++) { Press(core, 0, []); core.Run(); }
        }
        Console.WriteLine($"{name}, ms for the first picture / until the game asked for the controllers:{told}");
    }

    static void Press(Core core, double at, List<(double From, string What, double For)>? play)
    {
        Array.Clear(core.Held);
        core.Sticks[0] = default;
        core.Triggers[0] = default;
        if (core.Finger is { } finger) core.Finger = (finger.X, finger.Y, false);
        if (play is null)
        {
            // Through the menus, and then something like playing.
            var beat = at % 2;
            if (at > 4 && beat < 0.15) core.Held[0] |= 1 << (int)Button.Start;
            if (at > 4 && beat is > 1 and < 1.15) core.Held[0] |= 1 << (int)Button.B;
            if (at > 25) core.Sticks[0] = ((float)Math.Sin(at) * 0.6f, -0.8f, 0, 0);
            if (at > 25 && beat is > 0.3 and < 0.9) core.Held[0] |= 1 << (int)Button.B;
        }
        else
            foreach (var (from, what, how) in play)
                if (at >= from && at < from + how)
                {
                    // Another setting while it runs, such as =vibecast_remote:classic, for which how long does not count.
                    if (what[0] == '=') { if (Turns.Changed.Add(what)) { var (name, value) = (what[1..what.IndexOf(':')], what[(what.IndexOf(':') + 1)..]); Turns.Now[name] = value; core.Options(new Dictionary<string, string> { [name] = value }); } continue; }
                    // B@3 is the button of the third player.
                    if (what.IndexOf('@') is > 0 and var of && Enum.TryParse<Button>(what[..of], out var theirs)) { core.Held[what[of + 1] - '1'] = 1 << (int)theirs; continue; }
                    if (what[0] == 'T' && what.Split(',') is [var tx, var ty]) { core.Finger = (float.Parse(tx[1..]), float.Parse(ty), true); continue; }
                    if (what.Split(':') is ["L2" or "R2", var part])
                    {
                        var (t, far) = (core.Triggers[0], float.Parse(part));
                        core.Triggers[0] = what[0] == 'L' ? (far, t.R) : (t.L, far);
                        if (far > 0.305f) core.Held[0] |= 1 << (int)(what[0] == 'L' ? Button.L2 : Button.R2); // As a controller says it.
                        continue;
                    }
                    if (Enum.TryParse<Button>(what, out var b)) { core.Held[0] |= 1 << (int)b; continue; }
                    var s = core.Sticks[0];
                    var v = float.Parse(what[1..]);
                    core.Sticks[0] = what[0] switch { 'X' => s with { X = v }, 'Y' => s with { Y = v }, 'U' => s with { OtherX = v }, _ => s with { OtherY = v } };
                }
        for (var i = 1; i < 4 && core.Plugged >> i != 0; i++) (core.Held[i], core.Sticks[i]) = (core.Held[0], core.Sticks[0]);
    }

    // What Audio.cs does, with a sound card that takes the sound evenly in pieces of 10 ms.
    static (int Dry, int Dropped, double Low, double High) Buffer(double[] took, int[] heard, int n, double fps, int rate, int skip)
    {
        const double wanted = 0.045;
        var (time, due, waiting, level, ratio) = (0.0, 0.0, 0.0, wanted, 1.0);
        var (dry, dropped, low, high, card) = (0, 0, 9.0, 0.0, 0.0);
        for (var i = 0; i < n; i++)
        {
            var before = time;
            time = Math.Max(time, due);
            if (time - due > 1.5 / fps) due = time;
            due += 1 / fps;
            time += took[i] / 1000;
            for (; card + 0.01 <= time; card += 0.01) { waiting -= 0.01 * ratio; if (waiting < 0) waiting = 0; }
            if (heard[i] > 0)
            {
                if (waiting > wanted * 3) { if (i > skip) dropped++; }
                else
                {
                    if (waiting < 0.002) { if (i > skip) dry++; waiting += wanted; level = wanted; }
                    waiting += (double)heard[i] / rate;
                }
            }
            level += (waiting - level) * 0.05;
            ratio = 1 + Math.Clamp((level - wanted) / wanted, -1, 1) * 0.004;
            if (i > skip) (low, high) = (Math.Min(low, waiting), Math.Max(high, waiting));
        }
        return (dry, dropped, low, high);
    }

    // Moments of perfect silence of 2 to 200 ms in the middle of sound.
    static string Gaps(List<short> sound, int from, int rate)
    {
        var (gaps, run, loud) = (0, 0, 0);
        for (var i = from; i < sound.Count / 2; i++)
        {
            var quiet = Math.Abs((int)sound[i * 2]) <= 1 && Math.Abs((int)sound[i * 2 + 1]) <= 1;
            if (quiet) { run++; continue; }
            if (run > rate / 500 && run < rate / 5 && loud > rate / 100) gaps++;
            if (run > 0) loud = 0;
            run = 0;
            loud++;
        }
        return gaps.ToString();
    }

    static void Shot(string file, byte[] picture, int w, int h)
    {
        var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, picture, w * 4);
        if (file.EndsWith(".png"))
        {
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(b));
            using var all = File.Create(file);
            png.Save(all);
            return;
        }
        var jpg = new JpegBitmapEncoder { QualityLevel = 80 };
        jpg.Frames.Add(BitmapFrame.Create(new TransformedBitmap(b, new ScaleTransform(320.0 / w, 240.0 / h))));
        using var f = File.Create(file);
        jpg.Save(f);
    }

    static void Whole(string file, byte[] picture, int w, int h)
    {
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, picture, w * 4)));
        using var f = File.Create(file);
        png.Save(f);
    }

    static void Wave(string file, List<short> sound, int rate)
    {
        using var f = new BinaryWriter(File.Create(file));
        var size = sound.Count * 2;
        f.Write("RIFF"u8); f.Write(36 + size); f.Write("WAVEfmt "u8); f.Write(16); f.Write((short)1); f.Write((short)2); f.Write(rate); f.Write(rate * 4); f.Write((short)4); f.Write((short)16); f.Write("data"u8); f.Write(size);
        f.Write(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(sound)));
    }
}

/// <summary>What was changed while a game ran, and the settings that count since then.</summary>
internal static class Turns
{
    public static readonly HashSet<string> Changed = [];
    public static readonly Dictionary<string, string> Now = [];
}
