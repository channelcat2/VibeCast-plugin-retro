using System.Numerics;

namespace VibeCast.Retro.Room;

/// <summary>What is on a box and its manual from near by, as far as it is there.</summary>
internal interface ISheets
{
    /// <summary>How far the scan of its front (0), its back (1) or its spine (2) has come in.</summary>
    float Side(int which);
    /// <summary>Where the picture of a page is, and how far it has come in. -1 for none.</summary>
    (int Place, float In) Page(int number);
}

// A box taken from the shelf, held before the eyes and turned, and the manual that comes out of it. All of it hangs on the camera.
internal sealed partial class World
{
    /// <summary>What is held and how. Null puts everything back.</summary>
    public Hands? Hands { get; private set; }
    public ISheets? Sheets;
    /// <summary>How far the box is on its way from the shelf to the hand.</summary>
    public float H;
    /// <summary>The time since the manual began to come out of its box, or over a game that runs.</summary>
    public float M;
    private const float Taken = 1.25f, Risen = 0.60f;
    private Spring _yaw, _tilt, _near, _panX, _panY, _leaf;
    private Hands _held;
    private bool Over => T > 0;
    private float Full => Over ? Risen : Taken;

    /// <summary>Everything is where it belongs.</summary>
    public bool Free => H <= 0 && M <= 0 && C <= 0;
    /// <summary>How much darker the room behind it is.</summary>
    public float Dim => 0.72f * Math.Max(Ease.Soft(H), Over ? Ease.Soft(M / Risen) : 0);
    /// <summary>The leaf that is being turned. For the ear.</summary>
    public float Leafed => _leaf.Now;

    public void Hold(Hands? hands)
    {
        if (hands is { } h)
        {
            if (Free) { _yaw.Jump(0); _tilt.Jump(0); _near.Jump(0); _panX.Jump(0); _panY.Jump(0); _leaf.Jump(0); }
            _held = h;
        }
        Hands = hands;
    }

    /// <summary>The sides are seen a little from the front, so that they are the sides of something.</summary>
    internal static float YawOf(int quarter) => quarter * 90 + (quarter & 3) switch { 1 => -14, 3 => 14, _ => 0 };
    private bool Reads => Hands is { Reading: true, Pages: > 0 };
    private (float Yaw, float Tilt, float Near, float X, float Y, float Leaf) Aim => Hands is { } h
        ? (h.Reading || h.Loose ? 360 * MathF.Round(_yaw.Now / 360) : YawOf(h.Quarter), h.Reading || h.Loose ? 0 : h.Tilt * 38, h.Near ? 1 : 0, h.X, h.Y, h.Reading ? h.Leaf : 0)
        : (360 * MathF.Round(_yaw.Now / 360), 0, 0, 0, 0, 0);

    private bool Rests
    {
        get
        {
            var a = Aim;
            return Free && Hands is null || Hands is not null && (Over || H >= 1) && (Reads ? M >= Full : M <= 0) && Settles && _yaw.Rests(a.Yaw) && _tilt.Rests(a.Tilt) && _near.Rests(a.Near) && _panX.Rests(a.X) && _panY.Rests(a.Y) && _leaf.Rests(a.Leaf);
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
        _leaf.Step(a.Leaf, Hands is { Reading: true } ? 0.115f : 0.07f, seconds);
        // The box is in front of the eyes and shows its front before it is opened, and is closed before it goes home. The manual is closed before it goes back.
        var ready = H > 0.72f && Math.Abs(_yaw.Now - a.Yaw) < 24;
        Freeing(seconds, ready);
        if (Reads ? Over || ready && C <= 0 : false) M = Math.Min(Full, M + seconds);
        else if (M > 0 && (_leaf.Now < 1.2f || Over)) M = Math.Max(0, M - seconds * (Hands is null ? 1.7f : 1.25f));
        if (Over) return;
        H = Hands is not null ? Math.Min(1, H + seconds / 0.55f) : M < 0.12f && C < 0.12f ? Math.Max(0, H - seconds / 0.48f) : H;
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

    /// <summary>The box in the hand, without how far it has sunk.</summary>
    private Pose Gripped(Kit k, in Eye eye)
    {
        var r = Sight.Of(k.Box.X, k.Box.Y, k.Box.X, Aspect, Sight.Air);
        var far = Ease.Mix(r.Far, r.Near, _near.Now);
        var (v, side) = (Lens * far, MathF.Abs(MathF.Cos(_yaw.Now * MathF.PI / 180)));
        var x = -_panX.Now * Math.Max(0, k.Box.X / 2 * side - v * Aspect * Sight.Wide);
        var y = v * Sight.Middle - _panY.Now * Math.Max(0, k.Box.Y / 2 - v * Sight.High);
        // Somebody holds it, so it is never quite still. For reading it is.
        var sway = (1 - _near.Now) * Life * (M > 0 || C > 0 ? 0 : 1);
        return new Pose(Vector3.Zero, Pose.Turned(_tilt.Now + (1.6f + 0.7f * MathF.Sin(Clock * 0.83f)) * sway, _yaw.Now + (6 + 1.5f * MathF.Sin(Clock * 0.61f)) * sway * side)).In(Before(eye, far + k.Box.Z / 2, x, y));
    }

    private Pose Grip(Place p, in Eye eye)
    {
        var hand = Parted(p.Kit, eye, LidOf(Math.Max(M, C)), Math.Max(Ease.Soft(M, 0.38f, 1.08f), Ease.Soft(C, 0.62f, 1.22f)));
        return H >= 1 ? hand : Pose.Between(Leaned(p, 1), hand, Ease.Soft(H));
    }

    private Pose Parted(Kit k, in Eye eye, float open, float gone)
    {
        var hand = Gripped(k, eye);
        var r = Sight.Of(k.Box.X, k.Box.Y, k.Box.X, Aspect, Sight.Air);
        // It slides down off the manual.
        // One that opens at its end goes to the other side instead.
        var (away, far) = k.Style == BoxStyle.End ? (Vector3.UnitX, Lens * r.Far * Aspect + k.Box.X) : (Vector3.UnitY, Lens * r.Far + k.Box.Y);
        var sunk = gone * far * 1.25f;
        return hand with { At = hand.At - Vector3.Transform(away, Before(eye, 1, 0, 0).Turn) * sunk };
    }

    private static float LidOf(float m) => Ease.Soft(m, 0, 0.46f);

    /// <summary>The size of a page: as large as fits into the box.</summary>
    private static (float W, float H) PageOf(Kit k, float shape)
    {
        var h = Math.Min(k.Box.Y * 0.93f, k.Box.X * 0.93f / shape);
        return (h * shape, h);
    }

    /// <summary>The back of the open manual, where its leaves meet, and the size of its pages there.</summary>
    private (Pose At, float W, float H) Book(Place p, in Eye eye)
    {
        var (w, h) = PageOf(p.Kit, _held.Shape);
        var (t, last) = (_leaf.Now, _held.Pages / 2f);
        // Closed, its cover is in the middle; open, its back.
        var (front, back) = (1 - Ease.Clamp(t), Ease.Clamp(t - (last - 1)) * (_held.Pages % 2 == 0 ? 1 : 0));
        var (one, two) = (Sight.Of(w, h, w, Aspect), Sight.Of(w * 2, h, w, Aspect));
        var shut = Math.Max(front, back);
        var far = Ease.Mix(Ease.Mix(two.Far, one.Far, shut), Ease.Mix(two.Near, one.Near, shut), _near.Now);
        var v = Lens * far;
        var (x, y) = (-_panX.Now * w / 2, v * Sight.Middle - _panY.Now * Math.Max(0, h / 2 - v * Sight.High));
        var spine = new Pose(w / 2 * (back - front), 0, 0);
        if (Over)
        {
            // Up from below. In front of the glass of a handheld there is little room, so there it is smaller and nearer, which looks the same.
            y -= (1 - Ease.Out(M / Risen)) * (v + h) * 1.1f;
            var k = Math.Min(1, 0.6f * Vector3.Distance(eye.At, eye.To) / far);
            return (spine with { At = spine.At * k } is var s ? s.In(Before(eye, far * k, x * k, y * k)) : default, w * k, h * k);
        }
        var read = Before(eye, far, x, y);
        var kit = p.Kit;
        var inside = new Pose(0, -(kit.Box.Y - h) / 2 + 0.003f, kit.Kind == BoxKind.Case ? kit.Box.Z * 0.2f + 0.035f * Ease.Soft(M, 0.30f, 0.70f) : 0);
        var at = Pose.Between(inside.In(H >= 1 ? Gripped(kit, eye) : Grip(p, eye)), read, Ease.Soft(M, 0.72f, Taken));
        return (spine.In(at), w, h);
    }

    // ---- What is seen ----

    private void ShowBook(List<Thing> things, Place p, in Eye eye)
    {
        if (M <= 0 || _held.Pages == 0) return;
        var (at, w, h) = Book(p, eye);
        var (t, n) = (_leaf.Now, (_held.Pages + 1) / 2);
        // Open pages rise from the back and fall to their edge. A closed manual is flat.
        var (right, left) = (Ease.Clamp(t), Ease.Clamp(n - t));
        var scale = Matrix4x4.CreateScale(w, h, w);
        for (var k = Math.Max(0, (int)MathF.Floor(t) - 4); k < Math.Min(n, (int)MathF.Ceiling(t) + 5); k++)
        {
            var u = Ease.Clamp(t - k);
            // Those below lie a little lower, so that all their edges are seen.
            var under = Math.Max(Math.Max(k - t, 0), Math.Max(t - k - 1, 0));
            if (under > 4) continue;
            var (r0, r1, l0, l1) = (0.24f * right - 0.012f * under, -0.20f * right - 0.006f * under, MathF.PI - 0.24f * left + 0.012f * under, MathF.PI + 0.20f * left + 0.006f * under);
            // Whoever turns a leaf takes it at its edge, and the rest follows.
            var (from, to) = (Ease.Mix(r0, l0, Ease.Soft(u, 0.10f, 1)), Ease.Mix(r1, l1, Ease.Soft(u, 0, 0.90f)));
            var (a, b) = (Sheets?.Page(k * 2) ?? (-1, 0), k * 2 + 1 < _held.Pages ? Sheets?.Page(k * 2 + 1) ?? (-1, 0) : (-1, 0));
            things.Add(new(models.Leaf, scale * new Pose(0, 0, -0.0004f * under).In(at).Matrix)
            {
                Picked = 1, NoShadow = under >= 1, Held = new(a.In, b.In, Math.Max(right * left, 0), 3), Leaf = new(a.Place, b.Place, from, to - from),
            });
        }
    }
}
