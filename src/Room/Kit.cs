using System.Numerics;

namespace VibeCast.Retro.Room;

/// <summary>How far the parts of a console have moved: its switch, its lid, what was put into it, and its reset button.</summary>
internal readonly record struct Act(float On, float Lid, float In, float Reset = 0)
{
    /// <summary>How far a coin is on its way into it. 0 and 1 are without one.</summary>
    public float Pay { get; init; }
    /// <summary>What goes in lies on a tray.</summary>
    public bool Tray { get; init; }
}

/// <summary>A part of a console that may move by itself.</summary>
internal sealed record Part(Mesh Shape, Func<Act, Matrix4x4>? Moves = null)
{
    /// <summary>Its small lamp shines when the console is on.</summary>
    public bool Led { get; init; }
    /// <summary>It is a controller, or its cable.</summary>
    public bool Pad { get; init; }
    public bool Cable { get; init; }
    /// <summary>What a cable is plugged into at a controller. Without the controller it is not there either.</summary>
    public bool Plug { get; init; }
    /// <summary>The sticker of the game is on it, as on the sign above an arcade machine.</summary>
    public bool Named { get; init; }
    /// <summary>It is a screen that it brings.</summary>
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

    /// <summary>The console that stands on the table for it. Another one than itself only for games that came on something else than most of its console.</summary>
    public virtual Kit Machine => this;

    // ---- Its box ----

    /// <summary>Width, height and thickness of a box, standing with its cover to the front.</summary>
    public abstract Vector3 Box { get; }
    public virtual BoxStyle Style => BoxStyle.Top;
    public BoxKind Kind => Style is BoxStyle.Top or BoxStyle.End ? BoxKind.Carton : BoxKind.Case;
    public virtual Matter Shell => Matter.Cardboard;
    /// <summary>The inside of the lid of a case. In a jewel case, the tray.</summary>
    public virtual Matter Lining => Shell;
    /// <summary>What is seen between the paper and the frame of a case, under the film.</summary>
    public virtual Matter Under => Matter.CaseFilm;
    /// <summary>What the plastic leaves free around the paper on the front. Nothing for cardboard, which is printed all over.</summary>
    public virtual Frame Frame => Style switch { BoxStyle.Clam => new(0.0042f, 0.0034f, 0.0034f, 0.0034f), BoxStyle.Keep => new(0.0036f, 0.0032f, 0.0032f, 0.0032f), BoxStyle.Jewel => new(0.0160f, 0.0030f, 0.0025f, 0.0025f), _ => default };
    /// <summary>The size of the printed front, and the shape of the printed spine.</summary>
    public Vector2 Printed => new(Box.X - Frame.Hinge - Frame.Edge, Box.Y - Frame.Top - Frame.Bottom);
    internal const float SpineEdge = 0.0014f;
    public float SpineShape => Style switch { BoxStyle.Top or BoxStyle.End => Box.Z / Box.Y, BoxStyle.Jewel => (Box.Z - 0.0040f) / (Box.Y - 0.0060f), _ => (Box.Z - 2 * SpineEdge) / Printed.Y };
    /// <summary>For the names of kept pictures: they are made anew when the shape of a front changes.</summary>
    public string Cut => Kind == BoxKind.Carton ? Id : $"{Id}|{Printed.X * 1e4f:0}x{Printed.Y * 1e4f:0}x{SpineShape * 1e4f:0}";
    /// <summary>It has a piece on top to hang on a hook in the shop.</summary>
    public virtual bool Tab => false;
    /// <summary>The cartridge lies on its side in its box.</summary>
    public virtual bool Sideways => false;
    /// <summary>What stands in the plastic of its box.</summary>
    public virtual string? Molded => null;
    /// <summary>The middle of a disc in its box.</summary>
    protected virtual Vector2 Hub => Style == BoxStyle.Jewel ? new(0.0055f, 0) : default;
    /// <summary>The colour of the band at the top of a spine.</summary>
    public abstract uint Band { get; }

    // ---- The game itself ----

    /// <summary>The shapes that the cartridges of this console have. Most have only one.</summary>
    public virtual string[] Forms => [""];
    /// <summary>Standing, its sticker to the front and its contacts down, around its middle.</summary>
    /// <param name="form">One of <see cref="Forms"/>.</param>
    /// <param name="near">With all that is seen only from near by.</param>
    public abstract Mesh Media(Ink ink, string form, bool near);
    /// <summary>The width of its sticker by the height, for one of its forms, and how large that is.</summary>
    public virtual float StickerOf(string form) => Sticker;
    public virtual Vector3 SizeOf(string form) => MediaSize;
    /// <summary>How it goes into the console: the lower end of all of them is at the same place.</summary>
    public virtual Pose Fits(string form) => new(0, (SizeOf(form).Y - MediaSize.Y) / 2, 0);
    public abstract Vector3 MediaSize { get; }
    /// <summary>The width of its sticker by the height.</summary>
    public virtual float Sticker => 1;
    /// <summary>Half as wide as the hole of its disc.</summary>
    public float Hole => 0.0075f;
    /// <summary>It is a disc, not a cartridge or a floppy disk.</summary>
    public bool IsDisc => MediaSize.X == MediaSize.Y;
    /// <summary>Somebody blows on it when it is dusty. Nobody does that with a disc.</summary>
    public virtual bool Blown => true;
    /// <summary>What the game is on, as it is called in a menu.</summary>
    public virtual string Medium => MediaSize.Z < 0.0020f ? "disc" : "cartridge";
    /// <summary>What there is to be seen of it in the hand.</summary>
    public Medium Loose => new(MediaSize.Z < 0.0050f, Blown, Shutters);
    /// <summary>It is a disk with a metal shutter that slides open, see <see cref="Carts.Shutter"/>.</summary>
    public virtual bool Shutters => false;
    /// <summary>What holds the game in its open box.</summary>
    /// <param name="floor">How deep its bottom is.</param>
    internal virtual void Tray(Mesh body, float floor) { }

    // ---- The console ----

    /// <summary>Lying or standing around x = 0 and z = 0, on y = 0.</summary>
    public abstract IEnumerable<Part> Console(Ink ink);
    public virtual Pose At => new(0, Plan.TableY, -0.045f);
    /// <summary>The game right before it goes in, and in its place. Seen from the console.</summary>
    public abstract Pose Above { get; }
    public abstract Pose Slot { get; }
    /// <summary>How far the way from its box to there goes around the console, and what lies before it.</summary>
    public virtual Vector3 Lift => new(0, 0.050f, 0);
    /// <summary>A stop between the two, for those that go in and are then pushed down.</summary>
    public virtual Pose? Between => null;
    public virtual bool HasLid => false;
    /// <summary>A disc is seen turning in it while its lid is not quite shut.</summary>
    public virtual bool Turns => false;
    /// <summary>How far a tray comes out. The game lies on it and goes in with it. Nothing for a lid.</summary>
    public virtual Vector3 Slides => default;
    /// <summary>The glass of its own screen, seen from the console: its middle, and half its size. Null when it needs the television.</summary>
    public virtual (Pose Middle, float HalfW, float HalfH)? Own => null;
    /// <summary>That screen is a picture tube that stands in the place of the television, such as the monitor of a PC. It does all that the television does for the others.</summary>
    public virtual bool Brings => false;
    /// <summary>It stands on the floor, where the desk is for the others, and nothing of the desk is there then.</summary>
    public virtual bool Stands => false;
    /// <summary>Its screen is a small one in the hand, and the television stands behind it.</summary>
    public bool Handy => Own is not null && !Brings;
    /// <summary>How far the glass of that tube comes out in its middle.</summary>
    public virtual float Bulge => 0;
    /// <summary>A coin has to go in before the game begins, and this is where the camera is and looks for that.</summary>
    public virtual (Vector3 At, Vector3 To)? Pays => null;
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

    public static IReadOnlyDictionary<string, Kit> All { get; } = new Kit[] { new Kits.Snes(), new Kits.Macintosh(), new Kits.Nes(), new Kits.Genesis(), new Kits.MasterSystem(), new Kits.GameBoy(), new Kits.GameBoyColor(), new Kits.GameBoyAdvance(), new Kits.GameGear(), new Kits.PlayStation(), new Kits.Nintendo64(), new Kits.PlayStation2(), new Kits.GameCube(), new Kits.Wii(), new Kits.Xbox(), new Kits.Xbox360(), new Kits.PlayStation3(), new Kits.WiiUKit(), new Kits.DosPc(), new Kits.Dreamcast(), new Kits.ArcadeBoard() }.ToDictionary(k => k.Id);
    /// <summary>The same PC for the games that came on a CD.</summary>
    public static Kit DosCd { get; } = new Kits.DosDisc();
    /// <summary>How a game is seen, with what it came on. Null when its console is not in the room.</summary>
    public static Kit? Of(Game g) => g.Cd ? DosCd : All.GetValueOrDefault(g.Console.Id);

    // ---- Boxes ----

    /// <summary>The game in its box.</summary>
    public Pose Kept => Style switch
    {
        BoxStyle.Top => new(0, Math.Min(0, -Box.Y / 2 + MediaSize.Y / 2 + 0.004f), 0),
        BoxStyle.End => new(Box.X / 2 - MediaSize.X / 2 - 0.012f, 0, 0),
        BoxStyle.Clam => new(0, 0, -Box.Z / 2 + Boxmaker.Wall(Style) + MediaSize.Z / 2 + 0.0006f, 0, 0, Sideways ? 90 : 0),
        _ => new(Hub.X, Hub.Y, -Box.Z / 2 + (Style == BoxStyle.Jewel ? 0.0021f : Boxmaker.Wall(Style)) + 0.0020f),
    };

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

    /// <summary>How something comes to lie that is put down on 0: it tips forwards or backwards until its middle is as low as it gets, and touches the table.</summary>
    internal static Matrix4x4 Rest(Mesh what)
    {
        // Only what is lowest at each half millimetre of its length can touch the table.
        var (under, sum) = (new Dictionary<int, Vector2>(), Vector2.Zero);
        foreach (var v in what.Vertices)
        {
            var (p, at) = (new Vector2(v.At.Z, v.At.Y), (int)MathF.Floor(v.At.Z * 2000));
            sum += p;
            if (!under.TryGetValue(at, out var was) || p.Y < was.Y) under[at] = p;
        }
        var points = under.Values.ToArray();
        var middle = sum / what.Vertices.Count;
        var (best, lowest) = (0f, float.MaxValue);
        float High(float tip) { var (sin, cos) = MathF.SinCos(tip); var foot = float.MaxValue; foreach (var p in points) foot = Math.Min(foot, p.Y * cos - p.X * sin); return middle.Y * cos - middle.X * sin - foot; }
        for (var i = -30; i <= 30; i++) if (High(i * 0.01f) is var h && h < lowest - 1e-6f) (best, lowest) = (i * 0.01f, h);
        var turn = Matrix4x4.CreateRotationX(best);
        return turn * Matrix4x4.CreateTranslation(0, -what.Vertices.Min(v => Vector3.Transform(v.At, turn).Y), 0);
    }

    /// <summary>
    /// A controller on the table, and its cable: out of its back, around its left end, between it and the console, and to its plug from the front.
    /// The way follows from the outline of the controller, so that it never lies under one.
    /// </summary>
    /// <param name="pad">Lying, its back to the television.</param>
    /// <param name="at">Its middle on the table. How high it is follows from its shape.</param>
    /// <param name="side">The right side of the console.</param>
    protected static IEnumerable<Part> Wired(Mesh pad, float turn, Vector3 at, float side, Vector3 plug)
    {
        const float thick = 0.0022f, floor = 0.0025f;
        var where = Rest(pad) * Matrix4x4.CreateRotationY(turn) * Matrix4x4.CreateTranslation(at);
        // Where its middle ends at the back.
        var (back, high) = (0f, 0f);
        for (var i = 0; i < pad.Indices.Count; i += 3)
            for (var k = 0; k < 3; k++)
            {
                var (a, b) = (pad.Vertices[(int)pad.Indices[i + k]].At, pad.Vertices[(int)pad.Indices[i + (k + 1) % 3]].At);
                if (a.X < 0 != b.X < 0 && Vector3.Lerp(a, b, (0 - a.X) / (b.X - a.X)) is var p && p.Z < back) (back, high) = (p.Z, p.Y);
            }
        var (from, out1) = (Vector3.Transform(new(0, high, back + 0.004f), where), Vector3.TransformNormal(-Z, where));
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
        // Where it comes out, something soft keeps it from breaking.
        pad.Put(new Mesh().Turned(Matter.Cable, true, false, 16, (0.0042f, -0.0030f), (0.0040f, 0.0020f), (0.0034f, 0.0024f), (0.0036f, 0.0042f), (0.0030f, 0.0045f), (0.0031f, 0.0060f), (0.0023f, 0.0064f)), Matrix4x4.CreateRotationY(MathF.PI) * Matrix4x4.CreateTranslation(0, high, back + 0.0010f));
        yield return new(pad, _ => where) { Pad = true };
        yield return new(new Mesh().Cord([.. Mesh.Curve(10, way).Select(v => v with { Y = Math.Max(v.Y, thick) })], thick, Matter.Cable)) { Cable = true };
    }
}
