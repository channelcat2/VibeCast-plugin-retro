using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.InteropServices;

namespace VibeCast.Retro.Room;

/// <summary>The room as an ear knows it, from whoever listens: how far the walls are, how much comes back from them, and how long it takes until all is quiet.</summary>
/// <param name="Side">To the wall on the left. The other one is a quarter farther away.</param>
/// <param name="Walls">How much of a sound comes back from a wall, from 0 to 1.</param>
/// <param name="Tail">After so many seconds it is a thousandth.</param>
/// <param name="Much">How loud what is left in the room is.</param>
internal sealed record Hall(float Side, float High, float Back, float Walls, float Tail, float Much)
{
    private static readonly Hall Den = new(1.9f, 2.45f, 2.6f, 0.62f, 0.36f, 1);
    /// <summary>By <see cref="Era.Id"/>. All others are small rooms with a carpet.</summary>
    private static readonly Dictionary<string, Hall> All = new()
    {
        ["arcade"] = new(2.8f, 3.2f, 4.0f, 0.60f, 0.48f, 1), ["orbit"] = new(1.7f, 2.2f, 2.3f, 0.72f, 0.42f, 1), ["machine"] = new(2.4f, 2.8f, 3.2f, 0.72f, 0.50f, 1),
        ["keep"] = new(3.0f, 4.2f, 4.6f, 0.74f, 0.75f, 0.95f), ["haunted"] = new(2.6f, 3.4f, 3.8f, 0.62f, 0.60f, 0.9f), ["sea"] = new(2.6f, 3.4f, 3.6f, 0.55f, 0.50f, 0.9f),
        ["city"] = new(3.0f, 4.5f, 4.2f, 0.58f, 0.50f, 0.8f), ["drive"] = new(3.0f, 4.5f, 4.2f, 0.50f, 0.40f, 0.8f), ["pixels"] = new(3.0f, 4.5f, 4.2f, 0.50f, 0.36f, 0.8f),
    };
    public static Hall Of(string room) => All.GetValueOrDefault(room) ?? Den;
}

/// <summary>Knows what belongs to each sound on headphones: where it is now, and until when it is followed. By whoever draws.</summary>
internal sealed class Placer(float around = 1)
{
    public Phones Room { get; } = new() { Around = around };
    private readonly List<(int Id, Func<float, Vector3> At, float From, float Until)> _moving = [];
    private float _now;
    private Vector3 _eye, _ahead = -Vector3.UnitZ, _console = new(0, Plan.TableY, 0);
    private Foley.Take? _turns;
    private float[]? _outside;
    private int _turning, _left, _right;

    public void Play(Foley.Take t, Heard h, float pace)
    {
        // What nobody said a place for is in front of the face.
        var at = h.At ?? (_ => _eye + _ahead * 0.8f);
        var id = Room.Begin(t.Dry, t.Dull, at(0), h.Loud * Foley.Master, h.Wait, pace);
        _moving.Add((id, at, _now, _now + h.Wait + t.Dry.Length / (pace * Making.Rate) + 0.1f));
    }

    public void Follow(float seconds, World w, string room)
    {
        _now += seconds;
        var eye = w.Camera();
        (_eye, _ahead, _console) = (eye.At, Vector3.Normalize(eye.To - eye.At), Ears.Console(w));
        Room.Listen(eye, Hall.Of(room));
        _moving.RemoveAll(m => m.Until < _now);
        foreach (var (id, at, from, _) in _moving) Room.Aim(id, at(_now - from));
        if (_turning != 0) Room.Aim(_turning, _console);
        if (_left != 0) { Room.Aim(_left, _eye + Window); Room.Aim(_right, _eye + Window with { X = -Window.X }); }
    }
    // The background is around whoever listens and not at any thing.
    private static readonly Vector3 Window = new(-1.75f, 0.25f, -1.1f);

    /// <summary>What turns in the console, this loud. Null for nothing.</summary>
    public void Runs(Foley.Take? t, float much)
    {
        if (t != _turns)
        {
            if (_turning != 0) Room.End(_turning);
            (_turns, _turning) = (t, t is null ? 0 : Room.Begin(t.Dry, t.Dull, _console, Foley.Master, 0, 1, true, 0));
        }
        if (_turning != 0) Room.Set(_turning, much);
    }

    /// <summary>The background, this loud. Null for nothing.</summary>
    public void Outside((short[] Both, float[] Left, float[] Right)? s, float much)
    {
        if (s?.Left != _outside)
        {
            if (_left != 0) { Room.End(_left); Room.End(_right); }
            const float loud = 0.95f, pace = (float)Quiet.Rate / Making.Rate;
            _outside = s?.Left;
            (_left, _right) = s is { } on ? (Room.Begin(on.Left, on.Left, _eye + Window, loud, 0, pace, true, 0), Room.Begin(on.Right, on.Right, _eye + Window with { X = -Window.X }, loud, 0, pace, true, 0)) : (0, 0);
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

    // The walls it meets on its way: to the side, up or down, to the front or back. The one behind the shelf is near to what stands there, and full of things.
    private static readonly (int X, int Y, int Z, float Much)[] Ways =
        [(0, 0, 0, 1), (-1, 0, 0, 1), (1, 0, 0, 1), (0, -1, 0, 0.55f), (0, 1, 0, 0.9f), (0, 0, -1, 0.35f), (0, 0, 1, 1), (-1, 0, 1, 1), (1, 0, 1, 1), (-1, 1, 0, 0.9f), (1, 1, 0, 0.9f), (-1, 0, -1, 0.35f), (1, 0, -1, 0.35f)];

    /// <summary>One way to one ear.</summary>
    private sealed class Path(int taps)
    {
        public float[] Now = new float[taps], Next = new float[taps];
        /// <summary>What came this way before, as many as the answer of an ear is long.</summary>
        public readonly float[] Past = new float[taps - 1];
        public float Late = float.NaN, Much, Goal;
    }

    private sealed class Voice
    {
        public required float[] Sound, Dull;
        public required bool Loops;
        public required float Loud, Pace;
        /// <summary>In samples of the sound. It begins below 0 when it has to wait.</summary>
        public double At;
        public Vector3 Goal, Mid, Is;
        public float Much = 1, Wants = 1;
        /// <summary>What was heard of it last, at its own pace: all ways take it from here, each as much later as it is longer.</summary>
        public readonly float[] Bare = new float[Far + Block + 4], Soft = new float[Far + Block + 4];
        public int Turn;
        public readonly Path[] Paths = [.. Ways.SelectMany((_, i) => new[] { new Path(i == 0 ? HeadModel.Taps : Short), new Path(i == 0 ? HeadModel.Taps : Short) })];
    }

    private readonly HeadModel _head = HeadModel.One;
    private readonly Dictionary<int, Voice> _voices = [];
    private readonly ConcurrentQueue<Action> _said = [];
    private (Vector3 At, Vector3 X, Vector3 Y, Vector3 Z) _goal = (Vector3.Zero, Vector3.UnitX, Vector3.UnitY, -Vector3.UnitZ), _mid, _is;
    private bool _placed;
    private Hall _hall = Hall.Of("");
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
    public int Begin(float[] sound, float[] dull, Vector3 at, float loud, float wait = 0, float pace = 1, bool loops = false, float much = 1)
    {
        var id = ++_count;
        _said.Enqueue(() =>
        {
            // Too many at once: the oldest goes.
            if (_voices.Count >= 14 && _voices.Where(v => !v.Value.Loops).Select(v => (int?)v.Key).Min() is { } old) _voices.Remove(old);
            _voices[id] = new() { Sound = sound, Dull = dull, Loops = loops, Loud = loud, Pace = pace, At = -wait * Rate, Goal = at, Mid = at, Is = at, Much = much, Wants = much };
        });
        return id;
    }

    /// <summary>What makes the sound is there now.</summary>
    public void Aim(int id, Vector3 at) => _said.Enqueue(() => { if (_voices.TryGetValue(id, out var v)) v.Goal = at; });
    /// <summary>Louder or softer from now on.</summary>
    public void Set(int id, float much) => _said.Enqueue(() => { if (_voices.TryGetValue(id, out var v)) v.Wants = much; });
    public void End(int id) => _said.Enqueue(() => _voices.Remove(id));

    /// <summary>Where whoever looks is, and what they look at. What is in the middle of the picture is straight ahead.</summary>
    public void Listen(Eye eye, Hall hall)
    {
        var z = Vector3.Normalize(eye.To - eye.At);
        var x = Vector3.Normalize(Vector3.Cross(z, Vector3.UnitY));
        var (at, y) = (eye.At, Vector3.Cross(x, z));
        _said.Enqueue(() =>
        {
            _goal = (at, x, y, z);
            _hall = hall;
            if (_placed) return;
            (_mid, _is, _placed) = (_goal, _goal, true);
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
        List<int>? gone = null;
        foreach (var (id, v) in _voices)
        {
            v.Mid = Vector3.Lerp(v.Mid, v.Goal, k);
            v.Is = Vector3.Lerp(v.Is, v.Mid, k);
            Heard(v);
            if (!v.Loops && v.At > v.Sound.Length + Rate / 12) (gone ??= []).Add(id);
        }
        if (gone is not null) foreach (var id in gone) _voices.Remove(id);
        _tail.Add(_send, _left, _right, _hall.Tail);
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
        foreach (var (s, to) in new[] { (v.Sound, v.Bare), (v.Dull, v.Soft) })
        {
            Array.Copy(to, Block, to, 0, to.Length - Block);
            for (var i = 0; i < Block; i++) to[to.Length - Block + i] = Read(v, s, v.At + i * v.Pace);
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
            var (x, y, z, much) = Ways[w];
            var at = new Vector3(x < 0 ? 2 * low.X - goal.X : x > 0 ? 2 * high.X - goal.X : goal.X, y < 0 ? 2 * low.Y - goal.Y : y > 0 ? 2 * high.Y - goal.Y : goal.Y, z < 0 ? 2 * low.Z - goal.Z : z > 0 ? 2 * high.Z - goal.Z : goal.Z) - ear;
            var far = Math.Max(0.45f, at.Length());
            var way = at / Math.Max(1e-3f, at.Length());
            var to = new Vector3(Vector3.Dot(way, _is.X), Vector3.Dot(way, _is.Y), Vector3.Dot(way, _is.Z));
            var strong = near * v.Loud * much * (w == 0 ? 1 : 1.35f * Around * straight / far * MathF.Pow(_hall.Walls, Math.Abs(x) + Math.Abs(y) + Math.Abs(z)));
            var later = w == 0 ? 0 : Math.Max(0, far - straight) / Air * Rate;
            for (var side = 0; side < 2; side++)
            {
                var p = v.Paths[w * 2 + side];
                p.Goal = Math.Min(Far - 2, later + _head.Hear(to, side, p.Next));
                One(p, w == 0 ? v.Bare : v.Soft, p.Goal, strong * v.Much, side == 0 ? _left : _right, w == 0 ? 0.012f : 0.005f, true);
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

    /// <summary>Walls, curtains and carpets take away the high ones.</summary>
    public static float[] Dulled(float[] s)
    {
        var to = new float[s.Length];
        float a = 0;
        var k = 1 - MathF.Exp(-MathF.Tau * 5500 / Rate);
        for (var i = 0; i < s.Length; i++) to[i] = a += k * (s[i] - a);
        return to;
    }

    /// <summary>What is left in the room when the first echoes are over: from everywhere, so both ears hear something else, and only what is very low is the same for both.</summary>
    private sealed class Tail
    {
        private static readonly int[] Lines = [907, 1031, 1181, 1327, 1489, 1657, 1811, 1999];
        private readonly float[][] _lines = [.. Lines.Select(l => new float[l])];
        private readonly float[] _soft = new float[8], _falls = new float[8], _before = new float[480];
        private long _at;
        private float _lowL, _lowR, _dull, _seconds, _most;
        public bool Quiet => _most < 2e-6f;

        public void Add(float[] from, float[] left, float[] right, float seconds)
        {
            if (seconds != _seconds) { _seconds = seconds; for (var n = 0; n < 8; n++) _falls[n] = MathF.Pow(10, -3f * Lines[n] / Rate / seconds); }
            Span<float> v = stackalloc float[8];
            var low = 1 - MathF.Exp(-MathF.Tau * 450 / Rate);
            var most = 0f;
            for (var i = 0; i < Block; i++, _at++)
            {
                // After the first echoes.
                var now = _before[_at % 480];
                _before[_at % 480] = from[i] + 1e-20f;
                _dull += 0.5f * (now - _dull);
                float l = 0, r = 0, sum = 0;
                for (var n = 0; n < 8; n++) { _soft[n] += 0.40f * (_lines[n][_at % Lines[n]] - _soft[n]); v[n] = _soft[n] * _falls[n]; sum += v[n]; }
                for (var n = 0; n < 8; n++) _lines[n][_at % Lines[n]] = v[n] - sum / 4 + _dull * (n is 1 or 2 or 5 or 6 ? -0.22f : 0.22f);
                for (var n = 0; n < 8; n += 2) { l += v[n] * (n % 4 == 0 ? 1 : -1); r += v[n + 1] * (n % 4 == 0 ? 1 : -1); }
                _lowL += low * (l - _lowL);
                _lowR += low * (r - _lowR);
                var both = (_lowL + _lowR) * 0.7071f;
                left[i] += l - _lowL + both;
                right[i] += r - _lowR + both;
                most = Math.Max(most, Math.Max(Math.Abs(l), Math.Abs(r)));
            }
            _most = Math.Max(most, _most * 0.97f);
        }
    }
}
