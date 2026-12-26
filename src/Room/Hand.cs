using System.Numerics;

namespace VibeCast.Retro.Room;

/// <summary>What is on a box and its manual from near by, as far as it is there.</summary>
internal interface ISheets
{
    /// <summary>How far the scan of its front (0), its back (1) or its spine (2) has come in.</summary>
    float Side(int which);
    /// <summary>Where the picture of a page is, and how far it has come in. -1 for none.</summary>
    (int Place, float In) Page(int number);
    /// <summary>The same for the small pictures there are of all pages, for whoever leafs through them faster than they can be read.</summary>
    (int Place, float In) Small(int number);
}

// A box taken from the shelf, held before the eyes and turned, and the manual that comes out of it. All of it hangs on the camera.
internal sealed partial class World
{
    /// <summary>What is held and how. Null puts everything back.</summary>
    public Hands? Hands { get; private set; }
    public ISheets? Sheets;
    /// <summary>How far the box is on its way from the shelf to the hand.</summary>
    public float H;
    /// <summary>The time since the box began to open for its manual, or since that came up over a game that runs. While the manual is being loaded, it stands at <see cref="Opened"/>.</summary>
    public float M;
    /// <summary>How far the box has been opened to look into it, whatever is taken out of it then.</summary>
    public float O;
    /// <summary>Its manual lies there from then on when a box was open already.</summary>
    private const float Ready = 0.56f;
    private float Peeping => Ease.Soft(O);
    /// <summary>It is open, and stays so.</summary>
    private bool Standing => O >= 1 && Hands is { Open: true };
    /// <summary>How far its lid is open, and how far it has gone where that is seen.</summary>
    internal float Lids => Math.Max(Math.Max(LidOf(M), LooseLid(C)), Ease.Soft(O, 0.08f, 1));
    private float Apart => Math.Max(Math.Max(OpenOf(M), LooseLid(C)), Ease.Soft(O, 0, 0.92f));
    internal const float Opened = 0.62f, Taken = 1.75f, Risen = 0.70f;
    private Spring _yaw, _tilt, _near, _panX, _panY, _leaf, _rise, _form;
    private Hands _held;
    /// <summary>What is wanted is read by itself, with no box that it comes out of: such as a guide.</summary>
    public bool Alone { get; init; }
    private bool Over => T > 0 || Alone;
    /// <summary>As far as it goes for now.</summary>
    private float Full => _held.Pages > 0 ? Over ? Risen : Taken : Over ? Risen * (0.17f + 0.11f * _rise.Now) : Opened;

    /// <summary>Everything is where it belongs.</summary>
    public bool Free => H <= 0 && M <= 0 && C <= 0 && O <= 0;
    /// <summary>How much darker the room behind it is.</summary>
    public float Dim => 0.72f * Math.Max(Ease.Soft(H), Over ? Ease.Soft(M / Risen) : 0);
    /// <summary>The leaf that is being turned. For the ear.</summary>
    public float Leafed => _leaf.Now;

    public void Hold(Hands? hands)
    {
        if (hands is { } h)
        {
            if (Free) { _yaw.Jump(0); _tilt.Jump(0); _near.Jump(0); _panX.Jump(0); _panY.Jump(0); _leaf.Jump(0); _rise.Jump(0); _form.Jump(ShapeFor(h)); }
            _held = h;
        }
        Hands = hands;
    }

    /// <summary>The sides are seen a little from the front, so that they are the sides of something.</summary>
    internal static float YawOf(int quarter) => quarter * 90 + (quarter & 3) switch { 1 => -14, 3 => 14, _ => 0 };
    private bool Reads => Hands is { Reading: true };
    /// <summary>The leaves are only turned once the manual is out.</summary>
    private bool Read => Hands is { Reading: true, Pages: > 0 } && M >= Full * 0.92f;
    private (float Yaw, float Tilt, float Near, float X, float Y, float Leaf) Aim => Hands is { } h
        ? (h.Reading || h.Loose ? 360 * MathF.Round(_yaw.Now / 360) : YawOf(h.Quarter), h.Reading || h.Loose ? 0 : h.Tilt * 38, h.Near ? 1 : 0, h.X, h.Y, Read ? h.Leaf : 0)
        : (360 * MathF.Round(_yaw.Now / 360), 0, 0, 0, 0, 0);

    private bool Rests
    {
        get
        {
            var a = Aim;
            return Free && Hands is null || Hands is not null && (Over || H >= 1) && (Reads ? M >= Full && _held.Pages > 0 && _form.Rests(ShapeFor(_held)) : M <= 0) && Settles && (Hands is { Open: true } ? O >= 1 : O <= 0) && _yaw.Rests(a.Yaw) && _tilt.Rests(a.Tilt) && _near.Rests(a.Near) && _panX.Rests(a.X) && _panY.Rests(a.Y) && _leaf.Rests(a.Leaf);
        }
    }

    private void Held(float seconds)
    {
        if (Free && Hands is null) return;
        var a = Aim;
        _yaw.Step(a.Yaw, 0.095f, seconds);
        _tilt.Step(a.Tilt, 0.10f, seconds);
        _near.Step(a.Near, 0.085f, seconds);
        _panX.Step(a.X, 0.085f, seconds);
        _panY.Step(a.Y, 0.085f, seconds);
        // Many leaves fall one after the other, not all at once.
        _leaf.Step(a.Leaf, Hands is { Reading: true } ? 0.115f : Swaps ? 0.05f : 0.08f, seconds);
        if (Reads && _held.Pages == 0) _rise.Step(0.12f + 0.88f * _held.Got, 0.22f, seconds);
        _form.Step(ShapeFor(_held), 0.10f, seconds);
        // The box is in front of the eyes and shows its front before it is opened, and is closed before it goes home. The manual is closed before it goes back.
        var ready = H > 0.72f && Math.Abs(_yaw.Now - a.Yaw) < 24;
        // Out of cardboard it always comes straight, or it would go through the edge of the box, or through the game where that looks out.
        var straight = C > 0 || O > 0 || Focus is { Kit.Kind: BoxKind.Carton } ? 1 : 0;
        if (M <= Opened) _swap.Jump(straight); else _swap.Step(straight, 0.05f, seconds);
        Freeing(seconds, ready);
        if (Hands is { Open: true } && !Over ? ready || O > 0 : false) O = Math.Min(1, O + seconds / 0.60f);
        // What is out of it has to be back before.
        else if (M <= Ready && C <= Begins || M >= 0.60f || C >= LidUp) O = Math.Max(0, O - seconds / 0.50f);
        // From a box that is open already it comes at once, and nothing closes when it is back.
        if (Reads && (Over || ready || M > 0))
        {
            _reading = Hurry(_reading, C > 0 ? 2.7f : 1, seconds);
            var next = Math.Max(M, LeastM) + _reading * seconds;
            // Still on its way back for a moment, or as far as the game leaves it room.
            if (_reading > 0 && !Over && Focus is { } p) next = Math.Min(next, Math.Max(M, MayM(p.Kit)));
            M = Math.Clamp(next, 0, Full);
            if (M >= Full) _reading = 0;
        }
        // In a swap it is closed on its way back, and only has to be shut where the box begins.
        else if (M > 0 && !Reads && (_leaf.Now < 1.2f || Over || Swaps && M > 1.30f))
        {
            _reading = Hurry(_reading, Hands is null ? -1.75f : Frees ? -2.7f : -1.35f, seconds);
            var next = M + _reading * seconds;
            // Still on its way out for a moment.
            M = _reading > 0 && !Over && Focus is { } p ? Math.Min(next, Math.Max(M, MayM(p.Kit))) : next;
            if (_reading > 0) M = Math.Min(M, Taken);
            else if (M <= LeastM) (M, _reading) = (0, 0);
        }
        else _reading = 0;
        if (Over) return;
        H = Hands is not null ? Math.Min(1, H + seconds / 0.55f) : M < 0.22f && C < 0.22f && O < 0.35f ? Math.Max(0, H - seconds / 0.48f) : H;
    }

    // ---- Where it is ----

    /// <summary>A place in front of the eyes: so far away, to the right and up.</summary>
    private static Pose Before(in Eye eye, float far, float x, float y)
    {
        var z = Vector3.Normalize(eye.To - eye.At);
        var right = Vector3.Normalize(Vector3.Cross(z, Vector3.UnitY));
        var up = Vector3.Cross(right, z);
        var turn = Quaternion.CreateFromRotationMatrix(new(right.X, right.Y, right.Z, 0, up.X, up.Y, up.Z, 0, -z.X, -z.Y, -z.Z, 0, 0, 0, 0, 1));
        return new(eye.At + z * far + right * x + up * y, turn);
    }

    /// <summary>The box in the hand.</summary>
    /// <param name="open">How far it has gone where its open lid is seen, and there is room for what comes out of it.</param>
    /// <param name="gone">How far it has sunk out of sight.</param>
    private Pose Parted(Kit k, in Eye eye, float open, float gone)
    {
        var r = Sight.Of(k.Box.X, k.Box.Y, k.Box.X, Aspect, Sight.Air);
        var far = Ease.Mix(r.Far, r.Near, _near.Now);
        var (v, side) = (Lens * far, MathF.Abs(MathF.Cos(_yaw.Now * MathF.PI / 180)));
        // An open case is twice as wide, and from near by either half can be looked at.
        var x = -_panX.Now * Math.Max(0, k.Box.X * (k.Kind == BoxKind.Case ? Ease.Mix(0.5f, 0.92f, Peeping) : 0.5f) * side - v * Aspect * Sight.Wide);
        var y = v * Sight.Middle - _panY.Now * Math.Max(0, k.Box.Y / 2 - v * Sight.High);
        // What it opens at comes a little towards the eyes, and the other half of it, or what comes out, needs as much room as the box itself.
        var (back, right, up, tilt, yaw) = k.Style switch
        {
            BoxStyle.Top => (1.26f, 0f, -0.50f * k.Box.Y, 19f, -7f),
            BoxStyle.End => (1.22f, -0.42f * k.Box.X, -0.06f * k.Box.Y, 7f, -19f),
            BoxStyle.Jewel => (1.30f, 0.52f * k.Box.X, 0f, 7f, 0f),
            _ => (1.12f, 0.46f * k.Box.X, 0f, 7f, 0f),
        };
        far *= Ease.Mix(1, back, open);
        (x, y) = (x + right * open, y + up * open - (v * back + k.Box.Y) * 1.45f * gone);
        // Somebody holds it, so it is never quite still.
        var sway = (1 - _near.Now) * Math.Max(Life * (1 - open), 0.5f * open);
        return new Pose(Vector3.Zero, Pose.Turned(_tilt.Now + tilt * open + 14 * gone + (1.6f + 0.7f * MathF.Sin(Clock * 0.83f)) * sway, _yaw.Now + yaw * open + (6 * (1 - open) + 1.5f * MathF.Sin(Clock * 0.61f)) * sway * side)).In(Before(eye, far + k.Box.Z / 2, x, y));
    }

    private Pose Grip(Place p, in Eye eye)
    {
        // The cartridge has a shorter way out than the manual, so the box opens and leaves sooner for it.
        var hand = Parted(p.Kit, eye, Apart, Math.Max(GoneOf(M), Sunk(p.Kit, C)));
        if (H >= 1) return hand;
        if (!Afloat) return Pose.Between(Leaned(p, 1), hand, Ease.Soft(H));
        // There is no shelf: it comes up from below into the hand, turning its front to the eyes, and goes down again.
        var (far, away) = (Vector3.Distance(hand.At, eye.At), 1 - Ease.Soft(H));
        var up = Before(eye, 1, 0, 1).At - Before(eye, 1, 0, 0).At;
        return new Pose(Vector3.Zero, Pose.Turned(26 * away, -34 * away)).In(hand with { At = hand.At - up * ((Lens * far * 1.05f + Math.Max(p.Kit.Box.Y, p.Kit.Box.X) * 0.75f) * away) });
    }

    private static float OpenOf(float m) => Ease.Soft(m, 0, 0.56f);
    private static float GoneOf(float m) => Ease.Soft(m, Opened + 0.38f, Taken - 0.10f);
    private static float LidOf(float m) => Ease.Soft(m, 0.08f, 0.60f);
    private static float LooseLid(float c) => Ease.Soft(c, 0, 0.46f);
}
