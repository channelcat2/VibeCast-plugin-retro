using System.Runtime.InteropServices;

namespace VibeCast.Retro;

/// <summary>Gives memory back that is not in use any more. .NET would keep it until it is short of memory itself, but other programs may be long before.</summary>
internal static class Tidy
{
    private static int _coming;

    /// <summary>VIBECAST_RETRO_SHORT pretends that memory is short, for trying it on a computer that has plenty. It says after how many milliseconds what is slow to make again goes, otherwise after two minutes.</summary>
    private static readonly string? Pretend = Environment.GetEnvironmentVariable("VIBECAST_RETRO_SHORT");
    public static int Later { get; } = int.TryParse(Pretend, out var ms) ? ms : 120_000;

    /// <summary>In a moment, and beside everything else that runs: a game or a movement does not wait for it.</summary>
    /// <param name="calm">Nothing moves or sounds just then. So when the computer is short of memory it is done thoroughly, for which everything stands still for about a tenth of a second.</param>
    /// <param name="first">What else can go when the computer is short of memory.</param>
    public static async void Soon(int ms = 1500, Func<bool>? calm = null, Action? first = null)
    {
        if (calm is null && Interlocked.Exchange(ref _coming, 1) != 0) return;
        await Task.Delay(ms).ConfigureAwait(false);
        if (calm is null) { _coming = 0; GC.Collect(2, GCCollectionMode.Forced, blocking: false, compacting: false); }
        else if (Short(Promised()) && calm())
        {
            first?.Invoke();
            GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        }
    }

    private static int _pauses;
    private static long _thorough = long.MinValue / 2;

    /// <summary>
    /// A game was paused. When the computer is short of memory, what is easy to find goes beside everything else once the menu has come up. The thorough way,
    /// for which everything stands still for up to a quarter of a second, waits until nobody moves in the menu.
    /// </summary>
    /// <param name="paused">It still is, and nothing else needs to go on.</param>
    /// <param name="idle">For how long nobody has pressed anything.</param>
    public static async void WhilePaused(Func<bool> paused, Func<TimeSpan> idle)
    {
        var (turn, began) = (Interlocked.Increment(ref _pauses), Environment.TickCount64);
        await Task.Delay(1500).ConfigureAwait(false);
        if (turn != Volatile.Read(ref _pauses) || !paused() || !Short(Promised())) return;
        GC.Collect(2, GCCollectionMode.Forced, blocking: false, compacting: false);
        for (; turn == Volatile.Read(ref _pauses) && paused(); await Task.Delay(250).ConfigureAwait(false))
        {
            var now = Environment.TickCount64;
            if (!Thorough(Promised(), now - began, idle().TotalMilliseconds, now - Volatile.Read(ref _thorough))) continue;
            Volatile.Write(ref _thorough, now);
            GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            return;
        }
    }

    /// <summary>Whether everything may stand still now. All times are in milliseconds.</summary>
    /// <param name="paused">How long the game has been.</param>
    /// <param name="idle">Since somebody last pressed something.</param>
    /// <param name="since">The last time.</param>
    internal static bool Thorough((long Used, long All) promised, double paused, double idle, double since) =>
        promised.All > 0 && promised.Used > promised.All * 0.95 ? since > 60_000 && (idle > 1000 || paused > 5000) // Programs are about to crash, which is worse than a short stop.
        : Short(promised) && paused > 10_000 && idle > 1500 && since > 600_000;

    /// <summary>Windows gives no more memory to any program once it has promised all that it has, however much of it is free. Then programs crash.</summary>
    internal static bool Short((long Used, long All) promised) => promised.All > 0 && promised.Used > promised.All * 0.8;

    private static (long Used, long All) Promised()
    {
        if (Pretend is not null) return (1, 1);
        var m = new Status { Length = (uint)Marshal.SizeOf<Status>() };
        return GlobalMemoryStatusEx(ref m) ? ((long)(m.PageTotal - m.PageLeft), (long)m.PageTotal) : default;
    }

    [StructLayout(LayoutKind.Sequential)] private struct Status { public uint Length, Load; public ulong Total, Left, PageTotal, PageLeft, OwnTotal, OwnLeft, Extended; }
    [DllImport("kernel32")] private static extern bool GlobalMemoryStatusEx(ref Status status);
}
