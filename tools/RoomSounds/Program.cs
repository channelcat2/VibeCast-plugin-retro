// Writes the sounds of the game room into files, without a window and without playing them: for listening to them one by one, and for measuring.
//   dotnet run --project tools/RoomSounds -- <a folder> [all] [visit] [tunes] [rooms] [a console such as snes, for only that one]
// "all" writes each sound with all its takes, and a table with how loud, how long and how bright each one is.
// "visit" writes a whole visit: along the shelf, a game into its console and back, as it is heard in the room.
// "tunes" writes all tunes of a console, as they are heard by somebody who walks along its shelf.
// "drives" writes what turns in each console while it is on, once around.
// "rooms" writes the background of each room.
// "device" plays some of them on the real sound output, so quietly that nobody hears it, to see that this works.
using System.IO;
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
        if (args.Contains("tunes")) foreach (var k in kits) Sung(folder, k);
        if (args.Contains("drives")) foreach (var k in kits) if (Ears.Turns(k) is { } d) { var s = Foley.Going(d); Write(Path.Combine(folder, $"drive_{k.Id}.wav"), s, 2, Making.Rate); Console.WriteLine($"{d}: {Making.Loudness([.. s.Where((_, i) => i % 2 == 0)]):0.0} dB, seam {Math.Abs(s[0] - s[^2]):0.00000}, usual step {Enumerable.Range(1, s.Length / 2 - 1).Average(i => Math.Abs(s[i * 2] - s[i * 2 - 2])):0.00000}"); }
        if (args.Contains("device")) Device(kits[0]);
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

    private static void Device(Kit k)
    {
        using var f = new Foley(Console.WriteLine, () => Foley.All);
        var names = Ears.Needed(k, In(k, false)).ToList();
        Console.WriteLine($"{f.State}, last error: {SDL.SDL3.SDL_GetError()}");
        SDL.SDL3.SDL_ClearError();
        f.Ready(names, "80s");
        Thread.Sleep(3500);
        foreach (var n in names) { f.Play(new(n, 0.004f, 0, 1, 0)); f.Tend(0.05, 0.1f, "80s"); Thread.Sleep(50); }
        Console.WriteLine(f.State);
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

    private static void Visit(string folder, Kit k)
    {
        var w = In(k, k.Blown);
        var (now, all, log) = (0.0, new List<(double At, Heard H)>(), new List<string>());
        var ears = new Ears(w, h => { all.Add((now, h)); log.Add($"{now,6:0.00} s  T {w.T:0.00}  {h.Name,-22} side {h.Side,5:0.00}  near {h.Near:0.00}  loud {h.Loud:0.00}  after {h.Wait:0.00}"); });
        const float step = 1 / 120f;
        void Wait(double seconds) { for (var t = 0.0; t < seconds; t += step) { w.Step(step); ears.Step(step); now += step; } }
        void Go(int by) { var to = w.Shelf.Places[Math.Clamp(w.Focus!.Index + by, 0, w.Shelf.Places.Count - 1)]; ears.Along(w.Focus, to); w.Look(to); }
        Wait(0.5);
        foreach (var by in new[] { 1, 1, 1, -1 }) { Go(by); Wait(0.55); }
        for (var i = 0; i < 9; i++) { Go(1); Wait(0.07); }
        Wait(0.8);
        Go(-10);
        Wait(1.2);
        while (w.T < w.End) { var was = w.T; w.T = Math.Min(w.End, w.T + step); ears.Moved(was, w.T); if (was < w.On && w.T >= w.On) ears.Tube(true); w.Step(step); ears.Step(step); now += step; }
        Wait(1.8);
        ears.Press(true); Wait(0.27); ears.Press(false); Wait(1.0);
        ears.PowerOff(); ears.Tube(false); Wait(0.3);
        w.Blow = false;
        var rate = 0.5f;
        while (w.T > 0) { var was = w.T; rate += (World.Homeward(w.T, false) - rate) * step * 9; w.T = Math.Max(0, w.T - rate * step); ears.Moved(was, w.T); w.Step(step); ears.Step(step); now += step; }
        Wait(1.0);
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
