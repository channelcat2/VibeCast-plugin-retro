
namespace VibeCast.Retro;

/// <summary>
/// Takes surround out of stereo that has it hidden inside, as games for Dolby Surround and Pro Logic II send it. What is alike left and right was in the
/// middle, what is opposite was behind, and how loud the two are says how far to the side. This is found out for each pitch by itself, so
/// a car behind and a voice in front stay apart although both play at once. What has no direction goes around the listener. Used by one thread.
/// </summary>
internal sealed class Unmatrix
{
    /// <summary>What comes out, in the order of a 5.1 set. The bass speaker stays silent: nothing in such a sound is meant for it, and receivers give it the deep part of the others by themselves.</summary>
    public const int Speakers = 6;
    private const int Left = 0, Right = 1, Centre = 2, BackLeft = 4, BackRight = 5;
    private const float Half = 0.70710678f;
    /// <summary>Where the encoder of Pro Logic II puts the two rear speakers, in degrees below the line from left to right.</summary>
    private const float Rear = 70.53f;

    private readonly int _size, _hop, _bins, _low, _high;
    private readonly float[] _window, _l, _r, _same, _apart, _past0, _past1;
    private readonly float[][] _add, _ready;
    private readonly Complex32[] _work;
    private readonly Complex32[][] _out;
    private readonly Complex32[] _turns;
    private readonly int[] _order;
    private readonly float _speed;
    private int _at;
    private float _gain = 1, _peak;

    private readonly record struct Complex32(float Re, float Im);

    /// <summary>How many samples later sound comes out than it went in.</summary>
    public int Delayed => _size + _hop;

    /// <summary>How much of the last sound was behind, and how much there was in all. Both only grow, and <see cref="Forget"/> begins anew.</summary>
    public double Behind { get; private set; }
    public double All { get; private set; }
    /// <summary>How long that sound was, and whether it was more than a little noise.</summary>
    public double Seconds => (double)_turnsMade * _hop / _rate;
    public bool Loud => _turnsMade > 0 && All / _turnsMade > _size * 0.02;
    public void Forget() => (Behind, All, _turnsMade) = (0, 0, 0);
    private int _turnsMade;
    private readonly int _rate;

    public Unmatrix(int rate)
    {
        (_rate, _size) = (rate, 512);
        while (_size * 50000L < rate * 512L) _size *= 2;
        (_hop, _bins) = (_size / 4, _size / 2 + 1);
        (_low, _high) = (Math.Max(1, 150 * _size / rate), Math.Min(_bins, 8000 * _size / rate));
        _window = new float[_size];
        for (var i = 0; i < _size; i++) _window[i] = MathF.Sin(MathF.PI * (i + 0.5f) / _size); // Its square, four times over each other, is even.
        (_l, _r, _same, _apart) = (new float[_bins], new float[_bins], new float[_bins], new float[_bins]);
        (_past0, _past1) = (new float[_size], new float[_size]);
        (_add, _ready, _out) = (new float[Speakers][], new float[Speakers][], new Complex32[Speakers][]);
        for (var c = 0; c < Speakers; c++) (_add[c], _ready[c], _out[c]) = (new float[_size + _hop], new float[_hop], new Complex32[_bins]);
        _work = new Complex32[_size];
        _turns = new Complex32[_size / 2];
        for (var i = 0; i < _turns.Length; i++) _turns[i] = new((float)Math.Cos(2 * Math.PI * i / _size), (float)-Math.Sin(2 * Math.PI * i / _size));
        _order = new int[_size];
        for (var i = 1; i < _size; i++) _order[i] = _order[i / 2] / 2 + (i % 2 == 1 ? _size / 2 : 0);
        _speed = (float)(1 - Math.Exp(-_hop / (0.03 * rate)));
    }

    /// <summary>Six samples come out for each two that go in.</summary>
    public void Work(ReadOnlySpan<float> sound, Span<float> to) => Go(sound, to);

    /// <summary>Only finds out how much is behind.</summary>
    public void Listen(ReadOnlySpan<float> sound) => Go(sound, default);

    private void Go(ReadOnlySpan<float> sound, Span<float> to)
    {
        var frames = sound.Length / 2;
        for (var done = 0; done < frames;)
        {
            var now = Math.Min(frames - done, _hop - _at);
            for (int i = 0, at = _size - _hop + _at; i < now; i++, at++) (_past0[at], _past1[at]) = (sound[(done + i) * 2], sound[(done + i) * 2 + 1]);
            if (!to.IsEmpty)
                for (var c = 0; c < Speakers; c++)
                    for (var i = 0; i < now; i++) to[(done + i) * Speakers + c] = _ready[c][_at + i];
            done += now;
            if ((_at += now) < _hop) continue;
            _at = 0;
            Turn(!to.IsEmpty);
            Array.Copy(_past0, _hop, _past0, 0, _size - _hop);
            Array.Copy(_past1, _hop, _past1, 0, _size - _hop);
        }
    }

    private void Turn(bool play)
    {
        for (var i = 0; i < _size; i++) _work[_order[i]] = new(_past0[i] * _window[i], _past1[i] * _window[i]);
        Transform();
        double behind = 0, all = 0;
        for (var k = 0; k < _bins; k++)
        {
            // Both sides went through one transform.
            var (p, q) = (_work[k], _work[(_size - k) & (_size - 1)]);
            var (lr, li, rr, ri) = ((p.Re + q.Re) / 2, (p.Im - q.Im) / 2, (p.Im + q.Im) / 2, (q.Re - p.Re) / 2);
            _l[k] += (lr * lr + li * li - _l[k]) * _speed;
            _r[k] += (rr * rr + ri * ri - _r[k]) * _speed;
            _same[k] += (lr * rr + li * ri - _same[k]) * _speed;
            var sum = _l[k] + _r[k] + 1e-12f;
            // On a circle around the listener: the middle at 90 degrees, left at 0, right at 180, straight behind at -90.
            var (x, y) = ((_l[k] - _r[k]) / sum, 2 * _same[k] / sum);
            var sure = Rise(MathF.Sqrt(x * x + y * y), 0.15f, 0.9f);
            var angle = MathF.Atan2(y, x) * (180 / MathF.PI);
            if (k >= _low && k < _high)
            {
                all += sum;
                // The opposite of each other, and neither side nearly alone.
                if (angle is < -45 and > -135) behind += sum * sure;
            }
            if (!play) continue;

            var half = angle * (MathF.PI / 360);
            var (c, s) = (MathF.Cos(half), MathF.Sin(half));
            // What came from there, and the rest.
            var (ar, ai) = ((lr * c + rr * s) * sure, (li * c + ri * s) * sure);
            var (dlr, dli, drr, dri) = (lr - ar * c, li - ai * c, rr - ar * s, ri - ai * s);
            float gl = 0, gr = 0, gc = 0, bl = 0, br = 0;
            if (angle >= 90) (gc, gr) = Between((angle - 90) / 90);
            else if (angle >= 0) (gl, gc) = Between(angle / 90);
            else if (angle >= -Rear) (gl, bl) = Between(-angle / Rear);
            else if (angle >= Rear - 180) (bl, br) = Between((-angle - Rear) / (180 - 2 * Rear));
            else { (br, gr) = Between((-angle - 180 + Rear) / Rear); gr = -gr; }
            // Of what has no direction, a third of the power is around the listener.
            const float front = 0.8f, around = 0.6f, near = 0.8165f, far = 0.5774f;
            _out[Left][k] = new(ar * gl + dlr * front, ai * gl + dli * front);
            _out[Right][k] = new(ar * gr + drr * front, ai * gr + dri * front);
            _out[Centre][k] = new(ar * gc, ai * gc);
            _out[BackLeft][k] = new(ar * bl + (dlr * near - drr * far) * around, ai * bl + (dli * near - dri * far) * around);
            _out[BackRight][k] = new(ar * br + (dlr * far - drr * near) * around, ai * br + (dli * far - dri * near) * around);
        }
        (Behind, All) = (Behind + behind, All + all);
        _turnsMade++;
        if (!play) return;
        Back(Left, Right);
        Back(BackLeft, BackRight);
        Back(Centre, Centre);
        Give();
    }

    /// <summary>The way from one speaker to its neighbour, always equally loud.</summary>
    private static (float, float) Between(float way) => (MathF.Cos(way * MathF.PI / 2), MathF.Sin(way * MathF.PI / 2));
    private static float Rise(float v, float from, float to) { var t = Math.Clamp((v - from) / (to - from), 0, 1); return t * t * (3 - 2 * t); }

    /// <summary>Two speakers with one transform.</summary>
    private void Back(int a, int b)
    {
        for (var k = 0; k < _bins; k++)
        {
            var (x, y) = (_out[a][k], a == b ? default : _out[b][k]);
            var n = (_size - k) & (_size - 1);
            // Real and imaginary part exchanged, which turns the transform around.
            _work[_order[k]] = new(x.Im + y.Re, x.Re - y.Im);
            if (n != k) _work[_order[n]] = new(y.Re - x.Im, x.Re + y.Im);
        }
        Transform();
        var scale = 0.5f / _size;
        for (var i = 0; i < _size; i++)
        {
            var w = _window[i] * scale;
            _add[a][i] += _work[i].Im * w;
            if (a != b) _add[b][i] += _work[i].Re * w;
        }
    }

    /// <summary>What is complete now goes out. Something loud in both sides is louder still from the one speaker in the middle, so it is turned down in time before a peak would be cut off.</summary>
    private void Give()
    {
        float next = 0;
        for (var c = 0; c < Speakers; c++) for (var i = 0; i < _hop; i++) next = Math.Max(next, Math.Abs(_add[c][i + _hop]));
        // The next part is not complete yet, but its largest value is close to what it will be. A little more is left free for that.
        var need = Math.Min(1, 0.95f / Math.Max(1e-6f, Math.Max(_peak, next)));
        var to = need < _gain ? need : Math.Min(need, _gain + _hop / 12000f);
        for (var i = 0; i < _hop; i++)
        {
            var g = _gain + (to - _gain) * (i + 1) / _hop;
            for (var c = 0; c < Speakers; c++) _ready[c][i] = Math.Clamp(_add[c][i] * g, -1, 1);
        }
        (_gain, _peak) = (to, next);
        foreach (var a in _add) { Array.Copy(a, _hop, a, 0, _size); Array.Clear(a, _size, _hop); }
    }

    private void Transform()
    {
        for (var half = 1; half < _size; half *= 2)
        {
            var step = _size / 2 / half;
            for (var from = 0; from < _size; from += half * 2)
                for (var i = 0; i < half; i++)
                {
                    var (t, a, b) = (_turns[i * step], _work[from + i], _work[from + i + half]);
                    var (re, im) = (b.Re * t.Re - b.Im * t.Im, b.Re * t.Im + b.Im * t.Re);
                    _work[from + i] = new(a.Re + re, a.Im + im);
                    _work[from + i + half] = new(a.Re - re, a.Im - im);
                }
        }
    }
}
