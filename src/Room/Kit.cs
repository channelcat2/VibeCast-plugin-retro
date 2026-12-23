using System.Numerics;

namespace VibeCast.Retro.Room;

/// <summary>How far the parts of a console have moved: its switch, its lid, what was put into it, and its reset button.</summary>
internal readonly record struct Act(float On, float Lid, float In, float Reset = 0);

/// <summary>A part of a console that may move by itself.</summary>
internal sealed record Part(Mesh Shape, Func<Act, Matrix4x4>? Moves = null)
{
    /// <summary>Its small lamp shines when the console is on.</summary>
    public bool Led { get; init; }
    /// <summary>It is a controller, or its cable.</summary>
    public bool Pad { get; init; }
    public bool Cable { get; init; }
    /// <summary>It is the screen of a handheld.</summary>
    public bool Screen { get; init; }
    public uint Tint { get; init; } = 0x808080;
}

internal enum BoxKind
{
    /// <summary>Cardboard with a flap at the top.</summary>
    Carton,
    /// <summary>Plastic that opens like a book.</summary>
    Case,
}

/// <summary>
/// A console in the room, with its boxes and its games. Everything here is about how it looks and how a game gets into it; which games there are and
/// how they run is not its concern. A console without one is missing in the room, and has its place in the list.
/// </summary>
internal abstract class Kit
{
    public abstract string Id { get; }
    protected static readonly Vector3 X = Vector3.UnitX, Y = Vector3.UnitY, Z = Vector3.UnitZ;

    // ---- Its box ----

    /// <summary>Width, height and thickness of a box, standing with its cover to the front.</summary>
    public abstract Vector3 Box { get; }
    public virtual BoxKind Kind => BoxKind.Carton;
    public virtual Matter Shell => Matter.Cardboard;
    /// <summary>The inside of the lid of a case.</summary>
    protected virtual Matter Lining => Shell;
    /// <summary>The colour of the band at the top of a spine.</summary>
    public abstract uint Band { get; }

    // ---- The game itself ----

    /// <summary>Standing, its sticker to the front and its contacts down, around its middle.</summary>
    public abstract Mesh Media(Ink ink);
    public abstract Vector3 MediaSize { get; }
    /// <summary>The width of its sticker by the height.</summary>
    public virtual float Sticker => 1;
    /// <summary>Half as wide as the hole of its disc.</summary>
    public float Hole => 0.0075f;
    /// <summary>Somebody blows on it when it is dusty. Nobody does that with a disc.</summary>
    public virtual bool Blown => true;
    /// <summary>What holds the game in its open box.</summary>
    protected virtual void Tray(Mesh body) { }

    // ---- The console ----

    /// <summary>Lying or standing around x = 0 and z = 0, on y = 0.</summary>
    public abstract IEnumerable<Part> Console(Ink ink);
    public virtual Pose At => new(0, Plan.TableY, -0.045f);
    /// <summary>The game right before it goes in, and in its place. Seen from the console.</summary>
    public abstract Pose Above { get; }
    public abstract Pose Slot { get; }
    /// <summary>A stop between the two, for those that go in and are then pushed down.</summary>
    public virtual Pose? Between => null;
    public virtual bool HasLid => false;
    /// <summary>A disc is seen turning in it while its lid is not quite shut.</summary>
    public virtual bool Turns => false;
    /// <summary>How far a tray comes out. The game lies on it and goes in with it. Nothing for a lid.</summary>
    public virtual Vector3 Slides => default;
    /// <summary>The glass of a handheld, seen from the console: its middle, and half its size. Null when it needs the television.</summary>
    public virtual (Pose Middle, float HalfW, float HalfH)? Own => null;
    /// <summary>What is pressed to start a game again: the reset button, or the power switch where there is none. Seen from the console.</summary>
    public abstract Vector3 Button { get; }
    public virtual bool HasReset => true;
    /// <summary>Where the camera is and looks for that.</summary>
    public virtual (Vector3 At, Vector3 To) Again => (At.At + Button + new Vector3(0.035f, 0.165f, 0.215f), At.At + Button + new Vector3(-0.25f * Button.X, 0.012f, 0));
    /// <summary>The same from nearer, with the button at the same place of the picture: somebody has bent down to it.</summary>
    public (Vector3 At, Vector3 To) Bent { get { var (b, a) = (At.At + Button, Again); return (Vector3.Lerp(a.At, b, Bend), Vector3.Lerp(a.To, b, Bend)); } }
    protected virtual float Bend => 0.36f;
    /// <summary>Where the camera is when the game runs, before it goes to the screen.</summary>
    public virtual (Vector3 At, Vector3 To) Ready => Couch;
    /// <summary>The television and what stands before it.</summary>
    public static readonly (Vector3 At, Vector3 To) Couch = (new(0.030f, 0.930f, 0.98f), new(0.0f, 0.690f, -0.15f));
    /// <summary>Where the camera is and looks when the game goes in.</summary>
    public virtual (Vector3 At, Vector3 To) Close => (new(0.10f, 0.92f, 0.62f), new(0.0f, 0.60f, -0.05f));

    public static IReadOnlyDictionary<string, Kit> All { get; } = new Kit[] { new Kits.Snes(), new Kits.Macintosh(), new Kits.Nes(), new Kits.Genesis(), new Kits.MasterSystem(), new Kits.GameBoy(), new Kits.GameBoyColor(), new Kits.GameBoyAdvance(), new Kits.GameGear(), new Kits.PlayStation(), new Kits.Nintendo64(), new Kits.PlayStation2(), new Kits.GameCube(), new Kits.Xbox(), new Kits.PlayStation3(), new Kits.DosPc(), new Kits.Dreamcast(), new Kits.ArcadeBoard() }.ToDictionary(k => k.Id);

    // ---- Boxes ----

    public Mesh Closed() => new Mesh().Block(Vector3.Zero, Box, Kind == BoxKind.Case ? 0.0022f : 0.0009f, Matter.BoxSide, 2, [Matter.BoxEdge, Matter.Spine, Matter.BoxSide, Matter.BoxSide, Matter.Cover, Matter.BoxBack]);

    /// <summary>The same box, but it can be opened: what stays, and what moves.</summary>
    public (Mesh Body, Mesh Door) Open()
    {
        var (w, h, t) = (Box.X, Box.Y, Box.Z);
        var (body, door) = (new Mesh(), new Mesh());
        if (Kind == BoxKind.Carton)
        {
            const float p = 0.0011f;
            Matter[] Faces(int which, Matter m) { var f = Enumerable.Repeat(Matter.Cardboard, 6).ToArray(); f[which] = m; return f; }
            body.Block(new(0, 0, t / 2 - p / 2), new(w, h, p), 0.0004f, Matter.Cardboard, 1, Faces(4, Matter.Cover));
            body.Block(new(0, 0, -t / 2 + p / 2), new(w, h, p), 0.0004f, Matter.Cardboard, 1, Faces(5, Matter.BoxBack));
            body.Block(new(-w / 2 + p / 2, 0, 0), new(p, h, t - 0.0004f), 0.0003f, Matter.Cardboard, 1, Faces(1, Matter.Spine));
            body.Block(new(w / 2 - p / 2, 0, 0), new(p, h, t - 0.0004f), 0.0003f, Matter.Cardboard, 1, Faces(0, Matter.BoxEdge));
            body.Block(new(0, -h / 2 + p / 2, 0), new(w - 0.0004f, p, t - 0.0004f), 0.0003f, Matter.Cardboard, 1, Faces(3, Matter.BoxSide));
            // The flap hangs on the back edge, and has a tongue that goes into the box. Its hinge is at 0.
            door.Block(new(0, 0, t / 2), new(w - 0.0006f, p, t), 0.0003f, Matter.Cardboard, 1, Faces(2, Matter.BoxSide));
            door.Block(new(0, -0.007f, t - 0.0022f), new(w - 0.012f, 0.014f, p * 0.8f), 0.0003f, Matter.Cardboard, 1);
        }
        else
        {
            const float p = 0.0022f;
            var half = t / 2;
            // The tray, and the lid that turns about the spine.
            foreach (var (m, front) in new[] { (body, false), (door, true) })
            {
                var (dx, z) = (front ? w / 2 : 0, front ? half / 2 : -half / 2);
                var plate = front ? half - p / 2 : -half + p / 2;
                m.Block(new(dx, 0, plate), new(w, h, p), 0.0008f, Shell, 2, [Shell, Shell, Shell, Shell, front ? Matter.Cover : Shell, front ? Lining : Matter.BoxBack]);
                m.Block(new(dx, h / 2 - p / 2, z), new(w, p, half), 0.0006f, Shell, 1);
                m.Block(new(dx, -h / 2 + p / 2, z), new(w, p, half), 0.0006f, Shell, 1);
                m.Block(new(dx + w / 2 - p / 2, 0, z), new(p, h, half), 0.0006f, Shell, 1);
                if (!front) m.Block(new(dx - w / 2 + p / 2, 0, 0), new(p, h, t * 0.97f), 0.0006f, Shell, 1, [Shell, Matter.Spine, Shell, Shell, Shell, Shell]);
            }
            Tray(body);
        }
        return (body, door);
    }

    /// <summary>Where the moving part of the box is, for how far it is open.</summary>
    public Matrix4x4 Door(float open) => Kind == BoxKind.Carton
        ? Matrix4x4.CreateRotationX(-open * 1.95f) * Matrix4x4.CreateTranslation(0, Box.Y / 2 - 0.0005f, -Box.Z / 2)
        : Matrix4x4.CreateRotationY(-open * 2.35f) * Matrix4x4.CreateTranslation(-Box.X / 2, 0, 0);

    /// <summary>The game in its box, and where it is when it has just left it.</summary>
    public Pose Kept => new(0, Kind == BoxKind.Carton ? Math.Min(0, -Box.Y / 2 + MediaSize.Y / 2 + 0.004f) : 0, Kind == BoxKind.Carton ? 0 : -Box.Z * 0.12f);
    public Pose Taken => Kind == BoxKind.Carton ? new(0, Box.Y / 2 + MediaSize.Y / 2 + 0.02f, 0) : new(0.0f, 0.0f, 0.075f);

    /// <summary>The game while its box is on the wall, seen from the box: hidden behind it, a part of it beside it, or all of it for whoever looks.</summary>
    public Pose Behind => new(0, -Box.Y / 2 + MediaSize.Y / 2 + 0.003f, -(Box.Z + MediaSize.Z) / 2 - 0.003f);
    public Pose Peeking(float seen) => Behind with { At = Behind.At + new Vector3(Box.X / 2 + seen - MediaSize.X / 2 + 0.004f, 0, 0) };
    public Pose Beside => new(Box.X / 2 + MediaSize.X / 2 + 0.012f, -Box.Y / 2 + MediaSize.Y / 2 + 0.010f, 0.004f, 2, -20, -4);

    // ---- Pieces that many have ----

    protected static Matrix4x4 Move(float x, float y, float z) => Matrix4x4.CreateTranslation(x, y, z);
    protected static Matrix4x4 Lay(float x, float y, float z) => Mesh.Lying * Matrix4x4.CreateTranslation(x, y, z);

    protected static Vector2[] CrossLine(float size, float arm, float round = 0.0015f)
    {
        var (s, a) = (size / 2, arm / 2);
        Vector2[] corners = [new(s, -a), new(s, a), new(a, a), new(a, s), new(-a, s), new(-a, a), new(-s, a), new(-s, -a), new(-a, -a), new(-a, -s), new(a, -s), new(a, -a)];
        return Soften(corners, round);
    }

    /// <summary>The same outline with a point at least every 6 mm, so that it can be drawn towards a round hole.</summary>
    protected static Vector2[] Dense(Vector2[] corners)
    {
        var all = new List<Vector2>();
        for (var i = 0; i < corners.Length; i++)
        {
            var (a, b) = (corners[i], corners[(i + 1) % corners.Length]);
            var n = Math.Max(1, (int)(Vector2.Distance(a, b) / 0.006f));
            for (var k = 0; k < n; k++) all.Add(Vector2.Lerp(a, b, (float)k / n));
        }
        return [.. all];
    }

    /// <summary>A socket with nine pins in two rows.</summary>
    protected static void Nine(Mesh m, float x, float y, float z, Matter frame)
    {
        m.Put(new Mesh().Plate(Mesh.Round(0.0340f, 0.0160f, 0.0030f), 0.0030f, 0.0008f, frame), x, y, z);
        Vector2[] mouth = Soften([new(0.0118f, -0.0048f), new(0.0136f, 0.0048f), new(-0.0136f, 0.0048f), new(-0.0118f, -0.0048f)], 0.0020f);
        m.Put(new Mesh().Plate(mouth, 0.0004f, 0.0001f, Matter.Hole), x, y, z + 0.0015f);
        for (var i = 0; i < 9; i++) m.Put(new Mesh().Turned(Matter.Metal, true, false, 10, (0.0008f, 0), (0.0008f, 0.0009f)), x + (i < 5 ? (i - 2) * 0.0046f : (i - 6.5f) * 0.0046f), y + (i < 5 ? 0.0020f : -0.0020f), z + 0.0015f);
    }

    /// <summary>The socket that the controllers of the first two PlayStations go into: nine pins in three groups.</summary>
    protected static void Sockets(Mesh m, float x, float y, float z, Matter frame)
    {
        m.Put(new Mesh().Plate(Mesh.Round(0.0500f, 0.0122f, 0.0045f), 0.0030f, 0.0008f, frame), x, y, z);
        for (var g = -1; g <= 1; g++)
        {
            m.Put(new Mesh().Plate(Mesh.Round(0.0136f, 0.0078f, 0.0026f), 0.0004f, 0.0001f, Matter.Hole), x + g * 0.0148f, y, z + 0.0015f);
            for (var i = -1; i <= 1; i++) m.Put(new Mesh().Turned(Matter.Metal, true, false, 10, (0.0008f, 0), (0.0008f, 0.0010f)), x + g * 0.0148f + i * 0.0038f, y, z + 0.0015f);
        }
    }

    /// <summary>A word of its own that faces the front, to be put on a slope.</summary>
    protected static Mesh Word(Ink ink, string text, uint colour, float high) { var m = new Mesh(); ink.Write(m, text, colour, Vector3.Zero, X, Y, high); return m; }

    internal static Vector2[] Cross(float size, float arm, float round) => CrossLine(size, arm, round);
    internal static Vector2[] Soft(Vector2[] line, float round, int steps = 3) => Soften(line, round, steps);

    /// <summary>Rounds the corners of an outline.</summary>
    protected static Vector2[] Soften(Vector2[] line, float round, int steps = 3)
    {
        var all = new List<Vector2>();
        for (var i = 0; i < line.Length; i++)
        {
            var (a, b, c) = (line[(i + line.Length - 1) % line.Length], line[i], line[(i + 1) % line.Length]);
            var r = Math.Min(round, Math.Min(Vector2.Distance(a, b), Vector2.Distance(b, c)) * 0.45f);
            var (p, q) = (b + Vector2.Normalize(a - b) * r, b + Vector2.Normalize(c - b) * r);
            for (var s = 0; s <= steps; s++) { var t = (float)s / steps; all.Add(Vector2.Lerp(Vector2.Lerp(p, b, t), Vector2.Lerp(b, q, t), t)); }
        }
        return [.. all];
    }

    protected static Vector2[] Inset(Vector2[] line, float by) => Mesh.Inset(line, by);

    /// <summary>A round button that stands on a surface facing the front.</summary>
    protected static Mesh Knob(float radius, float high, Matter m, float hollow = 0) =>
        new Mesh().Turned(m, true, false, 28, (radius, 0), (radius, high * 0.75f), (radius * 0.93f, high * 0.95f), (radius * 0.8f, high), (radius * 0.3f, high - hollow));

    /// <summary>
    /// A controller on the table, and its cable: out of its back, around its left end, between it and the console, and to its plug from the front.
    /// The way follows from the outline of the controller, so that it never lies under one.
    /// </summary>
    /// <param name="pad">Lying, its back to the television.</param>
    /// <param name="side">The right side of the console.</param>
    protected static IEnumerable<Part> Wired(Mesh pad, float turn, Vector3 at, float side, Vector3 plug)
    {
        const float thick = 0.0022f, floor = 0.0025f;
        var where = Matrix4x4.CreateRotationY(turn) * Matrix4x4.CreateTranslation(at);
        // Where its middle ends at the back.
        var back = 0f;
        for (var i = 0; i < pad.Indices.Count; i += 3)
            for (var k = 0; k < 3; k++)
            {
                var (a, b) = (pad.Vertices[(int)pad.Indices[i + k]].At, pad.Vertices[(int)pad.Indices[i + (k + 1) % 3]].At);
                if (a.X < 0 != b.X < 0) back = Math.Min(back, a.Z + (b.Z - a.Z) * (0 - a.X) / (b.X - a.X));
            }
        var (from, out1) = (Vector3.Transform(new(0, 0, back + 0.004f), where), Vector3.TransformNormal(-Z, where));
        var lying = pad.Vertices.Select(v => Vector3.Transform(v.At, where)).ToList();
        var left = lying.Min(v => v.X);
        var far = lying.Where(v => v.X <= from.X + 0.02f).Min(v => v.Z);
        var gap = Math.Max(side + thick + 0.003f, left - 0.013f);
        Vector3 Flat(float x, float z) => new(x, floor, z);
        Vector3[] way =
        [
            from, from + out1 * 0.012f, (from + out1 * 0.026f) with { Y = floor + 0.002f }, Flat(from.X * 0.62f + left * 0.38f, far - 0.030f), Flat(left + 0.012f, far - 0.019f),
            Flat(gap, far + 0.012f), Flat(gap - 0.001f, (far + plug.Z) / 2), Flat(gap - 0.004f, plug.Z + 0.006f), Flat(gap * 0.7f + plug.X * 0.3f, plug.Z + 0.034f), Flat(gap * 0.2f + plug.X * 0.8f, plug.Z + 0.044f),
            plug + new Vector3(0, (floor - plug.Y) * 0.35f, 0.028f), plug + new Vector3(0, 0, 0.012f), plug,
        ];
        yield return new(pad, _ => where) { Pad = true };
        yield return new(new Mesh().Cord([.. Mesh.Curve(10, way).Select(v => v with { Y = Math.Max(v.Y, thick) })], thick, Matter.Cable)) { Cable = true };
    }

    /// <summary>The bottom of a cartridge: an opening with the edge of the board and its contacts.</summary>
    protected static void Contacts(Mesh m, float wide, float thick, float bottom, int count)
    {
        m.Block(new(0, bottom + 0.0045f, 0), new(wide, 0.0099f, thick), 0, Matter.Hole);
        m.Block(new(0, bottom + 0.0020f, 0), new(wide * 0.93f, 0.0060f, 0.0014f), 0.0003f, Matter.Board, 1);
        foreach (var side in new[] { -1, 1 })
            for (var i = 0; i < count; i++)
                m.Block(new((i - (count - 1) / 2f) * wide * 0.9f / count, bottom + 0.0016f, side * 0.0008f), new(wide * 0.9f / count * 0.62f, 0.0050f, 0.0003f), 0, Matter.Gold);
    }

    /// <summary>A hollow shell of a cartridge, so that its contacts are seen from below.</summary>
    /// <summary>Its sticker, with round corners, around a place on its front.</summary>
    protected static void Label(Mesh m, float x, float y, float z, float w, float h, float round) => m.Fill(Mesh.Round(w, h, round, 5, x, y), z, true, Matter.Label);

    protected static Mesh Husk(Vector2[] line, float thick, float round, Matter m, float opening, float openingThick, float bottom)
    {
        // The plate itself is whole; the opening is a dark block that comes out of it by a hair.
        var c = new Mesh().Plate(line, thick, round, m, 3);
        c.Block(new(0, bottom + 0.0002f, 0), new(opening, 0.0008f, openingThick), 0, Matter.Hole);
        return c;
    }
}
