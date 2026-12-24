// Writes the sounds of the game room into files, without a window and without playing them: for listening to them one by one, and for measuring.
//   dotnet run --project tools/RoomSounds -- <a folder> [all] [visit] [tunes] [rooms] [a console such as snes, for only that one]
// "all" writes each sound with all its takes, and a table with how loud, how long and how bright each one is.
// "visit" writes a whole visit: along the shelf, a game into its console and back, as it is heard in the room.
// "tunes" writes all tunes of a console, as they are heard by somebody who walks along its shelf.
// "drives" writes what turns in each console while it is on, once around.
// "rooms" writes the background of each room.
// "headphones" writes the same visit as it is heard on headphones, with "less" or "more" of the room on request.
// "themes" writes a visit on headphones in each theme, and one that goes through all of them, with a table of what each place does to a click.
// "head" writes what the head model does to a sound from many directions, for measuring.
// "device" plays some of them on the real sound output, so quietly that nobody hears it, to see that this works. With "worn" as on headphones, while memory is used up as fast as it can be, and with "switch" they are put on and taken off all the time.
using System.IO;
using System.Numerics;
using VibeCast.Retro;
using VibeCast.Retro.Room;

internal static class Program
{
    private static void Main(string[] args)
    {
        var folder = Directory.CreateDirectory(args[0]).FullName;
        var kits = Kit.All.Values.Where(k => !args.Skip(1).Any(Kit.All.ContainsKey) || args.Contains(k.Id)).ToList();
        if (args.Contains("all")) All(folder, kits);
        if (args.Contains("visit")) Parallel.ForEach(kits, new() { MaxDegreeOfParallelism = 6 }, k => Visit(folder, k));
        if (args.Contains("headphones")) foreach (var k in kits) foreach (var (name, around) in new[] { ("", 1f), ("less", 0.65f), ("more", 1.5f) }) if (name == "" || args.Contains(name)) Visit(folder, k, new Placer(around), name);
        if (args.Contains("themes")) Themes(folder, kits[0]);
        if (args.Contains("head")) Heads(folder);
        if (args.Contains("tunes")) foreach (var k in kits) Sung(folder, k);
        if (args.Contains("drives")) foreach (var k in kits) if (Ears.Turns(k) is { } d) { var s = Foley.Going(d); Write(Path.Combine(folder, $"drive_{k.Id}.wav"), s, 2, Making.Rate); Console.WriteLine($"{d}: {Making.Loudness([.. s.Where((_, i) => i % 2 == 0)]):0.0} dB, seam {Math.Abs(s[0] - s[^2]):0.00000}, usual step {Enumerable.Range(1, s.Length / 2 - 1).Average(i => Math.Abs(s[i * 2] - s[i * 2 - 2])):0.00000}"); }
        if (args.Contains("device")) Device(kits[0], args.Contains("worn"), args.Contains("switch"));
        if (args.Contains("rooms")) foreach (var e in Era.All) { var s = Quiet.Of(e.Id); Write(Path.Combine(folder, $"room_{e.Id}.wav"), [.. s.Select(v => v / 32768f)], 2, Quiet.Rate); }
    }

    private static void Sung(string folder, Kit k)
    {
        foreach (var (tune, i) in Tunes.For(k.Id).Select((t, i) => (t, i)))
        {
            const double pace = 0.24;
            var mix = new float[(int)((tune.Notes.Length * pace + 1) * Making.Rate) * 2];
            for (var n = 0; n < tune.Notes.Length; n++)
            {
                var one = Foley.Mix(Foley.Finished("note:" + tune.Notes[n], 0), new("", 1, 0.12f, 1, 0));
                var from = (int)((0.1 + n * pace) * Making.Rate) * 2;
                for (var at = 0; at < one.Length && from + at < mix.Length; at++) mix[from + at] += one[at];
            }
            Write(Path.Combine(folder, $"tune_{k.Id}_{Tunes.Games[k.Id][i].Tune}.wav"), mix, 2, Making.Rate);
            Console.WriteLine($"{k.Id}: {tune.Name}, from {Tunes.Games[k.Id][i].Game}, {tune.Notes.Length} notes, peak {mix.Max(Math.Abs):0.000}");
        }
    }

    private static void Device(Kit k, bool worn, bool change)
    {
        using var f = new Foley(Console.WriteLine, () => Foley.All, _ => worn && !(change && Environment.TickCount64 / 2000 % 2 == 1) ? Output.On : Output.Off);
        Console.WriteLine($"{Output.Last}");
        var w = In(k, false);
        var names = Ears.Needed(k, In(k, false)).ToList();
        Console.WriteLine($"{f.State}, last error: {SDL.SDL3.SDL_GetError()}");
        SDL.SDL3.SDL_ClearError();
        f.Ready(names, "80s");
        Thread.Sleep(3500);
        var end = false;
        var litter = new Thread(() => { var kept = new List<byte[]>(); while (!end) { kept.Add(new byte[2000]); if (kept.Count > 60000) kept.Clear(); } });
        if (worn) litter.Start();
        foreach (var n in names.Concat(worn ? names : [])) { f.Follow(0.05, w, "80s"); f.Play(new(n, 0.004f, 0, 1, 0)); f.Tend(0.05, 0.1f, "80s"); Thread.Sleep(50); }
        end = true;
        Console.WriteLine($"{f.State}, {GC.CollectionCount(0)}, {GC.CollectionCount(1)} and {GC.CollectionCount(2)} garbage collections");
        Thread.Sleep(3500);
        Console.WriteLine(f.State);
        for (var i = 0; i < 70; i++) { f.Tend(0.1, 0, "80s"); Thread.Sleep(20); }
        Console.WriteLine(f.State);
        f.Play(new(names[0], 0.004f, 0, 1, 0)); // Out of its rest.
        Thread.Sleep(1500);
        Console.WriteLine(f.State);
        Console.WriteLine($"{names.Count} sounds went to the sound output, last error: {SDL.SDL3.SDL_GetError()}");
    }

    private static World In(Kit k, bool blow)
    {
        var shelf = new Shelf(GameSystem.All.Where(s => s.Id == k.Id).SelectMany(s => Facts.Of(s).Games.Take(60).Select(f => Game.Example(s, f.Key)).DistinctBy(g => g.Id)));
        var w = new World(null!, shelf, null!) { Wide = 0, Life = 0 };
        w.Look(shelf.Places[3]);
        for (var i = 0; i < 600; i++) w.Step(1 / 60f);
        w.Blow = blow;
        return w;
    }

    private static void All(string folder, List<Kit> kits)
    {
        var names = kits.SelectMany(k => Ears.Needed(k, In(k, k.Blown))).Distinct().Order().ToList();
        var lines = new string[names.Count];
        Parallel.For(0, names.Count, new() { MaxDegreeOfParallelism = 6 }, i =>
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var takes = Enumerable.Range(0, Noises.Takes).Select(t => Noises.Make(names[i], t)).ToList();
            var took = clock.Elapsed.TotalMilliseconds / Noises.Takes;
            var gap = new float[Making.Rate / 4];
            Write(Path.Combine(folder, names[i].Replace(':', '_') + ".wav"), [.. takes.SelectMany(t => t.Concat(gap))], 1, Making.Rate);
            var s = takes[0];
            // Where half of its strength is below, and when its loudest moment is.
            double all = s.Sum(v => (double)v * v), low = 0, seen = 0;
            for (var k = 1; k < s.Length; k++) { var d = s[k] - s[k - 1]; low += d * d; }
            var most = s.Max(Math.Abs);
            var peak = Array.FindIndex(s, v => Math.Abs(v) == most);
            var end = s.Length - 1;
            while (end > 0 && seen < all * 0.001) { seen += s[end] * s[end]; end--; }
            lines[i] = $"{names[i],-22} {Making.Loudness(s),6:0.0} dB  peak {s.Max(Math.Abs),4:0.00} at {peak * 1000 / Making.Rate,4} ms  lasts {end * 1000 / Making.Rate,4} of {s.Length * 1000 / Making.Rate,4} ms  bright {Math.Sqrt(low / all) * Making.Rate / Math.Tau,5:0} Hz  first {Math.Abs(s[0]):0.0000}  last {Math.Abs(s[^1]):0.0000}  {took,4:0} ms to make";
        });
        File.WriteAllLines(Path.Combine(folder, "sounds.txt"), lines);
        foreach (var l in lines) Console.WriteLine(l);
    }

    private static void Themes(string folder, Kit k)
    {
        Console.WriteLine($"{"",-10} {"all",6} {"straight",9} {"walls",7} {"after 80 ms",12} {"quiet after",12} {"alike",6} {"bright",7}");
        foreach (var e in Era.All)
        {
            var click = new float[480];
            click[0] = 1;
            var p = new Phones();
            p.Listen(new Eye { At = new(1.4f, 1.1f, 0.65f), To = new(1.4f, 1.1f, -0.55f) }, Hall.Of(e.Id));
            p.Begin(click, new Vector3(1.6f, 1.0f, -0.5f), 0.5f);
            var to = new float[Phones.Block * 2 * 1200];
            p.Next(to);
            Write(Path.Combine(folder, $"click_{e.Id}.wav"), to, 2, Making.Rate);
            double Power(double from, double until) { var s = 0.0; for (var i = (int)(from * Making.Rate) * 2; i < Math.Min(to.Length, until * Making.Rate * 2); i++) s += to[i] * (double)to[i]; return s; }
            double Db(double v) => 10 * Math.Log10(v + 1e-20);
            // The first way of all is over after 2 ms.
            var (all, straight) = (Power(0, 9), Power(0, 0.0022));
            var end = 0.0;
            while (Power(end, 9) > all * 1e-6) end += 0.01;
            // How alike both ears are after the first way, and how high the middle of it is.
            double lr = 0, ll = 0, rr = 0, steps = 0;
            for (var i = 220; i < to.Length; i += 2) { lr += to[i] * to[i + 1]; ll += to[i] * to[i]; rr += to[i + 1] * to[i + 1]; var d = to[i] - to[i - 2]; steps += d * d; }
            Console.WriteLine($"{e.Id,-10} {Db(all),6:0.0} {Db(straight),9:0.0} {Db(Power(0.0022, 0.08) / straight),7:0.0} {Db(Power(0.08, 9) / straight),12:0.0} {end,10:0.00} s {lr / Math.Sqrt(ll * rr),6:0.00} {Math.Sqrt(steps / ll) * Making.Rate / Math.Tau,5:0} Hz");
            Visit(folder, k, new Placer(), "_" + e.Id, _ => e.Id);
        }
        Visit(folder, k, new Placer(), "_tour", t => Hall.All.Keys.ElementAt((int)(t / 2) % Hall.All.Count));
    }

    /// <summary>One click from each direction: the head alone, and then everything as it is played.</summary>
    private static void Heads(string folder)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var head = HeadModel.One;
        Console.WriteLine($"the head took {clock.ElapsedMilliseconds} ms to make");
        using var o = new StreamWriter(Path.Combine(folder, "head.csv"));
        var taps = new float[HeadModel.Taps];
        for (var el = -60; el <= 75; el += 15) for (var az = 0; az < 360; az += 15) for (var ear = 0; ear < 2; ear++)
        {
            var (a, e) = (az * Math.PI / 180, el * Math.PI / 180);
            var late = head.Hear(new((float)(Math.Sin(a) * Math.Cos(e)), (float)Math.Sin(e), (float)(Math.Cos(a) * Math.Cos(e))), ear, taps);
            o.WriteLine(FormattableString.Invariant($"{az},{el},{ear},{late},") + string.Join(',', taps.Select(t => t.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        }
        var click = new float[Making.Rate / 100];
        click[0] = 1;
        foreach (var az in new[] { 0, 10, 20, 30 })
        {
            var p = new Phones();
            p.Listen(new Eye { At = new(1.4f, 1.1f, 0.65f), To = new(1.4f, 1.1f, -0.55f) }, Hall.Of(""));
            p.Begin(click, new Vector3(1.4f + 1.2f * MathF.Sin(az * MathF.PI / 180), 1.1f, 0.65f - 1.2f * MathF.Cos(az * MathF.PI / 180)), 1);
            var to = new float[Phones.Block * 2 * 300];
            p.Next(to);
            Write(Path.Combine(folder, $"click_{az}.wav"), to, 2, Making.Rate);
        }
        // How long it takes while as much is heard as can be.
        var busy = new Phones();
        var noise = new float[Making.Rate * 3];
        for (var i = 0; i < noise.Length; i++) noise[i] = 0.01f * (Random.Shared.NextSingle() - 0.5f);
        for (var i = 0; i < 14; i++) busy.Begin(noise, new(i * 0.1f, 1, 0), 1);
        var piece = new float[Phones.Block * 2];
        for (var n = 0; n < 200; n++) busy.Next(piece);
        clock.Restart();
        for (var n = 0; n < 500; n++) { if (n % 6 == 0) busy.Listen(new Eye { At = new(n * 0.01f, 1, 1), To = new(n * 0.01f, 1, 0) }, Hall.Of("")); busy.Next(piece); }
        Console.WriteLine($"14 at once that all move: {clock.Elapsed.TotalMilliseconds / (500.0 * Phones.Block / Making.Rate * 1000) * 100:0.0} % of one processor core");
    }

    private static void Visit(string folder, Kit k, Placer? placer = null, string way = "", Func<double, string>? where = null)
    {
        // Always the same tune, so that two visits can be compared.
        var chance = new Random(7);
        var w = In(k, k.Blown);
        const float step = 1 / 120f;
        var (now, all, log) = (0.0, new List<(double At, Heard H)>(), new List<string>());
        var (room, worn, turns) = (Skin.All[0].For(k).Id, new List<float>(), Ears.Turns(k) is { } d ? new Foley.Take(Foley.Bare(d), []) : null);
        var outside = new Dictionary<string, (short[], float[], float[])>();
        // As the game room does for each picture, and what is heard until the next one.
        void Hear()
        {
            if (placer is null) return;
            room = where?.Invoke(now) ?? room;
            if (!outside.TryGetValue(room, out var air)) outside[room] = air = Foley.Apart(Quiet.Of(room));
            placer.Outside(air, 1);
            placer.Runs(w.Turning && w.T > 0 ? turns : null, 0.5f);
            placer.Follow(step, w, room);
            var piece = new float[Phones.Block * 2];
            while (worn.Count / 2 < now * Making.Rate) { placer.Room.Next(piece); worn.AddRange(piece); }
        }
        var ears = new Ears(w, h => { all.Add((now, h)); placer?.Play(Foley.Finished(h.Name, (all.Count - 1) % Noises.Takes), h, 1); log.Add($"{now,6:0.00} s  T {w.T:0.00}  {h.Name,-22} side {h.Side,5:0.00}  near {h.Near:0.00}  loud {h.Loud:0.00}  after {h.Wait:0.00}"); }, chance);
        void Wait(double seconds) { for (var t = 0.0; t < seconds; t += step) { w.Step(step); ears.Step(step); now += step; Hear(); } }
        void Go(int by) { var to = w.Shelf.Places[Math.Clamp(w.Focus!.Index + by, 0, w.Shelf.Places.Count - 1)]; ears.Along(w.Focus, to); w.Look(to); }
        Wait(0.5);
        foreach (var by in new[] { 1, 1, 1, -1 }) { Go(by); Wait(0.55); }
        for (var i = 0; i < 9; i++) { Go(1); Wait(0.07); }
        Wait(0.8);
        Go(-10);
        Wait(1.2);
        while (w.T < w.End) { var was = w.T; w.T = Math.Min(w.End, w.T + step); ears.Moved(was, w.T); if (was < w.On && w.T >= w.On) ears.Tube(true); w.Step(step); ears.Step(step); now += step; Hear(); }
        Wait(1.8);
        ears.Press(true); Wait(0.27); ears.Press(false); Wait(1.0);
        ears.PowerOff(); ears.Tube(false); Wait(0.3);
        w.Blow = false;
        var rate = 0.5f;
        while (w.T > 0) { var was = w.T; rate += (World.Homeward(w.T, false) - rate) * step * 9; w.T = Math.Max(0, w.T - rate * step); ears.Moved(was, w.T); w.Step(step); ears.Step(step); now += step; Hear(); }
        Wait(1.0);
        if (placer is not null)
        {
            Write(Path.Combine(folder, $"headphones{way}_{k.Id}.wav"), [.. worn], 2, Making.Rate);
            Console.WriteLine($"{k.Id} on headphones {way}: peak {worn.Max(Math.Abs):0.00}");
            return;
        }
        var mix = new float[(int)(now * Making.Rate) * 2 + Making.Rate];
        var n = 0;
        foreach (var (at, h) in all)
        {
            var one = Foley.Mix(Foley.Finished(h.Name, n++ % Noises.Takes), h);
            var from = (int)(at * Making.Rate) * 2;
            for (var i = 0; i < one.Length && from + i < mix.Length; i++) mix[from + i] += one[i];
        }
        var quiet = Quiet.Of(Skin.All[0].For(k).Id);
        for (var i = 0; i < mix.Length; i++) mix[i] += quiet[i / 4 * 2 + i % 2] / 32768f;
        Write(Path.Combine(folder, $"visit_{k.Id}.wav"), mix, 2, Making.Rate);
        lock (folder) { File.WriteAllLines(Path.Combine(folder, $"visit_{k.Id}.txt"), log); Console.WriteLine($"{k.Id}: {now:0.0} s, peak {mix.Max(Math.Abs):0.00}, {all.Count} sounds"); }
    }

    private static void Write(string file, float[] s, short sides, int rate)
    {
        using var o = new BinaryWriter(File.Create(file));
        o.Write("RIFF"u8); o.Write(36 + s.Length * 2); o.Write("WAVEfmt "u8); o.Write(16); o.Write((short)1); o.Write(sides); o.Write(rate); o.Write(rate * sides * 2); o.Write((short)(sides * 2)); o.Write((short)16); o.Write("data"u8); o.Write(s.Length * 2);
        foreach (var v in s) o.Write((short)(Math.Clamp(v, -1, 1) * 32767));
    }
}
