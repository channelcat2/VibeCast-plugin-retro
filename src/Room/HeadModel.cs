using System.Numerics;

namespace VibeCast.Retro.Room;

/// <summary>
/// What a head does to a sound before it gets to the two ears: it arrives later and duller at the ear that is turned away, and the outer ears colour
/// it by whether it comes from the front, from behind, from above or from below. Worked out, not measured on anybody: the head is a ball, for which there
/// is an exact answer (Duda and Martens, 1998), and shoulders and outer ears are the few peaks and dips that are alike for most people.
/// </summary>
internal sealed class HeadModel
{
    public const int Taps = 64, Rate = Making.Rate;
    private const int Size = 512, Bins = Size / 2 + 1, Round = 72, Rows = 17;
    private const float Radius = 0.0875f, Air = 343;
    /// <summary>Low sounds, which say most about the side, come around a ball even later than its size says.</summary>
    private const float Low = 1.2f;
    // By direction, 5 degrees apart around and 10 up and down: the short answer of each ear without its delay, and the delay in samples.
    private readonly float[] _taps = new float[Round * Rows * 2 * Taps], _late = new float[Round * Rows * 2];

    private static readonly Lazy<HeadModel> Made = new(() => new());
    /// <summary>The same for everybody. The first time takes a moment, so not where somebody waits.</summary>
    public static HeadModel One => Made.Value;

    private HeadModel()
    {
        // The ball, for each angle between the way to the sound and the way out of the ear.
        const int steps = 60;
        var (loud, late) = (new double[steps + 1, Bins], new double[steps + 1]);
        for (var i = 0; i <= steps; i++) Ball(Math.Cos(Math.PI * i / steps), i, loud, late);

        var all = new double[Round * Rows * 2, Bins];
        var (usual, much) = (new double[Bins], 0.0);
        for (var row = 0; row < Rows; row++) for (var a = 0; a < Round; a++) for (var ear = 0; ear < 2; ear++)
        {
            var (az, el) = (a * Math.Tau / Round, (row - 8) * Math.PI / 18);
            var to = new Vector3((float)(Math.Sin(az) * Math.Cos(el)), (float)Math.Sin(el), (float)(Math.Cos(az) * Math.Cos(el)));
            // Ears sit a little behind the middle.
            var outward = Vector3.Normalize(new Vector3(ear == 0 ? -1 : 1, 0, -0.14f));
            var angle = Math.Acos(Math.Clamp(Vector3.Dot(to, outward), -1, 1)) / Math.PI * steps;
            var (from, part) = ((int)Math.Min(angle, steps - 1), angle - Math.Min((int)angle, steps - 1));
            var n = At(a, row, ear);
            _late[n] = (float)((late[from] * (1 - part) + late[from + 1] * part) * Low * Rate);
            // What is above the ears' own size does not come around the outer ear of the far side.
            var hidden = Math.Max(0, -Vector3.Dot(to, outward));
            var weight = Math.Cos(el);
            much += weight;
            for (var k = 0; k < Bins; k++)
            {
                var v = (loud[from, k] * (1 - part) + loud[from + 1, k] * part) * Math.Pow(10, (Shape(k * (double)Rate / Size, to.Z, el, ear) - 9 * hidden / (1 + Math.Pow(4500.0 / Math.Max(1, k * (double)Rate / Size), 2))) / 20);
                all[n, k] = v;
                usual[k] += v * v * weight;
            }
        }
        // Headphones already sound as a room does from all sides, so only what differs from that is left.
        for (var k = 0; k < Bins; k++) usual[k] = Math.Sqrt(usual[k] / much);
        var least = _late.Min() - 1;
        for (var i = 0; i < _late.Length; i++) _late[i] -= least;
        Parallel.For(0, Round * Rows * 2, n =>
        {
            var want = new double[Bins];
            for (var k = 0; k < Bins; k++) want[k] = Math.Clamp(all[n, k] / usual[k], 0.02, 6);
            Soonest(want, _taps.AsSpan(n * Taps, Taps));
        });
    }

    private static int At(int a, int row, int ear) => (row * Round + a) * 2 + ear;

    /// <summary>How strong each pitch is on a ball, and how late the low ones are, which say most about the side.</summary>
    private static void Ball(double cos, int i, double[,] loud, double[] late)
    {
        // One and a half metres away.
        const double far = 1.5, rho = far / Radius;
        for (var k = 0; k < Bins; k++)
        {
            var f = k * (double)Rate / Size;
            if (k == 0) { loud[i, k] = 1; continue; }
            var mu = Math.Tau * f * Radius / Air;
            var (zr, za) = (1 / new Complex(0, mu * rho), 1 / new Complex(0, mu));
            var (qr2, qr1, qa2, qa1) = (zr, zr * (1 - zr), za, za * (1 - za));
            var (p2, p1) = (1.0, cos);
            var total = zr / (za * (za - 1));
            var term = 3 * cos * zr * (zr - 1) / (za * (2 * za * (za - 1) + 1));
            total += term;
            var before = Complex.Abs(term);
            for (var m = 2; m < 220; m++)
            {
                var qr = -(2 * m - 1) * zr * qr1 + qr2;
                var qa = -(2 * m - 1) * za * qa1 + qa2;
                var p = ((2 * m - 1) * cos * p1 - (m - 1) * p2) / m;
                term = (2 * m + 1) * p * qr / ((m + 1) * za * qa - qa1);
                total += term;
                (qr2, qr1, qa2, qa1, p2, p1) = (qr1, qr, qa1, qa, p1, p);
                var now = Complex.Abs(term);
                if (m > mu + 4 && now < 1e-7 && before < 1e-7) break;
                before = now;
            }
            // Against the same sound at the middle of the head without a head there.
            var h = rho * total * Complex.Exp(new Complex(0, -mu)) / new Complex(0, mu);
            loud[i, k] = Complex.Abs(h);
        }
        // Woodworth and Schlosberg: straight to the ears that see it, and around the ball to those that do not.
        var angle = Math.Acos(Math.Clamp(cos, -1, 1));
        late[i] = Radius / Air * (angle < Math.PI / 2 ? -Math.Cos(angle) : angle - Math.PI / 2);
    }

    /// <summary>What shoulders and outer ears add, in dB.</summary>
    /// <param name="ahead">1 is straight ahead, -1 behind.</param>
    private static double Shape(double f, double ahead, double el, int ear)
    {
        if (f < 60) return 0;
        double Peak(double at, double wide) { var o = Math.Log2(f / at) / wide; return Math.Exp(-o * o); }
        var (front, back, up) = (Math.Max(0, ahead), Math.Max(0, -ahead), el * 180 / Math.PI);
        // The chest takes something away around 700 Hz, and higher for what comes from above.
        var v = -2.6 * front * Peak(750 * Math.Pow(2, Math.Max(0, up) / 60), 0.55);
        v += 2.6 * front * Peak(3300, 0.75) - 2.5 * back * Peak(4500, 0.8);
        // No two ears are quite alike.
        var own = ear == 0 ? 0.975 : 1.025;
        // The best known sign of all: the dip that goes up with the sound.
        v -= 9.5 * Math.Sqrt(front) * Math.Clamp(1 - Math.Max(0, up) / 70, 0, 1) * Peak(7300 * own * Math.Pow(2, up / 75), 0.27);
        v += 5.0 * front * Peak(13000 * own, 0.35);
        // Behind them it is duller.
        v -= 6 * back * (1 / (1 + Math.Pow(6000 / f, 3)));
        return v;
    }

    /// <summary>The shortest sound that has these strengths: all of it comes as soon as it can.</summary>
    private static void Soonest(double[] loud, Span<float> to)
    {
        var a = new Complex[Size];
        for (var k = 0; k < Bins; k++) a[k] = a[(Size - k) % Size] = Math.Log(loud[k]);
        Turn(a, true);
        for (var i = 1; i < Size / 2; i++) (a[i], a[Size - i]) = (a[i] * 2, 0);
        Turn(a, false);
        for (var k = 0; k < Size; k++) a[k] = Complex.Exp(a[k]);
        Turn(a, true);
        for (var i = 0; i < to.Length; i++) to[i] = (float)(a[i].Real * (i < Taps * 3 / 4 ? 1 : 0.5 + 0.5 * Math.Cos(Math.PI * (i - Taps * 3 / 4) / (Taps / 4))));
    }

    /// <summary>Between a sound and its pitches.</summary>
    internal static void Turn(Complex[] a, bool back)
    {
        var n = a.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            var bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) (a[i], a[j]) = (a[j], a[i]);
        }
        for (var len = 2; len <= n; len <<= 1)
        {
            var step = Complex.FromPolarCoordinates(1, (back ? Math.Tau : -Math.Tau) / len);
            for (var i = 0; i < n; i += len)
            {
                var w = Complex.One;
                for (var k = 0; k < len / 2; k++) { var (u, v) = (a[i + k], a[i + k + len / 2] * w); (a[i + k], a[i + k + len / 2]) = (u + v, u - v); w *= step; }
            }
        }
        if (back) for (var i = 0; i < n; i++) a[i] /= n;
    }

    /// <summary>How one ear hears what comes from there: between the four nearest directions.</summary>
    /// <param name="to">From the head: to the right, up and ahead. Its length is 1.</param>
    /// <param name="taps">Only so many as fit in here.</param>
    /// <returns>How many samples later it is than at the nearest ear there is.</returns>
    public float Hear(Vector3 to, int ear, Span<float> taps)
    {
        var a = MathF.Atan2(to.X, to.Z) / MathF.Tau * Round;
        if (a < 0) a += Round;
        var row = Math.Clamp(MathF.Asin(Math.Clamp(to.Y, -1, 1)) / MathF.PI * 18 + 8, 0, Rows - 1.001f);
        var (a0, r0) = ((int)a, (int)row);
        var (u, v) = (a - a0, row - r0);
        a0 %= Round;
        var a1 = (a0 + 1) % Round;
        taps.Clear();
        var late = 0f;
        foreach (var (n, w) in (ReadOnlySpan<(int, float)>)[(At(a0, r0, ear), (1 - u) * (1 - v)), (At(a1, r0, ear), u * (1 - v)), (At(a0, r0 + 1, ear), (1 - u) * v), (At(a1, r0 + 1, ear), u * v)])
        {
            late += _late[n] * w;
            var from = _taps.AsSpan(n * Taps, taps.Length);
            for (var i = 0; i < taps.Length; i++) taps[i] += from[i] * w;
        }
        return late;
    }
}
