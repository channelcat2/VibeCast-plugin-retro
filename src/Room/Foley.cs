using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.InteropServices;
using SDL;
using static SDL.SDL3;

namespace VibeCast.Retro.Room;

/// <summary>
/// Plays the sounds of the room. They are made on a thread of their own that gives way to everything else, those of the console in focus first,
/// and each comes from where the thing is that makes it, with a little echo of the room. On headphones, <see cref="Room.Phones"/> places them.
/// </summary>
internal sealed unsafe class Foley : IDisposable
{
    /// <summary>What may be heard: everything, only what things do, or nothing.</summary>
    public const string All = "all", Things = "things", None = "off";
    public static readonly (string Id, string Name)[] Ways = [(All, "On"), (Things, "Sound effects only"), (None, "Off")];

    /// <summary>Nothing reaches the loudspeakers, and the log says what was played.</summary>
    public static readonly bool Check = Environment.GetEnvironmentVariable("VIBECAST_RETRO_QUIET") == "1";

    private readonly Action<string> _log;
    private readonly Func<string> _how;
    private readonly Func<string, string?> _choice;
    private readonly SDL_AudioDeviceID _device;
    private readonly SDL_AudioStream*[] _streams = new SDL_AudioStream*[10];
    private readonly SDL_AudioStream* _quiet, _turns, _around;
    private readonly bool _there;
    private readonly Random _chance = new();
    private int _next;

    /// <param name="how">What was chosen in the settings, asked each time.</param>
    /// <param name="choice">What was chosen for an output, by its id: one of <see cref="Output.Ways"/>, or null.</param>
    public Foley(Action<string> log, Func<string> how, Func<string, string?>? choice = null)
    {
        (_log, _how, _choice) = (log, how, choice ?? (_ => null));
        if (Check) SDL_SetHint(SDL_HINT_AUDIO_DRIVER, "dummy");
        SDL_SetHint(SDL_HINT_AUDIO_DEVICE_STREAM_NAME, "VibeCast");
        _there = SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO);
        if (!_there) { log($"no sound in the room: {SDL_GetError()}"); return; }
        new Thread(Ask) { IsBackground = true, Name = "Room output" }.Start();
        _asked.WaitOne(1000);
        Decide();
        if (_wants) { _placer = new(); Decide(); }
        // When Windows places sounds around the head too, it would be done twice. This one goes past that.
        var past = _wears && Output.Last is { Placed: true };
        if (past) SDL_SetHint(SDL_HINT_AUDIO_DEVICE_RAW_STREAM, "1");
        _device = SDL_OpenAudioDevice(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, null);
        if (past)
        {
            SDL_SetHint(SDL_HINT_AUDIO_DEVICE_RAW_STREAM, "0");
            if (_device == 0) _device = SDL_OpenAudioDevice(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, null);
        }
        if (_device == 0) { log($"no sound in the room: {SDL_GetError()}"); return; }
        SDL_AudioStream* Open(SDL_AudioFormat format, int rate)
        {
            var spec = new SDL_AudioSpec { format = format, channels = 2, freq = rate };
            var s = SDL_CreateAudioStream(&spec, null);
            if (s is not null) SDL_BindAudioStream(_device, s);
            return s;
        }
        for (var i = 0; i < _streams.Length; i++) _streams[i] = Open(SDL_AudioFormat.SDL_AUDIO_F32LE, Making.Rate);
        _quiet = Open(SDL_AudioFormat.SDL_AUDIO_S16LE, Quiet.Rate);
        if (_quiet is not null) SDL_SetAudioStreamGain(_quiet, 0);
        _turns = Open(SDL_AudioFormat.SDL_AUDIO_F32LE, Making.Rate);
        if (_turns is not null) SDL_SetAudioStreamGain(_turns, 0);
        _around = Open(SDL_AudioFormat.SDL_AUDIO_F32LE, Making.Rate);
        if (_around is not null)
        {
            // The thread of the sound output only knocks, with a function of Windows that takes what knocks as its first argument. It never waits for the garbage collector.
            SDL_SetAudioStreamGetCallback(_around, (delegate* unmanaged[Cdecl]<nint, SDL_AudioStream*, int, int, void>)NativeLibrary.GetExport(NativeLibrary.Load("kernel32.dll"), "SetEvent"), _knock.SafeWaitHandle.DangerousGetHandle());
            _giver = new Thread(Give) { IsBackground = true, Name = "Room sound", Priority = ThreadPriority.Highest };
            _giver.Start();
        }
        SDL_ResumeAudioDevice(_device);
        _maker = new Thread(Work) { IsBackground = true, Name = "Room sounds", Priority = ThreadPriority.BelowNormal };
        _maker.Start();
    }

    // ---- Making them ----

    /// <summary>A sound, and what comes back from the walls, for both sides.</summary>
    internal sealed record Take(float[] Dry, float[] Echo)
    {
        /// <summary>What a wall gives back of it, for headphones.</summary>
        public float[] Dull => field ??= Room.Phones.Dulled(Dry);
    }
    public static Take Finished(string name, int take) { var dry = Noises.Make(name, take); return new(dry, Echo.Of(dry)); }

    private readonly ConcurrentDictionary<(string Name, int Take), Take> _made = [];
    private readonly ConcurrentDictionary<string, (short[] Both, float[] Left, float[] Right)> _rooms = [];
    private readonly Dictionary<string, int> _last = [];
    private readonly Thread? _maker;
    private readonly object _work = new();
    private string[] _wanted = [];
    private string? _room, _drive;
    private readonly ConcurrentDictionary<string, (float[] Both, Take Bare)> _drives = [];
    private volatile bool _end;

    /// <summary>These are needed soon, the first ones first. What was made for other consoles goes when there is too much of it.</summary>
    /// <param name="drive">What turns in the console, see <see cref="Drive"/>. Null for nothing.</param>
    public void Ready(IEnumerable<string> names, string room, string? drive = null)
    {
        var all = names.ToArray();
        lock (_work) { (_wanted, _room, _drive) = (all, room, drive); Monitor.PulseAll(_work); }
    }

    /// <summary>All takes of a note are alike, and it is always in tune.</summary>
    private static bool Note(string name) => name.StartsWith("note:");

    private void Work()
    {
        try
        {
            while (true)
            {
                if (_wants && _placer is null) _placer = new();
                (string Name, int Take)? job = null;
                string? room = null, drive = null;
                lock (_work)
                {
                    if (_end) return;
                    if (_wants && _placer is null) continue;
                    if (_how() != None)
                    {
                        // One of each, and then the others.
                        for (var k = 0; k < Noises.Takes && job is null; k++) foreach (var n in _wanted) if ((k == 0 || !Note(n)) && !_made.ContainsKey((n, k))) { job = (n, k); break; }
                        if (job is null && _drive is { } d && !_drives.ContainsKey(d)) drive = d;
                        else if (job is null && _room is { } r && _how() == All && !_rooms.ContainsKey(r)) room = r;
                    }
                    if (job is null && room is null && drive is null) { Monitor.Wait(_work, 2000); continue; }
                    if (_made.Count > 260) foreach (var old in _made.Keys) if (!_wanted.Contains(old.Name)) _made.TryRemove(old, out _);
                }
                if (job is { } j) _made[j] = Finished(j.Name, j.Take);
                else if (drive is not null) { _drives.Clear(); _drives[drive] = (Going(drive), new(Bare(drive), [])); }
                else { _rooms.Clear(); _rooms[room!] = Apart(Quiet.Of(room!)); }
            }
        }
        catch (Exception e) { _log($"the sounds of the room can't be made: {e}"); }
    }

    /// <summary>What goes on for as long as a console is on, for both ears and with what the room answers. Its end fits its beginning.</summary>
    internal static float[] Going(string drive)
    {
        var one = Bare(drive);
        // The second time around, the room still answers to the first.
        var echo = Echo.Of([.. one, .. one]);
        var to = new float[one.Length * 2];
        for (var i = 0; i < to.Length; i++) to[i] = (one[i / 2] + 0.42f * echo[to.Length + i]) * Master;
        return to;
    }

    /// <summary>The same without the room.</summary>
    internal static float[] Bare(string drive)
    {
        var colon = drive.IndexOf(':');
        return Drive.All[drive[..colon]].On(drive, int.Parse(drive[(colon + 1)..]) / 100f);
    }
    /// <summary>A background, and each of its two sides.</summary>
    internal static (short[], float[], float[]) Apart(short[] s)
    {
        var (l, r) = (new float[s.Length / 2], new float[s.Length / 2]);
        for (var i = 0; i < l.Length; i++) (l[i], r[i]) = (s[i * 2] / 32768f, s[i * 2 + 1] / 32768f);
        return (s, l, r);
    }

    // ---- On headphones ----

    private volatile bool _wears;
    private volatile bool _wants;
    private readonly ManualResetEvent _asked = new(false), _leaves = new(false);
    private readonly AutoResetEvent _knock = new(false);
    private readonly Thread? _giver;
    private volatile Placer? _placer;
    /// <summary>How often a piece came too late.</summary>
    private int _late;

    /// <summary>
    /// Whether somebody has headphones on, by what was chosen and what Windows said last. They may put them on at any time.
    /// What was chosen counts at once, also when Windows takes long to answer.
    /// </summary>
    private void Decide()
    {
        var wants = Check && Environment.GetEnvironmentVariable("VIBECAST_RETRO_PHONES") is { Length: > 0 } said ? said == "1" : Output.Last is { } o && o.For(_choice(o.Id));
        // It takes a moment to make, and nobody waits here.
        if (wants && _placer is null) { if (!_wants) { _wants = true; lock (_work) Monitor.PulseAll(_work); } return; }
        if (wants == _wears) return;
        _wears = wants;
        _log(wants ? "the sounds of the room are placed for headphones" : "the sounds of the room are for loudspeakers");
    }

    /// <summary>Asks Windows again and again, on a thread of its own: an answer may take long, and then nothing else should wait for it.</summary>
    private void Ask()
    {
        do { Output.Ask(); _asked.Set(); } while (!_leaves.WaitOne(1500));
    }

    /// <summary>Works out what is heard on headphones, a little ahead: one piece is played while there is still another one.</summary>
    private void Give()
    {
        var (piece, turn, target, given) = (new float[Room.Phones.Block * 2], 0, 0, false);
        while (true)
        {
            _knock.WaitOne();
            if (_end) return;
            if (_placer is not { } p) continue;
            if (turn++ % 200 == 0)
            {
                SDL_AudioSpec spec;
                var samples = 0;
                if (!SDL_GetAudioDeviceFormat(_device, &spec, &samples) || spec.freq <= 0) (samples, spec.freq) = (480, Making.Rate);
                target = 2 * Math.Clamp(samples * Making.Rate / spec.freq, 240, 2048) * 8;
            }
            var waits = SDL_GetAudioStreamQueued(_around);
            if (given && waits == 0) _late++;
            for (given = false; waits < target && p.Room.Waiting; waits += piece.Length * 4)
            {
                p.Room.Next(piece);
                fixed (float* f = piece) SDL_PutAudioStreamData(_around, (nint)f, piece.Length * 4);
            }
            given = p.Room.Waiting;
        }
    }

    /// <summary>Whoever looks is there now, and so are the things that are still heard. For each picture.</summary>
    public void Follow(double seconds, World w, string room)
    {
        if (!_there || _device == 0) return;
        Decide();
        if (_wears && _placer is { } p) p.Follow((float)seconds, w, room);
    }

    // ---- Playing them ----

    /// <summary>How much louder everything is than it was made.</summary>
    public const float Master = 0.6f;

    /// <summary>One sound for both loudspeakers, as it is heard in the room.</summary>
    public static float[] Mix(Take t, Heard h)
    {
        var wait = (int)(h.Wait * Making.Rate) * 2;
        var to = new float[wait + Math.Max(t.Echo.Length, t.Dry.Length * 2)];
        // As loud in the middle as at a side.
        var turn = (h.Side + 1) * MathF.PI / 4;
        var (l, r) = (MathF.Cos(turn) * 1.4142f * h.Loud * h.Near * Master, MathF.Sin(turn) * 1.4142f * h.Loud * h.Near * Master);
        // The room answers as loudly to what is far as to what is near, and from all sides.
        var back = 0.42f * h.Loud * Master;
        for (var i = 0; i < t.Dry.Length; i++) { to[wait + i * 2] = t.Dry[i] * l; to[wait + i * 2 + 1] = t.Dry[i] * r; }
        for (var i = 0; i < t.Echo.Length; i++) to[wait + i] += t.Echo[i] * back;
        return to;
    }

    public void Play(Heard h)
    {
        if (!_there || _device == 0 || _how() == None) return;
        // Never the same take twice in a row.
        var from = _last.TryGetValue(h.Name, out var was) ? was + 1 + _chance.Next(Noises.Takes - 1) : _chance.Next(Noises.Takes);
        Take? take = null;
        for (var k = 0; k < Noises.Takes && take is null; k++) if (_made.TryGetValue((h.Name, (from + k) % Noises.Takes), out take)) _last[h.Name] = (from + k) % Noises.Takes;
        if (take is null) { _log($"the sound {h.Name} was not ready"); return; }
        var pace = h.Name is "blow" or "tube" || Note(h.Name) || h.Name.StartsWith("pc") ? 1 : 0.975f + 0.05f * (float)_chance.NextDouble();
        if (Check) _log($"heard {h.Name}, loud {h.Loud:0.0}, side {h.Side:0.00}, near {h.Near:0.00}{(_wears ? ", placed" : "")}");
        if (_wears && _placer is { } placer)
        {
            placer.Play(take, h, pace);
            _knock.Set();
            Wake();
            return;
        }
        // One that is silent, or else the oldest.
        SDL_AudioStream* s = null;
        for (var i = 0; i < _streams.Length && s is null; i++) if (_streams[(_next + i) % _streams.Length] is var free && free is not null && SDL_GetAudioStreamQueued(free) == 0) { s = free; _next += i + 1; }
        if (s is null) { s = _streams[_next++ % _streams.Length]; if (s is null) return; SDL_ClearAudioStream(s); }
        SDL_SetAudioStreamFrequencyRatio(s, pace);
        var a = Mix(take, h);
        fixed (float* p = a) SDL_PutAudioStreamData(s, (nint)p, a.Length * 4);
        SDL_FlushAudioStream(s);
        Wake();
    }

    /// <summary>What plays, and how many bytes still wait to be heard: for checks.</summary>
    public string State
    {
        get
        {
            SDL_AudioSpec spec;
            int samples;
            var known = SDL_GetAudioDeviceFormat(_device, &spec, &samples);
            var (waits, on) = (0, 0);
            foreach (var s in _streams) if (s is not null) { waits += SDL_GetAudioStreamQueued(s); if (SDL_GetAudioStreamDevice(s) != 0) on++; }
            return $"{SDL_GetCurrentAudioDriver()}, output {(uint)_device}{(known ? $", {spec.channels} speakers at {spec.freq} Hz, {samples} at a time" : ", unknown")}, {(SDL_AudioDevicePaused(_device) ? "rests" : "runs")}, {waits} bytes wait, {on} of {_streams.Length} connected";
        }
    }

    private string? _on;
    private float _loud;
    /// <summary>What turns in the console is heard this much, from 0 to 1. It never begins or ends at once.</summary>
    public void Runs(double seconds, string? drive, float loud)
    {
        if (!_there || _device == 0 || _turns is null) return;
        if (_how() == None || drive is null) loud = 0;
        if (_on != drive) { loud = 0; if (_loud <= 0) { _on = drive; SDL_ClearAudioStream(_turns); } }
        var before = _loud;
        _loud += Math.Clamp(loud - _loud, -(float)seconds / 0.45f, (float)seconds / 1.4f);
        var placed = _wears ? _placer : null;
        if (placed is not null || _loud != before || _loud > 0) SDL_SetAudioStreamGain(_turns, placed is null ? _loud * _loud : 0);
        _placer?.Runs(placed is not null && _loud > 0 && _on is { } on && _drives.TryGetValue(on, out var bare) ? bare.Bare : null, _loud * _loud);
        if (Check && before <= 0 != _loud <= 0) _log(_loud > 0 ? $"heard {_on} turning" : $"{_on} is still");
        if (_loud <= 0) return;
        Wake();
        if (placed is null && _drives.GetValueOrDefault(_on!).Both is { } sound && SDL_GetAudioStreamQueued(_turns) < Making.Rate * 8 * 3) fixed (float* p = sound) SDL_PutAudioStreamData(_turns, (nint)p, sound.Length * 4);
    }

    private bool _rests;
    private float _air;
    private string? _in;
    private double _busy;

    private void Wake() { _busy = 0; if (_rests) { _rests = false; SDL_ResumeAudioDevice(_device); } }

    /// <summary>The background of the room comes and goes softly. When nobody is there and nothing is heard, the sound output is let go, so that the computer may sleep.</summary>
    /// <param name="air">How much of the background there should be, from 0 to 1.</param>
    public void Tend(double seconds, float air, string room)
    {
        if (!_there || _device == 0) return;
        if (_how() != All) air = 0;
        // Into another room: the one goes before the other comes.
        if (_in != room) { air = 0; if (_air <= 0 && _rooms.ContainsKey(room)) { _in = room; if (_quiet is not null) SDL_ClearAudioStream(_quiet); } }
        var before = _air;
        _air += Math.Clamp(air - _air, -(float)seconds / 0.5f, (float)seconds / 1.8f);
        if (_quiet is not null)
        {
            var placed = _wears ? _placer : null;
            if (placed is not null || _air != before || _air > 0) SDL_SetAudioStreamGain(_quiet, placed is null ? _air * _air : 0);
            _placer?.Outside(placed is not null && _air > 0 && _in is { } here && _rooms.TryGetValue(here, out var both) ? both : null, _air * _air);
            if (_air > 0) Wake();
            // Once more, a good while before it ends.
            if (placed is null && _air > 0 && _in is { } now && _rooms.TryGetValue(now, out var sound) && SDL_GetAudioStreamQueued(_quiet) < Quiet.Rate * 4 * 6) fixed (short* p = sound.Both) SDL_PutAudioStreamData(_quiet, (nint)p, sound.Both.Length * 2);
        }
        _busy += seconds;
        if (!_rests && _busy > 5) { _rests = true; SDL_PauseAudioDevice(_device); }
    }

    public void Dispose()
    {
        lock (_work) { _end = true; Monitor.PulseAll(_work); }
        _maker?.Join(3000);
        _leaves.Set();
        _knock.Set();
        _giver?.Join(3000);
        if (_late > 0) _log($"the sound of the room came too late {_late} times");
        if (!_there) return;
        foreach (var s in _streams) if (s is not null) SDL_DestroyAudioStream(s);
        if (_quiet is not null) SDL_DestroyAudioStream(_quiet);
        if (_turns is not null) SDL_DestroyAudioStream(_turns);
        if (_around is not null) SDL_DestroyAudioStream(_around);
        if (_device != 0) SDL_CloseAudioDevice(_device);
        SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO);
    }
}
