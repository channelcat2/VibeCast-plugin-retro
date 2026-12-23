using System.Numerics;

namespace VibeCast.Retro.Room;

// The manual: it looks out of its open box while it is being loaded, comes out of it and into the hands, and goes back in.
internal sealed partial class World
{
    /// <summary>What a manual of a console looks like before anybody has seen it.</summary>
    private static float ShapeOf(Kit k) => k.Kind == BoxKind.Case ? k.Printed.X / k.Printed.Y : k.Box.X == k.Box.Y ? 1.37f : k.Id == "nes" ? 1.32f : 0.69f;
    private float ShapeFor(Hands h) => h.Pages > 0 ? h.Shape : Focus is { } p ? ShapeOf(p.Kit) : 0.7f;

    /// <summary>The size of a page: as large as fits into the box. In some it lies on its side, as it does in the real ones.</summary>
    internal static (float W, float H, bool Side) PageOf(Kit k, float shape)
    {
        float High(float w, float h) => Math.Min(h, w / shape);
        // A jewel case has its bar beside the hinge, and the lid is narrower than the box.
        var (x, y) = k.Style == BoxStyle.Jewel ? (k.Printed.X, k.Box.Y * 0.93f) : (k.Box.X * 0.93f, k.Box.Y * 0.93f);
        var (up, side) = (High(x, y), High(y, x));
        var h = Math.Max(up, side);
        return (h * shape, h, side > up * 1.02f);
    }

    /// <summary>The middle of the closed manual in its box, and beside it, seen from the box.</summary>
    /// <param name="out_">From 0, deep in it, to 1, all of it out.</param>
    private Pose Pulled(Kit k, float w, float h, bool side, float out_)
    {
        var turn = side ? Pose.Turned(0, 0, -90) : Quaternion.Identity;
        var (wide, high) = side ? (h, w) : (w, h);
        // In cardboard it stands behind the game.
        var behind = -k.Box.Z / 2 + 0.0030f;
        if (k.Style == BoxStyle.Top) return new(new(0, (k.Box.Y - high) / 2 - 0.004f + (high * 1.03f + 0.004f) * out_, behind), turn);
        if (k.Style == BoxStyle.End) return new(new((k.Box.X - wide) / 2 - 0.004f + (wide * 1.03f + 0.004f) * out_, 0, behind), turn);
        // In a case it lies in the lid and looks at whoever opens it.
        var jewel = k.Style == BoxStyle.Jewel;
        var under = k.Box.Z / 2 - (jewel ? 0.0019f : Boxmaker.Wall(k.Style)) - 0.0019f;
        Pose at;
        if (jewel)
        {
            // Between the lugs above and below it, it can only be drawn out where the lid is open, and comes nearer once it is free of them.
            var free = Ease.Soft(out_, 0.45f, 1);
            at = new(new Vector3((k.Frame.Hinge - k.Frame.Edge) / 2 + 0.050f * out_, 0, under - 0.045f * free), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI - 0.30f * free) * turn);
        }
        else
        {
            // Its back is under the clips. First its other edge is lifted off the lid, then it is drawn out from under them the way it leans, and never through anything.
            var lean = 0.13f * Ease.Soft(out_, 0, 0.30f) + 0.42f * Ease.Soft(out_, 0.34f, 1);
            var slide = 0.012f * Ease.Soft(out_, 0.10f, 0.50f) + 0.050f * Ease.Soft(out_, 0.40f, 1);
            var way = new Vector3(-MathF.Cos(lean), 0, -MathF.Sin(lean));
            var edge = new Vector3(-k.Box.X / 2 + 2 * Boxmaker.Wall(k.Style) + 0.0006f + wide, 0, under);
            at = new(edge + way * (slide + wide / 2) + new Vector3(0, 0, -0.030f * Ease.Soft(out_, 0.45f, 1)), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI - lean) * turn);
        }
        var lid = models.Kits[k.Id].Doors[^1].Moves(Lids);
        return at.In(new(lid.Translation, Quaternion.CreateFromRotationMatrix(lid)));
    }

    /// <summary>How far it looks out of the box while it is being loaded: farther the more of it is there.</summary>
    private float Peeks => (0.36f * _rise.Now + 0.008f * MathF.Sin(Clock * 2.1f)) * Ease.Soft(M, 0.30f, Opened + 0.05f);
    /// <summary>In a box of cardboard not much is seen of what is in there, so in an open one it looks out a little, but not into the way of the game.</summary>
    private float Offered(Kit k) => k.Kind == BoxKind.Carton ? 0.20f * Ease.Soft(Peeping, 0.35f, 1) * (1 - Ease.Soft(C, Begins, 0.66f)) : 0;

    /// <summary>The back of the open manual, where its leaves meet, and the size of its pages there.</summary>
    internal (Pose At, float W, float H) Book(Place p, in Eye eye)
    {
        var (w, h, side) = PageOf(p.Kit, _form.Now);
        var (t, last) = (_leaf.Now, _held.Pages / 2f);
        // Closed, its cover is in the middle; open, its back.
        var (front, back) = (1 - Ease.Clamp(t), _held.Pages == 0 ? 0 : Ease.Clamp(t - (last - 1)) * (_held.Pages % 2 == 0 ? 1 : 0));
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
            return ((spine with { At = spine.At * k }).In(Before(eye, far * k, x * k, y * k)), w * k, h * k);
        }
        // First it slides out as the box lets it, and before that ends it is on its way to the eyes: around in a bow, a little turned, as a hand would bring it.
        var out_ = Ease.Mix(Math.Max(Peeks, Offered(p.Kit)), 1, Ease.Soft(M, Opened, Opened + 0.66f));
        // The box goes away under it on its own way out, but takes it along when it goes for the game.
        var box = H >= 1 ? Parted(p.Kit, eye, Apart, Sunk(p.Kit, C)) : Grip(p, eye);
        var way = Ease.Soft(M, Opened + 0.24f + 0.30f * _swap.Now, Taken);
        var at = Pose.Between(Pulled(p.Kit, w, h, side, out_).In(box), Before(eye, far * (1 + (side ? 0.62f : 0.42f) * MathF.Sin(MathF.PI * way)), x, y), way);
        var bow = MathF.Sin(MathF.PI * way);
        at = new Pose(new(0, (side ? -0.10f : 0.03f) * h * bow, 0), Pose.Turned(-9 * bow, 13 * bow * (p.Kit.Kind == BoxKind.Case ? -1 : 1), -3 * bow)).In(at);
        return (spine.In(at), w, h);
    }

    // ---- What is seen ----

    private void ShowBook(List<Thing> things, List<Mote> motes, Place p, in Eye eye)
    {
        // In an open box it is seen too, when the game has one.
        if (M <= 0 && !((Peeping > 0 || C > 0) && _held.Manual && !Over)) return;
        var (at, w, h) = Book(p, eye);
        // Until it is known how many there are, it is as thick as most.
        var pages = _held.Pages == 0 ? 24 : _held.Pages;
        var (t, n) = (_leaf.Now, (pages + 1) / 2);
        // Open pages rise from the back and fall to their edge. A closed manual is flat.
        var (right, left) = (Ease.Clamp(t), Ease.Clamp(n - t));
        // Paper is never stiff on its way through the air, and as it comes to rest its cover lifts for a moment.
        var (air, lift) = Over ? (0, 0) : (MathF.Sin(MathF.PI * Ease.Part(M, Opened + 0.22f, Taken)), MathF.Sin(MathF.PI * Ease.Soft(M, Taken - 0.75f, Taken)));
        var scale = Matrix4x4.CreateScale(w, h, w);
        for (var k = Math.Max(0, (int)MathF.Floor(t) - 4); k < Math.Min(n, (int)MathF.Ceiling(t) + 5); k++)
        {
            var u = Ease.Clamp(t - k);
            // Those below lie a little lower, so that all their edges are seen.
            var under = Math.Max(Math.Max(k - t, 0), Math.Max(t - k - 1, 0));
            if (under > 4) continue;
            var wave = air * (1 - right) * (0.13f - 0.022f * under) * (1 + 0.35f * MathF.Sin(M * 11 - under * 0.7f));
            var cover = k == 0 ? lift * (1 - right) : 0;
            var (r0, r1, l0, l1) = (0.24f * right - 0.012f * under * right + 0.16f * cover, -0.20f * right - 0.006f * under * right + wave + 0.42f * cover, MathF.PI - 0.24f * left + 0.012f * under, MathF.PI + 0.20f * left + 0.006f * under);
            // Whoever turns a leaf takes it at its edge, and the rest follows.
            var (from, to) = (Ease.Mix(r0, l0, Ease.Soft(u, 0.10f, 1)), Ease.Mix(r1, l1, Ease.Soft(u, 0, 0.90f)));
            var (a, b) = (k * 2, k * 2 + 1);
            (int Place, float In) Large(int page) => page < _held.Pages ? Sheets?.Page(page) ?? (-1, 0) : (-1, 0);
            (int Place, float In) Small(int page) => page < _held.Pages ? Sheets?.Small(page) ?? (-1, 0) : (-1, 0);
            var (la, lb, sa, sb) = (Large(a), Large(b), Small(a), Small(b));
            var leaf = new Thing(models.Leaf, scale * new Pose(0, 0, -0.0004f * under).In(at).Matrix);
            // Before its own cover is there, it has the picture of the game.
            if (k == 0) { covers.Dress(ref leaf, p, true); (leaf.Bulb, leaf.Led, leaf.Slide) = (w / h, p.Kit.Printed.X / p.Kit.Printed.Y, Over ? 0 : Sheets?.Side(0) ?? 0); }
            (leaf.Picked, leaf.NoShadow, leaf.Held, leaf.Leaf) = (1, under >= 1, new(la.In, lb.In, Math.Max(right * left, 0), 3), new(la.Place, lb.Place, from, to - from));
            (leaf.Cover, leaf.Spine, leaf.CoverIn, leaf.SpineIn) = (sa.Place, sb.Place, sa.In, sb.In);
            things.Add(leaf);
        }
        if (!Over) Gleam(motes, p, eye);
    }

    /// <summary>What was shut in for so long shines when the box is opened: specks of golden dust float up out of it.</summary>
    private void Gleam(List<Mote> motes, Place p, in Eye eye)
    {
        // Of a box that stays open, only for a while.
        var much = Math.Max(Ease.Soft(M, 0.16f, 0.52f) * (1 - Ease.Soft(M, Opened + 0.50f, Taken - 0.05f)) * (1 - Peeping), Ease.Soft(Peeping, 0.2f, 1) * (1 - Ease.Soft(_since, 1.2f, Shines)));
        if (much <= 0) return;
        var (k, box) = (p.Kit, Parted(p.Kit, eye, Apart, Math.Max(0.35f * GoneOf(M), Sunk(p.Kit, C))));
        var (half, up) = (k.Box / 2, Vector3.Transform(Vector3.UnitY, Before(eye, 1, 0, 0).Turn));
        var chance = new Random(11);
        for (var i = 0; i < 90; i++)
        {
            var (r0, r1, r2, r3, r4) = ((float)chance.NextDouble(), (float)chance.NextDouble(), (float)chance.NextDouble(), (float)chance.NextDouble(), (float)chance.NextDouble());
            // Each comes up again and again, and nobody sees where it begins.
            var u = (Clock * (0.26f + 0.22f * r3) + r0) % 1;
            var (a, b) = ((r1 - 0.5f) * 1.7f, (r2 - 0.5f) * 1.5f);
            var (from, along) = k.Style switch
            {
                BoxStyle.Top => (new Vector3(a * half.X, half.Y, b * half.Z), new Vector3(a * 0.020f, 0.085f, 0.030f * r4)),
                BoxStyle.End => (new Vector3(half.X, a * half.Y, b * half.Z), new Vector3(0.080f, a * 0.020f, 0.030f * r4)),
                _ => (new Vector3(a * half.X, b * half.Y, 0), new Vector3(a * 0.015f, b * 0.015f, 0.060f)),
            };
            var way = (1 - MathF.Exp(-2.2f * u)) / 0.89f;
            var at = Vector3.Transform(from + along * way * (0.5f + 0.8f * r4), box.Turn) + box.At + up * (0.030f * u * u);
            at += new Vector3(0.004f * MathF.Sin(Clock * 1.3f + r1 * 9), 0, 0.004f * MathF.Cos(Clock * 1.1f + r2 * 9));
            var glint = 0.65f + 0.35f * MathF.Sin(Clock * (2 + 4 * r2) + r3 * 9);
            motes.Add(new() { Along = 1, At = at, Size = 0.0005f + 0.0013f * r4 * r4 * r4, Colour = new(1.0f, 0.78f, 0.42f), Strength = 1.5f * much * glint * MathF.Sin(MathF.PI * MathF.Sqrt(u)) });
        }
    }
}
