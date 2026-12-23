using System.Numerics;

namespace VibeCast.Retro.Room;

// The cartridge or the disc of the box in the hand, out of it and held before the eyes itself. The box opens for it, gives it free and sinks away.
internal sealed partial class World
{
    /// <summary>The time since it began to come out of its box.</summary>
    public float C;
    private const float Freed = 1.35f, Begins = 0.30f;
    private Spring _spin, _lean, _slide;
    private bool Frees => Hands is { Loose: true };
    /// <summary>It has some more air around it than a box, which is larger.</summary>
    internal const double Airy = 1.42;

    private (float Spin, float Lean) Bent => Hands is { Loose: true } h ? (YawOf(h.Spin), h.Tilt * 38) : (360 * MathF.Round(_spin.Now / 360), 0);
    private bool Settles => Frees ? C >= Freed && _spin.Rests(Bent.Spin) && _lean.Rests(Bent.Lean) && _slide.Rests(Drawn) : C <= 0;
    /// <summary>The shutter of a disk is held open.</summary>
    private float Drawn => Hands is { Loose: true, Slid: true } ? 1 : 0;

    /// <param name="ready">The box is before the eyes and shows its front.</param>
    private void Freeing(float seconds, bool ready)
    {
        if (C <= 0) { _spin.Jump(0); _lean.Jump(0); _slide.Jump(0); }
        else { _spin.Step(Bent.Spin, Swaps ? 0.055f : 0.095f, seconds); _lean.Step(Bent.Lean, Swaps ? 0.055f : 0.10f, seconds); _slide.Step(Drawn, Drawn > 0 ? 0.055f : 0.022f, seconds); }
        if (Frees && !Over)
        {
            if (!ready && C <= 0) return;
            _freeing = Hurry(_freeing, M > 0 ? 2.3f : 1, seconds);
            var next = Math.Max(C, LeastC) + _freeing * seconds;
            C = Math.Clamp(Focus is { } p ? Math.Min(next, Math.Max(C, MayC(p.Kit))) : next, 0, Freed);
            if (C >= Freed) _freeing = 0;
        }
        // It shows its front again before it is back in there.
        else if (C > 0 && (C > 0.80f || Math.Abs(_spin.Now - Bent.Spin) < 12))
        {
            _freeing = Hurry(_freeing, Hands is null ? -1.7f : Reads ? -2.4f : -1.25f, seconds);
            var next = C + _freeing * seconds;
            // Still on its way out for a moment.
            C = Math.Min(Freed, _freeing > 0 && Focus is { } p ? Math.Min(next, Math.Max(C, MayC(p.Kit))) : next);
            if (C <= LeastC) (C, _freeing) = (0, 0);
        }
        else _freeing = 0;
    }

    /// <summary>In the hand, turned as somebody wants to see it.</summary>
    private Pose Pinched(Kit k, Vector3 size, in Eye eye)
    {
        var r = Sight.Of(size.X, size.Y, size.X, Aspect, Airy);
        var far = Ease.Mix(r.Far, r.Near, _near.Now);
        var (v, side) = (Lens * far, MathF.Abs(MathF.Cos(_spin.Now * MathF.PI / 180)));
        var x = -_panX.Now * Math.Max(0, size.X / 2 * side - v * Aspect * Sight.Wide);
        var y = v * Sight.Middle - _panY.Now * Math.Max(0, size.Y / 2 - v * Sight.High);
        // It is light, so it moves a little more than a box does. A little from the side, light runs over its label.
        var sway = (1 - _near.Now) * Life;
        return new Pose(Vector3.Zero, Pose.Turned(_lean.Now + (2.0f + 1.1f * MathF.Sin(Clock * 0.83f)) * sway, _spin.Now + (8 + 2.4f * MathF.Sin(Clock * 0.61f)) * sway * side)).In(Before(eye, far + size.Z / 2, x, y));
    }

    /// <summary>Where it is, on its way out of the box and back.</summary>
    public Pose LooseAt(Place p, in Eye eye)
    {
        var (k, hand) = (p.Kit, Pinched(p.Kit, p.Kit.SizeOf(Shells.Of(p.Game).Form), eye));
        if (C >= Freed) return hand;
        if (C <= Begins) return InBox(k).In(Grip(p, eye));
        // It goes straight out of the box, wherever that is just then, and is turned and brought to the eyes only when nothing of it is around it any more.
        // A box that opens at its top is pulled down from it as well, or a tall one would leave the picture at the top.
        var (kept, clear, there) = (InBox(k), Clear(k), eye);
        Pose Sliding(float c, float sunk)
        {
            var u = Ease.Part(c, Begins, Cleared);
            return (kept with { At = Vector3.Lerp(kept.At, clear.At, u * u * (2.5f - 1.5f * u)) }).In(Parted(k, there, Math.Max(Apart, LooseLid(c)), Math.Max(sunk, GoneOf(M))));
        }
        if (C <= Cleared) return Sliding(C, Sunk(k, C));
        // From there on with the speed that it has, but not with that of the box, which goes the other way.
        var (sunk, left) = (Sunk(k, Cleared), Freed - Cleared);
        var from = Sliding(Cleared, sunk);
        var speed = (from.At - Sliding(Cleared - 0.01f, sunk).At) / 0.01f * left;
        var t = (C - Cleared) / left;
        var (t2, t3) = (t * t, t * t * t);
        return new(from.At * (2 * t3 - 3 * t2 + 1) + speed * (t3 - 2 * t2 + t) + hand.At * (3 * t2 - 2 * t3), Quaternion.Normalize(Quaternion.Slerp(from.Turn, hand.Turn, Ease.Soft(t))));
    }

    private const float Cleared = 0.78f;

    /// <summary>Right outside of its box, still as it lay in there.</summary>
    private static Pose Clear(Kit k) => k.Style switch
    {
        BoxStyle.Top => k.Kept with { At = k.Kept.At with { Y = k.Box.Y / 2 + k.MediaSize.Y / 2 + 0.004f } },
        BoxStyle.End => k.Kept with { At = k.Kept.At with { X = k.Box.X / 2 + k.MediaSize.X / 2 + 0.004f } },
        // Out of its tray, and past the edge of the case.
        _ => k.Kept with { At = k.Kept.At + new Vector3(0, 0, 0.060f + k.MediaSize.Z) },
    };

    /// <summary>How far the box has sunk. It goes when the game is out of it, or almost.</summary>
    private static float Sunk(Kit k, float c) => Ease.Soft(c, Cleared - (k.Style == BoxStyle.Top ? 0.22f * Ease.Part(k.MediaSize.Y / k.Box.Y, 0.40f, 0.75f) : 0), 1.28f);

    /// <summary>Where it is in its box. In an open one of cardboard it looks out a little.</summary>
    private Pose InBox(Kit k)
    {
        if (k.Kind == BoxKind.Case || Peeping <= 0) return k.Kept;
        var way = k.Style == BoxStyle.Top ? Vector3.UnitY : Vector3.UnitX;
        // However deep it lies in there, as much of it is seen.
        var deep = Vector3.Dot(k.Box / 2 - k.Kept.At - k.MediaSize / 2, way);
        return k.Kept with { At = k.Kept.At + way * Math.Max(0, deep + 0.020f) * Ease.Soft(Peeping, 0.35f, 1) };
    }

    /// <summary>In an open box it is seen, also when only the manual is wanted.</summary>
    private void ShowLoose(List<Thing> things, Place p, Thing like, (int Bare, int Shutter)? slides, in Eye eye)
    {
        if (C > 0)
        {
            like = like with { At = LooseAt(p, eye).Matrix, Held = new(Sheets?.Side(VibeCast.Retro.Room.Sheets.Label) ?? 0, p.Kit.Medium == "disc" ? 1 : 0, 0, 4) };
            things.Add(slides is { } s ? like with { Shape = s.Bare } : like);
            // Its spring pulls the shutter back.
            if (slides is { } t) things.Add(like with { Shape = t.Shutter, At = Matrix4x4.CreateTranslation(Carts.Slides * _slide.Now, 0, 0) * like.At });
        }
        else if ((M > 0 || Peeping > 0) && !Over) things.Add(like with { At = InBox(p.Kit).In(Grip(p, eye)).Matrix, Held = new(Sheets?.Side(VibeCast.Retro.Room.Sheets.Label) ?? 0, p.Kit.Medium == "disc" ? 1 : 0, 0, 4) });
    }
}
