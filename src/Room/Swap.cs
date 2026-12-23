namespace VibeCast.Retro.Room;

// The manual and the cartridge or the disc change places: while one goes back into the box, the other comes out of it. Each has its own time, and as nothing
// else says where they are, a swap can turn around at any moment. All that is needed is that the two are never both in the same place.
internal sealed partial class World
{
    /// <summary>How fast the two times run just now.</summary>
    private float _reading, _freeing;
    /// <summary>How straight the manual comes out of the box: all the way in a swap, where it leaves room for the other one.</summary>
    internal Spring _swap;
    /// <summary>One is wanted while the other is not back yet.</summary>
    private bool Swaps => !Over && (Reads && C > 0 || Frees && M > 0);

    /// <summary>Whatever came to a stop starts at once. What turns around does it like something that is held in a hand.</summary>
    private static float Hurry(float now, float wanted, float seconds)
    {
        if (now == 0 || now == wanted) return wanted;
        var by = 22 * seconds;
        return MathF.Abs(wanted - now) <= by ? wanted : now + MathF.Sign(wanted - now) * by;
    }

    /// <summary>How far the lid is open already without the manual, or without the game: with the time of that one, it goes on from there.</summary>
    private float LeastM => Over ? 0 : LidAt(0.08f, Math.Max((O - 0.08f) / 0.92f, C / LidUp), 0.60f, Ready);
    private float LeastC => LidAt(0, Math.Max((O - 0.08f) / 0.92f, (M - 0.08f) / 0.52f), LidUp, Begins);
    private static float LidAt(float from, float part, float to, float most) => part <= 0 ? 0 : Math.Min(most, from + (to - from) * part);
    private const float LidUp = 0.46f;

    /// <summary>The manual leaves the way free at the first of these times, and is out of it at the second. In a case it has to be beside the tray.</summary>
    private static (float Leaves, float Home) Gate(Kit k) => k.Kind == BoxKind.Case ? (0.92f, 0.64f) : (1.20f, 0.64f);

    /// <summary>So far the game may come while the manual is still there, and the manual while the game is. One is the other one read backwards.</summary>
    private float MayC(Kit k)
    {
        var (leaves, home) = Gate(k);
        return M <= home ? Freed : M >= leaves ? Begins : Begins + (leaves - M) / (leaves - home) * (Cleared - Begins);
    }
    private float MayM(Kit k)
    {
        var (leaves, home) = Gate(k);
        return C <= Begins ? Taken : C >= Cleared ? home : leaves - (C - Begins) / (Cleared - Begins) * (leaves - home);
    }
}
