using System.Buffers.Binary;
using System.IO;
using System.Net.WebSockets;
using System.Text.Json;
using VibeCast.Core;

namespace VibeCast.Retro.Far;

/// <summary>A controller somewhere else, as everybody in the game is told of it.</summary>
/// <param name="Who">The VibeCast it is connected to.</param>
/// <param name="Player">From 0, or -1 for one that only looks on.</param>
internal sealed record Seat(string Who, int Index, string Person, string Title, int Player);

/// <summary>What is played, and who plays.</summary>
/// <param name="Numbers">What stands for each VibeCast in the pictures.</param>
/// <param name="People">Everybody, also whoever runs the game. Null from versions before 1.23.</param>
/// <param name="Net">What it takes to run the game too, when the others may. Null when it is only streamed.</param>
/// <param name="Lends">The files of the game, for those who don't have it. Null from versions before 1.30.</param>
/// <param name="Takes">What it takes to go on with the game in place of the host, when somebody may.</param>
/// <param name="Runs">The VibeCast that runs the game now. Null while it is the host's.</param>
/// <param name="Pass">It is on its way to somebody else.</param>
/// <param name="By">The person who paused it. Null for the host.</param>
/// <param name="At">The person on whose PC it runs. Null from versions before 1.77.</param>
internal sealed record Info(string Title, string Console, bool Sticks, bool Paused, List<Seat> Seats, Dictionary<string, byte> Numbers, List<Side>? People = null, NetGame? Net = null, List<Loan>? Lends = null, NetGame? Takes = null, string? Runs = null, Pass? Pass = null, string? By = null, string? At = null);

/// <summary>What a VibeCast that joins has.</summary>
/// <param name="Net">It runs the game itself, so it needs no pictures.</param>
/// <param name="Why">Why it does not, in the middle of a sentence.</param>
internal sealed record Hello(string Who, List<string> Pads, bool Net = false, string? Why = null);

/// <summary>What a controller holds.</summary>
/// <param name="L">How far L2 is pressed, from 0 to 1, on consoles that ask for it. At 0 only <paramref name="Buttons"/> counts.</param>
/// <param name="R">The same of R2.</param>
internal readonly record struct Held(int Buttons, float X, float Y, float OtherX, float OtherY, float L = 0, float R = 0);

/// <summary>
/// What goes between who runs a game and those who joined it. The first byte says what it is; the server knows 1, 2, 10 and 255. Whatever comes
/// from others is looked over here, so that a wrong message is no more than a message that is left out.
/// </summary>
internal static class Msg
{
    public const byte Whole = 1, Part = 2, Sound = 3, About = 4, Shake = 5, Holds = 6, Turns = 7, Places = 8, Truths = 9, Lends = 10, Buttons = 20, Joins = 21, Plays = 22, Asks = 23, Asking = 24, All = 255, Server = 255, Came = 1, Left = 2, WantsWhole = 3;
    public const int MostPads = 5;
    private const int Head = 14;

    /// <param name="answers">Which buttons of each VibeCast the game had heard of when it made this picture.</param>
    public static byte[] Picture(bool whole, int w, int h, float aspect, IReadOnlyCollection<(byte Number, uint Stamp)> answers, byte[] video)
    {
        var m = new byte[Head + answers.Count * 5 + video.Length];
        m[0] = whole ? Whole : Part;
        BinaryPrimitives.WriteUInt16LittleEndian(m.AsSpan(1), (ushort)w);
        BinaryPrimitives.WriteUInt16LittleEndian(m.AsSpan(3), (ushort)h);
        BinaryPrimitives.WriteSingleLittleEndian(m.AsSpan(5), aspect);
        m[Head - 1] = (byte)answers.Count;
        var at = Head;
        foreach (var (number, stamp) in answers) { m[at] = number; BinaryPrimitives.WriteUInt32LittleEndian(m.AsSpan(at + 1), stamp); at += 5; }
        video.CopyTo(m, at);
        return m;
    }

    /// <param name="number">Of this VibeCast.</param>
    /// <param name="answer">Its buttons that the picture answers.</param>
    public static bool TryPicture(byte[] m, byte? number, out VideoSize size, out float aspect, out uint? answer, out int video)
    {
        (size, aspect, answer, video) = (default, 0, null, 0);
        if (m.Length <= Head || m.Length <= Head + m[Head - 1] * 5) return false;
        var (w, h) = (BinaryPrimitives.ReadUInt16LittleEndian(m.AsSpan(1)), BinaryPrimitives.ReadUInt16LittleEndian(m.AsSpan(3)));
        aspect = BinaryPrimitives.ReadSingleLittleEndian(m.AsSpan(5));
        if (w is 0 or > 4096 || h is 0 or > 4096 || !float.IsFinite(aspect) || aspect is < 0 or > 10) return false;
        size = VideoSize.Of(w, h);
        video = Head + m[Head - 1] * 5;
        for (var at = Head; at < video; at += 5) if (m[at] == number) answer = BinaryPrimitives.ReadUInt32LittleEndian(m.AsSpan(at + 1));
        return true;
    }

    public static byte[] Heard(ReadOnlySpan<short> sound, int rate)
    {
        var packed = Wave.Pack(sound);
        var m = new byte[7 + packed.Length];
        m[0] = Sound;
        BinaryPrimitives.WriteInt32LittleEndian(m.AsSpan(1), rate);
        BinaryPrimitives.WriteUInt16LittleEndian(m.AsSpan(5), (ushort)(sound.Length / 2));
        packed.CopyTo(m, 7);
        return m;
    }

    public static bool TrySound(byte[] m, out short[] sound, out int rate)
    {
        (sound, rate) = ([], 0);
        if (m.Length < 8) return false;
        rate = BinaryPrimitives.ReadInt32LittleEndian(m.AsSpan(1));
        if (rate is < 4000 or > 200_000) return false;
        sound = new short[BinaryPrimitives.ReadUInt16LittleEndian(m.AsSpan(5)) * 2];
        return Wave.Unpack(m.AsSpan(7), sound);
    }

    /// <param name="stamp">When this was, by the clock of whoever sends it.</param>
    /// <param name="delay">How long the last buttons took until a picture answered them, in milliseconds.</param>
    public static byte[] Pads(uint stamp, int delay, ReadOnlySpan<Held> pads)
    {
        var m = new byte[8 + pads.Length * 8];
        m[0] = Buttons;
        BinaryPrimitives.WriteUInt32LittleEndian(m.AsSpan(1), stamp);
        BinaryPrimitives.WriteUInt16LittleEndian(m.AsSpan(5), (ushort)Math.Clamp(delay, 0, 60_000));
        m[7] = (byte)pads.Length;
        for (var i = 0; i < pads.Length; i++)
        {
            var (at, p) = (8 + i * 8, pads[i]);
            BinaryPrimitives.WriteInt32LittleEndian(m.AsSpan(at), p.Buttons & 0xFFFF | Part8(p.L) << 16 | Part8(p.R) << 24); // Versions before 1.97 leave out the upper half.
            (m[at + 4], m[at + 5], m[at + 6], m[at + 7]) = (Small(p.X), Small(p.Y), Small(p.OtherX), Small(p.OtherY));
        }
        return m;
    }

    public static bool TryPads(ReadOnlySpan<byte> m, out uint stamp, out int delay, out Held[] pads)
    {
        (stamp, delay, pads) = (0, 0, []);
        if (m.Length < 8 || m[7] > MostPads || m.Length != 8 + m[7] * 8) return false;
        (stamp, delay) = (BinaryPrimitives.ReadUInt32LittleEndian(m[1..]), BinaryPrimitives.ReadUInt16LittleEndian(m[5..]));
        pads = new Held[m[7]];
        for (var i = 0; i < pads.Length; i++)
        {
            var p = m[(8 + i * 8)..];
            pads[i] = new(BinaryPrimitives.ReadInt32LittleEndian(p) & 0xFFFF, Large(p[4]), Large(p[5]), Large(p[6]), Large(p[7]), p[2] / 255f, p[3] / 255f);
        }
        return true;
    }

    /// <summary>What each player holds, for the controllers that are drawn beside the picture.</summary>
    public static byte[] Holding(ReadOnlySpan<Held> players) { var m = Pads(0, 0, players); m[0] = Holds; return m; }

    // ---- Netplay ----

    private static int Part8(float v) => (int)Math.Round(Math.Clamp(v, 0, 1) * 255);
    private static byte Small(float v) => (byte)(sbyte)Math.Round(Math.Clamp(v, -1, 1) * 127);
    private static float Large(byte v) => Math.Max(-1, (sbyte)v / 127f);
    /// <summary>As it arrives elsewhere, for it must be the same everywhere.</summary>
    public static Held Round(Held h) => new(h.Buttons & 0xFFFF, Large(Small(h.X)), Large(Small(h.Y)), Large(Small(h.OtherX)), Large(Small(h.OtherY)));

    /// <summary>What everybody holds in a picture.</summary>
    /// <param name="begins">Whoever runs the game went to a place just before it, for somebody who begins there.</param>
    /// <param name="all">That was for everybody, since the game is somewhere else now.</param>
    /// <param name="leads">How many pictures ahead the buttons of each came.</param>
    public static byte[] Turn(int frame, bool begins, bool all, IReadOnlyCollection<(byte Guest, int Lead)> leads, ReadOnlySpan<Held> held) =>
        [Turns, (byte)((begins ? 1 : 0) | (all ? 2 : 0)), (byte)leads.Count, .. leads.SelectMany(l => new[] { l.Guest, (byte)(sbyte)Math.Clamp(l.Lead, -127, 127) }), .. Pads((uint)frame, 0, held)];

    public static bool TryTurn(byte[] m, out int frame, out bool begins, out bool all, out (byte Guest, int Lead)[] leads, out Held[] held)
    {
        (frame, begins, all, leads, held) = (0, false, false, [], []);
        if (m.Length < 3 || m[0] != Turns || m.Length < 3 + m[2] * 2 || !TryPads(m.AsSpan(3 + m[2] * 2), out var stamp, out _, out held) || held.Length != MostPads || stamp > int.MaxValue) return false;
        (frame, begins, all) = ((int)stamp, (m[1] & 1) != 0, (m[1] & 2) != 0);
        leads = [.. Enumerable.Range(0, m[2]).Select(i => (m[3 + i * 2], (int)(sbyte)m[4 + i * 2]))];
        return true;
    }

    /// <summary>What the controllers of somebody who joined hold in a picture.</summary>
    public static byte[] Mine(int frame, ReadOnlySpan<Held> pads) { var m = Pads((uint)frame, 0, pads); m[0] = Plays; return m; }

    public const int Piece = 32 << 10;
    private const int MostPlace = 64 << 20;
    /// <summary>A place in the game, in pieces, so that the buttons can go in between.</summary>
    public static IEnumerable<byte[]> Place(byte to, int frame, byte[] packed)
    {
        var count = (packed.Length + Piece - 1) / Piece;
        for (var i = 0; i < count; i++)
        {
            var m = new byte[10 + Math.Min(Piece, packed.Length - i * Piece)];
            (m[0], m[1]) = (Places, to);
            BinaryPrimitives.WriteInt32LittleEndian(m.AsSpan(2), frame);
            BinaryPrimitives.WriteUInt16LittleEndian(m.AsSpan(6), (ushort)i);
            BinaryPrimitives.WriteUInt16LittleEndian(m.AsSpan(8), (ushort)count);
            packed.AsSpan(i * Piece, m.Length - 10).CopyTo(m.AsSpan(10));
            yield return m;
        }
    }

    public static bool TryPlace(byte[] m, out byte to, out int frame, out int part, out int count, out byte[] data)
    {
        (to, frame, part, count, data) = (0, 0, 0, 0, []);
        if (m.Length <= 10 || m[0] != Places) return false;
        (to, frame, part, count) = (m[1], BinaryPrimitives.ReadInt32LittleEndian(m.AsSpan(2)), BinaryPrimitives.ReadUInt16LittleEndian(m.AsSpan(6)), BinaryPrimitives.ReadUInt16LittleEndian(m.AsSpan(8)));
        if (frame < 0 || part >= count || count > MostPlace / Piece) return false;
        data = m[10..];
        return true;
    }

    /// <summary>What the memory of the game is before a picture.</summary>
    public static byte[] Truth(int frame, ulong what) => [Truths, .. BitConverter.GetBytes(frame), .. BitConverter.GetBytes(what)];
    public static bool TryTruth(byte[] m, out int frame, out ulong what)
    {
        (frame, what) = (0, 0);
        if (m.Length != 13 || m[0] != Truths) return false;
        (frame, what) = (BitConverter.ToInt32(m, 1), BitConverter.ToUInt64(m, 5));
        return true;
    }

    // ---- The game itself, for those who don't have it ----

    /// <param name="to">A bit for each of those who asked for it, by their number.</param>
    public static byte[] Lend(ushort to, int file, int piece, ReadOnlySpan<byte> data) => [Lends, (byte)to, (byte)(to >> 8), .. BitConverter.GetBytes((ushort)file), .. BitConverter.GetBytes(piece), .. data];
    public static bool TryLend(byte[] m, out int file, out int piece, out ReadOnlySpan<byte> data)
    {
        (file, piece) = (0, 0);
        data = default;
        if (m.Length <= 9 || m[0] != Lends) return false;
        (file, piece) = (BitConverter.ToUInt16(m, 3), BitConverter.ToInt32(m, 5));
        data = m.AsSpan(9);
        return piece >= 0;
    }

    public static byte[] Wants(int file, IReadOnlyCollection<int> pieces) => [Asking, .. BitConverter.GetBytes((ushort)file), .. pieces.SelectMany(BitConverter.GetBytes)];
    public static bool TryWants(ReadOnlySpan<byte> m, out int file, out int[] pieces)
    {
        (file, pieces) = (0, []);
        if (m.Length < 7 || m[0] != Asking || (m.Length - 3) % 4 != 0 || m.Length > 3 + 4 * 1024) return false;
        file = BitConverter.ToUInt16(m[1..]);
        pieces = new int[(m.Length - 3) / 4];
        for (var i = 0; i < pieces.Length; i++) if ((pieces[i] = BitConverter.ToInt32(m[(3 + i * 4)..])) < 0) return false;
        return true;
    }

    public static byte[] Say<T>(byte kind, T what) => [kind, .. JsonSerializer.SerializeToUtf8Bytes(what)];
    public static T? Read<T>(ReadOnlySpan<byte> m) where T : class
    {
        try { return JsonSerializer.Deserialize<T>(m[1..]); }
        catch (JsonException) { return null; }
    }
}

/// <summary>A connection for these messages. It is opened again when it breaks, until it is disposed of.</summary>
internal sealed class Wire : IDisposable
{
    private const int Most = 1 << 20;
    private readonly IServer _server;
    private readonly string _path;
    private readonly Action<byte[]> _take;
    private readonly Action<bool> _state;
    private readonly Action<string> _log;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _there = new(0);
    private readonly Queue<byte[]> _out = [], _slow = [];
    private int _pictures;
    private volatile bool _open;

    /// <param name="take">A message, one after the other, on any thread.</param>
    /// <param name="state">It is open, or it is not any more.</param>
    public Wire(IServer server, string path, Action<byte[]> take, Action<bool> state, Action<string> log)
    {
        (_server, _path, _take, _state, _log) = (server, path, take, state, log);
        _ = Task.Run(Run);
    }

    public bool Open => _open;
    /// <summary>Pictures that wait to be sent.</summary>
    public int Pictures => Volatile.Read(ref _pictures);
    /// <summary>Large things that wait.</summary>
    public int Slow { get { lock (_out) return _slow.Count; } }

    public void Send(byte[] m)
    {
        if (!_open) return;
        lock (_out) { if (_out.Count > 2000) return; _out.Enqueue(m); if (m[0] is Msg.Whole or Msg.Part) _pictures++; }
        _there.Release();
    }

    /// <summary>Something large, which goes when nothing else waits.</summary>
    public void Slowly(byte[] m)
    {
        if (!_open) return;
        lock (_out) { if (_slow.Count > 4000) return; _slow.Enqueue(m); }
        _there.Release();
    }

    private async Task Run()
    {
        for (var tries = 0; !_stop.IsCancellationRequested; tries++)
        {
            try
            {
                using var socket = await _server.Open(_path, _stop.Token).ConfigureAwait(false);
                lock (_out) { _out.Clear(); _slow.Clear(); _pictures = 0; }
                using var over = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                (tries, _open) = (0, true);
                _state(true);
                var sending = Send(socket, over);
                try { await Receive(socket, over.Token).ConfigureAwait(false); }
                finally { _open = false; over.Cancel(); await sending.ConfigureAwait(false); }
            }
            catch (Exception e) when (e is WebSocketException or IOException or OperationCanceledException or System.Net.Http.HttpRequestException or ServerRefused or ObjectDisposedException or InvalidOperationException)
            {
                if (tries == 0 && !_stop.IsCancellationRequested) _log($"the shared game: {e.Message}");
            }
            if (_stop.IsCancellationRequested) return;
            _state(false);
            try { await Task.Delay(Math.Min(3000, 300 + tries * 300), _stop.Token).ConfigureAwait(false); } catch (OperationCanceledException) { return; }
        }
    }

    private async Task Send(WebSocket socket, CancellationTokenSource over)
    {
        try
        {
            while (true)
            {
                await _there.WaitAsync(over.Token).ConfigureAwait(false);
                byte[]? m;
                lock (_out) if (!_out.TryDequeue(out m) && !_slow.TryDequeue(out m)) continue;
                await socket.SendAsync(m, WebSocketMessageType.Binary, true, over.Token).ConfigureAwait(false);
                if (m[0] is Msg.Whole or Msg.Part) Interlocked.Decrement(ref _pictures);
            }
        }
        catch (Exception e) when (e is WebSocketException or IOException or OperationCanceledException or ObjectDisposedException) { over.Cancel(); }
    }

    private async Task Receive(WebSocket socket, CancellationToken ct)
    {
        var (buffer, all) = (new byte[1 << 16], new MemoryStream());
        while (true)
        {
            var got = await socket.ReceiveAsync(buffer.AsMemory(), ct).ConfigureAwait(false);
            if (got.MessageType == WebSocketMessageType.Close) return;
            all.Write(buffer, 0, got.Count);
            if (all.Length > Most) throw new IOException("Too long a message");
            if (!got.EndOfMessage) continue;
            if (all.Length > 0) _take(all.ToArray());
            all.SetLength(0);
        }
    }

    public void Dispose() => _stop.Cancel();
}

/// <summary>How much the video may take, by how the line of those who look on copes. It gives way fast and comes back slowly.</summary>
internal sealed class Pace(int full)
{
    private readonly int _most = full;
    private readonly Dictionary<byte, int> _best = [];
    private int _worst;
    private long _changed, _bad;
    public int Rate { get; private set; } = full;
    private int Least => Math.Min(_most, 1_000_000);

    /// <summary>Somebody said how late a picture came. What is always there is the way itself; what is added is a line that is too full.</summary>
    public void Late(byte who, int ms)
    {
        if (ms <= 0) return;
        _best[who] = _best.TryGetValue(who, out var best) ? Math.Min(best, ms) : ms;
        _worst = Math.Max(_worst, ms - _best[who]);
    }
    public void Gone(byte who) => _best.Remove(who);
    /// <summary>Pictures had to be left out.</summary>
    public void Lost() => _worst = Math.Max(_worst, 1000);

    /// <summary>Looks again about once a second.</summary>
    public int Next(long now)
    {
        if (now - _changed < 1000) return Rate;
        _changed = now;
        if (_worst > 120) (Rate, _bad) = (Math.Max(Least, Rate * 7 / 10), now);
        else if (now - _bad > 8000 && Rate < _most) Rate = Math.Min(_most, Rate + _most / 20);
        _worst = 0;
        return Rate;
    }
}
