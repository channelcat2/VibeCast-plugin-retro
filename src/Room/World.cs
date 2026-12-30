using System.Runtime.CompilerServices;
using System.Numerics;

namespace VibeCast.Retro.Room;

/// <summary>Every shape there is, built once, and the numbers they have on the graphics card.</summary>
internal sealed class Models
{
    private readonly List<Mesh> _all = [];
    private Strips _writing;
    internal sealed record Set(Kit Kit, int Closed, int Body, (int Shape, Func<float, Matrix4x4> Moves)[] Doors, Dictionary<string, (int Near, int Far)> Media, (Part Part, int Shape)[] Console, (int Bare, int Shutter)? Slides = null)
    {
        /// <summary>The cartridge or the disc of a game, in its shape and its colour. From near by it has all its detail.</summary>
        public Thing Of(Thing like, Game g, bool near)
        {
            var shell = Shells.Of(g);
            var (one, other) = Media.TryGetValue(shell.Form, out var m) ? m : Media[Kit.Forms[0]];
            return like with { Shape = near ? one : other, Dye = shell.Flecked ? -1f - shell.Colour : 1f + shell.Colour };
        }
    }
    public readonly Dictionary<string, Set> Kits = [];
    public readonly int Shell, Table, Tv, TvGlass, TvLed, Lamp, Side, Sign, Star, Leaf;
    public readonly int[] Fillers;
    /// <summary>What belongs to each room: the numbers of its shapes, -1 for what it does not have.</summary>
    internal sealed record Plot(int Shell, int Side, int Table, int Lamp, int Tv, int Claw, Dictionary<int, (int Bay, int End)> Bays, (Prop Prop, int Shape, bool Desk)[] Props)
    {
        /// <summary>What is around the games of a console, among those that were picked or among all of it.</summary>
        public Dictionary<(string Kit, bool Prized), (Holder Holder, int Shape)[]> Around { get; init; } = [];
        /// <summary>What the characters stand and sit on.</summary>
        public (int Foot, int Post, int Deck, int Seat, int Pillow) Perch { get; init; }
    }
    /// <summary>The rooms that are there by now, see <see cref="Merge"/>.</summary>
    public readonly Dictionary<Era, Plot> Rooms = [];
    /// <summary>For each shape, what draws the part of it that only its room can draw.</summary>
    private readonly Dictionary<int, string> _own = [];

    /// <summary>Made once, on a thread of its own, when somebody first asks. They are the same for every visit. The look that is asked for first comes first, and all others once somebody may want them, see <see cref="Ask"/>.</summary>
    public static Task<Models> Ready(Skin first)
    {
        lock (Door)
        {
            if (_made is not null) return _made;
            var done = new TaskCompletionSource<Models>(TaskCreationOptions.RunContinuationsAsynchronously);
            // Its thread waits for as long as somebody uses them, and must not be what keeps them.
            TaskCompletionSource<Models>?[] handed = [done];
            var t = new Thread(() =>
            {
                if (Begin(first, handed) is not { } its) return;
                while (!its.Asked.Wait(5000)) if (!Used(its.Made)) return;
                Finish(its.Made);
            }) { IsBackground = true, Name = "Room models" };
            t.SetApartmentState(ApartmentState.STA); // For painting the words on things.
            t.Start();
            return _made = done.Task;
        }
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference<Models> Made, ManualResetEventSlim Asked)? Begin(Skin first, TaskCompletionSource<Models>?[] handed)
    {
        var done = handed[0]!;
        handed[0] = null;
        try
        {
            var m = new Models(first);
            done.SetResult(m);
            return (new(m), m._asked);
        }
        catch (Exception e) { done.SetException(e); return null; }
    }
    /// <summary>In a method of its own, like the other two: what a method has once held can count as held until it ends, and the thread's never does.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool Used(WeakReference<Models> made) => made.TryGetTarget(out _);
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Finish(WeakReference<Models> made) { if (made.TryGetTarget(out var m)) m.Others(); }
    /// <summary>Windows is short of memory and nobody is in the room: its shapes go, and are made again for the next visit, which then takes two or three seconds longer.</summary>
    /// <param name="used">Somebody is in the room after all. Whoever comes in says so before asking for the shapes.</param>
    public static void Let(Func<bool> used)
    {
        lock (Door)
        {
            if (!used() && _made is { IsCompleted: true }) _made = null;
        }
    }
    private static readonly Lock Door = new();
    private static Task<Models>? _made;

    private readonly Ink _ink;
    private readonly Dictionary<int, (int, int)> _bays;

    /// <summary>Takes a moment, so not on the interface thread. Needs a thread that WPF can draw on.</summary>
    /// <param name="first">Only this look, see <see cref="Others"/>. Null for all.</param>
    public Models(Skin? first = null)
    {
        _ink = new();
        int Take(Mesh m) { _all.Add(m.Press()); return _all.Count - 1; }
        (Shell, Table, Lamp, Side, Sign) = (Take(Furniture.Shell()), Take(Furniture.Table()), Take(Furniture.Lamp()), Take(Furniture.Side()), Take(Furniture.Sign()));
        Tv = Take(Furniture.Television(_ink));
        TvGlass = Take(Furniture.Pane(Plan.TvHalfW, Plan.TvHalfH, 1.05f, 24));
        TvLed = Take(Furniture.Light(0.0024f));
        (Star, Leaf) = (Take(Furniture.Star()), Take(Mesh.Paper()));
        Fillers = [.. Dressing.Fillers(_ink).Select(Take)];
        _bays = Bays(Furniture.Bay, Furniture.BayEnd, Take);
        foreach (var e in first?.Rooms ?? Era.All) Rooms[e] = Build(e, _all, 0, _own);
        foreach (var k in Kit.All.Values) Kits[k.Id] = Of(k, Take, true);
        _writing = _ink.Press();
    }

    /// <summary>Only what belongs to the box of one console, for holding it over a game that runs. Makes them on a thread of its own.</summary>
    public static Task<Models> One(Kit kit)
    {
        var done = new TaskCompletionSource<Models>(TaskCreationOptions.RunContinuationsAsynchronously);
        // The writing of one console mostly fits on a quarter of the sheet, which is there much sooner.
        static Models Made(Kit kit) { try { return new(kit, new(Renderer.WritingSize / 2)); } catch (InvalidOperationException) { return new(kit, new()); } }
        var t = new Thread(() => { try { done.SetResult(Made(kit)); } catch (Exception e) { done.SetException(e); } }) { IsBackground = true, Name = "Room models" };
        t.SetApartmentState(ApartmentState.STA); // For painting the words on things.
        t.Start();
        return done.Task;
    }
    private Models(Kit kit, Ink ink)
    {
        _ink = ink;
        (Fillers, _bays, Leaf) = ([], [], Take(Mesh.Paper()));
        Kits[kit.Id] = Of(kit, Take, false);
        _writing = _ink.Press();
        int Take(Mesh m) { _all.Add(m.Press()); return _all.Count - 1; }
    }
    private Set Of(Kit k, Func<Mesh, int> take, bool console)
    {
        var (body, doors) = Boxmaker.Open(k, _ink);
        return new(k, take(Boxmaker.Closed(k)), take(body), [.. doors.Select(d => (take(d.Shape), d.Moves))], k.Forms.ToDictionary(f => f, f => (take(k.Media(_ink, f, true)), take(k.Media(_ink, f, false)))), console ? [.. k.Console(_ink).Select(p => (p, take(p.Shape)))] : [], k.Shutters ? (take(Carts.Floppy(_ink, true, false)), take(Carts.Shutter())) : null);
    }

    // Only those with as many boards as a console asks for.
    private static readonly int[] Rows = [.. Kit.All.Values.Select(Shelf.RowsFor).Append(Shelf.RowsLately)
        .Concat(Era.All.Select(e => e.Showcase).OfType<Showcase>().SelectMany(s => Kit.All.Values.SelectMany(k => new[] { s.For(k, false).Rows, s.For(k, true).Rows }))).Distinct()];
    private static Dictionary<int, (int, int)> Bays(Func<int, float, Mesh> bay, Func<int, float, Mesh> end, Func<Mesh, int> take) =>
        Rows.ToDictionary(n => n, n => (take(bay(n, (Plan.ShelfHigh - Plan.ShelfLow) / n)), take(end(n, (Plan.ShelfHigh - Plan.ShelfLow) / n))));

    /// <summary>One room.</summary>
    /// <param name="to">Where its shapes go, and how many others there are before these.</param>
    private Plot Build(Era e, List<Mesh> to, int before, Dictionary<int, string> own)
    {
        int Take(Mesh m) { to.Add(m.Press()); return before + to.Count - 1; }
        int One(Mesh? m) => m is null ? -1 : Take(m);
        var from = before + to.Count;
        Plot plot;
        if (e.Build is not { } build) plot = new(Shell, Side, Table, Lamp, Tv, -1, _bays, [.. Dressing.Of(e, _ink).Select(p => { var desk = OnDesk(p); return (p, Take(p.Shape), desk); })]);
        else
        {
            var f = build(_ink);
            // The same shape in several places is there only once.
            var shapes = new Dictionary<Mesh, int>();
            plot = new(One(f.Shell), One(f.Side), One(f.Table), One(f.Lamp), f.Tv is null ? Tv : One(f.Tv), One(f.Claw), Bays(f.Bay, f.BayEnd, Take), [.. f.Props.Select(p => { var desk = OnDesk(p); return (p, shapes.TryGetValue(p.Shape, out var s) ? s : shapes[p.Shape] = Take(p.Shape), desk); })]);
        }
        var perch = Perches.Of(e);
        plot = plot with { Perch = (Take(perch.Foot), Take(perch.Post), Take(perch.Deck), Take(perch.Seat), Take(perch.Pillow)) };
        if (e.Showcase is { } s)
        {
            // Consoles whose boxes have the same size share what is around them, and so do those that use the same mesh.
            var (sizes, shapes) = (new Dictionary<(Vector3, bool), (Holder, int)[]>(), new Dictionary<Mesh, int>());
            foreach (var k in Kit.All.Values) foreach (var prized in new[] { false, true })
            {
                var size = (s.Size(k, prized), prized);
                if (!sizes.TryGetValue(size, out var all)) sizes[size] = all = [.. s.Of(k, prized).Select(h => (h, shapes.TryGetValue(h.Shape, out var n) ? n : shapes[h.Shape] = Take(h.Shape)))];
                plot.Around[(k.Id, prized)] = all;
            }
        }
        if (e.Own is { } name) for (var i = from; i < before + to.Count; i++) own[i] = name;
        return plot;
    }

    /// <summary>It stands on the desk, in it or under it, or is the seat before it. What hangs on the wall behind is not.</summary>
    internal static bool OnDesk(Prop p)
    {
        if (p.Desk is { } said) return said;
        if (p.InBays || p.AtEnd || p.Every > 0 || p.Shape.Count.Points == 0) return false;
        var (min, max) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        foreach (var v in p.Shape.Vertices) { var at = Vector3.Transform(v.At, p.At); (min, max) = (Vector3.Min(min, at), Vector3.Max(max, at)); }
        var mid = (min + max) / 2;
        // A rug lies there also under a machine.
        if (max.Y < 0.04f || mid.Y > 1.35f || min.Y < -0.5f) return false;
        return mid.X is > -1.15f and < 0.82f && (mid.Z is > -0.74f and < 0.20f || mid.Z is >= 0.20f and < 2.2f);
    }

    // ---- The looks that nobody asked for first ----

    private sealed record Rest(List<Mesh> Shapes, Dictionary<Era, Plot> Rooms, Dictionary<int, string> Own, Strips Writing);
    private readonly ManualResetEventSlim _asked = new();
    /// <summary>Makes the other looks, which takes some seconds. Together they are hundreds of megabytes, here and on the graphics card, so they wait until somebody looks for another one.</summary>
    public void Ask() => _asked.Set();
    private readonly TaskCompletionSource<Rest> _rest = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private void Others()
    {
        try
        {
            var (shapes, rooms, own) = (new List<Mesh>(), new Dictionary<Era, Plot>(), new Dictionary<int, string>());
            foreach (var e in Era.All) if (!Rooms.ContainsKey(e)) rooms[e] = Build(e, shapes, _all.Count, own);
            _rest.SetResult(new(shapes, rooms, own, _ink.Press()));
        }
        catch (Exception e) { _rest.SetException(e); }
    }
    public bool Has(Skin s) => s.Rooms.All(Rooms.ContainsKey);
    /// <summary>All others are made, and wait for <see cref="Merge"/>.</summary>
    public bool More => !_merged && _rest.Task.IsCompletedSuccessfully;
    private bool _merged;
    /// <summary>They come to those that are in use. By whoever draws, and only while that uses none of this.</summary>
    /// <param name="wait">Until they are made.</param>
    public void Merge(bool wait = false)
    {
        if (_merged || !wait && !More) return;
        Ask();
        var rest = _rest.Task.GetAwaiter().GetResult();
        _merged = true;
        _all.AddRange(rest.Shapes);
        foreach (var (e, p) in rest.Rooms) Rooms[e] = p;
        foreach (var (i, o) in rest.Own) _own[i] = o;
        _writing = rest.Writing;
    }

    /// <summary>All others onto the graphics card before they are in use, see <see cref="Merge"/>. On any thread, once there are <see cref="More"/>.</summary>
    public Renderer.Load Prepare(Renderer r)
    {
        var rest = _rest.Task.Result;
        return r.Prepare([.. _all.Select((m, i) => (m, _own.GetValueOrDefault(i))), .. rest.Shapes.Select((m, i) => (m, rest.Own.GetValueOrDefault(_all.Count + i)))], rest.Writing);
    }

    public int Count => _all.Count;
    /// <summary>The shape with a number.</summary>
    internal Mesh this[int shape] => _all[shape];
    /// <summary>All of it onto the graphics card, in the same order, so that the numbers are right.</summary>
    public void Give(Renderer r) => r.Take(r.Prepare([.. _all.Select((m, i) => (m, _own.GetValueOrDefault(i)))], _writing));
}

/// <summary>What is known about the pictures of a game right now, for drawing it.</summary>
internal interface ICovers
{
    /// <summary>Puts the pictures of a game on its box or its sticker, as far as they are there.</summary>
    void Dress(ref Thing thing, Place place, bool near);
    void Dress(ref Thing thing, Bay sign);
    /// <summary>Puts its own sticker or print on the cartridge or the disc of a game.</summary>
    void Label(ref Thing thing, Place place);
}

/// <summary>
/// What happens in the room, as a play that can be stopped and run backwards at any point. <see cref="T"/> is the time in it: 0 is the box in
/// front of the shelf, <see cref="End"/> the console running. <see cref="Z"/> is how far the camera has gone from there to the screen. Everything is
/// worked out from these numbers and from which game is in focus, so nothing can get out of step.
/// </summary>
internal sealed partial class World(Models models, Shelf shelf, ICovers covers)
{
    // The hours of the play, in seconds. Each thing begins before the one before it has ended, so that nothing waits. What comes after the blowing is sooner when nobody blows.
    public const float Arrive = 0.72f, OpenBox = 0.46f, TakeOut = 0.76f, Out = 1.06f, BlowFrom = 1.42f, BlowTo = 2.30f, Zoom = 1.35f;
    public float OverSlot => _blow ? 2.82f : 1.58f;
    public float In => OverSlot + 0.25f;
    public float Pushed => OverSlot + 0.47f;
    /// <summary>A coin takes this long, and then the camera has a longer way back.</summary>
    private float Paid => Focus?.Kit.Pays is null ? 0 : 0.94f;
    public float Switch => OverSlot + 0.60f + Paid;
    public float On => OverSlot + 0.72f + Paid;
    public float End => OverSlot + 1.00f + 1.35f * Paid;
    /// <summary>How fast the play runs on the way back, and how it slows down while the box goes home to its shelf, so that it settles there instead of stopping. Not for somebody in a hurry.</summary>
    public static float Homeward(float t, bool hurry) => hurry ? 2.325f : Homewards * Ease.Mix(0.55f, 1, Ease.Part(t, 0, Arrive));
    /// <summary>Calmly: 1.3 times as long as it once took, which was too sudden. The sounds on the way back, in <see cref="Ears"/>, are timed for this speed.</summary>
    internal const float Homewards = 1.55f / 1.3f;
    public const float Lens = 0.315f;
    /// <summary>
    /// When a game is started again: the camera comes to the console, where a finger lies on the button until somebody is sure. Then it goes down and
    /// up again, and the camera goes back to the game.
    /// </summary>
    public const float Near = 0.55f, Down = Near, Cut = 0.65f, Up = 0.82f, Again = 0.92f, Away = 0.90f, Done = 1.50f;

    /// <summary>There is nothing but what is held, with the picture of a game that runs behind it. The light is that of the room, so that it looks as it does there.</summary>
    public bool Afloat { get; init; }
    public Shelf Shelf { get; private set; } = shelf;
    public Models Models => models;
    public Place? Focus { get; private set; }
    public float T, Z;
    /// <summary>The time in the short play of starting again, and how much the camera belongs to it. Both are 0 otherwise.</summary>
    public float R, Reach;
    /// <summary>How far the button is down, and how black the picture is because of that.</summary>
    public float Press => Ease.Soft(R, Down, Cut) * (1 - Ease.Soft(R, Up, Again));
    /// <summary>The finger that lies on it: the button gives a little, as if it was about to be pressed, and there is more light on it.</summary>
    public float Touch => Ease.Soft(R, Near - 0.20f, Near) * (1 - Ease.Soft(R, Up, Again)) * (0.24f + 0.10f * Life * MathF.Sin(Clock * 3.4f));
    public float Shine => Ease.Soft(R, Near - 0.25f, Near) * (1 - Ease.Soft(R, Down, Cut)) * (0.70f + 0.30f * Life * MathF.Sin(Clock * 3.4f));
    public float Blank => Ease.Soft(R, Cut - 0.03f, Cut + 0.02f) * (1 - Ease.Soft(R, Again - 0.04f, Again + 0.16f));
    public void Restart(float to) => (R, Reach, Z) = (to, 1, to < Near ? 1 - to / Near : Ease.Part(to, Away, Done));
    /// <summary>From the whole room to the shelf when it opens: 1 is the whole room.</summary>
    public float Wide = 1;
    private readonly Dictionary<Place, Spring> _out = [];
    private Spring _x, _y, _quick, _row;
    /// <summary>
    /// The bookcase in the room is only a few parts long, however many games there are. In the middle of it the games slide along instead of the
    /// one who looks: this is how far. It moves only while neither end of the bookcase can be seen, so nobody notices. <see cref="_x"/> is where
    /// the camera is in the room, and the place in the long row of all games is both together.
    /// </summary>
    private Spring _slid;
    private bool _settled = true;
    /// <summary>How many parts the bookcase has: enough that its ends are out of sight from the middle.</summary>
    public int Parts => Math.Min(Shelf.Bays.Count, Slots(Aspect));
    public static int Slots(float aspect) => aspect > 2 ? 5 : 3;
    private float SlideFor(Place p) => Math.Clamp(p.Bay - Slots(Aspect) / 2, 0, Shelf.Bays.Count - Parts) * Plan.BayStep;
    /// <summary>From here to there in the room, neither end of the bookcase is in the picture.</summary>
    private (float From, float To) Middle
    {
        get
        {
            var reach = (1.12f + 0.10f + Behind) * Lens * Aspect + 0.03f;
            return (Plan.ShelfX + reach, Plan.ShelfX + Parts * Plan.BayStep - reach);
        }
    }
    /// <summary>How much farther away whoever looks stands in this room. Never so far that the ends of the bookcase could be seen while it slides.</summary>
    private float Behind => Math.Clamp(Ease.Mix(_was.Back, _is.Back, Ease.Soft(_change)), -0.40f, Math.Max(0, ((Slots(Aspect) * Plan.BayStep - 0.96f) / 2 - 0.03f) / (Lens * Aspect) - 1.22f));
    private bool Unseen => Middle is var m && _x.Now >= m.From - 0.02f && _x.Now <= m.To + 0.02f;
    /// <summary>Where a place in the row of all games is in the room now.</summary>
    private float Here(float x) => x + _off - _slid.Now - Turned;
    private Vector3 Here(Vector3 at) => at with { X = Here(at.X) };
    /// <summary>How far the pattern of a room has slid along with that. Before a tower nothing does: only the tower turns.</summary>
    private float SlidIn(Era e) => e.Rack.Turns ? 0 : _slid.Now + _passed;
    public float Slid => SlidIn(_is);
    /// <summary>How far a tower has turned, in the length of its shelves, and where the camera stands before it or before a straight shelf.</summary>
    private float Turned => Turns * (_x.Now - Front);
    private float Stands => _x.Now - Turned;
    private const float Front = Plan.ShelfX + 0.50f;
    public float LooksAt => Stands;
    /// <summary>How far along the row of all games the shelf in the room is, without what was left out on the way.</summary>
    public float Past => _slid.Now;

    // ---- A long way ----

    /// <summary>
    /// A leap over many parts of the shelf is no longer than one over a few, as the way to the television never is: what lies between is left out. The parts that
    /// are in sight stay where they are, and those around the goal come right after them. Here is which part stands at a place that would have another one
    /// by its number. A number that no part has is a place without any.
    /// </summary>
    private readonly Dictionary<int, int> _left = [];
    /// <summary>How far the part that is being looked at stands from its place by its number, and all that was left out so far, which the room does not know of.</summary>
    private float _off, _passed;
    public bool Leaping => _left.Count > 0;
    /// <summary>The wall itself is being changed.</summary>
    private bool _changes;
    private int BayAt(int slot) => _left.TryGetValue(slot, out var bay) ? bay : slot;
    /// <summary>Where a part of the shelf stands. For a moment it may be at two places, and then the nearer one counts.</summary>
    private int SlotOf(int bay)
    {
        var (at, best) = ((_x.Now + _slid.Now - Plan.ShelfX) / Plan.BayStep - 0.5f, _left.ContainsKey(bay) ? int.MaxValue : bay);
        foreach (var (slot, b) in _left) if (b == bay && Math.Abs(slot - at) < Math.Abs(best - at)) best = slot;
        return best == int.MaxValue ? bay : best;
    }
    /// <summary>How far somebody has really gone along the shelf, and the parts around, each with where it is from there.</summary>
    internal float Went => _x.Now + _slid.Now + _passed;
    internal IEnumerable<(int Bay, float X)> Wall(float wide)
    {
        for (var slot = 0; slot < Shelf.Bays.Count; slot++) if (!_left.ContainsKey(slot)) if (At(slot) is var x && Math.Abs(x) < wide) yield return (slot, x);
        foreach (var (slot, bay) in _left) if (bay >= 0 && bay < Shelf.Bays.Count && At(slot) is var x && Math.Abs(x) < wide) yield return (bay, x);
        float At(int slot) => Plan.ShelfX + (slot + 0.5f) * Plan.BayStep - _x.Now - _slid.Now;
    }
    private float Aside(Place p) => _left.Count == 0 || p.Bay == Focus?.Bay ? 0 : (SlotOf(p.Bay) - p.Bay) * Plan.BayStep;
    /// <summary>The places that are in sight, or nearly, from somewhere along the row.</summary>
    private (int From, int To) InSight(float at)
    {
        var wide = (1.12f + 0.10f + Behind) * Lens * Aspect + 0.45f;
        return ((int)MathF.Floor((at - wide - Plan.ShelfX) / Plan.BayStep), (int)MathF.Floor((at + wide - Plan.ShelfX) / Plan.BayStep));
    }
    private const float Fastest = 24;
    private void Leap(Place to)
    {
        var at = _x.Now + _slid.Now;
        var (from, till) = InSight(at);
        var goal = InSight(WantX + SlideFor(to));
        int by;
        // Back to what is still in sight, or on to something else. After several leaps in a row there may be something else beside it than belongs there.
        bool Whole(int slot) => Enumerable.Range(from, till - from + 1).All(k => k + to.Bay - slot is var there && (there < goal.From || there > goal.To || BayAt(k) == there));
        if (_left.Where(l => l.Key >= from && l.Key <= till && l.Value == to.Bay && Whole(l.Key)).Select(l => (int?)l.Key).FirstOrDefault() is { } still) by = to.Bay - still;
        else
        {
            var on = to.Bay >= BayAt((int)MathF.Floor((at - Plan.ShelfX) / Plan.BayStep));
            by = on ? goal.From - till - 1 : goal.To - from + 1;
            if ((on ? by <= 0 : by >= 0) && !_left.Keys.Any(k => k >= goal.From && k <= goal.To)) return;
        }
        if (by == 0) return;
        // Two more on each side, for what is seen farther back and for whoever turns round.
        var seen = Enumerable.Range(from - 2, till - from + 5).Where(k => k >= from && k <= till || k + by < goal.From || k + by > goal.To).Select(k => (Slot: k + by, Bay: BayAt(k))).ToList();
        _left.Clear();
        foreach (var (slot, bay) in seen) if (slot != bay) _left[slot] = bay;
        _slid.Now += by * Plan.BayStep;
        _passed -= by * Plan.BayStep;
    }

    /// <summary>Along the row, as one movement: the camera goes where the bookcase has room for it, and the games do the rest while neither end is in sight.</summary>
    private void Along(float seconds)
    {
        var (slide, m) = (SlideFor(Focus!), Middle);
        // Not even one in sight belongs to the way any more.
        if (Leaping && InSight(_x.Now + _slid.Now) is var (from, till) && !_left.Keys.Any(k => k >= from && k <= till)) _left.Clear();
        // From where it leads to, for that is exact also at the end of a long row.
        var goal = 0f;
        var (far, ends) = (_slid.Now - slide, WantX - (_slid.Now - slide));
        // First to the middle, when the way would not lead there by itself.
        if (far != 0 && _x.Now < m.From && ends < m.From) goal = m.From + 0.04f - ends;
        else if (far != 0 && _x.Now > m.To && ends > m.To) goal = m.To - 0.04f - ends;
        var before = _row.Now = _x.Now - WantX + far;
        _row.Step(goal, Leaping ? 0.105f : 0.13f, seconds);
        // One leap right after another does not get faster and faster.
        if (_row.Now - before is var gone && Math.Abs(gone) > Fastest * seconds) (_row.Now, _row.Speed) = (before + Math.Sign(gone) * Fastest * seconds, Math.Sign(gone) * Fastest);
        // Where the camera would be if the games stood still.
        var x = _x.Now + _row.Now - before;
        if (far != 0 && (x >= m.From && x <= m.To || Unseen))
        {
            _x.Step(Math.Clamp(WantX, m.From, m.To), 0.13f, seconds);
            var left = _row.Now + WantX - Math.Clamp(_x.Now, m.From, m.To);
            // There, or past it.
            if (Math.Abs(left) < 0.0005f || left > 0 != far > 0) left = 0;
            _slid.Now = left == 0 ? slide : slide + left;
            _x.Now = _row.Now + WantX - left;
        }
        else (_x.Now, _x.Speed) = (x, _row.Speed);
        _settled = _slid.Now == slide;
        if (_settled && _row.Rests(goal)) { _x.Jump(WantX); _left.Clear(); }
    }
    private bool _placed;
    /// <summary>The kit whose console stands on the table. Changes only when nobody sees it.</summary>
    public Kit? Station { get; private set; }

    // What the engine says about the picture.
    public float Bright = 1;
    /// <summary>The width of the picture against its height.</summary>
    public float Shape = 4f / 3;
    /// <summary>How much of the height of the screen the picture has at the end.</summary>
    public float Fill = 1;
    public float Aspect = 16f / 9;
    public float Clock;
    /// <summary>How far the tube has warmed up, and how far it has gone out: first to a line, then to a point.</summary>
    public float Warm, Off;
    /// <summary>
    /// What the television shows while the game is on its way: how far the tube has warmed up for that, how far it has gone out again, and how far it is
    /// on the way from there to the game. Halfway the picture is another one. A handheld lights up by itself, and there <see cref="Swap"/> stays 0.
    /// </summary>
    public float Tape, Fold, Swap;
    public const float Caught = 0.42f;
    public bool Taped => Tape > 0 && Swap < Caught;
    /// <summary>What turns in the console is at its speed.</summary>
    public bool Turning => T >= Switch + 0.3f && Off == 0 && Fold == 0 && Press < 0.5f;
    /// <summary>The camera is where the television is seen, also with a handheld.</summary>
    public float Watch;
    /// <summary>Whether somebody blows on it this time. Changes only while nothing is on its way, or after <see cref="OverSlot"/>, where both ways are the same but for the hour.</summary>
    public bool Blow { get => _blow; set { var was = OverSlot; _blow = value; if (T >= was) T += OverSlot - was; } }
    private bool _blow;
    /// <summary>On the way back there is no dust.</summary>
    public bool Back;
    /// <summary>How black everything is, for the beginning.</summary>
    public float Fade;
    /// <summary>The camera moves a little by itself, as long as somebody is there.</summary>
    public float Life = 1;
    /// <summary>How far the middle of the picture is from that of the screen, in halves of its height: half a point, when its size is odd.</summary>
    public Vector2 Shift;

    /// <summary>Another set of games. The same game stays in focus when it is still there.</summary>
    public void Change(Shelf shelf)
    {
        var (old, before) = (Focus, Shelf);
        _left.Clear();
        // Where every box is seen now. When the wall changes in front of somebody, they glide from there.
        var seen = new Dictionary<(string, Section), Vector3>();
        if (_placed && T <= 0) foreach (var p in before.Places) if (Here(p.At.X) is > -1 and < 6) seen[(p.Game.Id, p.Section)] = Here(p.At + Moved(p));
        Shelf = shelf;
        _from.Clear();
        _out.Clear();
        Focus = null;
        if (shelf.Places.Count == 0) return;
        var same = old is null ? null : shelf.Again(old);
        _changes = true;
        Look(same ?? shelf.Places[Math.Min(old?.Index ?? 0, shelf.Places.Count - 1)]);
        _changes = false;
        if (same is not null && old is not null && _placed)
        {
            if (same.Game.Id == old.Game.Id) _out[same] = new() { Now = 1 };
            if (T > 0)
            {
                // Nobody sees the wall: whoever comes back finds everything in its place.
                _slid.Jump(SlideFor(same));
                _x.Jump(WantX);
                _y.Jump(WantY);
                _settled = true;
            }
            else
            {
                // Another part may have come in front of this one, or gone. Whoever looks goes along and sees nothing of that. All the rest is a way to go.
                float? First(Shelf s) => s.Bays.FirstOrDefault(b => b.Section == old.Section && (b.Section != Section.Console || b.Lines.Any(l => l.Any(p => p.Kit.Machine == old.Kit.Machine))))?.X;
                var shift = First(shelf) - First(before) ?? 0;
                var slid = Math.Clamp(_slid.Now + shift, 0, (shelf.Bays.Count - Parts) * Plan.BayStep);
                _x.Now += _slid.Now + shift - slid;
                _slid.Now = slid;
                _settled = false;
                foreach (var p in shelf.Places)
                {
                    if (Here(p.At.X) is < -1 or > 6) continue;
                    // What is new comes from the back of the shelf.
                    var off = seen.TryGetValue((p.Game.Id, p.Section), out var at) ? at - Here(p.At) : new(0, 0, -0.16f);
                    if (off.Length() is > 0.0005f and < 1.3f) _from[p] = off;
                }
                _moving = 0;
            }
        }
        if (_placed && T <= 0) Leap(Focus!);
        if (Station is null || !shelf.Places.Any(p => p.Kit.Machine == Station)) Station = Focus!.Kit.Machine;
    }

    /// <summary>How far the boxes were from their places when the wall changed, and how long ago that was.</summary>
    private readonly Dictionary<Place, Vector3> _from = [];
    private float _moving;
    private const float Glide = 0.55f;
    private Vector3 Moved(Place p)
    {
        if (_from.Count == 0 || !_from.TryGetValue(p, out var off)) return Vector3.Zero;
        var u = Ease.Soft(_moving, 0, Glide);
        // In front of the others, not through them.
        var hop = off.X != 0 || off.Y != 0 ? 0.05f * MathF.Sin(MathF.PI * u) : 0;
        return off * (1 - u) + new Vector3(0, 0, hop);
    }

    public void Look(Place at)
    {
        Focus = at;
        Station ??= at.Kit.Machine;
        if (_placed && T <= 0 && !_changes) Leap(at);
        if (!_out.ContainsKey(at)) _out[at] = default;
    }

    /// <summary>The box and what is beside it are in the middle together.</summary>
    private static float Side(Place p) => p.At.X + p.Kit.MediaSize.X * 0.38f;
    /// <summary>At the beginning of the shelf there is more to see to the right.</summary>
    private float WantX => Math.Max(Side(Focus!), Plan.ShelfX + 0.36f) - SlideFor(Focus!);
    /// <summary>The camera follows down to the lowest line, so that no box is behind the words. Only at the top it stops sooner.</summary>
    private static float High(Place p) => Math.Min(p.At.Y, 1.18f) - 0.075f;
    private float WantY => High(Focus!);

    public void Step(float seconds)
    {
        Clock += seconds;
        Time += seconds * Life;
        Whole += (Showing ? seconds : -seconds) / 0.9f;
        Whole = Math.Clamp(Whole, 0, 1);
        if (_from.Count > 0 && (_moving += seconds) >= Glide) _from.Clear();
        if (Focus is null) return;
        if (!_placed || _shape != Slots(Aspect)) { _slid.Jump(SlideFor(Focus)); _x.Jump(WantX); if (!_placed) _was = _is = Skin.For(Focus.Kit); if (!_placed) _y.Jump(WantY); (_placed, _shape) = (true, Slots(Aspect)); }
        var before = _x.Now + _slid.Now;
        Along(seconds);
        var along = seconds > 0 ? (_x.Now + _slid.Now - before) / seconds : 0;
        _y.Step(WantY, 0.13f, seconds);
        // While somebody runs along the shelf, boxes only lean out a little.
        _quick.Step(Math.Clamp(Math.Abs(along) / 1.1f - 0.35f, 0, 1), 0.06f, seconds);
        foreach (var p in _out.Keys.ToList())
        {
            var s = _out[p];
            var to = p == Focus ? T > 0 ? 1 : 1 - 0.75f * _quick.Now : 0;
            s.Step(to, p == Focus ? 0.085f : 0.065f, seconds);
            if (p != Focus && s.Now < 0.002f) _out.Remove(p); else _out[p] = s;
        }
        Dress(seconds);
        Held(seconds);
        // The console is exchanged while the table is out of sight. When it is in sight, it is lifted away and the next one is put down.
        if (Station != Focus.Kit.Machine)
        {
            _wait += seconds;
            if (Stands - Lens * Aspect * 1.3f > 0.65f && T <= 0 && Wide <= 0 && Whole <= 0) (_other, Station, _lift) = (Focus.Kit.Machine, Focus.Kit.Machine, 0);
            else if (T > 0 || _wait > 0.25f) { _other = Focus.Kit.Machine; _lift += seconds / 0.32f; if (_lift >= 1) (_other, Station, _lift) = (Station, Focus.Kit.Machine, 1); }
        }
        else { _wait = 0; if ((_lift = Math.Max(0, _lift - seconds / 0.36f)) == 0) _other = Station; }
        // When nobody has done anything for long, they stop as everything else does.
        Stroll(T > 0 ? seconds : seconds * Life);
    }

    private float _lift, _wait;
    /// <summary>While consoles are exchanged: the one that comes next, or the one that was there.</summary>
    private Kit? _other;
    /// <summary>How much is there of something that some consoles need and others do not. It goes and comes as they are exchanged.</summary>
    private float There(Func<Kit, bool> needs) => Station is not { } k ? 1 : needs(k) ? _other is { } o && !needs(o) ? 1 - Ease.Soft(_lift) : 1 : 0;
    private float Desk => There(static k => !k.Stands);
    /// <summary>How far the console is above the table, while it is exchanged for another.</summary>
    public float Lifted => _lift;

    // ---- Which room ----

    private Era _was = Era.Years[1], _is = Era.Years[1];
    /// <summary>Which look of the room was chosen.</summary>
    public Skin Skin { get; set; } = Skin.All[0];
    /// <summary>The time in the room itself, for what moves there. It slows down and stops with <see cref="Life"/>.</summary>
    public float Time;
    /// <summary>Somebody wants to see all of the room, to choose its look, and how far the camera has gone back for that.</summary>
    public bool Showing;
    public float Whole { get; private set; }
    /// <summary>One look is changed for another, not only the room of some years for that of others.</summary>
    private bool Crossing => _change < 1 && (_was.Own ?? "") != (_is.Own ?? "");
    private float _change = 1, _asked;
    /// <summary>Where the bookcase ends.</summary>
    private float Ends => Afloat ? EndOf(Slots(Aspect), Aspect) : EndOf(Shelf, Aspect);
    /// <summary>Where the bookcase ends, which says how long the room is.</summary>
    public static float EndOf(Shelf shelf, float aspect) => EndOf(shelf.Bays.Count, aspect);
    public static float EndOf(int bays, float aspect) => Plan.ShelfX + Math.Min(bays, Slots(aspect)) * Plan.BayStep + Plan.BayPost;
    public Look Room => new(_was, _is, _change, Ends, Now, Crossing, Curl, Hub);
    /// <summary>What the lights do at this moment.</summary>
    private Live Now
    {
        get
        {
            var (a, b, mix) = (_was.Lives?.Invoke(Time) ?? new(), _is.Lives?.Invoke(Time) ?? new(), Ease.Soft(_change));
            return new() { Sun = Ease.Mix(a.Sun, b.Sun, mix), Lamp = Desk * Ease.Mix(a.Lamp, b.Lamp, mix), Track = Ease.Mix(a.Track, b.Track, mix), Strip = Ease.Mix(a.Strip, b.Strip, mix), Moving = mix < 0.5f ? a.Moving : b.Moving, MovingColour = Vector3.Lerp(a.MovingColour, b.MovingColour, mix) };
        }
    }

    /// <summary>The room is always one of the years of the console in focus. It changes when somebody has stopped there, or is on the way to the television.</summary>
    private void Dress(float seconds)
    {
        var want = Skin.For(Focus!.Kit);
        // Whoever is already at the next theme does not wait for this one.
        if (_change < 1) { _change = Math.Min(1, _change + seconds / (!Crossing ? 0.7f : want != _is ? 0.45f : Showing ? 1.2f : 1.9f)); return; }
        if (want == _is) { _asked = 0; _was = _is; return; }
        _asked += seconds;
        if (T <= 0 && _asked < 0.30f && !Showing || models?.Rooms.ContainsKey(want) == false || !Renderer.Known(new(_is, want, 0, Ends, new()))) return;
        (_was, _is, _change, _asked) = (_is, want, 0, 0);
    }
    private int _shape;

    /// <summary>Nothing moves by itself just now.</summary>
    public bool Still => Focus is null || Settled && Rests && !Leaping && _from.Count == 0 && _lift == 0 && Station == Focus.Kit.Machine && _change >= 1 && Skin.For(Focus.Kit) == _is && (Whole == 0 && !Showing) && _x.Rests(WantX) && _slid.Now == SlideFor(Focus) && _y.Rests(WantY) && _out.All(o => o.Value.Rests(o.Key == Focus ? 1 : 0));

    // ---- How the games stand ----

    /// <summary>From how it is in the one look to how it is in the other, while they change.</summary>
    private float Blend(Func<Rack, float> of) => _change >= 1 ? of(_is.Rack) : Ease.Mix(of(_was.Rack), of(_is.Rack), Ease.Soft(_change));
    private Rack Rack => _change < 0.5f ? _was.Rack : _is.Rack;
    private float Curl => Blend(static r => r.Curl);
    private float Turns => Blend(static r => r.Turns ? 1 : 0);
    /// <summary>Whoever looks at all of the room sees the shelf from its beginning.</summary>
    private float Hub => Ease.Mix(Stands, Front, Ease.Soft(Math.Max(Wide, Whole)));
    private static readonly Pose Straight = new(Vector3.Zero, Quaternion.Identity);

    /// <summary>The left end of a part of the bookcase, also of those that would come before the first or after the last.</summary>
    private float Left(int bay) => Here(Plan.ShelfX + bay * Plan.BayStep);
    /// <summary>Where something of a part of the bookcase really is. It comes as if all of it was straight.</summary>
    private Pose Stand(Pose q, int bay)
    {
        if (Curl is not 0 and var curl)
        {
            var x = q.At.X;
            q = (q with { At = q.At - new Vector3(x, 0, Plan.ShelfFront) }).In(Rack.Bent(x, Hub, curl));
        }
        return q;
    }
    /// <summary>The same for a shape that is a whole part of the bookcase, or lies along it. It is bent already.</summary>
    private Matrix4x4 Along(int bay)
    {
        return Matrix4x4.CreateTranslation(0, 0, -Plan.ShelfFront) * Rack.Bent(Left(bay), Hub, Curl).Matrix;
    }
    /// <summary>The middle of the foot of a place, and how one stands there where they don't all stand straight. While the look changes it is in between.</summary>
    private Vector3 Foot(Bay bay, int row, float x) => new(Here(x), bay.Floor(row), Plan.ShelfFront - 0.046f);
    private Pose Stood(Bay bay, int row, int column, int index)
    {
        Pose Of(Era e) => e.Showcase?.Stands?.Invoke(index, row, column, bay.Rows) ?? Straight;
        return _change >= 1 ? Of(_is) : Pose.Between(Of(_was), Of(_is), Ease.Soft(_change));
    }
    /// <summary>What belongs to a place of the wall, from its foot to where it is in the room.</summary>
    private Matrix4x4 Placed(int bay, int row, int column, int index, float x)
    {
        var own = Stood(Shelf.Bays[bay], row, column, index);
        return Stand(own with { At = own.At + Foot(Shelf.Bays[bay], row, x) }, bay).Matrix;
    }
    /// <summary>What is around the games of a part of the wall, also where none stands.</summary>
    private void Surround(List<Thing> things, Models.Plot of, Era era, int i, Bay bay, bool empty, float seen)
    {
        if (era.Showcase is not { } s || s != Shelf.Showcase || seen <= 0.002f) return;
        var some = bay.Lines.SelectMany(l => l).First().Kit;
        for (var row = 0; row < bay.Rows; row++) for (var column = 0; column < bay.Columns; column++)
        {
            var p = !empty && column < bay.Lines[row].Count ? bay.Lines[row][column] : null;
            var x = Plan.ShelfX + i * Plan.BayStep + bay.Middle(column) - bay.X;
            if (Gone(Here(x))) continue;
            var n = p?.Index ?? i * 31 + row * 7 + column;
            var own = Stood(bay, row, column, n);
            var at = Stand(own with { At = own.At + Foot(bay, row, x) }, i).Matrix;
            foreach (var (h, shape) in of.Around[((p?.Kit ?? some).Id, bay.Section != Section.Console)])
                if ((p is not null || h.Always) && (h.Only < 0 || h.Only == (n % 3 + 3) % 3)) things.Add(new(shape, h.At * at) { Tint = h.Tint, Slide = Slid, Bulb = 2 * Now.Strip, Seen = seen });
        }
    }
    /// <summary>A game on its shelf, where nobody touches it.</summary>
    private Pose Kept(Place p, float aside = 0)
    {
        var home = p.Home;
        home = home with { At = Here(home.At) + Moved(p) + new Vector3(aside, 0, 0) };
        var foot = Foot(Shelf.Bays[p.Bay], p.Row, p.At.X + p.Beside / 2);
        var own = Stood(Shelf.Bays[p.Bay], p.Row, p.Column, p.Index);
        return Stand((home with { At = home.At - foot }).In(own with { At = own.At + foot }), p.Bay);
    }
    /// <summary>So far along that it is behind the tower.</summary>
    private bool Gone(float x) => MathF.Abs(Curl * (x - Hub)) > 2.4f;

    // ---- The box ----

    /// <summary>A box on its way out of the shelf, over the edge of the board, until it floats in front of the others.</summary>
    private Pose Leaned(Place p, float s)
    {
        var (lift, turn) = (Ease.Soft(s, 0, 0.6f), Ease.Soft(s, 0.1f, 1));
        var sway = turn * Life;
        var home = p.At + Moved(p);
        var before = new Pose(new(Here(home.X), home.Y + 0.0022f * sway * MathF.Sin(Clock * 1.1f), Plan.ShelfFront + 0.215f), Pose.Turned(-2 + 0.8f * sway * MathF.Sin(Clock * 0.83f), 9 + 2.4f * sway * MathF.Sin(Clock * 0.61f)));
        // From a tower it comes straight out of its own place, also while that is turning away.
        var at = Pose.Between(Kept(p), Stand(before, p.Bay), turn);
        return at with { At = at.At + new Vector3(0, 0.016f * lift, 0) };
    }

    /// <summary>Its cartridge or disc, seen from the box: it comes out from behind it, and is back there when the box is taken away.</summary>
    private Pose Beside(Place p, float s)
    {
        var k = p.Kit;
        var rest = p.Beside > 0 ? k.Peeking(p.Beside) : k.Behind;
        var u = Ease.Soft(s, 0.25f, 1);
        var at = Pose.Between(rest, k.Beside, u);
        // Around the edge of the box, not through it.
        at = at with { At = at.At + new Vector3(0, 0, -0.012f * MathF.Sin(MathF.PI * u)), Turn = Quaternion.Normalize(at.Turn * Pose.Turned(0, 5 * u * Life * MathF.Sin(Clock * 0.72f + 1))) };
        return p == Focus && T > 0 ? Pose.Between(at, k.Behind, Ease.Soft(T, 0, Tucked)) : p == Focus && H > 0 ? Pose.Between(at, k.Behind, Ease.Soft(H, 0, 0.35f)) : at;
    }

    /// <summary>Those next to the one that comes out make room for it.</summary>
    private float Aside(Place p, float s)
    {
        // In a place of its own it stays in the middle.
        if (Shelf.Showcase is not null) return 0;
        var all = 0f;
        foreach (var (q, o) in _out)
        {
            if (q == p || q.Bay != p.Bay || q.Row != p.Row) continue;
            var far = p.At.X - q.At.X;
            all += MathF.Sign(far) * 0.022f * Ease.Soft(Math.Min(1, o.Now)) * MathF.Exp(-(far * far) / 0.09f);
        }
        if (all == 0) return 0;
        var (left, right) = (Shelf.Bays[p.Bay].X + Plan.BayPost + p.Kit.Box.X / 2 + 0.003f, Shelf.Bays[p.Bay].X + Plan.BayStep - p.Kit.Box.X / 2 - p.Beside - 0.003f);
        return (Math.Clamp(p.At.X + all, Math.Min(left, p.At.X), Math.Max(right, p.At.X)) - p.At.X) * (1 - Ease.Soft(s));
    }

    /// <summary>Where the box of a game is now.</summary>
    public Pose Box(Place p) { _off = Aside(p); var at = BoxAt(p); _off = 0; return at; }
    private Pose BoxAt(Place p) => p == Focus && T > 0 ? BoxWay(p, T) : p == Focus && H > 0 ? Grip(p, Camera()) : Leaned(p, _out.TryGetValue(p, out var s) ? Math.Min(1, s.Now) : 0);

    /// <summary>Where its cartridge or disc is, on the way to the console.</summary>
    public Pose Media(Place p) => MediaAt(p, T);

    // ---- The game out of it ----

    private static readonly Vector3 Mouth = new(0.150f, 0.985f, 0.960f);

    private Pose MediaAt(Place p, float t)
    {
        var k = p.Kit;
        var table = k.At;
        // Small ones are held nearer.
        var blown = new Pose(0.105f, 0.875f, 0.50f, -64, -6);
        blown = blown with { At = Vector3.Lerp(Mouth, blown.At, Math.Clamp(k.MediaSize.X / 0.120f, 0.52f, 1)) };
        // Some are taller than others or go in with their other end.
        var fits = k.Fits(Shells.Of(p.Game).Form);
        blown = (new Pose(0, 0, 0) with { Turn = fits.Turn }).In(blown);
        var above = fits.In(k.Above).In(table);
        var way = new Way();
        if (Blow)
        {
            if (t < BlowFrom) return Unpacked(p, t, blown, BlowFrom);
            way.Key(BlowFrom, blown, true).Key(BlowTo, blown, true);
        }
        else if (t < OverSlot) return Unpacked(p, t, above, OverSlot);
        way.Key(OverSlot, above, true);
        if (k.Between is { } between) way.Key(In, fits.In(between).In(table), true).Key(Pushed, fits.In(k.Slot).In(table));
        else way.Key(In + 0.08f, fits.In(k.Slot).In(table));
        var pose = way[t];
        if (t > In && k.Slides != default) pose = k.Slot.In(table) with { At = k.Slot.In(table).At + k.Slides * Moves(k, t).Lid };
        if (k.Turns && t > Pushed) pose = pose with { Turn = Quaternion.Normalize(pose.Turn * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -Spun(t))) };
        if (Blow && t > BlowFrom && t < BlowTo)
        {
            // It is moved along in front of the mouth, there and back, and trembles in the breath.
            var u = Ease.Part(t, BlowFrom, BlowTo);
            var swing = MathF.Sin(MathF.Tau * u) * Ease.Soft(u, 0, 0.2f) * Ease.Soft(1 - u, 0, 0.2f);
            var breath = Breath(t);
            pose = pose with { At = pose.At + new Vector3(-swing * k.MediaSize.X * 0.30f, 0, 0), Turn = Quaternion.Normalize(pose.Turn * Pose.Turned(breath * 1.2f * MathF.Sin(t * 61), swing * 5, breath * 0.8f * MathF.Sin(t * 47))) };
        }
        return pose;
    }

    /// <summary>
    /// How far a disc has turned: it begins when it lies in its place and the lid comes down. Backwards, whoever opens the lid too soon sees it turn for a
    /// moment, slower and slower, as it is with a real one.
    /// </summary>
    private float Spun(float t)
    {
        const float fast = 34, up = 0.42f; // Five times a second.
        t -= Pushed;
        return t <= 0 ? 0 : t < up ? fast * t * t / (2 * up) : fast * (t - up / 2);
    }
    /// <summary>How fast the hours go here: slower while there is a disc to be seen that turns.</summary>
    public float Pace => Focus is { Kit.Turns: true } ? 1 - 0.48f * Ease.Soft(T, Pushed - 0.12f, Pushed + 0.02f) * (1 - Ease.Soft(T, Pushed + 0.16f, Pushed + 0.30f)) : 1;

    /// <summary>How hard is blown: two breaths.</summary>
    public static float Breath(float t)
    {
        var u = Ease.Part(t, BlowFrom, BlowTo);
        float One(float a, float b) => Ease.Soft(u, a, a + 0.08f) * (1 - Ease.Soft(u, b - 0.10f, b));
        return u is <= 0 or >= 1 ? 0 : One(0.12f, 0.48f) + One(0.55f, 0.90f);
    }

    internal Act Moves(Kit k, float t)
    {
        var on = Ease.Soft(t, Switch, Switch + 0.14f);
        var lid = k.HasLid ? Ease.Soft(t, OverSlot - 0.62f, OverSlot - 0.14f) * (1 - Ease.Soft(t, Pushed - 0.02f, Pushed + 0.28f)) : 0;
        return new(on, lid, Ease.Soft(t, OverSlot, In)) { Pay = k.Pays is null || Back ? 0 : Ease.Part(t, Pushed + 0.05f, Switch), Tray = k.Slides != default };
    }

    // ---- The camera ----

    private Eye Browsing()
    {
        var (x, y) = (Stands, _y.Now);
        var at = new Vector3(x + 0.02f, y + 0.10f, Plan.ShelfFront + 1.10f + Behind + 0.10f * _quick.Now * (1 - Turns));
        var to = new Vector3(x + 0.02f, y - 0.005f, Plan.ShelfFront);
        // From the whole room at the beginning.
        var w = Ease.Soft(Math.Max(Wide, Whole));
        var mix = Ease.Soft(_change);
        var (all, middle) = (Vector3.Lerp(_was.Whole.At, _is.Whole.At, mix), Vector3.Lerp(_was.Whole.To, _is.Whole.To, mix));
        return new() { At = Vector3.Lerp(at, all, w), To = Vector3.Lerp(to, middle, w), Lens = Lens };
    }

    /// <summary>The middle of the picture, half its size and where it looks.</summary>
    public (Vector3 At, Vector3 X, Vector3 Y, Vector3 Z, float HalfW, float HalfH) Glass
    {
        get
        {
            if (Station?.Own is { } own && (Station.Brings || !Taped))
            {
                var p = own.Middle.In(Station.At);
                return (p.At, Vector3.Transform(Vector3.UnitX, p.Turn), Vector3.Transform(Vector3.UnitY, p.Turn), Vector3.Transform(Vector3.UnitZ, p.Turn), own.HalfW, own.HalfH);
            }
            return (Plan.TvScreen, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, Plan.TvHalfW, Plan.TvHalfH);
        }
    }

    /// <summary>How much of the glass the picture has, in width and height.</summary>
    public (float W, float H) Part { get { var g = Glass; var room = g.HalfW / g.HalfH; return Shape > room ? (1, room / Shape) : (Shape / room, 1); } }

    public Eye Camera()
    {
        var eye = Browsing();
        if (T > 0 && Focus is { } p)
        {
            var close = p.Kit.Close;
            static Pose P(Vector3 v) => new(v, Quaternion.Identity);
            var (show, over) = (Seen(p.Kit), Above(p.Kit));
            var blow = (At: Mouth, To: new Vector3(0.095f, 0.815f, 0.10f));
            var back = p.Kit.Ready;
            var at = new Way().Key(0, P(eye.At)).Key(Across, P(over.At + new Vector3(0.10f, 0.22f, 0.52f))).Key(Lies, P(show.At)).Key(TakeOut + 0.18f, P(Vector3.Lerp(show.At, close.At, 0.06f)));
            // One far at the left: from a little farther off, both are in the picture.
            var far = !Blow && close.To.X < -0.15f;
            if (far) at.Key(Out + 0.16f, P(new(0.270f, 0.970f, 0.900f)));
            if (Blow) at.Key(BlowFrom + 0.1f, P(blow.At), true).Key(BlowTo - 0.05f, P(Vector3.Lerp(blow.At, blow.To, 0.06f)), true);
            var pay = p.Kit.Pays;
            at.Key(OverSlot - 0.03f, P(close.At));
            if (pay is { } from) at.Key(Pushed + 0.30f, P(from.At), true).Key(Switch, P(Vector3.Lerp(from.At, back.At, 0.04f)));
            else at.Key(Switch, P(Vector3.Lerp(close.At, back.At, 0.35f)));
            at.Key(End, P(back.At));
            var to = new Way().Key(0, P(eye.To)).Key(Across, P(over.At + new Vector3(-0.02f, -0.03f, 0))).Key(Lies - 0.02f, P(show.To)).Key(TakeOut + 0.16f, P(Vector3.Lerp(show.To, close.To, 0.08f)));
            if (far) to.Key(Out + 0.16f, P(new(0.140f, 0.590f, -0.040f)));
            if (Blow) to.Key(BlowFrom, P(blow.To), true).Key(BlowTo - 0.05f, P(blow.To), true);
            to.Key(OverSlot - 0.08f, P(close.To));
            if (pay is { } look) to.Key(Pushed + 0.30f, P(look.To), true).Key(Switch, P(Vector3.Lerp(look.To, back.To, 0.04f)));
            else to.Key(Switch, P(Vector3.Lerp(close.To, back.To, 0.35f)));
            to.Key(End, P(back.To));
            (eye.At, eye.To) = (at[T].At, to[T].At);
            if (Watch > 0) { var u = Ease.Soft(Watch) * Ease.Soft(T, OverSlot, End); (eye.At, eye.To) = (Vector3.Lerp(eye.At, Kit.Couch.At, u), Vector3.Lerp(eye.To, Kit.Couch.To, u)); }
            if (Reach > 0) { var (near, u) = (p.Kit.Bent, Ease.Soft(Reach)); (eye.At, eye.To) = (Vector3.Lerp(eye.At, near.At, u), Vector3.Lerp(eye.To, near.To, u)); }
        }
        if (Z > 0)
        {
            var g = Glass;
            var far = g.HalfH * Part.H / (Lens * Fill);
            var z = Ease.Soft(Z);
            // The look goes to the glass sooner than the camera does, so that the way is a gentle bend.
            eye.To = Vector3.Lerp(eye.To, g.At, Ease.Soft(Z, 0, 0.75f));
            eye.At = Vector3.Lerp(eye.At, g.At + g.Z * far, z);
            if (Z >= 1) (eye.At, eye.To) = (g.At + g.Z * far, g.At);
            var aside = (g.X * -Shift.X + g.Y * -Shift.Y) * (Lens * far) * z;
            (eye.At, eye.To) = (eye.At + aside, eye.To + aside);
        }
        // Never quite still, as if somebody stood there.
        var life = (1 - Ease.Soft(Z)) * 0.0022f * Life;
        eye.At += new Vector3(MathF.Sin(Clock * 0.53f) + 0.5f * MathF.Sin(Clock * 0.91f), MathF.Sin(Clock * 0.71f + 1), 0) * life;
        eye.Lens = Lens;
        return eye;
    }

    private bool Handy => Station is { Handy: true };
    private float Bulge => Station is { Brings: true } k ? k.Bulge : Plan.TvBulge;
    public Glass Screen()
    {
        if (Afloat)
        {
            // The game fills the screen, point for point, wherever that looks.
            const float far = 1.1f;
            var from = Before(Camera(), far, 0, 0);
            return new() { At = from.At, X = Vector3.Transform(Vector3.UnitX, from.Turn) * (Lens * Aspect * far), Y = Vector3.Transform(Vector3.UnitY, from.Turn) * (Lens * far), Z = Vector3.Transform(Vector3.UnitZ, from.Turn), Bright = 1, Wide = 1, High = 1 };
        }
        var g = Glass;
        if (Taped)
        {
            // Towards the change it gets brighter than a tube can be.
            var leaves = Ease.Part(Swap, 0, Caught);
            return new()
            {
                At = g.At, X = g.X * g.HalfW, Y = g.Y * g.HalfH, Z = g.Z, Bulge = Bulge,
                Bright = Bright * Ease.Soft(Tape, 0.1f, 1) * Ease.Soft(1 - Fold, 0, 0.35f), Wide = Ease.Mix(1, 0.004f, Ease.Soft(Fold, 0.40f, 0.85f)), High = Ease.Mix(Ease.Soft(Tape, 0, 0.35f), 0.004f, Ease.Soft(Fold, 0, 0.42f)),
                Flash = Fold > 0 ? 1.6f * Ease.Soft(Fold, 0.05f, 0.42f) * (1 - Ease.Soft(Fold, 0.62f, 1)) : 0.16f * Tape * (1 - Tape) * 4 + 0.10f * leaves * leaves * leaves,
                Snow = 0.10f * Ease.Soft(leaves, 0.75f, 1),
            };
        }
        var caught = Swap > 0 ? 1 - Ease.Out(Ease.Part(Swap, Caught, 1)) : 0;
        var (w, h) = Part;
        return new()
        {
            At = g.At, X = g.X * g.HalfW, Y = g.Y * g.HalfH, Z = g.Z, Bulge = Handy ? 0 : Bulge * (1 - Ease.Soft(Z, 0.15f, 0.92f)),
            Bright = Bright * Warm * (1 - Blank) * Ease.Soft(1 - Off, 0, 0.35f), Wide = w * Ease.Mix(1, 0.004f, Ease.Soft(Off, 0.40f, 0.85f)), High = h * Ease.Mix(1, 0.004f, Ease.Soft(Off, 0, 0.42f)),
            Flash = Off > 0 ? 1.6f * Ease.Soft(Off, 0.05f, 0.42f) * (1 - Ease.Soft(Off, 0.62f, 1)) : 0.05f * Warm * (1 - Warm) * 4 + 0.10f * caught * caught * caught, Stray = caught,
            Snow = Off > 0 || Handy ? 0 : 0.010f * Ease.Soft(T, Switch, Switch + 0.25f) * (1 - Warm) + 0.22f * caught * caught,
        };
    }
    /// <summary>Around the picture it gets dark at the very end.</summary>
    public float Dark => Afloat ? 1 : Math.Max(Fade, Ease.Soft(Z, 0.80f, 1));

    // ---- Everything that is there ----

    /// <param name="all">Also what the camera doesn't see.</param>
    public void Show(List<Thing> things, List<Mote> motes, bool all = false)
    {
        things.Clear();
        motes.Clear();
        var eye = Camera();
        if (Afloat) { if (Focus is { } its) { if (!Over && H > 0) ShowOut(things, motes, its, _out[its], eye); ShowBook(things, its, eye); } return; }
        var one = Matrix4x4.Identity;
        static Matrix4x4 At(float x, float y, float z, float turn = 0) => Matrix4x4.CreateRotationY(turn) * Matrix4x4.CreateTranslation(x, y, z);
        var (was, now) = (models.Rooms[_was], models.Rooms[_is]);
        // What the two rooms have in common stays. The rest goes and comes: in fine points, or behind a wave that spreads from the television. See Come in room.hlsl.
        var (going, coming) = _change >= 1 ? (0, 1) : Crossing ? (4, 2) : (1 - Ease.Soft(_change), Ease.Soft(_change));
        void Both(int before, int after, Thing t, float? slid = null)
        {
            if (before == after || _change >= 1) { if (after >= 0) things.Add(t with { Shape = after }); return; }
            if (before >= 0) things.Add(t with { Shape = before, Seen = going, Slide = slid ?? t.Slide });
            if (after >= 0) things.Add(t with { Shape = after, Seen = coming });
        }
        Both(was.Shell, now.Shell, new(0, one) { NoShadow = true, Slide = SlidIn(_is) }, SlidIn(_was));
        // What is seen in the width of the picture. Things outside of it are left out, with some room for their shadows.
        var reach = (Vector3.Distance(eye.At, new(eye.At.X, eye.At.Y, Plan.WallZ)) + 0.1f) * Lens * Aspect;
        var way = eye.To - eye.At;
        var middle = eye.At.X + (way.Z < -0.05f ? way.X / -way.Z * (eye.At.Z - Plan.WallZ) : 0);
        var (left, right) = (Math.Min(middle, eye.At.X) - reach - 0.45f, Math.Max(middle, eye.At.X) + reach + 0.45f);
        if (all) (left, right) = (Era.Left, Ends + Era.Beyond);
        if (right > Ends) Both(was.Side, now.Side, new(0, At(Ends + Era.Beyond, 0, 0)) { NoShadow = true });
        // The things of these years, and while the room changes also those of the others. Those on the desk go with it.
        var (desk, sets) = (Desk, There(static k => !k.Brings));
        void Going(float there, int before, int after, Thing t)
        {
            if (there >= 1) Both(before, after, t);
            else if (there > 0 && after >= 0) things.Add(t with { Shape = after, Seen = there });
        }
        for (var k = _change < 1 ? 0 : 1; k < 2; k++)
            foreach (var (p, shape, onDesk) in (k == 0 ? was : now).Props)
            {
                if (onDesk && desk <= 0) continue;
                var own = (k == 0 ? _was : _is).Own is not null;
                var slid = SlidIn(k == 0 ? _was : _is);
                var put = p.Moves is { } moves ? moves(Time) * p.At : p.At;
                if (p.Travel is { } travel) { var (gone, size) = travel(Time, k == 0 ? _was : _is); if (size <= 0.001f) continue; put = Matrix4x4.CreateScale(size) * put * Matrix4x4.CreateTranslation(gone); }
                var t = new Thing(shape, put) { NoShadow = p.NoShadow, Seen = onDesk && desk < 1 ? desk : k == 0 ? going : coming, Tint = p.Tint, Leaf = p.Sway, Slide = slid };
                if (p.InBays) { for (var n = 0; n < Parts; n++) things.Add(t with { At = put * Matrix4x4.CreateTranslation(n * Plan.BayStep, 0, 0), Bulb = n }); }
                else if (p.Every > 0)
                {
                    // Far behind the bookcase more of them are in sight.
                    var wide = Math.Max(0, eye.At.Z - p.At.M43) * Lens * Aspect + p.Every + 1;
                    var x = put.M41 - slid;
                    for (var n = (int)MathF.Ceiling((eye.At.X - wide - x) / p.Every); n * p.Every + x < eye.At.X + wide; n++) things.Add(t with { At = put * Matrix4x4.CreateTranslation(n * p.Every - slid, 0, 0), Bulb = n });
                }
                else if (own ? p.AtEnd ? right > Ends - 0.2f : true : p.AtEnd ? right > Ends - 0.2f : left < 1.0f) things.Add(p.AtEnd ? t with { At = put * Matrix4x4.CreateTranslation(Ends, 0, 0) } : t);
            }
        if (all || _is.Floats is null && _was.Floats is null) { }
        else
        {
            var f = new Floating(motes) { Time = Time, Slid = SlidIn(_change < 0.5f ? _was : _is), Eye = eye.At };
            (_change < 0.5f ? _was : _is).Floats?.Invoke(f);
        }
        if (left < 1.0f)
        {
            Going(desk, was.Table, now.Table, new(0, one));
            var tv = At(Plan.TvScreen.X, Plan.TvScreen.Y, Plan.TvZ);
            Going(sets, was.Tv, now.Tv, new(0, tv));
            // Whose glass has the picture.
            var own = Station is { Brings: true } || Handy && !Taped;
            if (sets >= 1) things.Add(new(models.TvGlass, At(Plan.TvScreen.X, Plan.TvScreen.Y, Plan.TvScreen.Z)) { Screen = !own });
            if (sets >= 1) things.Add(new(models.TvLed, Matrix4x4.CreateTranslation(Furniture.TvLed) * tv) { Led = own ? 0 : Math.Max(Ease.Soft(Tape * 4) * (1 - Fold), !Handy ? Ease.Soft(T, Switch + 0.05f, On) : 0) });
            Going(desk, was.Lamp, now.Lamp, new(0, At(-0.80f, Plan.TableY, -0.47f)) { Bulb = 1.5f * Now.Lamp, NoShadow = true });
            if (Station is { } k)
            {
                // What is too large to be carried away comes and goes where it is.
                var there = k.Brings ? 1 - Ease.Soft(_lift) : 1;
                var lifted = k.Brings ? one : Matrix4x4.CreateTranslation(0, 1.3f * _lift * _lift, 0);
                var act = Focus is { } goes && goes.Kit.Machine == k ? Moves(goes.Kit, T) : default;
                Act Pressed(float far) => k.HasReset ? act with { Reset = far } : act with { On = act.On * (1 - far) };
                // Touching a switch does not turn it off yet, so its light stays as it is.
                var (light, moved) = (Pressed(Press).On, Pressed(Math.Max(Press, Touch)));
                var shine = Shine;
                foreach (var (part, shape) in models.Kits[k.Id].Console)
                {
                    var t = new Thing(shape, (part.Moves?.Invoke(moved) ?? one) * k.At.Matrix * lifted) { Led = !part.Led ? 0 : part.Named ? 0.30f + 0.70f * light : light, Screen = part.Screen && own && there >= 1, Seen = there, Picked = shine > 0 && IsButton(part, Pressed) ? 1 + shine : 0 };
                    if (part.Named && Focus is { } named && named.Kit.Machine == k) covers.Label(ref t, named);
                    if (there > 0) things.Add(t);
                }
            }
        }
        // When nothing slides, only those are there that are in the bookcase.
        var first = (int)MathF.Round(_slid.Now / Plan.BayStep);
        var sliding = Math.Abs(_slid.Now - first * Plan.BayStep) > 0.02f || !_settled;
        var bends = Curl != 0;
        IEnumerable<int> slots = Enumerable.Range(0, Shelf.Bays.Count);
        if (Leaping) slots = slots.Union(_left.Keys);
        foreach (var slot in slots)
        {
            var i = BayAt(slot);
            if (i < 0 || i >= Shelf.Bays.Count) continue;
            var bay = Shelf.Bays[i];
            _off = (slot - i) * Plan.BayStep;
            // One that is bent or lies open is there as far as it can be seen, for no wall is at its end.
            if (bends) { if (slot < first && _change < 1 || Gone(Here(bay.X)) && Gone(Here(bay.X) + Plan.BayStep)) continue; }
            else if (Here(bay.X) + Plan.BayStep < left || Here(bay.X) > right || !sliding && (slot < first || slot >= first + Parts)) continue;
            var part = Along(i);
            Both(was.Bays[bay.Rows].Bay, now.Bays[bay.Rows].Bay, new(0, part) { Slide = Slid, Pitch = bay.Pitch, Lit = 1, Bulb = Now.Strip });
            if (bends ? i == Shelf.Bays.Count - 1 : slot == first + Parts - 1) Both(was.Bays[bay.Rows].End, now.Bays[bay.Rows].End, new(0, bends ? At(0, 0, -Plan.ShelfFront) * Rack.Bent(Here(bay.X) + Plan.BayStep, Hub, Curl).Matrix : At(Plan.BayStep, 0, 0) * part) { Slide = Slid });
            Surround(things, was, _was, i, bay, false, _change >= 1 ? 0 : going);
            Surround(things, now, _is, i, bay, false, coming);
            var hangs = Vector3.Lerp(_was.Showcase?.Sign ?? Vector3.Zero, _is.Showcase?.Sign ?? Vector3.Zero, _change >= 1 ? 1 : Ease.Soft(_change));
            var sign = new Thing(models.Sign, Stand(new(new Vector3(Here(bay.X) + Plan.BayStep / 2, Plan.ShelfHigh + 0.032f, Plan.ShelfFront + 0.0215f) + hangs, Quaternion.Identity), i).Matrix) { Tint = Renderer.Linear(0xB08A48), Picked = 0.7f }; // It can be read in the darkest corner.
            covers.Dress(ref sign, bay);
            things.Add(sign);
            // Boards without games have some other things on them, always the same ones at the same place.
            if (Shelf.Showcase is null) for (var row = 0; row < bay.Rows; row++)
            {
                if (row < bay.Lines.Length && bay.Lines[row].Count > 0) continue;
                for (var k = 0; k < 2; k++)
                {
                    var pick = (i * 7 + row * 5 + k * 4 + i * row) % (models.Fillers.Length + 3);
                    if (pick >= models.Fillers.Length) continue;
                    things.Add(new(models.Fillers[pick], Stand(new(new(Here(bay.X) + Plan.BayPost + Plan.BayWide * (0.24f + k * 0.48f + 0.03f * ((i + row) % 3)), bay.Floor(row), Plan.ShelfFront - 0.060f), Quaternion.Identity), i).Matrix) { Pitch = bay.Pitch, Lit = 1 });
                }
            }
            foreach (var line in bay.Lines)
                foreach (var p in line)
                {
                    if (bends ? Gone(Here(p.At.X)) : Here(p.At.X) < left || Here(p.At.X) > right) continue;
                    var pose = Kept(p, Aside(p, 0));
                    if (bends && (pose.At.X < left || pose.At.X > right)) continue;
                    if (p.Starred && Shelf.Showcase is { } s) things.Add(new(models.Star, Matrix4x4.CreateTranslation(s.Star(p.Kit.Box with { X = p.Kit.Box.X + p.Beside })) * Placed(i, p.Row, p.Column, p.Index, p.At.X + p.Beside / 2)) { NoShadow = true });
                    else if (p.Starred) things.Add(new(models.Star, Stand(new(new(Here(p.At.X), bay.Floor(p.Row) - Plan.Board / 2, Plan.ShelfFront + 0.0135f), Quaternion.Identity), i).Matrix) { NoShadow = true });
                    if (_out.ContainsKey(p)) continue;
                    var box = new Thing(models.Kits[p.Kit.Id].Closed, pose.Matrix) { Pitch = bay.Pitch, Lit = 1, Leaf = Made(p.Kit, false) };
                    covers.Dress(ref box, p, false);
                    things.Add(box);
                    if (p.Beside > 0)
                    {
                        covers.Label(ref box, p);
                        things.Add(models.Kits[p.Kit.Id].Of(box, p.Game, false) with { At = p.Kit.Peeking(p.Beside).In(pose).Matrix });
                    }
                }
        }
        // A tower is whole, also where there are no games.
        if (_change >= 1 && Rack.Turns && Shelf.Bays.Count > 0)
            foreach (var slot in Enumerable.Range(-4, Shelf.Bays.Count + 8).Union(_left.Keys))
            {
                var i = BayAt(slot);
                _off = (slot - i) * Plan.BayStep;
                if ((i < 0 || i >= Shelf.Bays.Count) && !(Gone(Left(i)) && Gone(Left(i + 1))))
                {
                    var like = Shelf.Bays[i < 0 ? 0 : ^1];
                    things.Add(new(now.Bays[like.Rows].Bay, Along(i)) { Pitch = like.Pitch, Lit = 1, Bulb = Now.Strip });
                    Surround(things, now, _is, i, like, true, 1);
                }
            }
        foreach (var (p, s) in _out)
        {
            _off = Aside(p);
            ShowOut(things, motes, p, s, eye);
        }
        _off = 0;
        if (Focus is { } mine) ShowBook(things, mine, eye);
        ShowPerches(things);
        // What brings the games hangs over the one in focus, and goes up when that is taken.
        if (Focus is { } held_ && Math.Max(was.Claw, now.Claw) >= 0)
        {
            var (s, up) = (_out.TryGetValue(held_, out var o) ? Ease.Clamp(o.Now) : 0, Ease.Soft(Math.Max(T, H) / 0.5f));
            var top = new Vector3(Stands - held_.Kit.MediaSize.X * 0.38f, _y.Now + 0.075f + 0.016f + held_.Kit.Box.Y / 2 + 0.10f * (1 - Ease.Soft(s)) + 0.8f * up, Plan.ShelfFront + 0.215f - 0.09f * (1 - Ease.Soft(s)));
            if (up < 1) Both(was.Claw, now.Claw, new(0, Matrix4x4.CreateRotationZ(0.05f * Life * MathF.Sin(Time * 1.9f)) * Matrix4x4.CreateTranslation(top)) { NoShadow = true });
        }
    }

    /// <summary>A box that is out of the shelf, or on its way, with what comes out of it.</summary>
    private void ShowOut(List<Thing> things, List<Mote> motes, Place p, Spring s, in Eye eye)
    {
        var set = models.Kits[p.Kit.Id];
        var active = p == Focus && T > 0;
        var held = p == Focus && !active && H > 0;
        var pose = active ? BoxWay(p, T) : held ? Grip(p, eye) : Leaned(p, Math.Min(1, s.Now));
        var open = active ? Lid(p.Kit, T) : held ? Lids : 0;
        if (!active && !held) pose = pose with { At = pose.At + new Vector3(Aside(p, Math.Min(1, s.Now)), 0, 0) };
        var body = new Thing(set.Body, pose.Matrix) { Pitch = Shelf.Bays[p.Bay].Pitch, Lit = active ? 1 - Ease.Soft(T, 0, 0.35f) : 1, Picked = active ? 1 - Ease.Soft(T, Out, OverSlot) : Math.Clamp(s.Now, 0, 1), Leaf = Made(p.Kit, true) };
        if (held) (body.Lit, body.Held) = (1 - Ease.Soft(H), new(Sheets?.Side(0) ?? 0, Sheets?.Side(1) ?? 0, Sheets?.Side(2) ?? 0, p.Kit.Kind == BoxKind.Case ? 2 : 1 + 0.49f * (Sheets?.Side(3) ?? 0)));
        covers.Dress(ref body, p, true);
        things.Add(body);
        // The booklet in the lid of a jewel case is the manual, once that is seen.
        var bare = held && p.Kit.Style == BoxStyle.Jewel && open > 0.8f && (M > 0 || _held.Manual);
        foreach (var (shape, moves) in bare ? set.Doors[1..] : set.Doors) things.Add(body with { Shape = shape, At = moves(open) * pose.Matrix });
        covers.Label(ref body, p);
        // Behind the box it would be seen from the other side.
        if (held ? H < 0.4f : !active || T <= Tucked) things.Add(set.Of(body, p.Game, true) with { At = Beside(p, Math.Min(1, s.Now)).In(pose).Matrix });
        if (held) ShowLoose(things, p, set.Of(body, p.Game, true), p.Kit.Shutters ? set.Slides : null, eye);
        if (active && T > Tucked) things.Add(set.Of(body, p.Game, true) with { At = MediaAt(p, T).Matrix });
        if (active) Dust(motes, MediaAt(p, T), p.Kit);
    }

    /// <summary>What a box is made of, for its shine and its worn edges: 1 cardboard, 2 paper under film, 3 a jewel case, 4 one whose lid is really there. And its size.</summary>
    private static Vector4 Made(Kit kit, bool near) => new(kit.Kind == BoxKind.Carton ? 1 : kit.Style != BoxStyle.Jewel ? 2 : near ? 4 : 3, kit.Box.X, kit.Box.Y, kit.Box.Z);

    /// <summary>It is what goes down when a game is started again.</summary>
    internal static bool IsButton(Part part, Func<float, Act> pressed) => part is { Led: false, Moves: { } moves } && moves(pressed(0)) != moves(pressed(1));

    /// <summary>Dust that comes out of the contacts and drifts off in the light. Each speck knows where it is at any time, so that this too can run backwards.</summary>
    private void Dust(List<Mote> motes, Pose media, Kit k)
    {
        if (Back || !Blow || T < BlowFrom || T > BlowTo + 1.4f) return;
        var chance = new Random(5);
        for (var i = 0; i < 110; i++)
        {
            var (r0, r1, r2, r3, r4) = ((float)chance.NextDouble(), (float)chance.NextDouble(), (float)chance.NextDouble(), (float)chance.NextDouble(), (float)chance.NextDouble());
            var born = Ease.Mix(BlowFrom + 0.16f, BlowTo - 0.20f, r0);
            var age = T - born;
            var life = 0.7f + 0.8f * r3;
            if (age < 0 || age > life || Breath(born) < 0.4f) continue;
            // Fast at first and soon slowed down by the air; then it sinks.
            var gone = (1 - MathF.Exp(-age * 5.5f)) / 5.5f;
            var from = Vector3.Transform(new((r1 - 0.5f) * k.MediaSize.X * 0.75f, -k.MediaSize.Y / 2, 0), MediaAt(Focus!, born).Turn) + MediaAt(Focus!, born).At;
            var speed = new Vector3((r1 - 0.5f) * 0.9f + (r2 - 0.5f) * 0.5f, 0.25f + 0.65f * r4, 0.10f - 0.75f * r2);
            var at = from + speed * gone + new Vector3(0.010f * MathF.Sin(age * 5 + r1 * 9), -0.018f * age * age, 0.010f * MathF.Cos(age * 4 + r2 * 9));
            var u = age / life;
            motes.Add(new() { Along = 1, At = at, Size = 0.0007f + 0.0016f * r4 * r4, Colour = new(1.0f, 0.88f, 0.70f), Strength = 0.75f * (1 - u) * Ease.Clamp(age * 14) });
        }
    }

    /// <summary>What is seen at a place of the window lies along this.</summary>
    private static Vector3 Ray(Eye eye, float x, float y, float aspect)
    {
        var z = Vector3.Normalize(eye.To - eye.At);
        var right = Vector3.Normalize(Vector3.Cross(z, Vector3.UnitY));
        return z + right * (x * Lens * aspect) + Vector3.Cross(right, z) * (y * Lens);
    }

    /// <summary>The game at a place of the window, from -1 to 1 in both directions.</summary>
    public Place? Pick(float x, float y)
    {
        if (T > 0 || Focus is null || !Free) return null;
        var eye = Camera();
        var ray = Ray(eye, x, y, Aspect);
        // How far away the front of a box is hit, however it stands.
        float? Hit(Place p, Pose at)
        {
            var back = Quaternion.Inverse(at.Turn);
            var (from, along) = (Vector3.Transform(eye.At - at.At, back), Vector3.Transform(ray, back));
            if (along.Z >= -1e-4f) return null;
            var far = -from.Z / along.Z;
            var hit = from + along * far;
            return far > 0 && Math.Abs(hit.X) < p.Kit.Box.X / 2 && Math.Abs(hit.Y) < p.Kit.Box.Y / 2 ? far : null;
        }
        // The one that is out is in front of the others.
        if (Hit(Focus, Leaned(Focus, 1)) is not null) return Focus;
        // While the shelf goes by, nobody can point at a game.
        if (Leaping) return null;
        return Shelf.Places.Where(p => !Gone(Here(p.At.X)) && Math.Abs(Here(p.At.X) - Hub) < 5).Select(p => (Place: p, Far: Hit(p, Kept(p)))).Where(h => h.Far is not null).OrderBy(h => h.Far).FirstOrDefault().Place; // Null beside all of them.
    }
}
