using System.Numerics;

namespace VibeCast.Retro.Room;

// The cartridge or the disc of the box in the hand, out of it and held before the eyes itself. The box opens for it, gives it free and sinks away.
internal sealed partial class World
{
    /// <summary>The time since it began to come out of its box.</summary>
    public float C;
    private const float Freed = 1.35f, Begins = 0.30f;
    private Spring _spin, _lean;
    private bool Frees => Hands is { Loose: true };
    /// <summary>It has some more air around it than a box, which is larger.</summary>
    internal const double Airy = 1.42;

    private (float Spin, float Lean) Bent => Hands is { Loose: true } h ? (YawOf(h.Spin), h.Tilt * 38) : (360 * MathF.Round(_spin.Now / 360), 0);
    private bool Settles => Frees ? C >= Freed && _spin.Rests(Bent.Spin) && _lean.Rests(Bent.Lean) : C <= 0;

    /// <param name="ready">The box is before the eyes and shows its front.</param>
    private void Freeing(float seconds, bool ready)
    {
        if (C <= 0) { _spin.Jump(0); _lean.Jump(0); }
        else { _spin.Step(Bent.Spin, 0.095f, seconds); _lean.Step(Bent.Lean, 0.10f, seconds); }
        if (Frees && !Over) { if (ready && M <= 0) C = Math.Min(Freed, Math.Max(C, Standing ? Begins : 0) + seconds); }
        // It shows its front again before it is back in there.
        else if (C > 0 && (C > 0.80f || Math.Abs(_spin.Now - Bent.Spin) < 12)) C = C - seconds * (Hands is null ? 1.7f : 1.25f) is var c && c > (Standing ? Begins : 0) ? c : 0;
    }

    /// <summary>In the hand, turned as somebody wants to see it.</summary>
    private Pose Pinched(Kit k, in Eye eye)
    {
        var size = k.MediaSize;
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
        var (k, hand) = (p.Kit, Pinched(p.Kit, eye));
        if (C >= Freed) return hand;
        var box = Grip(p, eye);
        if (C <= Begins) return InBox(k).In(box);
        // The way begins in the box as it is held, not in one that has sunk already.
        var held = Parted(k, eye, Apart, 0);
        return new Way().Key(Begins, InBox(k).In(held), true).Key(0.74f, Pose.Between(k.Taken.In(held), hand, 0.16f)).Key(Freed, hand)[C];
    }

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
    private void ShowLoose(List<Thing> things, Place p, Thing like, in Eye eye)
    {
        if (C > 0) things.Add(like with { At = LooseAt(p, eye).Matrix, Held = new(Sheets?.Side(VibeCast.Retro.Room.Sheets.Label) ?? 0, p.Kit.Medium == "disc" ? 1 : 0, 0, 4) });
        else if ((M > 0 || Peeping > 0) && !Over) things.Add(like with { At = InBox(p.Kit).In(Grip(p, eye)).Matrix, Held = new(Sheets?.Side(VibeCast.Retro.Room.Sheets.Label) ?? 0, p.Kit.Medium == "disc" ? 1 : 0, 0, 4) });
    }
}
