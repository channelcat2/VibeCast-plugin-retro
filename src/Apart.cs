using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;

namespace VibeCast.Retro;

/// <summary>
/// An emulator in a program of its own, core/player/player.cpp, which has the same head as here. The later consoles need emulators that write machine
/// code and catch their own faults, which goes badly together with .NET. When one crashes, only the game is gone.
/// </summary>
internal sealed unsafe class Apart : Core
{
    private enum Order { Load = 1, Run, Save, Restore, Reset, Disc, Options, Close, Fetch }
    private const int Players = 5, SoundRoom = 1 << 17, LogRoom = 1 << 14, TextRoom = 1 << 15, KeyRoom = 512, DataAt = 1 << 20;
    private const long Size = 384L << 20; // Only what is used takes memory, but Windows counts all of it at once towards what it has promised to programs.

    [StructLayout(LayoutKind.Sequential)]
    private struct Head
    {
        public int Order, Argument;
        public fixed int Held[Players];
        public fixed float Sticks[Players * 4];
        public fixed float Points[Players * 2];
        public fixed float Triggers[Players * 2];
        public int Fast, Blind, OnCard;
        public fixed int Devices[Players];
        public fixed int Mouse[4];
        public fixed uint Keys[KeyRoom / 32];
        public ulong StateSize;
        public fixed byte Text[TextRoom];
        public int Good, Ended, Pictures, Width, Height, Discs, Disc, Rate;
        public double Fps, Card;
        public float Aspect;
        public fixed float Shakes[Players * 2];
        public int Stays;
        public ulong Place;
        public long Read;
        public int Sounds;
        public fixed short Sound[SoundRoom];
        public int Channels;
        public fixed byte Log[LogRoom];
    }

    private MemoryMappedFile _memory;
    private MemoryMappedViewAccessor _view;
    private EventWaitHandle _go, _done;
    private Head* _head;
    private byte* _data;
    private Process _process;
    private WaitHandle[] _wait;
    /// <summary>What it was started with, to do that again.</summary>
    private readonly string _player, _what;
    private readonly (int One, int Two) _devices;
    private readonly bool _seats; // It is told who has a controller.
    private readonly Dictionary<string, string> _options;
    private short[] _stereo = [];
    private readonly (float, float)[] _shaken = new (float, float)[Players];

    /// <summary>The program that runs them, beside the emulators.</summary>
    private const string Player = "retro_player.exe";
    public static bool Wants(string library) => Path.GetFileName(library) is var name && (Mac.IsCore(name) || name == Myst.Library) || GameSystem.All.Any(s => s.Apart && s.Library == name);

    private Apart(string player, string what, IReadOnlyDictionary<string, string> options, Device one, Device two)
    {
        (_player, _what, _options, _devices) = (player, what, new(options), ((int)one, (int)two));
        _seats = Path.GetFileName(what[..what.IndexOf('\0')]).StartsWith("rpcs3", StringComparison.OrdinalIgnoreCase);
        Open();
    }

    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_memory), nameof(_view), nameof(_go), nameof(_done), nameof(_process), nameof(_wait))]
    private void Open()
    {
        var name = $"VibeCastRetro{Environment.ProcessId}-{Guid.NewGuid():N}";
        _memory = MemoryMappedFile.CreateNew(name, Size);
        _view = _memory.CreateViewAccessor();
        byte* at = null;
        _view.SafeMemoryMappedViewHandle.AcquirePointer(ref at);
        _head = (Head*)at;
        _data = at + DataAt;
        (_go, _done) = (new(false, EventResetMode.AutoReset, name + "go"), new(false, EventResetMode.AutoReset, name + "done"));
        _process = Process.Start(new ProcessStartInfo(_player, $"{name} {Environment.ProcessId}") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(_player) })!;
        _wait = [_done, new Ending(_process)];
        _program = _process.Id;
    }

    private Tick? _tick;
    private WaitHandle[]? _often;
    /// <summary>Far more exact than what Windows does by itself, which can take 15 ms for one.</summary>
    private sealed class Tick : WaitHandle
    {
        public Tick() => SafeWaitHandle = new(Runner.Timer(), true);
        public void Set(double seconds) => Runner.Wake(SafeWaitHandle.DangerousGetHandle(), seconds);
    }

    /// <summary>What everybody holds.</summary>
    private void Tell()
    {
        for (var i = 0; i < Players; i++)
        {
            _head->Held[i] = Held[i];
            if (_seats) _head->Devices[i] = Plugged >> i & 1;
            var s = Sticks[i];
            (_head->Points[i * 2], _head->Points[i * 2 + 1]) = Points[i];
            (_head->Triggers[i * 2], _head->Triggers[i * 2 + 1]) = Triggers[i];
            (_head->Sticks[i * 4], _head->Sticks[i * 4 + 1], _head->Sticks[i * 4 + 2], _head->Sticks[i * 4 + 3]) = (s.X, s.Y, s.OtherX, s.OtherY);
        }
    }

    private sealed class Ending : WaitHandle { public Ending(Process p) => SafeWaitHandle = new(p.Handle, false); }

    /// <summary>Null when the file is not a game that works.</summary>
    public static Core? Start(string library, string rom, string saves, string system, IReadOnlyDictionary<string, string> options, Device one, Device two)
    {
        var a = new Apart(Path.Combine(Path.GetDirectoryName(library)!, Player), string.Join('\0', library, rom, saves, system) + "\0", options, one, two) { _whole = Path.GetFileName(library).StartsWith("dolphin", StringComparison.OrdinalIgnoreCase) };
        if (a.Load()) return a;
        a.Free();
        return null;
    }

    private bool Load()
    {
        // Some games mind controllers that nobody holds.
        var pads = _options.TryGetValue(WiiU.Pads, out var p) ? int.Parse(p) : Players;
        for (var i = 0; i < Players; i++) _head->Devices[i] = _seats ? Plugged >> i & 1 : i == 0 ? _devices.One : _options.GetValueOrDefault(Remote.Count) == "1" ? 0 : i < pads ? _devices.Two : 0;
        Hold();
        Write(_what + Listed(_options));
        return Do(Order.Load, Math.Max(60, Patience) * 1000);
    }

    private static string Listed(IReadOnlyDictionary<string, string> options) => string.Concat(options.Select(o => $"{o.Key}\0{o.Value}\0")) + "\0";

    private void Write(string text)
    {
        var all = Encoding.UTF8.GetBytes(text);
        if (all.Length > TextRoom) throw new ArgumentException("Too much text for the emulator.");
        all.CopyTo(new Span<byte>(_head->Text, TextRoom));
    }

    /// <summary>Has it done and waits. False when that didn't work, or when the program is gone.</summary>
    private bool Do(Order order, int patience = 20_000)
    {
        if (Ended) return false;
        (_head->Order, _head->Sounds, _head->Fast, _head->Blind) = ((int)order, 0, FastForward ? 1 : 0, OnPicture is null ? 1 : 0);
        _head->OnCard = OnCard is null ? 0 : 1;
        Tell();
        if (order == Order.Run)
        {
            (_head->Mouse[0], _head->Mouse[1], _head->Mouse[2], _head->Mouse[3]) = (MouseMove.X, MouseMove.Y, MouseMove.Left ? 1 : 0, MouseMove.Right ? 1 : 0);
            (MouseMove.X, MouseMove.Y) = (0, 0);
            // Before the first touch as well, or it would be taken for a remote that always points.
            if (_options.ContainsKey(WiiU.Pads) && Finger is null) Finger = (0.5f, 0.5f, false);
            if (Finger is { } f) (_head->Mouse[0], _head->Mouse[1], _head->Mouse[2], _head->Mouse[3]) = ((int)(f.X * 65534) - 32767, (int)(f.Y * 65534) - 32767, f.Down ? 1 : 0, 2); // 2: a touch screen, see player.cpp.
        }
        var pictures = _head->Pictures;
        _go.Set();
        var which = WaitHandle.WaitTimeout;
        if (order == Order.Run && Live is { } live)
        {
            _tick ??= new();
            _often ??= [.. _wait, _tick];
            for (var since = Environment.TickCount64; Environment.TickCount64 - since < patience;)
            {
                _tick.Set(0.001);
                if ((which = WaitHandle.WaitAny(_often, patience)) != 2) break;
                which = WaitHandle.WaitTimeout;
                live();
                Tell();
            }
        }
        // A long start can be given up at any moment.
        for (var since = Environment.TickCount64; which == WaitHandle.WaitTimeout && Environment.TickCount64 - since < patience && !(order == Order.Load && Unwanted?.Invoke() == true);)
            which = WaitHandle.WaitAny(_wait, order == Order.Load ? 200 : patience);
        if (_head->Log[0] != 0)
        {
            foreach (var line in Marshal.PtrToStringUTF8((nint)_head->Log)!.Split('\n', StringSplitOptions.RemoveEmptyEntries)) OnTrouble?.Invoke(line);
            _head->Log[0] = 0;
        }
        if (which != 0)
        {
            if (order != Order.Close && !(order == Order.Load && Unwanted?.Invoke() == true)) OnTrouble?.Invoke(which == 1 ? $"The emulator's program ended ({_process.ExitCode:X8})." : $"The emulator isn't responding ({order}).");
            Ended = true;
            return false;
        }
        (Fps, SampleRate, Aspect) = (_head->Fps, _head->Rate, _head->Aspect);
        CardTime = _head->Card;
        Read = Live is null ? 0 : _head->Read;
        if (_head->Pictures != pictures)
        {
            if (_head->Stays != 0) OnCard?.Invoke((nint)_head->Place, _head->Width, _head->Height);
            else OnPicture?.Invoke((nint)_data, _head->Width, _head->Height, _head->Width * 4);
        }
        if (_head->Sounds > 0 && OnSound is { } heard)
        {
            if (_head->Channels != 6) heard(_head->Sound, _head->Sounds);
            else
            {
                OnWide?.Invoke(_head->Sound, _head->Sounds);
                if (_stereo.Length < _head->Sounds * 2) _stereo = new short[_head->Sounds * 2];
                Spread.Down(new(_head->Sound, _head->Sounds * 6), _stereo);
                fixed (short* s = _stereo) heard(s, _head->Sounds);
            }
        }
        for (var i = 0; i < Players; i++)
            if ((_head->Shakes[i * 2], _head->Shakes[i * 2 + 1]) is var now && now != _shaken[i]) { _shaken[i] = now; OnShake?.Invoke(i, now.Item1, now.Item2); }
        if (_head->Ended != 0) Ended = true;
        return _head->Good != 0;
    }

    public override void Plug(int port, Device device) { }
    public override void Run() => Do(Order.Run);
    public override void Fetch() => Do(Order.Fetch);
    public override int Lines => 0;
    private int _program;
    public override int Program => _program;
    public override void Type(uint key, bool down)
    {
        if (key >= KeyRoom || !(down ? _down.Add(key) : _down.Remove(key))) return;
        if (down) _head->Keys[key / 32] |= 1u << (int)(key % 32); else _head->Keys[key / 32] &= ~(1u << (int)(key % 32));
    }
    /// <summary>Dolphin goes on after its reset, but what is saved from then on comes back with a purple picture. So its console is turned off and on instead.</summary>
    private bool _whole;
    public override void Reset()
    {
        if (!_whole) { Do(Order.Reset); return; }
        if (Ended) return;
        Do(Order.Close, 10_000); // The memory cards are written down.
        Free();
        Open();
        Ended = false;
        if (!Load()) Ended = true;
    }
    public override void Options(IReadOnlyDictionary<string, string> options)
    {
        var before = (_options.GetValueOrDefault(Remote.Kind), _options.GetValueOrDefault(Remote.Stick));
        foreach (var (k, v) in options) _options[k] = v;
        if (before != (_options.GetValueOrDefault(Remote.Kind), _options.GetValueOrDefault(Remote.Stick))) { _other = !_other; Hold(); }
        Remote.Turn(_options, _other);
        Write(Listed(_options));
        Do(Order.Options);
    }

    /// <summary>What the remote of a Wii is, which its emulator reads from a file beside what the game saves. It only looks there again when the setting for it is another one.</summary>
    private bool _other;
    private void Hold()
    {
        if (_options.ContainsKey(Remote.Kind)) Remote.Place(_what.Split('\0')[2], _options);
        Remote.Turn(_options, _other);
    }

    public override int Disc { get => _head->Disc; set { if (value != Disc && value >= 0 && value < Discs) { _head->Argument = value; Do(Order.Disc); } } }
    public override int Discs => _head->Discs;

    public override int StateSize => (int)_head->StateSize;
    /// <summary>How large it was, and then all of it without the empty rest: they ask for much more than they use.</summary>
    public override byte[] Save()
    {
        if (!Do(Order.Save)) return [];
        var all = new Span<byte>(_data, (int)_head->StateSize);
        var used = all[..(all.LastIndexOfAnyExcept((byte)0) + 1)];
        var kept = new byte[8 + used.Length];
        BitConverter.TryWriteBytes(kept, (long)all.Length);
        used.CopyTo(kept.AsSpan(8));
        return kept;
    }

    public override bool Restore(byte[] data)
    {
        if (data.Length <= 8 || BitConverter.ToInt64(data) is var size && (size < data.Length - 8 || size > Size - DataAt)) return false;
        // It is written over what the last one left, so the rest has to be emptied again.
        var all = new Span<byte>(_data, (int)size);
        data.AsSpan(8).CopyTo(all);
        all[(data.Length - 8)..].Clear();
        _head->StateSize = (ulong)size;
        return Do(Order.Restore);
    }

    public override int Save(ref byte[] into) { into = Save(); return into.Length; }
    public override void Restore(byte[] data, int size) => Restore(data.AsSpan(0, size).ToArray());
    /// <summary>These emulators write down by themselves what the memory cards have.</summary>
    public override Span<byte> Memory(uint which) => default;

    public override void Close()
    {
        Do(Order.Close, 10_000);
        Ended = true;
        Free();
    }

    private void Free()
    {
        _tick?.Dispose();
        (_tick, _often) = (null, null);
        try { if (!_process.WaitForExit(2000)) _process.Kill(); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        _view.SafeMemoryMappedViewHandle.ReleasePointer();
        foreach (var d in new IDisposable[] { _view, _memory, _go, _done, _process }) d.Dispose();
    }
}
