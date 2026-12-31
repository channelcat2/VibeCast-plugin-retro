using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace VibeCast.Retro;

/// <summary>How hard the computer worked for a game during some seconds. What nobody could tell is less than 0.</summary>
/// <param name="At">When these seconds were over, since the game began.</param>
/// <param name="Ran">For how many seconds of the time since the look before the game ran. The rest it was paused, or had not begun.</param>
/// <param name="Of">And how long that was. What the threads and programs did is told in parts of this.</param>
/// <param name="Took">ms for a picture, as the game's loop counts it.</param>
/// <param name="Steps">Steps of the console in a second in which it ran. Fewer than it should have means that the game was slow.</param>
/// <param name="Draws">How much of the time the emulator's first thread was busy, in %. It hands the pictures to the graphics card.</param>
/// <param name="Others">The same for its other threads that did most, the busiest first. One near 100 is what holds the game up; when none is, they waited.</param>
/// <param name="Ours">VibeCast itself, in % of one core.</param>
/// <param name="Whole">All programs, in % of all cores.</param>
/// <param name="Speed">The processor's clock, in % of what it is sold with. More than 100 when it has turned itself up.</param>
/// <param name="Clock">The graphics card's, in MHz.</param>
/// <param name="Busy">The graphics card, in %.</param>
/// <param name="State">Its power state: 0 is the fastest, 8 and more are for a desktop.</param>
/// <param name="Held">Why it runs no faster, as the bits that NVIDIA has for it.</param>
/// <param name="Fetched">Pages of memory a second that had to come from the disk.</param>
/// <param name="Free">MB that Windows can still promise to programs.</param>
internal readonly record struct Effort(double At, double Ran, double Of, double Took, double Steps, double Draws, double[] Others, double Ours, double Whole, double Speed, int Clock, int Busy, int State, long Held, double Fetched, long Free)
{
    public override string ToString()
    {
        static string Or(double v, string how) => v < 0 ? "?" : v.ToString(how, CultureInfo.InvariantCulture);
        return $"{Or(At, "0")} s, running {Or(Ran, "0.0")} of {Or(Of, "0.0")} s: {Or(Took, "0.0")} ms a picture, {Or(Steps, "0.0")} steps a second, emulator's first thread {Or(Draws, "0")} % and others {(Others.Length == 0 ? "?" : string.Join(", ", Others.Select(o => Or(o, "0"))))} %, VibeCast {Or(Ours, "0")} %, "
            + $"processor {Or(Whole, "0")} % at {Or(Speed, "0")} % of its clock, graphics card {Or(Busy, "0")} % at {Or(Clock, "0")} MHz in state {Or(State, "0")}{(Held > 0 ? $" held by {Held:X}" : "")}, {Or(Fetched, "0")} pages a second from the disk, {Or(Free, "0")} MB left";
    }
}

/// <summary>
/// Looks every few seconds what a game in a program of its own needs, for the log: a slow game can't be understood from how long its pictures took, as an
/// emulator that works and one that waits take equally long. It has a thread of its own, so that the game never waits for it, and only asks: nothing is set.
/// </summary>
internal sealed class Efforts : IDisposable
{
    private const int Every = 5000, Most = 720; // An hour. Then the oldest go.
    private readonly ManualResetEvent _over = new(false);
    private readonly Func<(int Program, long Pictures, long Steps, long Worked, long Went)> _game;
    private readonly List<Effort> _all = [];
    private string? _trouble;
    private readonly string _library;
    private string? _file;
    private bool _read; // Once is enough, also when it could not be read.

    /// <param name="library">The file of the emulator, of which the log tells exactly which one it was.</param>
    /// <param name="game">The number of the emulator's program, how many pictures and steps there were, how many microseconds the pictures took, and for how many it ran.</param>
    public Efforts(string library, Func<(int Program, long Pictures, long Steps, long Worked, long Went)> game)
    {
        (_library, _game) = (library, game);
        // Without it there is less in the log, and the game goes on.
        try { new Thread(Work) { IsBackground = true, Name = "Efforts", Priority = ThreadPriority.BelowNormal }.Start(); }
        catch (Exception e) when (e is OutOfMemoryException or ThreadStartException) { _trouble = e.Message; }
    }

    /// <summary>The thread ends by itself, at once or after the look it is at, and nobody waits for that.</summary>
    public void Dispose() => _over.Set();

    public override string ToString()
    {
        lock (_all) return Told(_all) + (_file is null ? "" : $"; emulator {_file}") + (_trouble is null ? "" : $" (not everything could be told: {_trouble})");
    }

    /// <summary>The usual one, which has half of them on each side, and the slowest: each as it was, for what belongs together must stay together.</summary>
    internal static string Told(IReadOnlyList<Effort> all)
    {
        if (all.Count == 0) return "too short to tell what it needed";
        var sorted = all.OrderBy(e => e.Took).ToList();
        return $"looked {all.Count} times, usual at {sorted[(sorted.Count - 1) / 2]}; slowest at {string.Join("; at ", sorted.AsEnumerable().Reverse().Take(3))}";
    }

    /// <summary>One part that fails takes none of the others with it, and never the game: what a thread throws would end all of VibeCast.</summary>
    private void Try(Action what)
    {
        try { what(); }
        catch (Exception e) { lock (_all) _trouble ??= e.Message; }
    }

    private void Work()
    {
        var (query, clock, whole, fetched, card) = ((nint)0, (nint)0, (nint)0, (nint)0, (nint)0);
        Try(() => card = Card());
        Try(() =>
        {
            if (PdhOpenQueryW(null, 0, out query) != 0) { query = 0; return; }
            _ = PdhAddEnglishCounterW(query, @"\Processor Information(_Total)\% Processor Performance", 0, out clock);
            _ = PdhAddEnglishCounterW(query, @"\Processor Information(_Total)\% Processor Time", 0, out whole);
            _ = PdhAddEnglishCounterW(query, @"\Memory\Pages Input/sec", 0, out fetched);
            _ = PdhCollectQueryData(query);
        });
        var since = Stopwatch.StartNew();
        (double At, (int Program, long Pictures, long Steps, long Worked, long Went) Game, List<(int Id, TimeSpan Took)> Threads, TimeSpan Ours) Look() => (since.Elapsed.TotalSeconds, _game(), Threads(_game().Program), Ours());
        var last = (At: 0.0, Game: (Program: 0, Pictures: 0L, Steps: 0L, Worked: 0L, Went: 0L), Threads: new List<(int Id, TimeSpan Took)>(), Ours: TimeSpan.Zero);
        Try(() => last = Look());
        while (!_over.WaitOne(Every))
        {
            Try(() =>
            {
                var (before, now) = (last, Look());
                last = now;
                if (query != 0) _ = PdhCollectQueryData(query);
                var (pictures, passed, ran) = (now.Game.Pictures - before.Game.Pictures, now.At - before.At, (now.Game.Went - before.Game.Went) / 1e6);
                // While a game is paused there is nothing to tell.
                if (pictures <= 0 || now.Game.Program != before.Game.Program) return;
                double Share(TimeSpan more) => 100 * more.TotalSeconds / passed;
                var shares = now.Threads.Select(t => Share(t.Took - before.Threads.FirstOrDefault(b => b.Id == t.Id).Took)).ToList();
                var (mhz, busy, state, held) = Asked(card);
                var one = new Effort(now.At, ran, passed, (now.Game.Worked - before.Game.Worked) / 1000.0 / pictures, ran > 0 ? (now.Game.Steps - before.Game.Steps) / ran : -1, shares.Count > 0 ? shares[0] : -1,
                    [.. shares.Skip(1).OrderDescending().Take(4)], Share(now.Ours - before.Ours), Value(whole), Value(clock), mhz, busy, state, held, Value(fetched), Left());
                lock (_all)
                {
                    if (_all.Count == Most) _all.RemoveAt(0);
                    _all.Add(one);
                }
            });
            if (!_read) { _read = true; Try(() => { var file = File(_library); lock (_all) _file = file; }); } // Not while the game begins.
        }
        if (query != 0) Try(() => _ = PdhCloseQuery(query));
    }

    /// <summary>The name of a file, and the beginning of its SHA-256, which says exactly which one it is.</summary>
    internal static string File(string path)
    {
        using var file = System.IO.File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return $"{Path.GetFileName(path)} {Convert.ToHexString(SHA256.HashData(file))[..12]}";
    }

    /// <summary>What each thread of a program took until now, the first one first. Empty when it is gone.</summary>
    private static List<(int Id, TimeSpan Took)> Threads(int program)
    {
        var all = new List<(int Id, TimeSpan Took, DateTime Began)>();
        if (program == 0) return [];
        try
        {
            using var p = Process.GetProcessById(program);
            foreach (ProcessThread t in p.Threads)
                using (t)
                    try { all.Add((t.Id, t.TotalProcessorTime, t.StartTime)); }
                    catch (Exception e) when (e is Win32Exception or InvalidOperationException) { } // It has just ended.
        }
        catch (Exception e) when (e is ArgumentException or Win32Exception or InvalidOperationException) { return []; }
        return [.. all.OrderBy(t => t.Began).Select(t => (t.Id, t.Took))];
    }

    private static TimeSpan Ours() { using var p = Process.GetCurrentProcess(); return p.TotalProcessorTime; }

    private static double Value(nint counter) => counter != 0 && PdhGetFormattedCounterValue(counter, 0x200, out _, out var v) == 0 && v.Status <= 1 ? v.Value : -1; // 0x200: as a double. 0 and 1: it is good.

    private static long Left()
    {
        var m = new Status { Length = (uint)Marshal.SizeOf<Status>() };
        return GlobalMemoryStatusEx(ref m) ? (long)(m.PageLeft >> 20) : -1;
    }

    /// <summary>The first card of NVIDIA, or 0. Its library comes with the driver and lets everybody ask.</summary>
    private static nint Card()
    {
        try { return nvmlInit_v2() == 0 && nvmlDeviceGetHandleByIndex_v2(0, out var card) == 0 ? card : 0; }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { return 0; }
    }

    private static (int Clock, int Busy, int State, long Held) Asked(nint card)
    {
        if (card == 0) return (-1, -1, -1, -1);
        try
        {
            return (nvmlDeviceGetClockInfo(card, 0, out var mhz) == 0 ? (int)mhz : -1, nvmlDeviceGetUtilizationRates(card, out var use) == 0 ? (int)use.Card : -1,
                nvmlDeviceGetPerformanceState(card, out var state) == 0 ? state : -1, nvmlDeviceGetCurrentClocksThrottleReasons(card, out var held) == 0 ? (long)held : -1);
        }
        catch (EntryPointNotFoundException) { return (-1, -1, -1, -1); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct Status { public uint Length, Load; public ulong Total, Left, PageTotal, PageLeft, OwnTotal, OwnLeft, Extended; }
    [StructLayout(LayoutKind.Sequential)] private struct Counted { public uint Status; public double Value; }
    [StructLayout(LayoutKind.Sequential)] private struct Use { public uint Card, Memory; }
    [DllImport("kernel32")] private static extern bool GlobalMemoryStatusEx(ref Status status);
    [DllImport("pdh", CharSet = CharSet.Unicode)] private static extern uint PdhOpenQueryW(string? source, nint user, out nint query);
    [DllImport("pdh", CharSet = CharSet.Unicode)] private static extern uint PdhAddEnglishCounterW(nint query, string path, nint user, out nint counter);
    [DllImport("pdh")] private static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh")] private static extern uint PdhGetFormattedCounterValue(nint counter, uint format, out uint type, out Counted value);
    [DllImport("pdh")] private static extern uint PdhCloseQuery(nint query);
    [DllImport("nvml"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlInit_v2();
    [DllImport("nvml"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out nint card);
    [DllImport("nvml"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlDeviceGetClockInfo(nint card, int kind, out uint clock);
    [DllImport("nvml"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlDeviceGetUtilizationRates(nint card, out Use use);
    [DllImport("nvml"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlDeviceGetPerformanceState(nint card, out int state);
    [DllImport("nvml"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlDeviceGetCurrentClocksThrottleReasons(nint card, out ulong reasons);
}
