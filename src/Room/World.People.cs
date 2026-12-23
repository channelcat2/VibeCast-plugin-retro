using System.Numerics;

namespace VibeCast.Retro.Room;

/// <summary>Somebody whose character is in the room.</summary>
/// <param name="Key">Tells them apart, and is their number on the server when they have one.</param>
/// <param name="Avatar">Which character, and the colour of its clothes.</param>
/// <param name="Me">Whoever looks into the room: their character is where they look.</param>
/// <param name="Game">The game that somebody else looks at now, when that is known.</param>
/// <param name="Console">Where that is, for when this shelf does not have it.</param>
internal sealed record Guest(string Key, string Avatar, int Colour, bool Me, string? Game = null, string? Console = null);

// The characters. They walk about before the shelf where their people browse, and sit down before the screen when a game is started. They only follow
// what happens: nothing waits for them, and the camera does not know about them.
internal sealed partial class World
{
    /// <summary>How large they are: one of their own units in the room. A character is about three of them high.</summary>
    private const float Size = 0.098f;
    private const float Soles = AvatarFigure.Soles * Size;
    /// <summary>How far beside the middle of the picture whoever looks has their own.</summary>
    private const float OwnSide = 0.375f;
    /// <summary>Right of this they are before the shelf, left of it before the table.</summary>
    private const float Corner = 0.98f;
    /// <summary>Nearer to the wall than this the table is in the way.</summary>
    private const float Edge = 0.235f;

    private sealed class Walker(Guest guest)
    {
        public Guest Guest = guest;
        public readonly Avatar Who = new(guest.Avatar, guest.Colour) { Seated = false, Standing = true };
        public readonly AvatarFigure Figure = new();
        public Vector2 At, Speed; // x and z in the room.
        public float Yaw = -1.4f, High, Hips, Sits, Seen;
        public bool There, Leaves, Walks;
        /// <summary>Where somebody goes whose person does not say what they look at, and until when.</summary>
        public Place? Fancies;
        public float Until;
        public bool Left; // It stands at the left of what it looks at.
    }
    private readonly List<Walker> _people = [];
    private readonly Random _chance = new();
    private readonly List<float> _taken = []; // Where others are on their way to already, along the shelf.
    private double _alive;
    private float _wasSlid;

    /// <summary>All characters in the next picture.</summary>
    public List<Shown> People { get; } = [];
    /// <summary>What they hold while they play, for the console that is played. Ready to be drawn.</summary>
    public AvatarPad? Pad { get; set; }
    public bool Lively => _people.Count > 0;
    /// <summary>Nobody is on the way to anywhere, or all of them have stopped with the room.</summary>
    private bool Settled => Life <= 0 || _people.TrueForAll(static w => !w.Walks && w.Seen is 0 or 1);

    /// <summary>Where each of them is on the floor, and how far it sits. For tests.</summary>
    internal IReadOnlyList<(Vector2 At, float Sits)> Seats => [.. _people.Select(w => (w.At, w.Sits))];

    /// <summary>These are here now. Whoever was here before goes on where they are.</summary>
    public void Invite(IReadOnlyList<Guest> all)
    {
        foreach (var w in _people) w.Leaves = !all.Any(g => g.Key == w.Guest.Key && g.Avatar == w.Guest.Avatar);
        foreach (var g in all)
        {
            if (_people.Find(p => p.Guest.Key == g.Key && !p.Leaves) is { } old) { if ((old.Guest.Game, old.Guest.Console) != (g.Game, g.Console)) old.Until = 0; old.Guest = g; lock (old.Who) old.Who.Colour = g.Colour; continue; }
            var w = new Walker(g);
            if (g.Key.Length > 0) w.Who.StandFor(g.Key);
            AvatarPainter.Warm(w.Who.Id);
            _people.Add(w);
        }
        // Whoever looks comes first, and has the best seat.
        _people.Sort((a, b) => (a.Guest.Me ? 0 : 1) - (b.Guest.Me ? 0 : 1));
    }

    /// <summary>Before the screen of the console that stands there, seen from where the camera is at the end: at its side, so that nobody sits before the picture.</summary>
    /// <remarks>What is small is looked at from near by. There they sit on a cushion on the table, beside it.</remarks>
    private (Vector3 At, Vector3 Looks, bool OnTable) SeatOf(int which)
    {
        var (eye, to) = (Focus ?? Shelf.Places[0]).Kit.Ready;
        var g = Glass;
        var (side, row) = (which % 2 == 0 ? 1 : -1, which / 2);
        if (eye.Z < 0.70f) return (new(side * ((Handy ? 0.225f : 0.275f) + row * 0.2f), Plan.TableY + 0.028f, (Handy ? -0.07f : -0.03f) - row * 0.03f), g.At, true);
        var z = Math.Max(Edge, eye.Z - 0.74f);
        var u = (eye.Z - z) / Math.Max(0.1f, eye.Z - to.Z);
        var middle = Vector3.Lerp(eye, to, u);
        // Two beside the picture, and the others farther out. Whoever looks has the one next to the shelf.
        var x = middle.X + side * (0.292f + row * 0.215f);
        return (new(x, Math.Max(0.24f, middle.Y - 0.125f) - 2.42f * Size, z + row * 0.03f), g.At, false);
    }

    /// <summary>A game is on its way to the screen, or is there.</summary>
    private bool Plays => T > 0 && !(Back && T < End - 0.05f);

    private void Stroll(float seconds)
    {
        People.Clear();
        _taken.Clear();
        _alive += seconds;
        // What stands before a straight shelf stays before it while that slides along.
        var slid = _is.Rack.Turns ? _wasSlid : _slid.Now + _passed;
        var (along, seat) = (slid - _wasSlid, 0);
        _wasSlid = _slid.Now + _passed;
        for (var i = _people.Count - 1; i >= 0; i--)
        {
            var w = _people[i];
            w.Seen = Math.Clamp(w.Seen + (w.Leaves ? -seconds : seconds) / 0.5f, 0, 1);
            if (w.Leaves && w.Seen <= 0) _people.RemoveAt(i);
        }
        foreach (var w in _people)
        {
            if (w.Sits <= 0)
            {
                // Those that the shelf takes past its end, where the table is, come back from the other side. The camera is far from there then.
                w.At.X -= along;
                if (w.There && w.At.X <= Corner && w.At.Y < Edge - 0.05f) (w.At.X, w.Speed) = (Stands + Far, Vector2.Zero);
            }
            if (Plays || w.Sits > 0) Sit(w, seat++, seconds); else { Browse(w, seconds); seat++; }
            if (!w.Figure.Take(w.Who, _alive)) { w.Seen = 0; continue; }
            People.Add(new(w.Figure, Matrix4x4.CreateScale(Size) * Matrix4x4.CreateRotationY(w.Yaw) * Matrix4x4.CreateTranslation(w.At.X, HeightOf(w), w.At.Y), Ease.Soft(w.Seen)));
        }
    }

    /// <summary>The middle of its body over the floor.</summary>
    private float HeightOf(Walker w)
    {
        var stands = GroundAt(w.At) + w.High + Soles + (Footing.Floats ? 0.012f * MathF.Sin((float)_alive * 1.7f + w.Yaw) : 0);
        return w.Sits <= 0 ? stands : Ease.Mix(stands, w.Hips, Ease.Soft(w.Sits)) + 0.07f * MathF.Sin(MathF.PI * w.Sits);
    }

    /// <summary>So far from where somebody looks nothing is in the picture.</summary>
    private float Far => 0.95f + Lens * Aspect;
    private bool Outside(float x) => MathF.Abs(x - Stands) > 0.2f + Lens * Aspect;

    private Footing Footing => (_change < 0.5f ? _was : _is).Footing;
    private float GroundAt(Vector2 at) => Footing.Ground?.Invoke(at.X, at.Y) ?? 0;

    // ---- Before the shelf ----

    private void Browse(Walker w, float seconds)
    {
        if (w.Guest.Me) { w.Fancies = Focus; w.Left = false; }
        else if ((w.Until -= seconds) <= 0 || w.Fancies is null || !Shelf.Places.Contains(w.Fancies))
        {
            var known = (w.Guest.Game is { } id ? Shelf.Find(id) : null) ?? (w.Guest.Console is { } at ? Shelf.Places.FirstOrDefault(p => !p.Prized && p.Kit.Id == at) : null);
            w.Until = known is not null ? 1e6f : 5 + 6 * _chance.NextSingle();
            // Not known: somewhere near, where there is something to see.
            if (known is null && _chance.Next(4) > 0 && w.Fancies?.Bay == Focus?.Bay) known = w.Fancies;
            known ??= _chance.GetItems([.. Shelf.Places.Where(p => Focus is null || p.Bay == Focus.Bay)], 1)[0];
            w.Fancies = known;
        }
        var looks = w.Fancies!;
        var game = Kept(looks).At;
        Vector2 to;
        float high;
        if (w.Guest.Me)
        {
            to = new(Stands + OwnSide, Plan.ShelfFront + Footing.Aisle);
            _taken.Add(to.X);
            high = _y.Now - 0.255f;
            if (Math.Max(Wide, Whole) > 0.5f) high = Math.Min(high, 0.5f);
        }
        else
        {
            // Never where it would be in the way of whoever looks.
            var x = Here(looks.At.X);
            // Nobody walks around to the back of a tower: it turns, and they wait at its side.
            if (_is.Rack.Turns) x = Math.Clamp(x, Stands - 0.9f, Stands + 0.9f);
            var from = x - Stands;
            var (near, side) = (MathF.Abs(from) < 0.62f, from < 0.62f ? -1 : 1);
            var beside = near ? -0.50f - from : side * 0.16f;
            // The table stands at the left end of the shelf. There they are on the other side.
            void Aside() { if (x + beside < Corner + 0.12f) (side, beside) = (1, near ? OwnSide + 0.2f - from : Math.Max(0.16f, Corner + 0.12f - x)); }
            Aside();
            // Two who look at the same stand side by side.
            while (_taken.Exists(t => MathF.Abs(t - x - beside) < 0.17f)) { beside += side * 0.18f; Aside(); }
            _taken.Add(x + beside);
            to = Ground(Stand(new(new(x + beside, 0, Plan.ShelfFront + Footing.Aisle + 0.02f), Quaternion.Identity), (int)MathF.Floor((x + beside - Left(0)) / Plan.BayStep)).At);
            high = looks.At.Y - 0.33f;
        }
        high = Math.Max(0, high - GroundAt(to));
        if (!w.There)
        {
            // It comes in from the side.
            (w.There, w.At, w.High) = (true, to + new Vector2(w.Guest.Me ? 0.55f : 0.3f, 0.10f), high);
        }
        // Whoever jumps along the shelf does not wait for it: it runs into the picture from where that ends. One's own always comes from the right, for from the left it would pass before the game.
        var ahead = to.X - w.At.X;
        if (w.At.X > Corner && MathF.Abs(ahead) > Far && Outside(w.At.X))
        {
            var x = w.Guest.Me ? to.X + Far : to.X - MathF.Sign(ahead) * Far;
            // Nobody comes up in the middle of the picture. Who goes to a place that is not in it is there already.
            if (x <= Corner || Outside(to.X) && !Outside(x)) x = Outside(to.X) ? to.X : to.X + Far;
            w.At.X = x;
        }
        Go(w, to, w.Guest.Me ? 0.55f + 2.4f * MathF.Abs(ahead) : 0.42f + 0.5f * MathF.Abs(ahead), seconds);
        // Up and down only near the place, so that it does not roll along high above the table.
        var there = w.At.X > Corner - 0.05f;
        w.High = Approach(w.High, there ? high : 0, (0.25f + 3.5f * MathF.Abs(w.High - high)) * seconds);
        lock (w.Who)
        {
            (w.Who.Standing, w.Who.Act) = (true, AvatarAct.Browse);
            Face(w, new(game.X, game.Y, game.Z + 0.05f), 0.80f, seconds);
        }
    }

    // ---- Before the screen ----

    private void Sit(Walker w, int which, float seconds)
    {
        var (seat, looks, _) = SeatOf(which);
        w.Hips = seat.Y;
        var (to, on) = (new Vector2(seat.X, Math.Max(Edge, seat.Z)), new Vector2(seat.X, seat.Z));
        if (!w.There) (w.There, w.At, w.Sits) = (true, Plays ? on : to, Plays ? 1 : 0);
        if (!Plays)
        {
            // Up again.
            w.Sits = Math.Max(0, w.Sits - seconds / 0.30f);
            w.At = Vector2.Lerp(to, on, Ease.Soft(w.Sits));
            lock (w.Who) w.Who.Standing = true;
            return;
        }
        w.High = Approach(w.High, 0, 1.5f * seconds);
        if (w.Sits <= 0)
        {
            // As fast as it has to be to sit there in time.
            var far = MathF.Abs(w.At.X - to.X) + MathF.Abs(w.At.Y - to.Y);
            Go(w, to, Math.Clamp(far / Math.Max(0.25f, End - 0.55f - T), 0.7f, 3.2f), seconds);
            if (Vector2.Distance(w.At, to) < 0.03f && w.High <= 0.01f) w.Sits = 0.001f;
        }
        else
        {
            w.Speed = Vector2.Zero;
            w.At = Vector2.Lerp(on, w.At, MathF.Exp(-14 * seconds));
            w.Sits = Math.Min(1, w.Sits + seconds / 0.34f);
        }
        lock (w.Who)
        {
            w.Who.Standing = w.Sits <= 0;
            if (w.Sits > 0) (w.Who.Act, w.Who.Pad) = (AvatarAct.Play, Pad);
            Face(w, looks, 0, seconds);
        }
    }

    // ---- Walking ----

    private static float Approach(float now, float to, float most) => now + Math.Clamp(to - now, -most, most);
    private static Vector2 Ground(Vector3 v) => new(v.X, v.Z);

    /// <summary>On to that place, around the corner of the table.</summary>
    private void Go(Walker w, Vector2 to, float fast, float seconds)
    {
        var lane = Math.Max(Edge, SeatOf(0).At.Z) + 0.10f;
        var goal = to;
        if (w.At.X >= Corner && to.X < Corner && w.At.Y < lane - 0.06f) goal = new(Corner + 0.03f, lane);
        else if (w.At.X < Corner && to.X >= Corner) goal = new(Corner + 0.05f, lane);
        var way = goal - w.At;
        var far = way.Length();
        var last = goal == to;
        // Not every small step of the picture moves it, but once it goes, it goes all the way.
        if (last && (w.Walks ? far < 0.004f : far < 0.035f) || seconds <= 0) { w.Walks = false; w.Speed = Vector2.Zero; return; }
        w.Walks = true;
        var want = way / far * Math.Min(fast, last ? 0.05f + far * 6 : fast);
        w.Speed = Vector2.Lerp(want, w.Speed, MathF.Exp(-12 * seconds));
        var step = w.Speed * seconds;
        if (step.Length() > far && last) step = way;
        w.At += step;
        lock (w.Who) w.Who.Walk(step.Length() / Size);
    }

    /// <summary>It turns to where it goes, or to what it looks at, and its head goes the rest of the way.</summary>
    /// <param name="open">How much less than all the way its body turns, so that its face is seen.</param>
    private void Face(Walker w, Vector3 what, float open, float seconds)
    {
        var there = Ground(what) - w.At;
        var to = MathF.Atan2(there.X, there.Y);
        var body = to - MathF.Sign(to) * open;
        if (w.Speed.Length() > 0.16f) body = MathF.Atan2(w.Speed.X, w.Speed.Y);
        w.Yaw = Round(w.Yaw + Round(body - w.Yaw) * (1 - MathF.Exp(-11 * seconds)));
        var eyes = HeightOf(w) + 1.45f * Size;
        w.Who.Screen = new(Math.Clamp(Round(to - w.Yaw) / 0.75f, -1, 1), Math.Clamp(MathF.Atan2(what.Y - eyes, there.Length()) / 0.6f, -1, 1));
        static float Round(float a) => MathF.IEEERemainder(a, MathF.Tau);
    }

    // ---- The mouse ----

    /// <summary>What they consist of, roughly: the head and the body, in their own units. A little less than what is seen, so that what is beside them can be clicked.</summary>
    private static readonly (Vector3 At, Vector3 Size)[] Bulk = [(new(0, 1.45f, 0), new(0.92f, 0.80f, 0.80f)), (new(0, 0.15f, 0), new(0.52f, 0.75f, 0.45f))];

    /// <summary>Whose character is at a place of the window, from -1 to 1 in both directions, while somebody is at the shelf. The game that is chosen comes before them.</summary>
    public string? Who(float x, float y)
    {
        if (T > 0 || Focus is null || !Free || Pick(x, y) == Focus) return null;
        var (eye, best, whose) = (Camera(), float.MaxValue, (string?)null);
        var ray = Ray(eye, x, y, Aspect);
        foreach (var w in _people)
        {
            if (!w.There || w.Leaves || w.Seen < 0.5f || w.Guest.Key.Length == 0) continue;
            var back = Matrix4x4.CreateRotationY(-w.Yaw);
            var (from, along) = (Vector3.Transform(eye.At - new Vector3(w.At.X, HeightOf(w), w.At.Y), back) / Size, Vector3.TransformNormal(ray, back));
            foreach (var (at, size) in Bulk)
            {
                var (o, d) = ((from - at) / size, along / size);
                var (a, b, c) = (d.LengthSquared(), Vector3.Dot(o, d), o.LengthSquared() - 1);
                if (b * b - a * c is >= 0 and var under && (-b - MathF.Sqrt(under)) / a is > 0 and var far && far < best) (best, whose) = (far, w.Guest.Key);
            }
        }
        return whose;
    }

    /// <summary>The mouse came to somebody: they look up.</summary>
    public void Notice(string key) { if (_people.Find(w => w.Guest.Key == key) is { } w) lock (w.Who) w.Who.Notice(); }

    // ---- What they stand and sit on ----

    private void ShowPerches(List<Thing> things)
    {
        var set = models.Rooms[_change < 0.5f ? _was : _is].Perch;
        static Matrix4x4 On(float x, float y, float z, float tall = 1) => Matrix4x4.CreateScale(1, tall, 1) * Matrix4x4.CreateTranslation(x, y, z);
        void Put(int top, float x, float high, float z, float seen, float thick, bool laid = false)
        {
            if (laid) { things.Add(new(top, On(x, high, z)) { Seen = seen }); return; }
            var low = GroundAt(new(x, z));
            things.Add(new(set.Foot, On(x, low, z)) { Seen = seen });
            if (high - low > thick + 0.012f) things.Add(new(set.Post, On(x, low + 0.010f, z, high - low - thick - 0.010f)) { Seen = seen });
            things.Add(new(top, On(x, high, z)) { Seen = seen });
        }
        var seat = 0;
        foreach (var w in _people)
        {
            if (!w.There) continue;
            if (w.High > 0.03f && !Footing.Floats && w.Sits <= 0) Put(set.Deck, w.At.X, GroundAt(w.At) + w.High, w.At.Y, Ease.Soft(w.High, 0.03f, 0.10f) * w.Seen, 0.02f);
            if (T > 0 || w.Sits > 0) { var (at, _, laid) = SeatOf(seat); Put(laid ? set.Pillow : set.Seat, at.X, at.Y + 0.004f, at.Z, w.Seen, 0.04f, laid); }
            seat++;
        }
    }
}
