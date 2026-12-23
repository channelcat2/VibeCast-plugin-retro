using System.Buffers.Binary;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace VibeCast.Retro.Far;

/// <summary>An address of this PC on its own network, or of another one there.</summary>
internal readonly record struct Place(IPAddress Address, int Prefix, int Port)
{
    public const int Size = 7, Most = 6;

    /// <summary>Both are on the same network, as far as their addresses tell.</summary>
    public bool Near(Place other)
    {
        var (a, b) = (BinaryPrimitives.ReadUInt32BigEndian(Address.GetAddressBytes()), BinaryPrimitives.ReadUInt32BigEndian(other.Address.GetAddressBytes()));
        var mask = Prefix is <= 0 or > 32 ? uint.MaxValue : uint.MaxValue << (32 - Prefix);
        return a == b || Own(Address) && Own(other.Address) && (a & mask) == (b & mask);
    }

    /// <summary>An address that is only used inside of a network, never on the internet.</summary>
    public static bool Own(IPAddress a) => a.AddressFamily == AddressFamily.InterNetwork && a.GetAddressBytes() is var b && (b[0] == 10 || b[0] == 172 && b[1] is >= 16 and < 32 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254);

    public static byte[] Pack(IReadOnlyCollection<Place> all) => [.. all.SelectMany(p => (byte[])[.. p.Address.GetAddressBytes(), (byte)p.Prefix, (byte)p.Port, (byte)(p.Port >> 8)])];
    public static List<Place> Read(ReadOnlySpan<byte> m)
    {
        var all = new List<Place>();
        for (; m.Length >= Size && all.Count < Most; m = m[Size..])
            if (new Place(new IPAddress(m[..4]), m[4], m[5] | m[6] << 8) is { Port: > 0 } p && Own(p.Address)) all.Add(p);
        return all;
    }
}

/// <summary>
/// The way from one VibeCast to another on the same network, without the server in between. Both send to each other at the same time from ports
/// that Windows has picked, so the firewall sees answers and needs no rule. The keys for it come over the server, which knows who is in the party:
/// whatever isn't sealed with them is left out. Everything arrives, and in its order. Whoever hears nothing for a moment says that it is over.
/// </summary>
internal sealed class Link : IDisposable
{
    private const byte Ping = 0, Pong = 1, Data = 2, Got = 3;
    private const int Room = 1200, Window = 384, Ahead = 2048, Largest = 1 << 20, MostPictures = 12;
    /// <summary>Hearing nothing for so long, in milliseconds, means that the way is gone.</summary>
    public const int Silence = 500;
    /// <summary>So long it is tried whether there is a way at all.</summary>
    private const int Patience = 3000;
    private const int Beat = 100;

    private sealed class Piece(uint number, byte[] plain) { public uint Number { get; } = number; public byte[] Plain { get; } = plain; public long Sent; public int Tries; public bool Has; }
    private sealed class Whole(uint number, byte[] message) { public uint Number { get; } = number; public byte[] Message { get; } = message; public uint Last; public int At; }
    private sealed class Pair(Socket from, IPEndPoint to) { public Socket From { get; } = from; public IPEndPoint To { get; } = to; public double Best = double.MaxValue; public int Asked, Answered; }

    private readonly Lock _gate = new();
    private readonly List<(Place Place, Socket Socket)> _sockets = [];
    private readonly Action<Link, byte[]> _take;
    private readonly Action<Link, string> _over;
    private readonly byte[] _in = new byte[2048], _clear = new byte[2048], _sealed = new byte[2048], _nonce = new byte[12];
    private List<Pair> _pairs = [];
    private AesGcm? _seals, _opens;
    private ulong _count;
    private Pair? _pair;
    private volatile bool _end, _good;
    private long _heard, _began, _beat;
    private double _way;
    private readonly List<double> _ways = [];

    // What goes out: messages, of which one is cut into pieces, and the pieces that were not confirmed yet.
    private readonly Queue<byte[]> _out = [], _slow = [];
    private readonly LinkedList<Piece> _flying = [];
    private readonly LinkedList<Whole> _open = [];
    private uint _nextMessage = 1, _nextPiece = 1;
    private int _pictures;
    // What comes in.
    private readonly Dictionary<uint, byte[]> _early = [];
    private uint _wants = 1;
    private readonly MemoryStream _part = new();
    private bool _answer;

    /// <summary>How many messages of the other side have arrived.</summary>
    public uint Arrived { get; private set; }

    /// <param name="take">A message, one after the other, on the thread of this way.</param>
    /// <param name="over">It ended by itself, and why. Once, on the same thread.</param>
    public Link(Action<Link, byte[]> take, Action<Link, string> over)
    {
        (_take, _over) = (take, over);
        foreach (var (address, prefix) in Mine())
            try
            {
                var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ReceiveBufferSize = 1 << 20, SendBufferSize = 1 << 20, Blocking = false };
                try { s.IOControl(-1744830452, [0, 0, 0, 0], null); } // Nobody at the other end yet is no error.
                catch (SocketException) { }
                s.Bind(new IPEndPoint(address, 0));
                _sockets.Add((new(address, prefix, ((IPEndPoint)s.LocalEndPoint!).Port), s));
            }
            catch (SocketException) { } // This address is on its way out.
    }

    private static IEnumerable<(IPAddress, int)> Mine()
    {
        NetworkInterface[] all;
        try { all = NetworkInterface.GetAllNetworkInterfaces(); }
        catch (NetworkInformationException) { return []; }
        return [.. all.Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback).SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Where(a => Place.Own(a.Address)).Select(a => (a.Address, a.PrefixLength)).Take(Place.Most)];
    }

    public IReadOnlyList<Place> Places => [.. _sockets.Select(s => s.Place)];
    /// <summary>Another PC could be on the same network.</summary>
    public bool Reaches(IReadOnlyList<Place> others) => _sockets.Any(s => others.Any(s.Place.Near));
    /// <summary>The way there and back, in milliseconds, once it is known.</summary>
    public double Way => _way;
    /// <summary>Pictures that wait to be sent, or to be confirmed.</summary>
    public int Pictures { get { lock (_gate) return _pictures; } }
    public int Slow { get { lock (_gate) return _slow.Count; } }

    /// <summary>Begins to look for the other one at these addresses.</summary>
    /// <param name="key">32 bytes that only the two know.</param>
    /// <param name="first">One of the two is the first, so that both never seal with the same key.</param>
    public void Begin(byte[] key, bool first, IReadOnlyList<Place> others)
    {
        byte[] Of(string way) => HKDF.DeriveKey(HashAlgorithmName.SHA256, key, 32, info: System.Text.Encoding.ASCII.GetBytes("VibeCast " + way));
        lock (_gate)
        {
            if (_end || _seals is not null) return;
            (_seals, _opens) = (new(Of(first ? "one" : "two"), 16), new(Of(first ? "two" : "one"), 16));
            _pairs = [.. _sockets.SelectMany(s => others.Where(s.Place.Near).Select(o => new Pair(s.Socket, new(o.Address, o.Port))))];
            _began = _heard = Environment.TickCount64;
        }
        new Thread(Run) { IsBackground = true, Name = "Direct way", Priority = ThreadPriority.AboveNormal }.Start();
    }

    /// <summary>Found, and tried for long enough to know how fast it is.</summary>
    public bool Good => _good;
    /// <summary>The other one answers here.</summary>
    public bool Found => _pair is not null;
    public bool Ended => _end;

    // ---- Sending ----

    /// <summary>False when the other end can't keep up with the pictures.</summary>
    public bool Send(byte[] m, bool slowly = false)
    {
        lock (_gate)
        {
            // Even when it is over: whoever sends the rest another way hears of that a moment later.
            if (m[0] is Msg.Whole or Msg.Part && ++_pictures > MostPictures) { _pictures--; return false; }
            (slowly ? _slow : _out).Enqueue(m);
            Pump();
            return true;
        }
    }

    /// <summary>What has not arrived for certain, by its number, to be sent another way. Nothing goes out here any more.</summary>
    public List<(uint Number, byte[] Message)> Rest()
    {
        lock (_gate)
        {
            var all = _open.Select(o => (o.Number, o.Message)).ToList();
            foreach (var m in _out.Concat(_slow)) all.Add((_nextMessage++, m));
            _open.Clear();
            _out.Clear();
            _slow.Clear();
            _flying.Clear();
            return all;
        }
    }

    private void Pump()
    {
        while (!_end && _pair is not null && _flying.Count < Window)
        {
            var m = _open.Last?.Value;
            if (m is null || m.At >= m.Message.Length)
            {
                if (!_out.TryDequeue(out var next) && !_slow.TryDequeue(out next)) return;
                m = _open.AddLast(new Whole(_nextMessage++, next)).Value;
            }
            var n = Math.Min(Room, m.Message.Length - m.At);
            var plain = new byte[6 + n];
            plain[0] = Data;
            BinaryPrimitives.WriteUInt32LittleEndian(plain.AsSpan(1), _nextPiece);
            plain[5] = (byte)(m.At + n == m.Message.Length ? 1 : 0);
            m.Message.AsSpan(m.At, n).CopyTo(plain.AsSpan(6));
            m.At += n;
            var piece = _flying.AddLast(new Piece(_nextPiece, plain)).Value;
            m.Last = _nextPiece++;
            Give(piece);
        }
    }

    private void Give(Piece p) { (p.Sent, p.Tries) = (System.Diagnostics.Stopwatch.GetTimestamp(), p.Tries + 1); Seal(_pair!, p.Plain); }

    /// <summary>Its number, then what is sealed, then the seal.</summary>
    private void Seal(Pair to, ReadOnlySpan<byte> plain)
    {
        if (_seals is null || _end || Drops?.Invoke() == true) return;
        BinaryPrimitives.WriteUInt64LittleEndian(_sealed, ++_count);
        _nonce.AsSpan().Clear();
        _sealed.AsSpan(0, 8).CopyTo(_nonce);
        _seals.Encrypt(_nonce, plain, _sealed.AsSpan(8, plain.Length), _sealed.AsSpan(8 + plain.Length, 16));
        try { to.From.SendTo(_sealed.AsSpan(0, 24 + plain.Length), SocketFlags.None, to.To); }
        catch (SocketException) { } // It is sent again, or the way is over soon.
        catch (ObjectDisposedException) { }
    }

    /// <summary>For tests: what is lost on the way.</summary>
    internal static Func<bool>? Drops { get; set; }

    private static double Ms(long since) => System.Diagnostics.Stopwatch.GetElapsedTime(since).TotalMilliseconds;

    // ---- The thread of this way ----

    private void Run()
    {
        var why = "it is closed";
        var from = new EndPoint[1];
        var nonce = new byte[12];
        try
        {
            while (!_end)
            {
                var ready = _sockets.Select(s => s.Socket).ToList();
                if (ready.Count == 0) { why = "there is no network"; break; }
                Socket.Select(ready, null, null, 5000);
                foreach (var s in ready)
                    for (var i = 0; i < 256 && !_end; i++)
                    {
                        from[0] = new IPEndPoint(IPAddress.Any, 0);
                        int n;
                        try { n = s.ReceiveFrom(_in, ref from[0]); }
                        catch (SocketException) { break; } // Nothing more is there.
                        if (n < 25) continue;
                        nonce.AsSpan().Clear();
                        _in.AsSpan(0, 8).CopyTo(nonce);
                        var plain = _clear.AsMemory(0, n - 24);
                        try { _opens!.Decrypt(nonce, _in.AsSpan(8, n - 24), _in.AsSpan(n - 16, 16), plain.Span); }
                        catch (CryptographicException) { continue; } // From somebody else.
                        Hear(s, (IPEndPoint)from[0], plain.Span);
                    }
                if (_end) break;
                lock (_gate)
                {
                    if (_answer) Confirm();
                    Again();
                    Pump();
                }
                var now = Environment.TickCount64;
                if (_pair is null ? now - _began > Patience : now - _heard > Silence) { why = _pair is null ? "the two can't reach each other" : "it went silent"; break; }
                if (now - _beat < Beat) continue;
                _beat = now;
                lock (_gate) foreach (var p in _pair is { } one && _first ? [one] : _pairs) { p.Asked++; Knock(p, Ping, System.Diagnostics.Stopwatch.GetTimestamp()); }
                if (!_first && now - _began > 600) Choose();
            }
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException) { why = e.Message; }
        if (_end) return;
        Dispose();
        _over(this, why);
    }

    /// <summary>The way was picked, and not only the first that was heard of.</summary>
    private volatile bool _first;
    private void Choose()
    {
        lock (_gate)
        {
            if (_pairs.Where(p => p.Answered > 0).MinBy(p => p.Best) is not { } best) return;
            (_pair, _first) = (best, true);
            (best.Asked, best.Answered) = (0, 0);
            _ways.Clear();
        }
    }

    private void Knock(Pair to, byte kind, long stamp)
    {
        Span<byte> m = stackalloc byte[9];
        m[0] = kind;
        BinaryPrimitives.WriteInt64LittleEndian(m[1..], stamp);
        Seal(to, m);
    }

    private void Hear(Socket at, IPEndPoint from, ReadOnlySpan<byte> m)
    {
        _heard = Environment.TickCount64;
        if (m[0] == Ping && m.Length == 9)
        {
            // Where it came from may be another port than the one that was told.
            lock (_gate)
            {
                var p = _pairs.Find(p => p.From == at && p.To.Equals(from));
                if (p is null) { if (_pairs.Count > 64) return; _pairs.Add(p = new(at, from)); }
                Knock(p, Pong, BinaryPrimitives.ReadInt64LittleEndian(m[1..]));
            }
        }
        else if (m[0] == Pong && m.Length == 9)
        {
            var took = Ms(BinaryPrimitives.ReadInt64LittleEndian(m[1..]));
            if (took is < 0 or > 5000) return;
            lock (_gate)
            {
                if (_pairs.Find(p => p.From == at && p.To.Equals(from)) is not { } p) return;
                p.Answered++;
                p.Best = Math.Min(p.Best, took);
                if (p != _pair) return;
                _ways.Add(took);
                if (_ways.Count > 15) _ways.RemoveAt(0);
                _way = _ways.Order().ElementAt(_ways.Count / 2);
                if (!_good && _first && p.Answered >= 8) { if (p.Answered >= p.Asked - 2) _good = true; else (p.Asked, p.Answered) = (0, 0); }
            }
        }
        else if (m[0] == Data && m.Length > 6)
        {
            var number = BinaryPrimitives.ReadUInt32LittleEndian(m[1..]);
            _answer = true;
            if (number < _wants || number > _wants + Ahead) return;
            _early.TryAdd(number, m[5..].ToArray());
            while (_early.Remove(_wants, out var piece))
            {
                _wants++;
                _part.Write(piece, 1, piece.Length - 1);
                if (_part.Length > Largest) throw new SocketException((int)SocketError.MessageSize);
                if (piece[0] == 0) continue;
                var whole = _part.ToArray();
                _part.SetLength(0);
                Arrived++;
                _take(this, whole);
                if (_end) return; // Not confirmed any more, so it comes again another way and is known there.
            }
        }
        else if (m[0] == Got && m.Length == 13) lock (_gate) Confirmed(BinaryPrimitives.ReadUInt32LittleEndian(m[1..]), BinaryPrimitives.ReadUInt64LittleEndian(m[5..]));
    }

    /// <summary>Tells what has arrived: all before a number, and which of the 64 after it.</summary>
    private void Confirm()
    {
        if (_pair is null) return;
        _answer = false;
        Span<byte> m = stackalloc byte[13];
        m[0] = Got;
        BinaryPrimitives.WriteUInt32LittleEndian(m[1..], _wants);
        ulong more = 0;
        if (_early.Count > 0) for (var i = 0; i < 64; i++) if (_early.ContainsKey(_wants + 1 + (uint)i)) more |= 1UL << i;
        BinaryPrimitives.WriteUInt64LittleEndian(m[5..], more);
        Seal(_pair, m);
    }

    private void Confirmed(uint before, ulong more)
    {
        if (before > _nextPiece) return;
        while (_flying.First is { } f && f.Value.Number < before) _flying.RemoveFirst();
        while (_open.First is { } o && o.Value.At >= o.Value.Message.Length && o.Value.Last < before)
        {
            if (o.Value.Message[0] is Msg.Whole or Msg.Part) _pictures--;
            _open.RemoveFirst();
        }
        if (more != 0)
        {
            var newest = before + 1 + (uint)(63 - System.Numerics.BitOperations.LeadingZeroCount(more));
            foreach (var p in _flying)
            {
                if (p.Number > newest) break;
                if (p.Number > before && (more >> (int)(p.Number - before - 1) & 1) != 0) p.Has = true;
                else if (newest - p.Number >= 3 && Ms(p.Sent) > Math.Max(1, _way)) Give(p); // Those after it came, so it is lost.
            }
        }
        Pump();
    }

    /// <summary>Sends once more what should have been confirmed by now.</summary>
    private void Again()
    {
        if (_pair is null) return;
        var late = Math.Max(20, _way * 3);
        var most = 64;
        foreach (var p in _flying)
        {
            if (p.Has || Ms(p.Sent) < late * Math.Min(4, p.Tries)) continue;
            Give(p);
            if (--most == 0) return;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_end) return;
            _end = true;
            foreach (var s in _sockets) s.Socket.Dispose();
            // The thread may be opening one just now, so the keys are left to go by themselves.
        }
    }
}
