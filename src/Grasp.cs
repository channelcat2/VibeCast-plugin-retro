using VibeCast.Core;
using System.Windows;
using System.Windows.Threading;

namespace VibeCast.Retro;

/// <summary>
/// How long a button is held that does something for as long as that. A key and a mouse button say when they go up, see <see cref="Up"/>. A controller
/// is asked. A remote only sends the same press again and again, so it has let go when no more of them come.
/// </summary>
/// <param name="pad">Whether the button is held on a controller now.</param>
/// <param name="matters">Whether what it holds is still there.</param>
/// <param name="letGo">It went up.</param>
internal sealed class Grasp(Func<bool> pad, Func<bool> matters, Action letGo)
{
    /// <summary>The first repeat of a remote comes later than all others.</summary>
    internal const int Silence = 750;
    private readonly DispatcherTimer _watch = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(20) };
    private Hand _by;
    private long _at;
    private bool _front;
    private bool _wired;

    /// <summary>The button went down, or a remote says once more that it is.</summary>
    /// <param name="by">Null for what is used now. A mouse is like a keyboard.</param>
    public void Down(Hand? by = null)
    {
        (_by, _at, _front) = (by ?? InHand.With, Environment.TickCount64, Front);
        if (!_wired) { _wired = true; _watch.Tick += (_, _) => { if (!matters() || Over(_by, Environment.TickCount64 - _at, _by == Hand.Controller && pad(), _front && !Front)) Up(); }; }
        _watch.Start();
    }

    private static bool Front => Application.Current?.Windows.OfType<Window>().Any(w => w.IsActive) ?? true;

    /// <summary>It isn't held any more.</summary>
    /// <param name="since">Milliseconds since the last press.</param>
    /// <param name="away">Another program came in front meanwhile. Then nobody tells VibeCast that a key goes up.</param>
    internal static bool Over(Hand by, long since, bool pad, bool away) => by switch
    {
        Hand.Controller => !pad,
        Hand.Remote => since > Silence,
        _ => away,
    };

    public void Up()
    {
        if (!_watch.IsEnabled) return;
        _watch.Stop();
        letGo();
    }
}
