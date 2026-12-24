using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.InteropServices;

namespace VibeCast.Retro.Room;

/// <summary>The place somebody is in as an ear knows it, from whoever listens. Each theme of the game room has its own: a den is small and soft, a castle is of stone, and a meadow has no walls at all.</summary>
/// <param name="Side">Metres to what is on the left. What is on the right is a quarter farther away.</param>
/// <param name="Sides">How much of a sound comes back from there, from 0 to 1. The same for the floor, for what is above, for what is behind the shelf and for what is behind the back.</param>
/// <param name="Tone">What comes back loses what is above this many Hz: much with curtains, hardly anything with glass.</param>
/// <param name="Tail">After so many seconds, what is left in the place is a thousandth.</param>
/// <param name="Much">How loud that is.</param>
/// <param name="Clear">How long it stays bright, from 0 to 1.</param>
/// <param name="Late">It begins after so many seconds. In the open it only comes back from far away.</param>
/// <param name="Veil">How much duller even what comes straight is, from 0 to 1: under water.</param>
/// <param name="Air">From where the left half of the background comes, from whoever listens. The right half comes from the other side.</param>
internal sealed record Hall(float Side, float High, float Back, float Sides, float Floor, float Above, float Front, float Behind, float Tone, float Tail, float Much, float Clear, float Late, float Veil, Vector3 Air)
{
    /// <summary>A small room with a carpet, a bookcase and a window beside the table.</summary>
    private static readonly Hall Den = new(1.9f, 2.45f, 2.6f, 0.62f, 0.341f, 0.558f, 0.217f, 0.62f, 5500, 0.36f, 1, 0.40f, 0.010f, 0, new(-1.75f, 0.25f, -1.1f));
    // In the open it is on both sides, and a little behind.
    private static readonly Vector3 Open = new(-2.0f, 0.35f, 0.45f);

    /// <summary>By <see cref="Era.Id"/>.</summary>
    internal static readonly Dictionary<string, Hall> All = new()
    {
        ["80s"] = Den,
        // A child's room, full of soft things.
        ["early90s"] = Den with { Side = 1.7f, High = 2.4f, Back = 2.2f, Sides = 0.56f, Floor = 0.28f, Above = 0.55f, Behind = 0.52f, Tone = 4800, Tail = 0.30f, Clear = 0.36f },
        ["late90s"] = Den with { Side = 1.8f, High = 2.35f, Back = 2.4f, Sides = 0.58f, Floor = 0.28f, Above = 0.54f, Behind = 0.57f, Tone = 5000, Tail = 0.33f, Clear = 0.37f },
        // A flat with a wooden floor.
        ["2000s"] = Den with { Side = 2.3f, High = 2.6f, Back = 3.2f, Sides = 0.64f, Floor = 0.45f, Above = 0.60f, Front = 0.24f, Tone = 6800, Tail = 0.46f, Clear = 0.46f },
        // A wide, low hall with a carpet, and machines everywhere that break up what comes back.
        ["arcade"] = new(3.4f, 3.2f, 5.0f, 0.50f, 0.25f, 0.50f, 0.36f, 0.50f, 5200, 0.62f, 0.95f, 0.42f, 0.016f, 0, new(-1.95f, 0.1f, -0.7f)),
        // Metal and glass, close by.
        ["orbit"] = new(2.0f, 2.5f, 2.6f, 0.78f, 0.60f, 0.76f, 0.42f, 0.76f, 9500, 0.56f, 0.85f, 0.62f, 0.007f, 0, new(-1.6f, 0.9f, -1.0f)),
        // A hard board without an end, and chips as large as houses.
        ["machine"] = new(4.6f, 7.0f, 6.0f, 0.50f, 0.62f, 0.22f, 0.34f, 0.46f, 9000, 0.95f, 0.55f, 0.58f, 0.026f, 0, new(-1.5f, 0.9f, -1.15f)),
        // Stone all around, and arches to the outside behind the table.
        ["keep"] = new(4.2f, 5.6f, 6.0f, 0.72f, 0.52f, 0.60f, 0.20f, 0.72f, 6800, 1.45f, 0.60f, 0.46f, 0.024f, 0, new(-1.7f, 0.4f, -1.1f)),
        // Soft ground and fog. Only the old house and the trees give something back.
        ["haunted"] = new(3.8f, 9, 5.0f, 0.38f, 0.30f, 0, 0.36f, 0.28f, 3800, 1.0f, 0.34f, 0.28f, 0.075f, 0.10f, Open),
        // Water takes the high ones and carries the low ones.
        ["sea"] = new(2.9f, 4.6f, 3.8f, 0.52f, 0.36f, 0.50f, 0.28f, 0.48f, 1800, 0.85f, 0.95f, 0.17f, 0.012f, 0.45f, Open with { Z = 0 }),
        // The whole wall behind the table is a window.
        ["city"] = new(2.7f, 2.9f, 3.4f, 0.58f, 0.45f, 0.60f, 0.62f, 0.54f, 8200, 0.48f, 0.90f, 0.50f, 0.010f, 0, new(-1.3f, 0.15f, -1.6f)),
        // A smooth road, and mountains far away.
        ["drive"] = new(5.0f, 9, 6.0f, 0.16f, 0.58f, 0, 0.16f, 0.12f, 6500, 1.3f, 0.26f, 0.34f, 0.115f, 0, Open),
        // Grass, a few blocks and trees.
        ["pixels"] = new(3.4f, 9, 4.6f, 0.38f, 0.28f, 0, 0.36f, 0.26f, 5000, 0.36f, 0.30f, 0.40f, 0.032f, 0, Open),
    };
    public static Hall Of(string room) => All.GetValueOrDefault(room) ?? Den;

    /// <summary>A little on the way to another place. Where things are is not on the way: between a small room and a large one there is no third one.</summary>
    public Hall Toward(Hall to, float u)
    {
        float Mix(float a, float b) => a + (b - a) * u;
        var on = to with
        {
            Sides = Mix(Sides, to.Sides), Floor = Mix(Floor, to.Floor), Above = Mix(Above, to.Above), Front = Mix(Front, to.Front), Behind = Mix(Behind, to.Behind),
            Tone = Mix(Tone, to.Tone), Tail = Mix(Tail, to.Tail), Much = Mix(Much, to.Much), Clear = Mix(Clear, to.Clear), Veil = Mix(Veil, to.Veil),
        };
        return Math.Abs(on.Tone - to.Tone) < 5 && Math.Abs(on.Tail - to.Tail) < 0.002f && Math.Abs(on.Sides - to.Sides) + Math.Abs(on.Much - to.Much) + Math.Abs(on.Veil - to.Veil) < 0.004f ? to : on;
    }
}

/// <summary>Knows what belongs to each sound on headphones: where it is now, and until when it is followed. By whoever draws.</summary>
internal sealed class Placer(float around = 1)
{
    public Phones Room { get; } = new() { Around = around };
    private readonly List<(int Id, Func<float, Vector3> At, float From, float Until)> _moving = [];
    private float _now;
    private Vector3 _eye, _ahead = -Vector3.UnitZ, _air = Hall.Of("").Air, _console = new(0, Plan.TableY, 0);
    private Foley.Take? _turns;
    private float[]? _outside;
    private int _turning, _left, _right;

    public void Play(Foley.Take t, Heard h, float pace)
    {
        // What nobody said a place for is in front of the face.
        var at = h.At ?? (_ => _eye + _ahead * 0.8f);
        var id = Room.Begin(t.Dry, at(0), h.Loud * Foley.Master, h.Wait, pace);
        _moving.Add((id, at, _now, _now + h.Wait + t.Dry.Length / (pace * Making.Rate) + 0.1f));
    }

    public void Follow(float seconds, World w, string room)
    {
        _now += seconds;
        var eye = w.Camera();
        (_eye, _ahead, _console) = (eye.At, Vector3.Normalize(eye.To - eye.At), Ears.Console(w));
        var hall = Hall.Of(room);
        _air = hall.Air;
        Room.Listen(eye, hall);
        _moving.RemoveAll(m => m.Until < _now);
        foreach (var (id, at, from, _) in _moving) Room.Aim(id, at(_now - from));
        if (_turning != 0) Room.Aim(_turning, _console);
        if (_left != 0) { Room.Aim(_left, _eye + _air); Room.Aim(_right, _eye + _air with { X = -_air.X }); }
    }

    /// <summary>What turns in the console, this loud. Null for nothing.</summary>
    public void Runs(Foley.Take? t, float much)
    {
        if (t != _turns)
        {
            if (_turning != 0) Room.End(_turning);
            (_turns, _turning) = (t, t is null ? 0 : Room.Begin(t.Dry, _console, Foley.Master, 0, 1, true, 0));
        }
        if (_turning != 0) Room.Set(_turning, much);
    }

    /// <summary>The background, this loud. Null for nothing. It is around whoever listens and not at any thing.</summary>
    public void Outside((short[] Both, float[] Left, float[] Right)? s, float much)
    {
        if (s?.Left != _outside)
        {
            if (_left != 0) { Room.End(_left); Room.End(_right); }
            const float loud = 0.95f, pace = (float)Quiet.Rate / Making.Rate;
            _outside = s?.Left;
            (_left, _right) = s is { } on ? (Room.Begin(on.Left, _eye + _air, loud, 0, pace, true, 0), Room.Begin(on.Right, _eye + _air with { X = -_air.X }, loud, 0, pace, true, 0)) : (0, 0);
        }
        if (_left != 0) { Room.Set(_left, much); Room.Set(_right, much); }
    }
}

/// <summary>
/// Puts the sounds of the room around somebody with headphones on. Each comes from the thing that makes it and goes along with it, straight to both ears and
/// by way of the walls, and all of them leave a little sound in the room. Without the walls everything would seem to be inside of the head.
/// </summary>
internal sealed class Phones
{
    /// <summary>So many samples are worked out at a time. What moves is followed that often.</summary>
    public const int Block = 128;
    private const int Rate = Making.Rate, Short = 32;
    private const float Air = 343;
    /// <summary>No way is longer than this many samples.</summary>
    private const int Far = 2048;
    /// <summary>So much of what is heard comes by way of the walls, and stays in the room: this is what puts it outside of the head.</summary>
    public float Around { get; init; } = 1;

    // ---- Where the sound goes ----

    // The walls it meets on its way: to the side, up or down, to the front or back.
    private static readonly (int X, int Y, int Z)[] Ways =
        [(0, 0, 0), (-1, 0, 0), (1, 0, 0), (0, -1, 0), (0, 1, 0), (0, 0, -1), (0, 0, 1), (-1, 0, 1), (1, 0, 1), (-1, 1, 0), (1, 1, 0), (-1, 0, -1), (1, 0, -1)];

    /// <summary>One way to one ear.</summary>
    private sealed class Path(int taps)
    {
        public float[] Now = new float[taps], Next = new float[taps];
        /// <summary>What came this way before, as many as the answer of an ear is long.</summary>
        public readonly float[] Past = new float[taps - 1];
        public float Late = float.NaN, Much, Goal;
        /// <summary>Below 1 while it goes over to another way that is much longer or shorter.</summary>
        public float Here = 1;
    }

    private sealed class Voice
    {
        public required float[] Sound;
        public required bool Loops;
        public required float Loud, Pace;
        /// <summary>In samples of the sound. It begins below 0 when it has to wait.</summary>
        public double At;
        public Vector3 Goal, Mid, Is;
        public float Much = 1, Wants = 1;
        /// <summary>What was heard of it last, at its own pace: all ways take it from here, each as much later as it is longer. The soft one is what comes back from walls.</summary>
        public readonly float[] Bare = new float[Far + Block + 4], Soft = new float[Far + Block + 4];
        public int Turn;
        /// <summary>What the walls have left of it so far.</summary>
        public float Dull;
        public readonly Path[] Paths = [.. Ways.SelectMany((_, i) => new[] { new Path(i == 0 ? HeadModel.Taps : Short), new Path(i == 0 ? HeadModel.Taps : Short) })];
    }

    private readonly HeadModel _head = HeadModel.One;
    private readonly Dictionary<int, Voice> _voices = [];
    private readonly ConcurrentQueue<Action> _said = [];
    private (Vector3 At, Vector3 X, Vector3 Y, Vector3 Z) _goal = (Vector3.Zero, Vector3.UnitX, Vector3.UnitY, -Vector3.UnitZ), _mid, _is;
    private bool _placed;
    private Hall _hall = Hall.Of(""), _to = Hall.Of("");
    private int _count;
    private readonly float[] _in = new float[Block + HeadModel.Taps], _a = new float[Block], _b = new float[Block], _left = new float[Block], _right = new float[Block], _send = new float[Block];
    private readonly Tail _tail = new();

    // ---- What whoever draws says ----

    /// <summary>How many are heard, for whoever wants to know whether it may rest.</summary>
    public int Busy => _busy;
    private volatile int _busy;
    /// <summary>There is something to hear, or to be done.</summary>
    public bool Waiting => _busy > 0 || !_said.IsEmpty;

    /// <summary>A sound begins, at a place in the room.</summary>
    /// <param name="wait">After so many seconds.</param>
    /// <returns>Its number, for <see cref="Aim"/>.</returns>
    public int Begin(float[] sound, Vector3 at, float loud, float wait = 0, float pace = 1, bool loops = false, float much = 1)
    {
        var id = ++_count;
        _said.Enqueue(() =>
        {
            // Too many at once: the oldest goes.
            if (_voices.Count >= 14 && _voices.Where(v => !v.Value.Loops).Select(v => (int?)v.Key).Min() is { } old) _voices.Remove(old);
            _voices[id] = new() { Sound = sound, Loops = loops, Loud = loud, Pace = pace, At = -wait * Rate, Goal = at, Mid = at, Is = at, Much = much, Wants = much };
        });
        return id;
    }

    /// <summary>What makes the sound is there now.</summary>
    public void Aim(int id, Vector3 at) => _said.Enqueue(() => { if (_voices.TryGetValue(id, out var v)) v.Goal = at; });
    /// <summary>Louder or softer from now on.</summary>
    public void Set(int id, float much) => _said.Enqueue(() => { if (_voices.TryGetValue(id, out var v)) v.Wants = much; });
    public void End(int id) => _said.Enqueue(() => _voices.Remove(id));

    /// <summary>Where whoever looks is, what they look at, and in what place. What is in the middle of the picture is straight ahead. Another place comes softly.</summary>
    public void Listen(Eye eye, Hall hall)
    {
        var z = Vector3.Normalize(eye.To - eye.At);
        var x = Vector3.Normalize(Vector3.Cross(z, Vector3.UnitY));
        var (at, y) = (eye.At, Vector3.Cross(x, z));
        _said.Enqueue(() =>
        {
            _goal = (at, x, y, z);
            _to = hall;
            if (_placed) return;
            (_mid, _is, _hall, _placed) = (_goal, _goal, _to, true);
        });
    }

    // ---- What is heard ----

    /// <summary>The next piece, for the left and the right ear in turns. Its length is a multiple of <see cref="Block"/> for both.</summary>
    public void Next(Span<float> to)
    {
        while (_said.TryDequeue(out var say)) say();
        for (var from = 0; from < to.Length; from += Block * 2) Piece(to.Slice(from, Block * 2));
        _busy = _voices.Count + (_tail.Quiet ? 0 : 1);
    }

    private void Piece(Span<float> to)
    {
        Array.Clear(_left);
        Array.Clear(_right);
        Array.Clear(_send);
        // The picture says 60 times a second where things are. In between they go on smoothly.
        const float k = 0.29f;
        (Vector3, Vector3, Vector3, Vector3) Mix((Vector3 A, Vector3 B, Vector3 C, Vector3 D) a, (Vector3 A, Vector3 B, Vector3 C, Vector3 D) b) =>
            (Vector3.Lerp(a.A, b.A, k), Vector3.Normalize(Vector3.Lerp(a.B, b.B, k)), Vector3.Normalize(Vector3.Lerp(a.C, b.C, k)), Vector3.Normalize(Vector3.Lerp(a.D, b.D, k)));
        _mid = Mix(_mid, _goal);
        _is = Mix(_is, _mid);
        // Half a second into another place, about as long as its picture takes.
        if (_hall != _to) _hall = _hall.Toward(_to, 0.018f);
        List<int>? gone = null;
        foreach (var (id, v) in _voices)
        {
            v.Mid = Vector3.Lerp(v.Mid, v.Goal, k);
            v.Is = Vector3.Lerp(v.Is, v.Mid, k);
            Heard(v);
            if (!v.Loops && v.At > v.Sound.Length + Rate / 12) (gone ??= []).Add(id);
        }
        if (gone is not null) foreach (var id in gone) _voices.Remove(id);
        _tail.Add(_send, _left, _right, _hall);
        for (var i = 0; i < Block; i++) (to[i * 2], to[i * 2 + 1]) = (Soft(_left[i]), Soft(_right[i]));
    }
    // Several at once may be more than there is room for.
    private static float Soft(float v) => MathF.Abs(v) is var a && a > 0.7f ? MathF.Sign(v) * (0.7f + 0.28f * MathF.Tanh((a - 0.7f) / 0.28f)) : v;

    /// <summary>As much nearer things are louder. A little less than in the open, for a screen is not as deep as a room.</summary>
    internal static float Near(float far) => Math.Clamp(MathF.Pow(0.85f / Math.Max(0.1f, far), 0.8f), 0.4f, 1.3f);

    private void Heard(Voice v)
    {
        var (ear, goal) = (_is.At, v.Is);
        var straight = Math.Max(0.45f, Vector3.Distance(ear, goal));
        var near = Near(straight);
        // The walls go along with whoever walks past the shelf, for the room is longer than it looks.
        var (low, high) = (new Vector3(ear.X - _hall.Side, 0, Plan.WallZ), new Vector3(ear.X + _hall.Side * 1.25f, Math.Max(_hall.High, ear.Y + 0.5f), Math.Max(_hall.Back, ear.Z + 1)));
        v.Much += Math.Clamp(v.Wants - v.Much, -0.02f, 0.02f);
        foreach (var to in new[] { v.Bare, v.Soft }) Array.Copy(to, Block, to, 0, to.Length - Block);
        // Walls, curtains and carpets take away the high ones, and water does it before that.
        var dull = 1 - MathF.Exp(-MathF.Tau * _hall.Tone / Rate);
        for (var i = 0; i < Block; i++)
        {
            var now = Read(v, v.Sound, v.At + i * v.Pace);
            v.Dull += dull * (now - v.Dull) + 1e-20f;
            (v.Bare[^(Block - i)], v.Soft[^(Block - i)]) = (now + _hall.Veil * (v.Dull - now), v.Dull);
        }
        v.Turn++;
        for (var w = 0; w < Ways.Length; w++)
        {
            // The walls are looked at in turns, a hundred times a second each.
            if (w > 0 && v.Turn > 1 && (v.Turn + w) % 4 != 0)
            {
                for (var side = 0; side < 2; side++) if (v.Paths[w * 2 + side] is var same) One(same, v.Soft, same.Goal, same.Much, side == 0 ? _left : _right, 0.005f, false);
                continue;
            }
            var (x, y, z) = Ways[w];
            var much = (x == 0 ? 1 : _hall.Sides) * (y == 0 ? 1 : y < 0 ? _hall.Floor : _hall.Above) * (z == 0 ? 1 : z < 0 ? _hall.Front : _hall.Behind);
            var at = new Vector3(x < 0 ? 2 * low.X - goal.X : x > 0 ? 2 * high.X - goal.X : goal.X, y < 0 ? 2 * low.Y - goal.Y : y > 0 ? 2 * high.Y - goal.Y : goal.Y, z < 0 ? 2 * low.Z - goal.Z : z > 0 ? 2 * high.Z - goal.Z : goal.Z) - ear;
            var far = Math.Max(0.45f, at.Length());
            var way = at / Math.Max(1e-3f, at.Length());
            var to = new Vector3(Vector3.Dot(way, _is.X), Vector3.Dot(way, _is.Y), Vector3.Dot(way, _is.Z));
            var strong = near * v.Loud * much * (w == 0 ? 1 : 1.35f * Around * straight / far);
            var later = w == 0 ? 0 : Math.Max(0, far - straight) / Air * Rate;
            for (var side = 0; side < 2; side++)
            {
                var p = v.Paths[w * 2 + side];
                p.Goal = Math.Min(Far - 2, later + _head.Hear(to, side, p.Next));
                // A wall that is suddenly somewhere else does not come flying: it is gone for a moment, and then it is there.
                if (w > 0 && !float.IsNaN(p.Late))
                {
                    var other = Math.Abs(p.Goal - p.Late) > 240;
                    if (other && p.Here <= 0) (p.Late, other) = (p.Goal, false);
                    p.Here = Math.Clamp(p.Here + (other ? -0.25f : 0.25f), 0, 1);
                }
                One(p, w == 0 ? v.Bare : v.Soft, p.Goal, strong * v.Much * p.Here, side == 0 ? _left : _right, w == 0 ? 0.012f : 0.005f, true);
            }
        }
        // What stays in the room is as loud for what is far as for what is near.
        var stays = 1.5f * v.Loud * Around * _hall.Much * v.Much;
        for (var i = 0; i < Block; i++) _send[i] += stays * v.Soft[^(Block - i)];
        v.At += Block * v.Pace;
        if (v.Loops && v.At >= v.Sound.Length * 2) v.At -= v.Sound.Length;
    }

    /// <summary>One way to one ear, from how it was at the last piece to how it is now.</summary>
    /// <param name="most">So much later or sooner it may get with each sample. More could be heard as a change of pitch.</param>
    /// <param name="other">The direction may be another one: it is in <see cref="Path.Next"/>.</param>
    private void One(Path p, float[] sound, float late, float after, float[] to, float most, bool other)
    {
        if (float.IsNaN(p.Late)) { (p.Late, p.Much) = (late, after); p.Next.CopyTo(p.Now, 0); }
        var before = p.Much;
        var step = Math.Clamp((late - p.Late) / Block, -most, most);
        var n = p.Now.Length;
        p.Past.CopyTo(_in, 0);
        // The newest sample but two, for the curve between them needs those.
        var newest = sound.Length - Block - 2;
        if (step == 0 && before == after)
        {
            var whole = (int)MathF.Ceiling(p.Late);
            var (u, from) = (whole - p.Late, newest - whole);
            var (a, b, c, d) = (after * u * (-0.5f + u * (1 - 0.5f * u)), after * (1 + u * u * (1.5f * u - 2.5f)), after * u * (0.5f + u * (2 - 1.5f * u)), after * u * u * (0.5f * u - 0.5f));
            for (var i = 0; i < Block; i += Vector<float>.Count)
                (new Vector<float>(sound, from + i - 1) * a + new Vector<float>(sound, from + i) * b + new Vector<float>(sound, from + i + 1) * c + new Vector<float>(sound, from + i + 2) * d).CopyTo(_in, n - 1 + i);
        }
        else for (var i = 0; i < Block; i++)
        {
            p.Late += step;
            var whole = (int)MathF.Ceiling(p.Late);
            var (u, from) = (whole - p.Late, newest + i - whole);
            var (a, b, c, d) = (sound[from - 1], sound[from], sound[from + 1], sound[from + 2]);
            _in[n - 1 + i] = (b + 0.5f * u * (c - a + u * (2 * a - 5 * b + 4 * c - d + u * (3 * (b - c) + d - a)))) * (before + (after - before) * (i + 1) / Block);
        }
        p.Much = after;
        Array.Copy(_in, Block, p.Past, 0, n - 1);
        Through(p.Now, _a);
        var moved = 0f;
        if (other) for (var i = 0; i < n; i++) moved += MathF.Abs(p.Next[i] - p.Now[i]);
        if (moved < 0.002f) { for (var i = 0; i < Block; i++) to[i] += _a[i]; return; }
        Through(p.Next, _b);
        for (var i = 0; i < Block; i++) { var u = (i + 1f) / Block; to[i] += _a[i] + (_b[i] - _a[i]) * u; }
        (p.Now, p.Next) = (p.Next, p.Now);
    }

    private void Through(float[] taps, float[] to)
    {
        var (n, wide) = (taps.Length, Vector<float>.Count);
        ref var from = ref MemoryMarshal.GetArrayDataReference(_in);
        ref var into = ref MemoryMarshal.GetArrayDataReference(to);
        // Four at a time stay in the processor until they are done.
        for (var i = 0; i < Block; i += 4 * wide)
        {
            Vector<float> a = default, b = default, c = default, d = default;
            for (var k = 0; k < n; k++)
            {
                var (t, at) = (new Vector<float>(taps[k]), n - 1 - k + i);
                a += t * Vector.LoadUnsafe(ref from, (nuint)at);
                b += t * Vector.LoadUnsafe(ref from, (nuint)(at + wide));
                c += t * Vector.LoadUnsafe(ref from, (nuint)(at + 2 * wide));
                d += t * Vector.LoadUnsafe(ref from, (nuint)(at + 3 * wide));
            }
            a.StoreUnsafe(ref into, (nuint)i);
            b.StoreUnsafe(ref into, (nuint)(i + wide));
            c.StoreUnsafe(ref into, (nuint)(i + 2 * wide));
            d.StoreUnsafe(ref into, (nuint)(i + 3 * wide));
        }
    }

    /// <summary>The sound between two of its samples. What goes around has no end.</summary>
    private static float Read(Voice v, float[] s, double at)
    {
        var i = (int)Math.Floor(at);
        var u = (float)(at - i);
        float a, b, c, d;
        if (v.Loops)
        {
            if (i < 1) return 0;
            var n = s.Length;
            (a, b, c, d) = (s[(i - 1) % n], s[i % n], s[(i + 1) % n], s[(i + 2) % n]);
        }
        else
        {
            if (i < -2 || i >= s.Length + 1) return 0;
            float Of(int k) => (uint)k < (uint)s.Length ? s[k] : 0;
            (a, b, c, d) = (Of(i - 1), Of(i), Of(i + 1), Of(i + 2));
        }
        return b + 0.5f * u * (c - a + u * (2 * a - 5 * b + 4 * c - d + u * (3 * (b - c) + d - a)));
    }

    /// <summary>What is left in the room when the first echoes are over: from everywhere, so both ears hear something else, and only what is very low is the same for both.</summary>
    private sealed class Tail
    {
        private static readonly int[] Lines = [907, 1031, 1181, 1327, 1489, 1657, 1811, 1999];
        private readonly float[][] _lines = [.. Lines.Select(l => new float[l])];
        private readonly float[] _soft = new float[8], _falls = new float[8], _before = new float[8192];
        private long _at;
        private float _lowL, _lowR, _dull, _seconds, _most;
        /// <summary>So many samples after the sound it begins. Another number does not slide there, which would be heard as another pitch: the one goes while the other comes.</summary>
        private int _late = -1, _next;
        private float _over;
        public bool Quiet => _most < 2e-6f;

        public void Add(float[] from, float[] left, float[] right, Hall hall)
        {
            var seconds = hall.Tail;
            var goal = Math.Clamp((int)(hall.Late * Rate), 1, _before.Length - 1);
            if (_late < 0) _late = _next = goal;
            if (_late == _next) _next = goal;
            if (seconds != _seconds) { _seconds = seconds; for (var n = 0; n < 8; n++) _falls[n] = MathF.Pow(10, -3f * Lines[n] / Rate / seconds); }
            Span<float> v = stackalloc float[8];
            var low = 1 - MathF.Exp(-MathF.Tau * 450 / Rate);
            var most = 0f;
            for (var i = 0; i < Block; i++, _at++)
            {
                // After the first echoes.
                var now = _before[(_at - _late) & (_before.Length - 1)];
                if (_next != _late)
                {
                    _over += 1f / (Rate / 10);
                    now += (_before[(_at - _next) & (_before.Length - 1)] - now) * Math.Min(1, _over);
                    if (_over >= 1) (_late, _over) = (_next, 0);
                }
                _before[_at & (_before.Length - 1)] = from[i] + 1e-20f;
                _dull += 0.5f * (now - _dull);
                float l = 0, r = 0, sum = 0;
                for (var n = 0; n < 8; n++) { _soft[n] += hall.Clear * (_lines[n][_at % Lines[n]] - _soft[n]); v[n] = _soft[n] * _falls[n]; sum += v[n]; }
                for (var n = 0; n < 8; n++) _lines[n][_at % Lines[n]] = v[n] - sum / 4 + _dull * (n is 1 or 2 or 5 or 6 ? -0.22f : 0.22f);
                for (var n = 0; n < 8; n += 2) { l += v[n] * (n % 4 == 0 ? 1 : -1); r += v[n + 1] * (n % 4 == 0 ? 1 : -1); }
                _lowL += low * (l - _lowL);
                _lowR += low * (r - _lowR);
                var both = (_lowL + _lowR) * 0.7071f;
                left[i] += l - _lowL + both;
                right[i] += r - _lowR + both;
                // What has gone in and is not out yet counts too: in the open that is a while.
                most = Math.Max(most, Math.Max(Math.Abs(from[i]), Math.Max(Math.Abs(l), Math.Abs(r))));
            }
            _most = Math.Max(most, _most * 0.97f);
        }
    }
}
