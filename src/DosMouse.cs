namespace VibeCast.Retro;

/// <summary>
/// Moves the mouse of a DOS game with the right stick, and clicks with the triggers. The emulator has the keys of many known games for a controller.
/// What it uses there stays as it is: then a shoulder button clicks, or the stick is left to the game.
/// </summary>
internal sealed class DosMouse
{
    /// <summary>What <see cref="GameSettings.Aim"/> can be. Null is for whatever fits the game.</summary>
    public const string Mouse = "mouse", Keys = "keys";
    private const uint Joypad = 1, Analog = 5;
    /// <summary>How far it goes in a second with the stick pushed all the way. A screen is 640 wide for the mouse of nearly every game.</summary>
    private const float Fastest = 800;
    private float _restX, _restY;

    /// <summary>What a button does in a game the emulator doesn't know. Few games need these keys, and they are on the keyboard on the screen too.</summary>
    private static bool Free(IReadOnlyDictionary<(uint Device, uint Index, uint Id), string> named, uint device, uint index, uint id, string usual) =>
        !named.TryGetValue((device, index, id), out var does) || does == usual;

    /// <summary>Whether the stick moves the mouse, and the buttons that click.</summary>
    /// <param name="named">What the emulator says that the first controller does.</param>
    public static (bool Moves, Button? Left, Button? Right) Of(string? aim, IReadOnlyDictionary<(uint Device, uint Index, uint Id), string> named)
    {
        if (aim == Mouse) return (true, Button.R2, Button.L2);
        if (aim == Keys || !Free(named, Analog, 1, 0, "Keyboard Home/End") || !Free(named, Analog, 1, 1, "Keyboard Page-Up/Page-Down")) return default;
        Button? First(params (Button Button, string Usual)[] all)
        {
            foreach (var (b, usual) in all) if (Free(named, Joypad, 0, (uint)b, usual)) return b;
            return null;
        }
        return (true, First((Button.R2, "Keyboard 4"), (Button.R, "Keyboard 2")), First((Button.L2, "Keyboard 3"), (Button.L, "Keyboard 1")));
    }

    /// <summary>Takes the stick and the buttons away from the game, and says how the mouse moved since the last picture.</summary>
    public (int X, int Y, bool Left, bool Right) Look(ref int held, ref (float X, float Y, float OtherX, float OtherY) stick, string? aim, IReadOnlyDictionary<(uint Device, uint Index, uint Id), string> named, double fps)
    {
        var (moves, left, right) = Of(aim, named);
        if (!moves) { (_restX, _restY) = (0, 0); return default; }
        bool Take(ref int held, Button? b)
        {
            if (b is not { } a || (held & 1 << (int)a) == 0) return false;
            held &= ~(1 << (int)a);
            return true;
        }
        var clicks = (Take(ref held, left), Take(ref held, right));
        var (x, y) = (stick.OtherX, stick.OtherY);
        (stick.OtherX, stick.OtherY) = (0, 0);
        // A small push goes slowly, to hit small things, and twice as far gives four times the pace.
        var far = Math.Min(1, MathF.Sqrt(x * x + y * y));
        var pace = far * Fastest / (float)Math.Clamp(fps, 20, 240);
        // Slowly pushed, the stick moves by less than a point each time, so the rest is kept.
        (_restX, _restY) = far == 0 ? (0, 0) : (_restX + x * pace, _restY + y * pace);
        var (wholeX, wholeY) = ((int)_restX, (int)_restY);
        (_restX, _restY) = (_restX - wholeX, _restY - wholeY);
        return (wholeX, wholeY, clicks.Item1, clicks.Item2);
    }
}
