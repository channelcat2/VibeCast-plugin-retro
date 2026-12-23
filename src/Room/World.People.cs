using System.Numerics;

namespace VibeCast.Retro.Room;

/// <summary>Somebody whose character is in the room.</summary>
/// <param name="Key">Tells them apart, and is their number on the server when they have one.</param>
/// <param name="Avatar">Which character, and the colour of its clothes.</param>
/// <param name="Me">Whoever looks into the room: their character is where they look. </param>
/// <param name="Game">The game that somebody else looks at now, when that is known.</param>
internal sealed record Guest(string Key, string Avatar, int Colour, bool Me, string? Game = null);

// The characters. They walk about before the shelf where their people browse, and sit down before the screen when a game is started. They only follow
// what happens: nothing waits for them, and the camera does not know about them.
internal sealed partial class World
{
    /// <summary>How large they are: one of their own units in the room. A character is about three of them high.</summary>
    private const float Size = 0.098f;
    private const float Soles = AvatarFigure.Soles * Size;
    /// <summary>How far before the shelf they walk, and how far beside the middle of the picture whoever looks has their own.</summary>
    private const float Aisle = 0.26f, OwnSide = 0.425f;
    /// <summary>Right of this they are before the shelf, left of it before the table.</summary>
    private const float Corner = 0.98f;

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
    private double _alive;
    private float _wasSlid;

    /// <summary>All characters in the next picture.</summary>
    public List<Shown> People { get; } = [];
    /// <summary>What they hold while they play, for the console that is played. Ready to be drawn.</summary>
    public AvatarPad? Pad { get; set; }
    /// <summary>Something about them moves in every picture.</summary>
    public bool Lively => _people.Count > 0;

    /// <summary>These are here now. Whoever was here before goes on where they are.</summary>
    public void Invite(IReadOnlyList<Guest> all)
    {
        foreach (var w in _people) w.Leaves = !all.Any(g => g.Key == w.Guest.Key && g.Avatar == w.Guest.Avatar);
        foreach (var g in all)
        {
            if (_people.Find(p => p.Guest.Key == g.Key && !p.Leaves) is { } old) { if (old.Guest.Game != g.Game) old.Until = 0; old.Guest = g; lock (old.Who) old.Who.Colour = g.Colour; continue; }
            var w = new Walker(g);
            if (g.Key.Length > 0) w.Who.StandFor(g.Key);
            AvatarPainter.Warm(w.Who.Id);
            _people.Add(w);
        }
        // Whoever looks comes first, and has the best seat.
        _people.Sort((a, b) => (a.Guest.Me ? 0 : 1) - (b.Guest.Me ? 0 : 1));
    }

    /// <summary>Before the screen of the console that stands there, seen from where the camera is at the end: at its side, so that nobody sits before the picture.</summary>
    private (Vector3 At, Vector3 Looks) SeatOf(int which)
    {
        var (eye, to) = (Focus ?? Shelf.Places[0]).Kit.Ready;
        var g = Glass;
        var z = Math.Max(0.235f, eye.Z - 0.74f);
        var u = (eye.Z - z) / Math.Max(0.1f, eye.Z - to.Z);
        var middle = Vector3.Lerp(eye, to, u);
        // Two beside the picture, and the others farther out. Whoever looks has the one next to the shelf.
        var side = which % 2 == 0 ? 1 : -1;
        var x = middle.X + side * (0.292f + which / 2 * 0.215f);
        var top = Math.Clamp(middle.Y - 0.125f, 0.24f, 1.1f) - 2.42f * Size;
        return (new(x, top, z + which / 2 * 0.03f), g.At);
    }

    /// <summary>A game is on its way to the screen, or is there.</summary>
    private bool Plays => T > 0 && !(Back && T < End - 0.05f);

    private void Stroll(float seconds)
    {
        People.Clear();
        _alive += seconds;
        // What stands before a straight shelf stays before it while that slides along.
        var slid = _is.Rack.Turns ? _wasSlid : _slid.Now;
        var (along, seat) = (slid - _wasSlid, 0);
        _wasSlid = _slid.Now;
        for (var i = _people.Count - 1; i >= 0; i--)
        {
            var w = _people[i];
            w.Seen = Math.Clamp(w.Seen + (w.Leaves ? -seconds : seconds) / 0.5f, 0, 1);
            if (w.Leaves && w.Seen <= 0) _people.RemoveAt(i);
        }
        foreach (var w in _people)
        {
            if (w.Sits <= 0) w.At.X -= along;
            if (Plays || w.Sits > 0) Sit(w, seat++, seconds); else { Browse(w, seconds); seat++; }
            if (!w.Figure.Take(w.Who, _alive)) { w.Seen = 0; continue; }
            People.Add(new(w.Figure, Matrix4x4.CreateScale(Size) * Matrix4x4.CreateRotationY(w.Yaw) * Matrix4x4.CreateTranslation(w.At.X, HeightOf(w), w.At.Y), Ease.Soft(w.Seen)));
        }
    }

    /// <summary>The middle of its body over the floor.</summary>
    private float HeightOf(Walker w)
    {
        var stands = w.High + Soles + (Swims ? 0.012f * MathF.Sin((float)_alive * 1.7f + w.Yaw) : 0);
        return w.Sits <= 0 ? stands : Ease.Mix(stands, w.Hips, Ease.Soft(w.Sits)) + 0.07f * MathF.Sin(MathF.PI * w.Sits);
    }

    /// <summary>Under water nobody needs anything to stand on.</summary>
    private bool Swims => _is.Own == "Sea";

    // ---- Before the shelf ----

    private void Browse(Walker w, float seconds)
    {
        if (w.Guest.Me) { w.Fancies = Focus; w.Left = false; }
        else if ((w.Until -= seconds) <= 0 || w.Fancies is null || !Shelf.Places.Contains(w.Fancies))
        {
            var known = w.Guest.Game is { } id ? Shelf.Find(id) : null;
            w.Until = known is not null ? 1e6f : 5 + 6 * _chance.NextSingle();
            // Not known: somewhere near, where there is something to see.
            if (known is null && _chance.Next(4) > 0 && w.Fancies is not null) known = w.Fancies;
            known ??= Shelf.Places[Math.Clamp((Focus?.Index ?? 0) + _chance.Next(-24, 25), 0, Shelf.Places.Count - 1)];
            w.Fancies = known;
        }
        var looks = w.Fancies!;
        var game = Kept(looks).At;
        Vector2 to;
        float high;
        if (w.Guest.Me)
        {
            to = new(Stands + OwnSide, Plan.ShelfFront + Aisle);
            high = _y.Now - 0.255f;
            if (Math.Max(Wide, Whole) > 0.5f) high = Math.Min(high, 0.5f);
        }
        else
        {
            // Never where it would be in the way of whoever looks.
            var x = Here(looks.At.X);
            var from = x - Stands;
            var beside = MathF.Abs(from) < 0.62f ? -0.52f - from : from > 0 ? 0.16f : -0.16f;
            to = Ground(Stand(new(new(x + beside, 0, Plan.ShelfFront + Aisle + 0.02f), Quaternion.Identity), looks.Bay).At);
            high = looks.At.Y - 0.33f;
        }
        high = Math.Max(0, high);
        if (!w.There)
        {
            // It comes in from the side.
            (w.There, w.At, w.High) = (true, to + new Vector2(w.Guest.Me ? 0.55f : 0.3f, 0.10f), high);
        }
        // Whoever jumps along the shelf does not wait for it: it runs into the picture from where that ends.
        var ahead = to.X - w.At.X;
        var most = 0.95f + Lens * Aspect;
        if (w.At.X > Corner && MathF.Abs(ahead) > most) w.At.X = to.X - MathF.Sign(ahead) * most;
        Go(w, to, w.Guest.Me ? 0.55f + 2.4f * MathF.Abs(ahead) : 0.42f + 0.5f * MathF.Abs(ahead), seconds);
        // Up and down only near the place, so that it does not roll along high above the table.
        var near = w.At.X > Corner - 0.05f;
        w.High = Approach(w.High, near ? high : 0, (0.25f + 3.5f * MathF.Abs(w.High - high)) * seconds);
        lock (w.Who)
        {
            (w.Who.Standing, w.Who.Act) = (true, AvatarAct.Browse);
            Face(w, new(game.X, game.Y, game.Z + 0.05f), 0.42f, seconds);
        }
    }

    // ---- Before the screen ----

    private void Sit(Walker w, int which, float seconds)
    {
        var (seat, looks) = SeatOf(which);
        w.Hips = seat.Y;
        var to = new Vector2(seat.X, seat.Z);
        if (!w.There) (w.There, w.At, w.Sits) = (true, to, Plays ? 1 : 0);
        if (!Plays)
        {
            // Up again.
            w.Sits = Math.Max(0, w.Sits - seconds / 0.30f);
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
            w.At = Vector2.Lerp(to, w.At, MathF.Exp(-14 * seconds));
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
        var lane = SeatOf(0).At.Z + 0.10f;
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

    // ---- What they stand and sit on ----

    private void ShowPerches(List<Thing> things)
    {
        var set = models.Rooms[_change < 0.5f ? _was : _is].Perch;
        static Matrix4x4 On(float x, float y, float z, float tall = 1) => Matrix4x4.CreateScale(1, tall, 1) * Matrix4x4.CreateTranslation(x, y, z);
        void Put(int top, float x, float high, float z, float seen, float thick)
        {
            things.Add(new(set.Foot, On(x, 0, z)) { Seen = seen });
            if (high > thick + 0.012f) things.Add(new(set.Post, On(x, 0.010f, z, high - thick - 0.010f)) { Seen = seen });
            things.Add(new(top, On(x, high, z)) { Seen = seen });
        }
        var seat = 0;
        foreach (var w in _people)
        {
            if (!w.There) continue;
            if (w.High > 0.03f && !Swims && w.Sits <= 0) Put(set.Deck, w.At.X, w.High, w.At.Y, Ease.Soft(w.High, 0.03f, 0.10f) * w.Seen, 0.02f);
            if (T > 0 || w.Sits > 0) { var (at, _) = SeatOf(seat); Put(set.Seat, at.X, at.Y + 0.004f, at.Z, w.Seen, 0.04f); }
            seat++;
        }
    }
}
