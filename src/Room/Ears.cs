using System.Numerics;

namespace VibeCast.Retro.Room;

/// <summary>One sound that is to be heard: which, how much of it, on which side (-1 to 1), how near (1 is at the table), and after how many seconds.</summary>
/// <param name="At">Where in the room the thing is that makes it, so many seconds after it began: it goes on moving while it is heard. For headphones.</param>
internal readonly record struct Heard(string Name, float Loud, float Side, float Near, float Wait, Func<float, Vector3>? At = null);

/// <summary>Knows what is heard at which moment of the play, on the way there and on the way back, and from where. It only looks on, and plays nothing itself.</summary>
internal sealed class Ears(World world, Action<Heard> play, Random? chance = null)
{
    private enum Spot { Box, Opening, Media, Console, Tv }
    private readonly record struct Mark(float At, string Name, float Loud, Spot From);

    private static string Sized(string name, Voice v) => $"{name}:{(int)MathF.Round(v.Size * 100)}";

    /// <summary>What is heard while a game goes into its console: each sound begins a little before what is seen, for its loudest moment comes later.</summary>
    private static List<Mark> There(Kit k, World w)
    {
        var v = Voice.Of(k);
        List<Mark> all =
        [
            new(0.0001f, "grab." + v.Box, 1, Spot.Box), new(0.30f, "turn." + v.Box, 0.6f, Spot.Box), new(World.OpenBox, "open." + v.Box, 1, Spot.Opening), new(World.TakeOut + 0.03f, "take." + v.Media, 1, Spot.Media),
            new(World.Lies - 0.03f, "down." + v.Box, 1, Spot.Box),
        ];
        if (w.Blow) all.Add(new(World.BlowFrom, "blow", 1, Spot.Media));
        var (over, into, pushed) = (w.OverSlot, w.In, w.Pushed);
        switch (v.Way)
        {
            case "press":
                all.AddRange([new(over - 0.60f, "flap", 1, Spot.Console), new(over - 0.18f, Sized("stop", v), 0.6f, Spot.Console), new(into - 0.17f, Sized("rub." + v.Media, v), 1, Spot.Media), new(into - 0.02f, Sized("touch." + v.Media, v), 1, Spot.Media),
                    new(pushed - 0.07f, Sized("press", v), 1, Spot.Console), new(pushed + 0.24f, Sized("clap", v), 0.6f, Spot.Console)]);
                break;
            case "lid":
                all.AddRange([new(over - 0.62f, Sized("lid", v), 1, Spot.Console), new(over - 0.18f, Sized("stop", v), 1, Spot.Console), new(pushed - 0.03f, Sized("hub", v), 1, Spot.Media), new(pushed + 0.24f, Sized("clap", v), 1, Spot.Console)]);
                break;
            case "tray":
                all.AddRange([new(over - 0.62f, Sized("trayout", v), 1, Spot.Console), new(into - 0.01f, "lay", 1, Spot.Media), new(pushed - 0.01f, Sized("trayin", v), 1, Spot.Console)]);
                break;
            case "pull": all.AddRange([new(into - 0.02f, Sized("touch." + v.Media, v), 0.6f, Spot.Media), new(into + 0.02f, Sized("draw", v), 1, Spot.Console)]); break;
            default: all.AddRange([new(into - 0.13f, Sized("rub." + v.Media, v), 1, Spot.Media), new(into + 0.02f, Sized("seat." + v.Media, v), 1, Spot.Console)]); break;
        }
        if (k.Pays is not null) all.Add(new(w.Switch - 0.62f, "coin", 1, Spot.Console));
        all.Add(new(w.Switch, On(v), 1, Spot.Console));
        if (v.Runs != "") all.Add(new(w.Switch + 0.16f, Starts(v), 1, Spot.Console));
        return all;
    }

    /// <summary>And on the way back, where the hours are passed the other way round.</summary>
    private static List<Mark> Back(Kit k, World w)
    {
        var v = Voice.Of(k);
        var (over, into, pushed) = (w.OverSlot, w.In, w.Pushed);
        List<Mark> all =
        [
            new(World.TakeOut + (v.Media == "disc" ? 0.20f : 0.16f), "keep." + v.Media, 1, Spot.Media), new(World.Lies - 0.02f, "up." + v.Box, 1, Spot.Box),
            new(World.OpenBox + 0.07f, "shut." + v.Box, 1, Spot.Opening), new(0.42f, "turn." + v.Box, 0.6f, Spot.Box), new(0.145f, "home." + v.Box, 1.5f, Spot.Box),
        ];
        switch (v.Way)
        {
            case "press":
                all.AddRange([new(pushed + 0.28f, "flap", 1, Spot.Console), new(pushed + 0.04f, Sized("loose", v), 1, Spot.Console), new(into, Sized("rub." + v.Media, v), 0.9f, Spot.Media), new(over - 0.57f, Sized("clap", v), 0.7f, Spot.Console)]);
                break;
            case "lid":
                all.AddRange([new(pushed + 0.29f, Sized("lid", v), 1, Spot.Console), new(pushed + 0.01f, Sized("stop", v), 0.8f, Spot.Console), new(pushed - 0.05f, Sized("hub", v), 0.8f, Spot.Media), new(over - 0.58f, Sized("clap", v), 1, Spot.Console)]);
                break;
            case "tray":
                all.AddRange([new(pushed + 0.29f, Sized("trayout", v), 1, Spot.Console), new(into, "lay", 0.5f, Spot.Media), new(over - 0.15f, Sized("trayin", v), 1, Spot.Console)]);
                break;
            case "pull": all.Add(new(pushed + 0.05f, Sized("give", v), 1, Spot.Console)); break;
            default: all.Add(new(into + 0.065f, Sized("pull." + v.Media, v), 1, Spot.Console)); break;
        }
        return all;
    }

    private static string Starts(Voice v) => Sized(v.Runs == "pc" ? "pc" : "spin." + v.Runs, v);
    private static string Stops(Voice v) => v.Runs == "pc" ? "pcoff" : Sized("spun." + v.Runs, v);
    private static string On(Voice v) => Sized("on." + v.Power, v);
    private static string Off(Voice v) => Sized("off." + v.Power, v);

    /// <summary>These are always needed, for the next console along the shelf may have another kind of box.</summary>
    private static readonly string[] Shelves = [.. Enumerable.Range(Tunes.Low, Tunes.High - Tunes.Low + 1).Select(n => "note:" + n), .. new[] { "carton", "case", "jewel" }.SelectMany(b => new[] { "home." + b, "grab." + b, "turn." + b, "open." + b, "shut." + b }), "slide", "leaf"];

    /// <summary>What is needed for its box in the hand, and for what comes out of that.</summary>
    public static IEnumerable<string> InHand(Kit k) => [.. new[] { "grab.", "home.", "turn.", "open.", "shut." }.Select(n => n + Voice.Of(k).Box), "slide", "leaf", "shutter.open", "shutter.shut"];
    /// <summary>All that is needed for a console, so that it can be made before.</summary>
    public static IEnumerable<string> Needed(Kit k, World w)
    {
        var v = Voice.Of(k);
        // First what comes first.
        return ((string[])[.. Shelves, .. There(k, w).OrderBy(m => m.At).Select(m => m.Name), "tube", "dark", "caught",
            Off(v), Sized("on." + v.Reset, v), Sized("off." + v.Reset, v), .. v.Runs == "" ? [] : new[] { Stops(v) }, .. Back(k, w).Select(m => m.Name), Sized("stand", v), .. k.Shutters ? new[] { "shutter.open", "shutter.shut" } : [], "blow"]).Distinct().Where(n => n != "blow" || k.Blown);
    }

    // ---- What happens ----

    private (Kit Kit, bool Blow, List<Mark> There, List<Mark> Back)? _marks;

    /// <summary>The play has moved on from one time to another, or back.</summary>
    public void Moved(float from, float to)
    {
        if (world.Focus is not { } p || from == to) return;
        // Another hour of the same play, for nobody blows any more.
        if (_marks is not { } m || m.Kit != p.Kit || m.Blow != world.Blow) _marks = m = (p.Kit, world.Blow, There(p.Kit, world), Back(p.Kit, world));
        foreach (var s in to > from ? m.There : m.Back)
            if (to > from ? from < s.At && to >= s.At : from >= s.At && to < s.At) Say(s.Name, s.Loud, s.From);
    }

    /// <summary>A box went on its way into the hand and back, and its manual out of it.</summary>
    public void Held(float h0, float h1, float m0, float m1)
    {
        if (world.Focus is not { } p || (h0, m0) == (h1, m1)) return;
        var box = Voice.Of(p.Kit).Box;
        bool Up(float a, float b, float at) => a < at && b >= at;
        if (Up(h0, h1, 0.0001f)) Say("grab." + box, 1, Spot.Box);
        if (Up(h1, h0, 0.18f)) Say("home." + box, 1.2f, Spot.Box);
        // Over a game that runs, there is only the manual.
        if (world.T > 0 || world.Alone) { if (Up(m0, m1, 0.0001f) || Up(m1, m0, 0.5f)) play(new("slide", 1, 0, 1, 0, Paper())); return; }
        if (Up(m0, m1, World.Opened + 0.06f) || Up(m1, m0, World.Opened + 0.50f)) play(new("slide", 1, 0, 1, 0, Paper()));
        // Its cover lies down again when it is there.
        if (Up(m0, m1, World.Taken - 0.45f)) play(new("leaf", 0.6f, 0, 1, 0, Paper(1)));
    }

    /// <summary>Its cartridge or its disc came out of the box, or went back into it.</summary>
    public void Loosened(float from, float to)
    {
        if (world.Focus is not { } p || from == to) return;
        var box = Voice.Of(p.Kit).Box;
        bool Up(float a, float b, float at) => a < at && b >= at;
        if (Up(from, to, 0.38f) || Up(to, from, 0.90f)) play(new("slide", 0.8f, 0, 1, 0, Of(p)));
    }

    /// <summary>The lid of the box went up or down, whatever that was for.</summary>
    public void Opened(float from, float to)
    {
        if (world.Focus is not { } p || from == to || world.T > 0 || world.Alone) return;
        if (from <= 0 && to > 0) play(new("open." + Voice.Of(p.Kit).Box, 1, 0, 1, 0, Of(p)));
        if (from > 0.35f && to <= 0.35f) play(new("shut." + Voice.Of(p.Kit).Box, 1, 0, 1, 0, Of(p)));
    }

    /// <summary>What is held was turned, or a leaf of it.</summary>
    public void Turned(Hands? from, Hands to)
    {
        if (from is not { } was || world.Focus is not { } p) return;
        if (was.Slid != to.Slid) play(new(to.Slid ? "shutter.open" : "shutter.shut", 1, 0, 1, 0, Of(p)));
        if (was.Quarter != to.Quarter && !to.Reading && !to.Loose) play(new("turn." + Voice.Of(p.Kit).Box, 1, Math.Sign(to.Quarter - was.Quarter) * 0.25f, 1, 0, Of(p, Math.Sign(to.Quarter - was.Quarter))));
        if (was.Loose && to.Loose && was.Spin != to.Spin) play(new("turn." + Voice.Of(p.Kit).Box, 0.7f, Math.Sign(to.Spin - was.Spin) * 0.25f, 1, 0, Of(p, Math.Sign(to.Spin - was.Spin))));
        if (!was.Reading || !to.Reading || was.Leaf == to.Leaf) return;
        var side = Math.Sign(to.Leaf - was.Leaf) * 0.25f;
        play(new("leaf", 1, side, 1, 0, Paper(Math.Sign(side))));
        if (Math.Abs(to.Leaf - was.Leaf) > 1) play(new("leaf", 0.8f, -side, 1, 0.11f, Paper(Math.Sign(side), 0.11f)));
    }

    private float _since = 9;
    /// <summary>Time goes by.</summary>
    public void Step(float seconds)
    {
        _since += seconds;
        // Another console was lifted onto the table while somebody saw it.
        if (_lifted > 0 && world.Lifted == 0 && world.Station is { } k) Say(Sized("stand", Voice.Of(k)), 1, Spot.Console);
        _lifted = world.Lifted;
    }
    private float _lifted;

    private readonly Tunes _tunes = new(chance ?? new());
    private (Section, string)? _part;

    /// <summary>
    /// Somebody went along the shelf from one game to another, and each step is the next note of a tune. What was played lately and the favourites have games of
    /// many consoles, and are heard as one part, with a tune of the console that was first.
    /// </summary>
    public void Along(Place? from, Place to)
    {
        if (from == to) return;
        (Section, string) Part(Place p) => (p.Section, p.Prized ? "" : p.Kit.Id);
        var entered = _part is not null && _part != Part(to) || from is not null && Part(from) != Part(to);
        // In a hurry there are more steps than notes that anybody could tell apart. A new part is always heard.
        if (_since < 0.055f && !entered) return;
        var fast = _since < 0.15f;
        _since = 0;
        if (entered || _part is null) _tunes.Enter(to.Kit.Id);
        _part = Part(to);
        // Where it will be, not where it is now: whoever looks goes along.
        var far = from is null ? 0 : Vector3.Distance(from.At, to.At);
        var side = from is null ? 0 : Math.Clamp((to.At.X - from.At.X) * 0.9f, -0.35f, 0.35f);
        play(new("note:" + _tunes.Note(), fast ? 0.6f : 1, side, 1, 0, Of(to)));
        // A long way is two notes.
        if (far > 1.3f && !fast) play(new("note:" + _tunes.Note(), 0.9f, side, 1, 0.13f, Of(to)));
    }

    /// <summary>The first picture is on the tube, or the last one is gone.</summary>
    /// <param name="tape">It is what the television shows before that, also with a handheld.</param>
    public void Tube(bool on, bool tape = false) { if (tape || world.Station is { Handy: false }) Say(on ? "tube" : "dark", 1, Spot.Tv); }
    /// <summary>The television goes over to the signal of the console.</summary>
    public void Caught() => Say("caught", 1, Spot.Tv);

    public void PowerOff()
    {
        if (world.Station is not { } k) return;
        var v = Voice.Of(k);
        Say(Off(v), 1, Spot.Console);
        if (v.Runs != "") Say(Stops(v), 1, Spot.Console);
    }

    /// <summary>What turns in the console on the table, for <see cref="Foley.Runs"/>. Null when nothing does.</summary>
    public static string? Turns(Kit k) => Voice.Of(k) is { Runs: not "" } v ? Sized(v.Runs, v) : null;

    /// <summary>The button for starting again goes down, or up.</summary>
    public void Press(bool down)
    {
        if (world.Station is not { } k) return;
        var v = Voice.Of(k);
        if (k.HasReset) Say(Sized((down ? "on." : "off.") + v.Reset, v), down ? 1 : 0.5f, Spot.Console);
        else Say(down ? Off(v) : On(v), 1, Spot.Console);
    }

    private void Say(string name, float loud, Spot from)
    {
        // The one it was when it began: somebody may go on to another game while it is still heard.
        Func<float, Vector3> at = from switch
        {
            Spot.Box when world.Focus is { } p => Of(p), Spot.Opening when world.Focus is { } p => Of(p, opens: true), Spot.Media when world.Focus is { } p => _ => world.Media(p).At,
            Spot.Tv => _ => world.Glass.At, _ => _ => Console(world),
        };
        var (side, near) = Where(world.Camera(), at(0), world.Aspect);
        play(new(name, loud, side, near, 0, at));
    }

    /// <summary>The place where a console is touched and opened.</summary>
    internal static Vector3 Console(World world) => world.Station is { Stands: true } k ? k.At.At + k.Button : (world.Station?.At.At ?? new(0, Plan.TableY, 0)) + new Vector3(0, 0.05f, 0);

    /// <summary>A box, wherever it goes.</summary>
    /// <param name="opens">Where it is opened, and not its middle.</param>
    /// <param name="turned">It is turned to this side, and its edge goes along with that.</param>
    private Func<float, Vector3> Of(Place p, int turned = 0, bool opens = false)
    {
        var last = Vector3.Zero;
        // Its shelf may be another one by now.
        return t => (p.Index < world.Shelf.Places.Count && world.Shelf.Places[p.Index] == p ? last = opens ? world.Opening(p) : world.Box(p).At : last) + Across(turned * (0.24f * Ease.Soft(t, 0, 0.24f) - 0.12f));
    }
    /// <summary>A manual in front of the face.</summary>
    /// <param name="over">A leaf goes over from this side to the other one.</param>
    private Func<float, Vector3> Paper(int over = 0, float wait = 0) => t =>
    {
        var eye = world.Camera();
        return eye.At + Vector3.Normalize(eye.To - eye.At) * 0.62f + Across(over * (0.17f - 0.34f * Ease.Soft(t - wait, 0.04f, 0.30f)));
    };
    /// <summary>So far to the right of whoever looks.</summary>
    private Vector3 Across(float x)
    {
        if (x == 0) return Vector3.Zero;
        var eye = world.Camera();
        return Vector3.Normalize(Vector3.Cross(eye.To - eye.At, Vector3.UnitY)) * x;
    }

    /// <summary>Where something is for whoever looks: at the edge of the picture it comes mostly from one loudspeaker, and nothing is louder than when it is held in front of the face. For loudspeakers.</summary>
    internal static (float Side, float Near) Where(Eye eye, Vector3 at, float aspect)
    {
        var z = Vector3.Normalize(eye.To - eye.At);
        var right = Vector3.Normalize(Vector3.Cross(z, Vector3.UnitY));
        var to = at - eye.At;
        var side = Vector3.Dot(to, right) / Math.Max(0.15f, Vector3.Dot(to, z)) / (World.Lens * aspect);
        return (Math.Clamp(side * 0.75f, -0.8f, 0.8f), Math.Clamp(MathF.Pow(0.85f / Math.Max(0.1f, to.Length()), 0.6f), 0.5f, 1.3f));
    }
}
