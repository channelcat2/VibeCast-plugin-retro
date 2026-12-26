using System.Collections.Concurrent;
using System.IO;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VibeCast.Retro.Room;

/// <summary>
/// The covers and the spines of the boxes: scans of the real ones where somebody made them, else the cover alone and a spine that is painted. They are painted on threads of their own, the nearest first. Every box around has its cover, in a small
/// form for the graphics card, and the few that are nearest have it as it is. The thread that draws only takes what is ready, a little with each picture, so that it never waits.
/// </summary>
internal sealed class Pictures : ICovers, IDisposable
{
    private const int Version = 4;
    /// <summary>Covers around the one in focus that are kept ready, large and small.</summary>
    private const int Near = 12;
    /// <summary>So many boxes around it have their pictures on the graphics card.</summary>
    public int Reach = Renderer.FrontSlots - 90;
    private const int Labels = Renderer.LabelSlots * 4 / 7, Spines = Renderer.SpineSlots - 60;
    private enum What { Front, Cover, Spine, Label }

    private sealed class Entry
    {
        /// <summary>The place of each kind on the graphics card, and how far it has come in.</summary>
        public readonly int[] Slot = [-1, -1, -1, -1];
        public readonly float[] In = new float[4];
        /// <summary>The place of the label before this one, while this one comes in.</summary>
        public int Was = -1;
        public long Used;
        public Vector3 Colour;
    }
    /// <param name="Over">The box has a picture already, and this is a better one of the same.</param>
    private sealed record Ready(string Key, What What, byte[][]? Sizes, Vector3 Colour, bool Over = false);
    private sealed record Task_(string Key, What What, Game? Game, Kit Kit, string Name);

    private readonly string _folder;
    private readonly Func<Game, Task<BitmapSource?>> _load;
    private readonly Func<Game, Task<BitmapSource?>> _scan;
    private readonly Func<Game, BoxSide, Task<BitmapSource?>>? _side;
    private readonly Func<bool> _wait;
    private readonly Action<string> _log;
    private readonly Dictionary<string, Entry> _entries = [];
    /// <summary>What is painted and not on the graphics card yet. The fronts on the shelf do not wait behind the rest: without them a box is bare.</summary>
    private readonly ConcurrentQueue<Ready> _ready = new(), _fronts = new();
    private bool Taken => _ready.IsEmpty && _fronts.IsEmpty;
    private readonly object _lock = new();
    private List<Task_> _wanted = [];
    /// <summary>What was painted, what is being painted, and what has only words so far because its cover is not here yet.</summary>
    private readonly HashSet<(string, What)> _done = [], _doing = [], _plain = [];
    /// <summary>What could not be painted: how often, and when it is tried again.</summary>
    private readonly Dictionary<(string, What), (int Times, long Next)> _failed = [];
    private const int Tries = 5;
    /// <summary>Scans that did not come and are asked for again, and what has something else in place of its scan: a cover, or a painted spine.</summary>
    private readonly HashSet<(string, What)> _late = [], _stood = [];
    /// <summary>How long until then, in milliseconds.</summary>
    public int Pause = 20000;
    private readonly HashSet<(string, What)> _lost = [];
    /// <summary>Goes up when the graphics card has nothing any more. What was begun before that is not for the new one.</summary>
    private int _round;
    private readonly bool _one;
    private readonly Queue<int>[] _free;
    private Queue<int>[] Empty() => Renderer.Places(_one) is var (fronts, covers, spines, labels) ? [new(Enumerable.Range(0, fronts)), new(Enumerable.Range(0, covers)), new(Enumerable.Range(0, spines)), new(Enumerable.Range(fronts, labels))] : [];
    private volatile bool _end;
    private long _clock;
    private Place? _around;
    private long _moved;

    /// <param name="load">The box of a game, or null when it has none.</param>
    /// <param name="wait">Something runs that must not be disturbed.</param>
    /// <param name="scan">The label of its cartridge or the print of its disc.</param>
    /// <param name="side">The scan of a side of its box.</param>
    /// <param name="one">Only one game is there, see <see cref="Renderer.Places"/>.</param>
    public Pictures(string data, Func<Game, Task<BitmapSource?>> load, Func<bool> wait, Action<string> log, Func<Game, Task<BitmapSource?>>? scan = null, Func<Game, BoxSide, Task<BitmapSource?>>? side = null, bool one = false)
    {
        _one = one;
        _free = Empty();
        _side = side;
        _scan = scan ?? (_ => Task.FromResult<BitmapSource?>(null));
        (_folder, _load, _wait, _log) = (Directory.CreateDirectory(Path.Combine(data, "room")).FullName, load, wait, log);
        // The first ones never wait for the internet. The others mostly do nothing else.
        var painters = one ? 2 : Math.Clamp(Environment.ProcessorCount / 4, 2, 4);
        for (var i = 0; i < painters + (one ? 2 : 4); i++)
        {
            var fetches = i >= painters;
            var t = new Thread(() => Work(fetches)) { IsBackground = true, Name = "Room pictures", Priority = ThreadPriority.BelowNormal };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }
        if (one) return;
        var ahead = new Thread(Ahead) { IsBackground = true, Name = "Room labels ahead", Priority = ThreadPriority.Lowest };
        ahead.SetApartmentState(ApartmentState.STA);
        ahead.Start();
    }

    // ---- For the thread that draws ----

    private Entry Of(string key, uint crc)
    {
        if (_entries.TryGetValue(key, out var e)) return e;
        return _entries[key] = new() { Colour = Plain(crc) };
    }

    public void Dress(ref Thing thing, Place place, bool near)
    {
        var e = Of(place.Game.Id, place.Game.Crc);
        e.Used = _clock;
        thing.Tint = Bare(e.Colour, near ? Math.Max(e.In[(int)What.Front], e.In[(int)What.Cover]) : e.In[(int)What.Front]);
        (thing.Spine, thing.SpineIn) = (e.Slot[(int)What.Spine], e.In[(int)What.Spine]);
        (thing.Front, thing.FrontIn) = (e.Slot[(int)What.Front], e.In[(int)What.Front]);
        (thing.Cover, thing.CoverIn) = near ? (e.Slot[(int)What.Cover], e.In[(int)What.Cover]) : (-1, 0);
    }

    /// <summary>The colour of a box while its picture is not all there. A dark one would look like a hole in a dim shelf, so it is lighter until then.</summary>
    internal static Vector3 Bare(Vector3 colour, float there)
    {
        var light = Vector3.Dot(colour, new(0.2126f, 0.7152f, 0.0722f));
        const float least = 0.16f;
        if (there >= 1 || light >= least) return colour;
        // Very dark ones have hardly a colour of their own, and would become garish.
        var lighter = light < 0.02f ? colour + new Vector3(least - light) : colour * (least / light);
        return Vector3.Lerp(Vector3.Min(lighter, new(0.6f)), colour, there);
    }

    public void Label(ref Thing thing, Place place)
    {
        var e = Of(place.Game.Id, place.Game.Crc);
        (thing.Front, thing.FrontIn, thing.Was) = (e.Slot[(int)What.Label], e.In[(int)What.Label], e.Was);
        (thing.Cover, thing.CoverIn) = (-1, 0);
    }

    public void Dress(ref Thing thing, Bay sign)
    {
        var e = Of("sign " + sign.Name, 0);
        e.Used = _clock;
        (thing.Spine, thing.SpineIn) = (e.Slot[(int)What.Spine], e.In[(int)What.Spine]);
    }

    /// <summary>What is near comes first. Asked again only when the focus is somewhere else.</summary>
    public void Around(Shelf shelf, Place? focus)
    {
        if (focus is null || focus == _around) return;
        // Whoever leaps there sees the boxes first.
        var far = _around is { } was && Math.Abs(was.At.X - focus.At.X) > 1.5f;
        // While somebody runs along the shelf, only the fronts are made. What is seen of a box from near by waits until the end, for on the way it would be made for nothing.
        var runs = !far && Environment.TickCount64 - _moved < Run;
        _moved = Environment.TickCount64;
        _around = focus;
        var tasks = new List<Task_>();
        var p = shelf.Places;
        // Those next to it, and where the next step may lead. More of the wall is seen in width than in height.
        var near = p.OrderBy(q => Vector2.DistanceSquared(new(q.At.X * 0.7f, q.At.Y), new(focus.At.X * 0.7f, focus.At.Y))).DistinctBy(q => q.Game.Id).Take(Reach).ToList();
        var leaps = new[] { shelf.Next(focus, Nav.PageDown), shelf.Next(focus, Nav.PageUp), shelf.Next(focus, Nav.Left), shelf.Next(focus, Nav.Right), shelf.Next(focus, Nav.Up), shelf.Next(focus, Nav.Down) }.DistinctBy(q => q.Game.Id).ToList();
        Task_ Of(Place q, What what) => new(q.Game.Id, what, q.Game, q.Kit, q.Game.Title);
        tasks.Add(Of(focus, What.Cover));
        tasks.AddRange(leaps.Prepend(focus).Select(q => Of(q, What.Label)));
        tasks.AddRange(near.Take(70).Select(q => Of(q, What.Front)));
        tasks.AddRange(shelf.Bays.OrderBy(b => Math.Abs(b.X - focus.At.X)).DistinctBy(b => b.Name).Take(24).Select(b => new Task_("sign " + b.Name, What.Spine, null, focus.Kit, b.Name)));
        tasks.Add(Of(focus, What.Spine));
        var large = leaps.Concat(near).DistinctBy(q => q.Game.Id).Take(Near).ToList();
        tasks.AddRange(large.Where(q => q.Game.Id != focus.Game.Id).Select(q => Of(q, What.Cover)));
        tasks.AddRange(large.Where(q => q.Game.Id != focus.Game.Id).Select(q => Of(q, What.Spine)));
        // The cartridges of the next steps, and those that peek out from behind their boxes.
        tasks.AddRange(leaps.Prepend(focus).Concat(near.Take(24)).Concat(near.Take(120).Where(q => q.Beside > 0)).DistinctBy(q => q.Game.Id).Take(Labels).Select(q => Of(q, What.Label)));
        // Around where a leap may lead, too.
        tasks.AddRange(leaps.Take(2).SelectMany(l => p.Skip(Math.Max(0, l.Index - 6)).Take(24)).DistinctBy(q => q.Game.Id).Select(q => Of(q, What.Front)));
        // All boxes that can be seen from the side as well.
        tasks.AddRange(near.Take(Spines).Select(q => Of(q, What.Spine)));
        tasks.AddRange(near.Skip(70).Select(q => Of(q, What.Front)));
        if (far) tasks.InsertRange(1, near.Take(48).Select(q => Of(q, What.Front)).Prepend(Of(focus, What.Label)));
        tasks = [.. tasks.DistinctBy(t => (t.Key, t.What))];
        _keep = [.. tasks.Select(t => (t.Key, t.What))];
        _rest = runs ? tasks : null;
        if (runs) tasks = [Of(focus, What.Front), .. tasks.Where(t => (t.What == What.Front || t.Game is null) && t.Key != focus.Game.Id)];
        Want(tasks, p, focus.Index);
    }
    /// <summary>Steps that follow each other within so many milliseconds are a run.</summary>
    private const int Run = 150;
    /// <summary>All that is wanted once the run is over.</summary>
    private volatile List<Task_>? _rest;

    private void Want(List<Task_> tasks, IReadOnlyList<Place> p, int at)
    {
        lock (_lock)
        {
            (_all, _at) = (p, at);
            // Those that had to make room are painted again when they come near.
            foreach (var t in tasks) if (_entries.TryGetValue(t.Key, out var e) && e.Slot[(int)t.What] < 0) { if (_gone.Remove((t.Key, t.What))) _done.Remove((t.Key, t.What)); }
            _wanted = tasks;
            Monitor.PulseAll(_lock);
        }
    }
    /// <summary>What is wanted now does not make room for something else.</summary>
    private HashSet<(string, What)> _keep = [];
    private readonly HashSet<(string, What)> _gone = [];

    /// <summary>How many of the nearest have to be there before the room is shown.</summary>
    public int Now = 96;

    /// <summary>Everything around the focus is there, as far as it can be.</summary>
    public bool Settled { get { lock (_lock) return Taken && _wanted.Take(Now).All(t => _done.Contains((t.Key, t.What))); } }

    /// <summary>All that is wanted was painted, whether the graphics card has it or not.</summary>
    internal bool Through { get { lock (_lock) return _wanted.Count > 0 && _wanted.All(t => _done.Contains((t.Key, t.What))); } }

    /// <summary>How much of what is in the middle of the picture is there, from 0 to 1.</summary>
    public double First { get { lock (_lock) return _wanted.Count == 0 ? 0 : _wanted.Take(32).Count(t => _done.Contains((t.Key, t.What))) / (double)Math.Min(32, _wanted.Count); } }

    /// <summary>The nearest have their real covers too.</summary>
    public bool Real { get { lock (_lock) return Settled && !_wanted.Where((t, i) => i < 60 || t.What == What.Label).Any(t => _plain.Contains((t.Key, t.What))); } }

    /// <summary>Takes a few finished pictures and lets the others come in softly.</summary>
    public void Take(IPlaces r, float seconds, int most = 3)
    {
        _clock++;
        if (_rest is { } rest && Environment.TickCount64 - _moved >= Run) { _rest = null; Want(rest, _all!, _at); }
        // A front is an eighth of the size of a large cover.
        Some(r, _fronts, most * 4);
        Some(r, _ready, most);
        foreach (var e in _entries.Values)
        {
            for (var k = 0; k < e.In.Length; k++) if (e.Slot[k] >= 0 && e.In[k] < 1) e.In[k] = Math.Min(1, e.In[k] + seconds * (k == (int)What.Label ? 1.6f : 5));
            if (e.Was >= 0 && e.In[(int)What.Label] >= 1) { _free[(int)What.Label].Enqueue(e.Was); e.Was = -1; }
        }
        if (_clock % 120 == 0) Check();
    }

    // A few of those that are ready.
    private void Some(IPlaces r, ConcurrentQueue<Ready> from, int most)
    {
        for (var i = 0; i < most && from.TryDequeue(out var n); i++)
        {
            var e = Of(n.Key, 0);
            if (n.Colour != default) e.Colour = n.Colour;
            if (n.Sizes is null) continue;
            var k = (int)n.What;
            // Whoever came by is far away by now. It is read again when somebody comes back.
            if (e.Slot[k] < 0 && !_keep.Contains((n.Key, n.What))) { lock (_lock) _gone.Add((n.Key, n.What)); i--; continue; }
            if (n.What == What.Label && e.Slot[k] >= 0 && Free(What.Label) is >= 0 and var next)
            {
                // The one before it stays until the new one is all there.
                if (e.Was >= 0) _free[k].Enqueue(e.Was);
                (e.Was, e.Slot[k]) = (e.Slot[k], next);
            }
            if (e.Slot[k] < 0) e.Slot[k] = Free(n.What);
            // The small one would show the plain colour for a moment. The large one comes in over the small one.
            if (!n.Over || n.What == What.Cover) e.In[k] = 0;
            e.Used = _clock;
            if (e.Slot[k] < 0) { lock (_lock) _gone.Add((n.Key, n.What)); continue; }
            if (n.What == What.Cover) r.Cover(e.Slot[k], n.Sizes); else if (n.What is What.Front or What.Label) r.Front(e.Slot[k], n.Sizes); else r.Spine(e.Slot[k], n.Sizes);
        }
    }

    /// <summary>What is near and was painted has to be there. If it is not, whatever the reason, it is painted again.</summary>
    private void Check()
    {
        lock (_lock)
        {
            if (!Taken) return;
            foreach (var t in _wanted.Take(Now))
            {
                var which = (t.Key, t.What);
                if (!_done.Contains(which) || _failed.ContainsKey(which) || _lost.Contains(which) || _entries.TryGetValue(t.Key, out var e) && e.Slot[(int)t.What] >= 0) continue;
                _log($"the box of {t.Name} had lost its picture ({t.What})");
                _lost.Add(which); // Once is enough.
                _done.Remove(which);
                Monitor.PulseAll(_lock);
            }
        }
    }

    /// <summary>The graphics card has none of them any more.</summary>
    public void Forget()
    {
        lock (_lock)
        {
            _entries.Clear();
            _ready.Clear();
            _fronts.Clear();
            _done.Clear();
            _gone.Clear();
            _plain.Clear();
            _failed.Clear();
            _lost.Clear();
            _stood.Clear();
            _late.Clear();
            _round++;
            Empty().CopyTo(_free, 0);
            Monitor.PulseAll(_lock);
        }
    }

    /// <summary>At the beginning nobody sees them come in.</summary>
    public void AllIn() { foreach (var e in _entries.Values) for (var k = 0; k < e.In.Length; k++) e.In[k] = e.Slot[k] >= 0 ? 1 : 0; }

    private int Free(What what)
    {
        var k = (int)what;
        if (_free[k].TryDequeue(out var slot)) return slot;
        var old = _entries.Where(e => e.Value.Slot[k] >= 0 && !_keep.Contains((e.Key, what))).MinBy(e => e.Value.Used);
        if (old.Value is null) return -1;
        lock (_lock) _gone.Add((old.Key, what));
        if (what == What.Label && old.Value.Was >= 0) { _free[k].Enqueue(old.Value.Was); old.Value.Was = -1; }
        slot = old.Value.Slot[k];
        (old.Value.Slot[k], old.Value.In[k]) = (-1, 0);
        return slot;
    }

    // ---- Painting ----

    /// <summary>Those whose box could not be had just now, which does not mean that there is none.</summary>
    private readonly HashSet<(string, What)> _away = [];

    private bool Due(Task_ t) => !_failed.TryGetValue((t.Key, t.What), out var f) || f.Next <= Environment.TickCount64;

    private void Work(bool fetches)
    {
        while (!_end)
        {
            Task_? t = null;
            var again = false;
            var round = 0;
            Ready? made = null;
            var (failed, nothing) = (false, false);
            var more = false; // What is there now is not the last of it.
            var wordsOnly = false; // The last try, with nothing that may be the cause.
            lock (_lock)
            {
                // Better ones of what is there already wait until a run is over.
                var better = fetches && _rest is null;
                // The real label of the game one is at, and of those next to it, comes before all that is further away.
                if (better) foreach (var w in _wanted.Take(8)) if (_plain.Contains((w.Key, w.What)) && Due(w) && _doing.Add((w.Key, w.What))) { (t, again) = (w, true); break; }
                if (t is null) foreach (var w in _wanted) if (!_done.Contains((w.Key, w.What)) && Due(w) && _doing.Add((w.Key, w.What))) { t = w; break; }
                // A box without any picture comes before one that gets a better one.
                if (t is null && better) foreach (var w in _wanted) if (w.What == What.Front && _plain.Contains((w.Key, w.What)) && !_stood.Contains((w.Key, w.What)) && Due(w) && _doing.Add((w.Key, w.What))) { (t, again) = (w, true); break; }
                if (t is null && better) foreach (var w in _wanted) if (_plain.Contains((w.Key, w.What)) && Due(w) && _doing.Add((w.Key, w.What))) { (t, again) = (w, true); break; }
                if (t is null) { Monitor.Wait(_lock, 500); continue; }
                (round, wordsOnly) = (_round, _failed.GetValueOrDefault((t.Key, t.What)).Times >= Tries - 1);
            }
            try
            {
                while (!_end && _wait()) Thread.Sleep(300);
                // Both are found out anew. The scan may have come another way since: one that is fetched ahead lies on the disk, and nobody has to ask for it.
                lock (_lock) { _away.Remove((t.Key, t.What)); _late.Remove((t.Key, t.What)); }
                if (t.Game is null) made = new(t.Key, What.Spine, Sizes(PaintSign(t.Name), Renderer.SpineW, Renderer.SpineH), default);
                else if (t.What == What.Label) { if ((made = Sticker(t, again, wordsOnly)) is null) continue; }
                else if (t.What != What.Spine) { if ((made = Face(t, again, wordsOnly, out more)) is null) continue; }
                else if ((made = Spine(t, again, wordsOnly)) is null) continue;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException or OverflowException or AggregateException)
            {
                failed = true;
                if (nothing = e is NothingPainted) { if (Interlocked.Exchange(ref _dark, 1) == 0) _log("Windows paints nothing just now, as while the PC is locked. The boxes wait for it"); }
                else _log($"the box of {t.Name} can't be painted ({t.What}): {(e.InnerException ?? e).GetType().Name}: {(e.InnerException ?? e).Message}");
            }
            finally
            {

                lock (_lock)
                {
                    var which = (t.Key, t.What);
                    _doing.Remove(which);
                    // The picture and the word that it is there go together. When the graphics card began anew meanwhile, it is painted once more.
                    var times = failed ? _failed.GetValueOrDefault(which).Times + 1 : 0;
                    // That is not the fault of this one, so it does not count.
                    if (nothing) times = _failed.GetValueOrDefault(which).Times;
                    if (failed && round == _round) _failed[which] = (times, Environment.TickCount64 + (nothing ? 2000 : 300 * times * times));
                    if (!failed) _dark = 0;
                    if (round == _round && (!failed || times >= Tries))
                    {
                        if (made is not null) (made.What == What.Front ? _fronts : _ready).Enqueue(made);
                        if (!failed) _failed.Remove(which);
                        _done.Add(which);
                    }
                    if (round == _round && !failed && _late.Contains(which))
                    {
                        _plain.Add(which);
                        // While the cover is on its way, another thread waits for that first.
                        if (again || _stood.Contains(which)) _failed[which] = (0, Environment.TickCount64 + Pause); else Monitor.PulseAll(_lock);
                    }
                    // The box may be there later.
                    else if (round == _round && !failed && _away.Contains(which)) { _plain.Add(which); _failed[which] = (0, Environment.TickCount64 + Pause); }
                    else if (round != _round || failed && again && times < Tries) { }
                    else if (again && !more) _plain.Remove(which); else if (_plain.Contains(which)) Monitor.PulseAll(_lock);
                }
            }
        }
    }

    /// <summary>
    /// The cover of a game. It may have to come over the internet, which must not hold up the others: at first it is only waited for as long as
    /// the disk takes, and <paramref name="again"/> another thread waits for it.
    /// </summary>
    private BitmapSource? Cover(Task_ t, bool again)
    {
        var c = _load(t.Game!);
        try { if (c.Wait(again ? 20000 : 150)) return c.Result; }
        catch (AggregateException e) when (e.InnerException is IOException) { lock (_lock) _away.Add((t.Key, t.What)); return null; }
        lock (_lock) (again ? _away : _plain).Add((t.Key, t.What));
        return null;
    }

    /// <summary>Where the scan of this side is, or null when the box does without it: a picture that somebody put beside the game goes before all others.</summary>
    private string? Scan(Game g, BoxSide side) => _side is null || side == BoxSide.Front && Art.Own(g) is not null ? null : Papers.Part(g, side)?.Key;
    /// <summary>The scan of this side is kept on the disk, and not only what stands in for it.</summary>
    internal bool Keeps(Place p, BoxSide side) => Scan(p.Game, side) is { } address && File.Exists(SideFile(address, p.Kit, side == BoxSide.Spine ? What.Spine : What.Front));
    /// <summary>The spine is a part of a large scan of the Internet Archive that is not here yet. That is not asked for a whole wall at once.</summary>
    private bool Slow(Game g) => Papers.Part(g, BoxSide.Spine) is { Slow: true } && Close?.Invoke(g, BoxSide.Spine) != true;
    private string SideFile(string address, Kit kit, What what) => Kept($"{Version}|side|{address}|{kit.Cut}", what == What.Spine ? ".spine" : ".front");

    /// <summary>
    /// A scan that may take its time. When it can't be had now, it is noted for later, and <paramref name="late"/> says so.
    /// </summary>
    private BitmapSource? Fetched(Task_ t, Func<Task<BitmapSource?>> from, out bool late)
    {
        late = false;
        var which = (t.Key, t.What);
        try
        {
            var scan = from();
            if (!scan.Wait(60000)) throw new AggregateException(new IOException("it takes too long"));
            lock (_lock) { _late.Remove(which); if (scan.Result is not null) _away.Remove((t.Key, t.What)); }
            return scan.Result;
        }
        catch (AggregateException e) when (e.InnerException is IOException)
        {
            lock (_lock) _late.Add(which);
            late = true;
            return null;
        }
    }

    /// <summary>
    /// The front of a box: the scan of the real one, as the graphics card reads it, and its colour. That is kept, so that it is made only once. Until it is here,
    /// and when there is none, it is the cover as the list has it, and without one its name on a plain box.
    /// </summary>
    /// <param name="more">The scan comes later.</param>
    private Ready? Face(Task_ t, bool again, bool wordsOnly, out bool more)
    {
        more = false;
        var which = (t.Key, t.What);
        if (wordsOnly) return Front(t, null, null, false);
        if (Scan(t.Game!, BoxSide.Front) is not { } address) return Cover(t, again) is { } only ? Front(t, only, null, false) : again ? null : Front(t, null, null, false);
        var file = SideFile(address, t.Kit, What.Front);
        bool stood;
        lock (_lock) stood = _stood.Contains(which);
        var there = File.Exists(file);
        if (there && t.What == What.Front && Read(file, Renderer.CoverSize, Renderer.CoverSize) is { } kept) return new(t.Key, t.What, kept.Sizes, kept.Colour, again && stood);
        if (again)
        {
            // A box without a picture gets the cover first, which mostly comes sooner.
            if (!stood && Cover(t, true) is { } first)
            {
                lock (_lock) _stood.Add(which);
                more = true;
                return Front(t, first, null, false);
            }
            return Fetched(t, () => _side!(t.Game!, BoxSide.Front), out _) is { } scan ? Front(t, scan, file, stood) : null;
        }
        // The large one is made of the scan itself. It lies on the disk as a rule once the small one is there.
        if (there && _side!(t.Game!, BoxSide.Front) is var near && Task.WhenAny(near, Task.Delay(500)).Result == near && near.IsCompletedSuccessfully && near.Result is { } whole) return Front(t, whole, file, false);
        var cover = Cover(t, false);
        // The threads that may wait get the scan.
        lock (_lock)
        {
            _plain.Add(which);
            if (cover is null) _stood.Remove(which); else _stood.Add(which);
        }
        return Front(t, cover, null, false);
    }

    private Ready Front(Task_ t, BitmapSource? from, string? file, bool over)
    {
        // One that is made of the cover, or only of words, is kept as well: reading it is many times as fast as making it, and a leap over the wall needs fifty at once.
        if (t.What == What.Front && file is null)
        {
            file = Kept($"{Version}|front|{Print(from)}|{(from is null ? $"{t.Game!.Title}|{t.Game.Crc}|{t.Game.Console.Id}" : "")}|{t.Kit.Id}|{t.Kit.Cut}", ".front");
            if (File.Exists(file) && Read(file, Renderer.CoverSize, Renderer.CoverSize) is { } kept) return new(t.Key, t.What, kept.Sizes, kept.Colour, over);
        }
        var all = from is null ? PaintPlain(t.Game!, t.Kit) : Fitted(from, t.Kit);
        if (t.What == What.Cover) return new(t.Key, t.What, Shrink(all, Renderer.CoverSize, Renderer.CoverSize), default, over);
        var made = new Ready(t.Key, t.What, Sizes(all, Renderer.CoverSize, Renderer.CoverSize), from is null ? default : Main(from).Colour, over);
        if (file is not null) Keep(file, made.Colour, made.Sizes!);
        return made;
    }

    /// <summary>What tells one picture from another: its size and some of its lines.</summary>
    internal static string Print(BitmapSource? of)
    {
        if (of is null) return "";
        var wide = (of.PixelWidth * of.Format.BitsPerPixel + 7) / 8;
        const int lines = 16;
        var some = new byte[wide * lines];
        for (var i = 0; i < lines; i++) of.CopyPixels(new Int32Rect(0, (int)((i + 0.5) * of.PixelHeight / lines), of.PixelWidth, 1), some, wide, i * wide);
        return $"{of.PixelWidth}x{of.PixelHeight} {of.Format} {Convert.ToHexString(SHA256.HashData(some), 0, 12)}";
    }

    /// <summary>
    /// The sticker of a cartridge or the print of a disc. The real one is kept as the graphics card reads it, so its scan is fetched once. Until it is here, and
    /// when there is none, the cover of the box stands in for it.
    /// </summary>
    private Ready? Sticker(Task_ t, bool again, bool wordsOnly)
    {
        var address = wordsOnly ? null : Stickers.Address(t.Game!);
        var file = address is null ? null : LabelFile(address, t.Kit);
        if (file is not null && File.Exists(file) && Read(file, Renderer.CoverSize, Renderer.CoverSize) is { } kept) return new(t.Key, What.Label, kept.Sizes, default);
        if (file is not null)
        {
            // Nothing can be cut out of this one, as was found before.
            if (new FileInfo(file) is { Exists: true, Length: 0 }) return Stand(t, again, wordsOnly);
            // The threads that may wait get it, those nearest to where one is now first.
            if (!again)
            {
                lock (_lock) _plain.Add((t.Key, t.What));
                return Stand(t, again, wordsOnly);
            }
            if (Fetched(t, () => _scan(t.Game!), out _) is { } s && Made(s, t.Game!, t.Kit, file) is { } sizes) return new(t.Key, What.Label, sizes, default);
            // What stands there already is the same one.
            lock (_lock) if (_stood.Contains((t.Key, t.What))) return null;
        }
        return Stand(t, again, wordsOnly);
    }

    /// <summary>The real label out of its scan, which is kept. An empty file says that nothing can be cut out of it.</summary>
    private byte[][]? Made(BitmapSource scan, Game g, Kit kit, string file)
    {
        if (Stickers.Cut(scan, kit, g.Console.Discs, Shells.Of(g).Form) is { } cut)
        {
            var sizes = Sizes(cut, Renderer.CoverSize, Renderer.CoverSize);
            Keep(file, default, sizes);
            return sizes;
        }
        _log($"no label can be cut out of the scan of {g.Title}, which is {scan.PixelWidth}x{scan.PixelHeight}: {Stickers.Address(g)}");
        try { File.WriteAllBytes(file, []); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return null;
    }

    private string LabelFile(string address, Kit kit) => Kept($"{Version}|{Stickers.Version}|{address}|{kit.Id}", ".label");

    // ---- Ahead of time ----

    /// <summary>All games of the room, in the order they stand in, and where one is.</summary>
    private IReadOnlyList<Place>? _all;
    private int _at;
    /// <summary>Between two scans that nobody waits for, in milliseconds. Below 0 none are fetched ahead. The site belongs to others.</summary>
    public int Gap = 1500;
    /// <summary>After this time those that could not be had are asked for once more.</summary>
    public int Again = 1_800_000;
    /// <summary>Gets the box of a game before anybody comes by. False when it was there already, or there is none.</summary>
    public Func<Game, Task<bool>>? Box;
    /// <summary>The label of a game need not come over the internet, so there is no pause after it.</summary>
    public Func<Game, BoxSide?, bool>? Close;
    /// <summary>Nothing is fetched ahead when the disk has less room than this.</summary>
    private const long Room = 5L << 30;

    /// <summary>Gets the labels and the boxes of all the other games, one after another and those nearest to where one is first, so that they are there before anybody comes by.</summary>
    private void Ahead()
    {
        var (seen, boxed, made) = (new HashSet<string>(), new HashSet<string>(), new HashSet<string>());
        var (fetched, told, boxes, away, began) = (0, false, 0, 0, Environment.TickCount64);
        // One that can't be had now does not hold up the others. When several in a row can't, the site is left alone for a while.
        void Trouble() => Rest(++away < 3 ? Gap : Math.Max(Gap, Pause));
        Sweep();
        while (!_end)
        {
            Place? next = null;
            string? file = null;
            var what = What.Label;
            IReadOnlyList<Place>? all;
            int at;
            bool busy;
            // Those that are wanted now come first.
            lock (_lock) (all, at, busy) = (_all, _at, _plain.Any(p => !_failed.TryGetValue(p, out var f) || f.Next <= Environment.TickCount64) || _wanted.Any(w => !_done.Contains((w.Key, w.What))));
            if (Environment.TickCount64 - began > Again) { boxed.Clear(); seen.Clear(); began = Environment.TickCount64; }
            if (all is null || busy || Gap < 0 || _wait()) { Rest(500); continue; }
            // All boxes first, which fill the walls and are small.
            if (Box is not null && Enumerable.Range(0, all.Count * 2).Select(n => at + (n % 2 == 0 ? n / 2 : -n / 2 - 1)).Where(i => i >= 0 && i < all.Count).Select(i => all[i].Game).FirstOrDefault(g => !boxed.Contains(g.Id)) is { } bare)
            {
                try
                {
                    if (new DriveInfo(Path.GetPathRoot(_folder)!).AvailableFreeSpace < Room) { _log("no more boxes are fetched ahead: the disk is almost full"); return; }
                    var box = Box(bare);
                    if (!box.Wait(60000)) throw new IOException("it takes too long");
                    boxed.Add(bare.Id);
                    if (box.Result) { boxes++; away = 0; Rest(Gap / 5); }
                }
                catch (Exception e) when ((e as AggregateException)?.InnerException is IOException || e is IOException) { if (away < 2) boxed.Add(bare.Id); Trouble(); }
                catch (Exception e) when (e is AggregateException or UnauthorizedAccessException) { boxed.Add(bare.Id); }
                continue;
            }
            if (boxes > 0) { _log($"{boxes} boxes were fetched ahead"); boxes = 0; }
            // Those that are made here are made now, so that nobody waits for them at the end of a leap.
            if (Enumerable.Range(0, all.Count * 2).Select(n => at + (n % 2 == 0 ? n / 2 : -n / 2 - 1)).Where(i => i >= 0 && i < all.Count).Select(i => all[i]).FirstOrDefault(q => !made.Contains(q.Game.Id)) is { } plain)
            {
                made.Add(plain.Game.Id);
                try
                {
                    if (Scan(plain.Game, BoxSide.Front) is null && new DriveInfo(Path.GetPathRoot(_folder)!).AvailableFreeSpace > Room && _load(plain.Game) is var cover && cover.Wait(5000))
                    {
                        Front(new(plain.Game.Id, What.Front, plain.Game, plain.Kit, plain.Game.Title), cover.Result, null, false);
                        Rest(10);
                    }
                }
                catch (Exception e) when (e is AggregateException or IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException or OverflowException) { } // It is made when somebody comes by.
                continue;
            }
            // Those that come slowly are the last.
            for (var (far, slowly) = (0, false); far < all.Count && next is null && !_end; (far, slowly) = !slowly && far == all.Count - 1 ? (0, true) : (far + 1, slowly))
                foreach (var i in far == 0 ? [at] : new[] { at + far, at - far })
                {
                    if (i < 0 || i >= all.Count || seen.Contains(all[i].Game.Id)) continue;
                    var (g, kit) = (all[i].Game, all[i].Kit);
                    if (Stickers.Address(g) is { } label && Lacks(What.Label, LabelFile(label, kit)) || Scan(g, BoxSide.Front) is { } front && Lacks(What.Front, SideFile(front, kit, What.Front))
                        || Scan(g, BoxSide.Spine) is { } spine && Lacks(What.Spine, SideFile(spine, kit, What.Spine)) && (slowly || !Slow(g))) { next = all[i]; break; }
                    if (slowly || Papers.Part(g, BoxSide.Spine) is not { Slow: true }) seen.Add(g.Id);
                    bool Lacks(What kind, string to) { if (seen.Contains($"{kind} {g.Id}") || File.Exists(to)) return false; (what, file) = (kind, to); return true; }
                }
            if (next is null)
            {
                if (fetched > 0 && !told) _log($"the labels and boxes of all games are here, {fetched} pictures were fetched ahead");
                told = true;
                Rest(5000);
                continue;
            }
            try
            {
                seen.Add($"{what} {next.Game.Id}");
                if (new DriveInfo(Path.GetPathRoot(_folder)!).AvailableFreeSpace < Room) { _log("no more labels and boxes are fetched ahead: the disk is almost full"); return; }
                BoxSide? side = what == What.Label ? null : what == What.Front ? BoxSide.Front : BoxSide.Spine;
                var close = Close?.Invoke(next.Game, side) == true;
                var slow = what == What.Spine && Slow(next.Game);
                var scan = what == What.Label ? _scan(next.Game) : _side!(next.Game, side!.Value);
                if (!scan.Wait(60000)) throw new IOException("it takes too long");
                if (scan.Result is { } s && (what == What.Label ? Made(s, next.Game, next.Kit, file!) is not null : what == What.Spine ? RealSpine(s, next.Game, next.Kit, file!) is not null
                    : Front(new(next.Game.Id, What.Front, next.Game, next.Kit, next.Game.Title), s, file, false) is not null)) fetched++;
                away = 0;
                Rest(close ? Math.Min(Gap, 100) : slow ? Gap * 7 : Gap);
            }
            catch (Exception e) when ((e as AggregateException)?.InnerException is IOException || e is IOException)
            {
                if (away >= 2) seen.Remove($"{what} {next.Game.Id}");
                Trouble();
            }
            catch (Exception e) when (e is AggregateException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException or OverflowException)
            {
                _log($"the {what} of {next.Game.Title} can't be made ahead: {(e.InnerException ?? e).Message}");
                Rest(Gap);
            }
        }
        void Rest(int time) { for (; time > 0 && !_end; time -= 100) Thread.Sleep(Math.Min(100, time)); }
    }

    /// <summary>What stands in for a label. The cover it is made of may be on its way as well.</summary>
    private Ready? Stand(Task_ t, bool again, bool wordsOnly)
    {
        var cover = wordsOnly ? null : Cover(t, again);
        if (cover is null && again) return null;
        if (cover is not null) lock (_lock) _stood.Add((t.Key, t.What));
        return new(t.Key, What.Label, Sizes(Stickers.Instead(cover is null ? PaintPlain(t.Game!, t.Kit) : Fitted(cover, t.Kit), t.Game!, t.Kit), Renderer.CoverSize, Renderer.CoverSize), default);
    }

    private string Kept(string of, string ending) => Path.Combine(_folder, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(of)), 0, 12) + ending);

    private static void Keep(string file, Vector3 colour, byte[][] sizes)
    {
        // Whatever the reason is, one without any colour is never kept.
        if (sizes.All(s => s.AsSpan().IndexOfAnyExcept((byte)0) < 0)) return;
        var to = $"{file}.{Environment.CurrentManagedThreadId}";
        try
        {
            using (var f = new BinaryWriter(File.Create(to)))
            {
                f.Write(colour.X); f.Write(colour.Y); f.Write(colour.Z);
                foreach (var s in sizes) f.Write(s);
            }
            File.Move(to, file, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // It is only kept for the next time.
    }

    /// <summary>
    /// The spine of a box: the real one when it was scanned, which is kept like a label. Until it is here, and without a scan, one is painted.
    /// </summary>
    private Ready? Spine(Task_ t, bool again, bool wordsOnly)
    {
        var file = wordsOnly || Scan(t.Game!, BoxSide.Spine) is not { } address ? null : SideFile(address, t.Kit, What.Spine);
        if (file is null) return Painted(t, again);
        if (File.Exists(file) && Read(file, Renderer.SpineW, Renderer.SpineH) is { } kept) return new(t.Key, What.Spine, kept.Sizes, default, true);
        if (new FileInfo(file) is { Exists: true, Length: 0 }) return Painted(t, again); // The scan shows something else.
        var which = (t.Key, t.What);
        if (!again) lock (_lock) _plain.Add(which);
        else if (Fetched(t, () => Slow(t.Game!) ? Task.FromException<BitmapSource?>(new IOException("It is fetched after all others.")) : _side!(t.Game!, BoxSide.Spine), out _) is { } scan && RealSpine(scan, t.Game!, t.Kit, file) is { } sizes) return new(t.Key, What.Spine, sizes, default, true);
        if (again) lock (_lock) if (_stood.Contains(which)) return null;
        var made = Painted(t, again);
        // With the colours of the cover it is as good as it gets without a scan.
        if (made is not null) lock (_lock) if (made.Colour != Plain(t.Game!.Crc)) _stood.Add(which); else _stood.Remove(which);
        return made;
    }

    /// <summary>The real spine out of its scan, which is kept. An empty file says that there is none in it.</summary>
    private byte[][]? RealSpine(BitmapSource scan, Game g, Kit kit, string file)
    {
        if (Sheets.SpineIn(scan, kit) is { } spine)
        {
            var sizes = Sizes(Ink.Pixels(Sheets.Whole(spine, Renderer.SpineW, Renderer.SpineH, kit.SpineShape), Renderer.SpineW, Renderer.SpineH), Renderer.SpineW, Renderer.SpineH);
            Keep(file, default, sizes);
            return sizes;
        }
        _log($"the scan of the spine of {g.Title} has another shape, {scan.PixelWidth}x{scan.PixelHeight}");
        try { File.WriteAllBytes(file, []); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return null;
    }

    private Ready? Painted(Task_ t, bool again)
    {
        var file = Kept($"{Version}|{t.Key}|{t.Kit.Cut}|{t.Name}", ".spine");
        if (File.Exists(file) && Read(file, Renderer.SpineW, Renderer.SpineH) is { } kept) return new(t.Key, What.Spine, kept.Sizes, kept.Colour);
        var cover = Cover(t, again);
        // Until it is here there is a plain one, with the same words.
        if (cover is null && again) return null;
        var (colour, light) = cover is null ? (Plain(t.Game!.Crc), false) : Main(cover);
        var sizes = Sizes(PaintSpine(t.Game!, t.Kit, cover, colour, light), Renderer.SpineW, Renderer.SpineH);
        var made = new Ready(t.Key, What.Spine, sizes, colour);
        if (cover is null) return made;
        Keep(file, colour, sizes);
        return made;
    }

    private static (byte[][] Sizes, Vector3 Colour)? Read(string file, int w, int h)
    {
        var all = File.ReadAllBytes(file);
        var sizes = new List<byte[]>();
        var at = 12;
        for (; ; w = Math.Max(1, w / 2), h = Math.Max(1, h / 2))
        {
            var n = ((w + 3) / 4) * ((h + 3) / 4) * 8;
            if (at + n > all.Length) return null;
            sizes.Add(all[at..(at + n)]);
            at += n;
            if (w == 1 && h == 1) break;
        }
        // Not a single point of it has a colour: it was kept while Windows painted nothing. It is made again.
        if (Black(all)) { Drop(file); return null; }
        return ([.. sizes], new(BitConverter.ToSingle(all, 0), BitConverter.ToSingle(all, 4), BitConverter.ToSingle(all, 8)));
    }

    private static bool Black(byte[] kept) => kept.Length > 12 && kept.AsSpan(12).IndexOfAnyExcept((byte)0) < 0;
    private static bool Drop(string file)
    {
        try { File.Delete(file); return true; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// Before version 1.64.0, boxes were kept black when the PC was locked while they were painted. Those are thrown out once, all at a time, so that they are made again before anybody comes by.
    /// </summary>
    private void Sweep()
    {
        var done = Path.Combine(_folder, "swept");
        if (File.Exists(done)) return;
        try
        {
            var gone = 0;
            var last = new byte[8];
            foreach (var file in new[] { "*.front", "*.label", "*.spine" }.SelectMany(kind => Directory.EnumerateFiles(_folder, kind)))
            {
                if (_end) return;
                try
                {
                    // The end of it is the whole picture as a single point, which tells most of them apart at once.
                    using (var f = File.OpenRead(file))
                    {
                        if (f.Length < 20) continue; // Those that say that there is none.
                        f.Seek(-8, SeekOrigin.End);
                        f.ReadExactly(last);
                    }
                    if (last.AsSpan().IndexOfAnyExcept((byte)0) < 0 && Black(File.ReadAllBytes(file)) && Drop(file)) gone++;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // It is looked at again when it is read.
            }
            if (gone > 0) _log($"{gone} pictures of boxes were black, they are made again");
            File.WriteAllBytes(done, []);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    internal static Vector3 Plain(uint crc)
    {
        var h = crc % 360 / 60f;
        float C(float n) { var k = (n + h) % 6; return 0.36f - 0.36f * 0.48f * Math.Clamp(Math.Min(k, 4 - k), 0, 1); }
        return Renderer.Linear((uint)(C(5) * 255) << 16 | (uint)(C(3) * 255) << 8 | (uint)(C(1) * 255));
    }

    /// <summary>The colour a cover is remembered by: strong ones count more than grey ones. And whether dark words are needed on it.</summary>
    internal static (Vector3 Colour, bool Light) Main(BitmapSource cover)
    {
        const int n = 24;
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        using (var d = v.RenderOpen()) d.DrawImage(cover, new Rect(0, 0, n, n));
        var p = Ink.Pixels(v, n, n);
        if (p.AsSpan().IndexOfAnyExcept((byte)0) < 0) throw new NothingPainted(); // Its colour would be black.
        // The most common of a few kinds of colours, and the mean of those.
        var kinds = new (float Weight, Vector3 Sum)[13];
        for (var i = 0; i < p.Length; i += 4)
        {
            var c = new Vector3(p[i + 2], p[i + 1], p[i]) / 255;
            var (high, low) = (Math.Max(c.X, Math.Max(c.Y, c.Z)), Math.Min(c.X, Math.Min(c.Y, c.Z)));
            var strong = high - low;
            var hue = strong < 0.12f ? -1 : high == c.X ? ((c.Y - c.Z) / strong + 6) % 6 : high == c.Y ? (c.Z - c.X) / strong + 2 : (c.X - c.Y) / strong + 4;
            var k = hue < 0 ? 12 : (int)(hue * 2) % 12;
            var w = 0.12f + strong * strong * 1.6f;
            kinds[k] = (kinds[k].Weight + w, kinds[k].Sum + c * w);
        }
        var best = kinds.MaxBy(k => k.Weight);
        var m = best.Sum / Math.Max(best.Weight, 1e-4f);
        var bright = Vector3.Dot(m, new(0.3f, 0.59f, 0.11f));
        if (bright is > 0.38f and < 0.72f) m *= 0.38f / bright; // White words have to be read on it.
        m = Vector3.Clamp(m, new(0.02f), new(0.92f));
        return (Renderer.Linear((uint)(m.X * 255) << 16 | (uint)(m.Y * 255) << 8 | (uint)(m.Z * 255)), bright >= 0.72f);
    }

    internal static Color Shown(Vector3 linear, float times = 1)
    {
        static byte B(float v) => (byte)(MathF.Pow(Math.Clamp(v, 0, 1), 1 / 2.2f) * 255);
        return Color.FromRgb(B(linear.X * times), B(linear.Y * times), B(linear.Z * times));
    }

    /// <param name="sharp">How many times as large it is painted as it is on the shelf.</param>
    internal static byte[] PaintSpine(Game g, Kit kit, BitmapSource? cover, Vector3 colour, bool light, int sharp = 1)
    {
        // Laid out in the true shape of the spine, 512 high, and then drawn as wide as the texture is.
        double wide = Renderer.SpineH * kit.SpineShape, band = wide * 0.52, art = wide * 0.95;
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        using (var d = v.RenderOpen())
        {
            d.PushTransform(new ScaleTransform(Renderer.SpineW * sharp / wide, sharp));
            var fill = new LinearGradientBrush(Shown(colour, 1.15f), Shown(colour, 0.80f), 90);
            d.DrawRectangle(fill, null, new Rect(0, 0, wide, Renderer.SpineH));
            d.DrawRectangle(Ink.Solid(kit.Band), null, new Rect(0, 0, wide, band));
            var name = Ink.Text(g.Console.Id.ToUpperInvariant() switch { "GENESIS" => "GEN", var n => n }, band * 0.42, Brushes.White, true);
            if (name.Width > wide * 0.84) name.SetFontSize(band * 0.42 * wide * 0.84 / name.Width);
            d.DrawText(name, new Point((wide - name.Width) / 2, (band - name.Height) / 2));
            var low = (double)Renderer.SpineH;
            if (cover is not null)
            {
                low -= art;
                // The middle of the cover.
                var brush = new ImageBrush(cover) { ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.UniformToFill };
                double cw = cover.Width, ch = cover.Height, s = Math.Min(cw, ch) * 0.80;
                brush.Viewbox = new Rect((cw - s) / 2, (ch - s) / 2 + ch * 0.04, s, s);
                d.DrawRectangle(brush, null, new Rect(0, low, wide, art));
            }
            // The title runs down the spine, in one line or in two.
            var room = low - band - wide * 0.30;
            var ink = light ? Ink.Solid(0x15161A) : Brushes.White;
            var size = wide * 0.56;
            var t = Ink.Text(g.Title, size, ink, true);
            if (t.Width > room && size * room / t.Width >= wide * 0.40) t = Ink.Text(g.Title, size * room / t.Width, ink, true);
            else if (t.Width > room)
                for (size = wide * 0.38; ; size -= wide * 0.02)
                {
                    t = Ink.Text(g.Title, size, ink, true);
                    (t.MaxTextWidth, t.LineHeight) = (room, size * 1.10);
                    if (t.Height < size * 2.6) break;
                    if (size > wide * 0.27) continue;
                    (t.MaxLineCount, t.Trimming) = (2, TextTrimming.CharacterEllipsis);
                    break;
                }
            d.PushTransform(new TranslateTransform(wide / 2, band + wide * 0.15));
            d.PushTransform(new RotateTransform(90));
            d.DrawText(t, new Point(0, -t.Height / 2));
        }
        return Ink.Pixels(v, Renderer.SpineW * sharp, Renderer.SpineH * sharp);
    }

    private static byte[] PaintSign(string name)
    {
        var v = new DrawingVisual();
        using (var d = v.RenderOpen())
        {
            d.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0xC9, 0xA2, 0x5E), Color.FromRgb(0xA8, 0x82, 0x40), 0), null, new Rect(0, 0, Renderer.SpineW, Renderer.SpineH));
            d.PushTransform(new TranslateTransform(Renderer.SpineW / 2.0, Renderer.SpineH / 2.0));
            d.PushTransform(new RotateTransform(-90));
            var t = Ink.Text(name, 58, Ink.Solid(0x2A1C0A), true);
            if (t.Width > 470) t.SetFontSize(58 * 470 / t.Width);
            d.DrawText(t, new Point(-t.Width / 2, -t.Height / 2));
        }
        return Ink.Pixels(v, Renderer.SpineW, Renderer.SpineH);
    }

    /// <summary>The front of its box, <see cref="Renderer.CoverSize"/> wide and high.</summary>
    internal static byte[] Front(BitmapSource? cover, Game g, Kit kit) => cover is null ? PaintPlain(g, kit) : Fitted(cover, kit);

    /// <summary>A cover for a game that has no picture: its name, and a creature of its own that comes from its data, as from a game of that time.</summary>
    private static byte[] PaintPlain(Game g, Kit kit)
    {
        const int n = Renderer.CoverSize;
        double wide = n * kit.Printed.X / kit.Printed.Y;
        var v = new DrawingVisual();
        using (var d = v.RenderOpen())
        {
            d.PushTransform(new ScaleTransform(n / wide, 1));
            var chance = new Random((int)g.Crc);
            var hue = g.Crc % 360;
            Color C(double turn, double strong, double light)
            {
                double F(double k) { k = (k + (hue + turn) / 30) % 12; return light - strong * Math.Min(light, 1 - light) * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1)); }
                return Color.FromRgb((byte)(F(0) * 255), (byte)(F(8) * 255), (byte)(F(4) * 255));
            }
            d.DrawRectangle(new LinearGradientBrush(C(0, 0.62, 0.30), C(48, 0.70, 0.10), 90), null, new Rect(0, 0, wide, n));
            // The floor of a game of that time runs off to the horizon, and a glow stands on it.
            const double far = 330;
            d.DrawEllipse(new RadialGradientBrush(Color.FromArgb(150, C(24, 0.9, 0.62).R, C(24, 0.9, 0.62).G, C(24, 0.9, 0.62).B), Color.FromArgb(0, 0, 0, 0)), null, new Point(wide / 2, far), wide * 0.62, 190);
            var line = new Pen(new SolidColorBrush(C(24, 0.8, 0.60)) { Opacity = 0.42 }, 1.6);
            for (var i = -12; i <= 12; i++) d.DrawLine(line, new Point(wide / 2 + i * 18, far + 62), new Point(wide / 2 + i * 92, n));
            for (var i = 0; i < 9; i++) d.DrawLine(line, new Point(0, far + 62 + 118 * Math.Pow(i / 8.0, 2)), new Point(wide, far + 62 + 118 * Math.Pow(i / 8.0, 2)));
            // Both halves of it are the same. Its middle is always there, so that it is one creature.
            const int cols = 11, rows = 9;
            var size = Math.Floor(Math.Min(wide * 0.52 / cols, 19));
            var (left, top) = ((wide - size * cols) / 2, far + 84 - size * rows);
            Brush skin = new SolidColorBrush(C(180, 0.85, 0.66)), shade = new SolidColorBrush(C(196, 0.80, 0.46));
            for (var y = 0; y < rows; y++)
                for (var x = 0; x <= cols / 2; x++)
                {
                    var edge = Math.Abs(y - rows / 2.0 + 0.5) / (rows / 2.0) + (cols / 2 - x) / (cols / 2.0);
                    if (chance.NextDouble() > (x == cols / 2 ? 1 : 1.12 - edge * 0.55)) continue;
                    var with = y > rows * 0.62 || chance.NextDouble() < 0.18 ? shade : skin;
                    foreach (var at in new[] { x, cols - 1 - x }.Distinct()) d.DrawRectangle(with, null, new Rect(left + at * size, top + y * size, size + 0.6, size + 0.6));
                }
            foreach (var side in new[] { -1, 1 })
            {
                var eye = new Rect(wide / 2 + side * size * 1.5 - size * 0.5, top + size * 3, size, size);
                d.DrawRectangle(Brushes.White, null, new Rect(eye.X - size * 0.25, eye.Y - size * 0.5, size * 1.5, size * 1.8));
                d.DrawRectangle(Ink.Solid(0x101014), null, new Rect(eye.X + size * 0.1, eye.Y, size * 0.8, size));
            }
            d.DrawRectangle(Ink.Solid(kit.Band), null, new Rect(0, 0, wide, 46));
            d.DrawRectangle(new SolidColorBrush(C(180, 0.85, 0.66)), null, new Rect(0, 46, wide, 4));
            var s = Ink.Text(g.Console.Name.ToUpperInvariant(), 21, Brushes.White, true);
            d.DrawText(s, new Point(24, 23 - s.Height / 2));
            // As large as it can be above the creature.
            for (var big = 66.0; ; big -= 4)
            {
                FormattedText T(Brush b) { var t = Ink.Text(g.Title, big, b, true); (t.MaxTextWidth, t.LineHeight, t.TextAlignment) = (wide - 44, big * 1.02, TextAlignment.Center); return t; }
                var t = T(Brushes.White);
                var fits = t.Height < top - 74 && g.Title.Split(' ').All(w => Ink.Text(w, big, Brushes.White, true).Width < wide - 46);
                if (!fits && big > 26) continue;
                var dark = T(Ink.Solid(0x000000, 0.55));
                foreach (var x in new[] { t, dark }) (x.MaxTextHeight, x.Trimming) = (Math.Max(big * 1.1, top - 66), TextTrimming.CharacterEllipsis);
                var y = 58 + Math.Max(0, (top - 66 - t.Height) / 2);
                d.DrawText(dark, new Point(22 + 3, y + 4));
                d.DrawText(t, new Point(22, y));
                break;
            }
        }
        return Ink.Pixels(v, n, n);
    }

    /// <summary>A cover over the whole front of the box. One of quite another shape stays whole, on its own colours.</summary>
    internal static byte[] Fitted(BitmapSource cover, Kit kit)
    {
        const int n = Renderer.CoverSize;
        double shape = cover.Width / cover.Height, box = kit.Printed.X / kit.Printed.Y;
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        using (var d = v.RenderOpen())
        {
            if (shape / box is > 0.82 and < 1.22) d.DrawImage(cover, new Rect(0, 0, n, n));
            else
            {
                d.DrawRectangle(new SolidColorBrush(Shown(Main(cover).Colour, 0.8f)), null, new Rect(0, 0, n, n));
                var (w, h) = shape > box ? ((double)n, n * box / shape) : (n * shape / box, (double)n);
                d.DrawImage(cover, new Rect((n - w) / 2, (n - h) / 2, w, h));
            }
        }
        return Ink.Pixels(v, n, n);
    }

    /// <summary>While nobody is signed in at the screen, or it is locked, Windows leaves what is painted empty. That must neither be shown nor kept.</summary>
    private sealed class NothingPainted() : InvalidOperationException("Windows painted nothing");
    private int _dark;

    private static byte[][] Shrink(byte[] pixels, int w, int h)
    {
        if (pixels.AsSpan().IndexOfAnyExcept((byte)0) < 0) throw new NothingPainted();
        var all = new List<byte[]> { pixels };
        while (w > 1 || h > 1)
        {
            var (from, fw, fh) = (all[^1], w, h);
            (w, h) = (Math.Max(1, w / 2), Math.Max(1, h / 2));
            var to = new byte[w * h * 4];
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                {
                    var (x0, x1, y0, y1) = (x * fw / w, Math.Min(fw - 1, x * fw / w + 1), y * fh / h, Math.Min(fh - 1, y * fh / h + 1));
                    for (var c = 0; c < 4; c++) to[(y * w + x) * 4 + c] = (byte)((from[(y0 * fw + x0) * 4 + c] + from[(y0 * fw + x1) * 4 + c] + from[(y1 * fw + x0) * 4 + c] + from[(y1 * fw + x1) * 4 + c] + 2) / 4);
                }
            all.Add(to);
        }
        return [.. all];
    }

    /// <summary>To make a picture takes many times as long as to read one that is kept. Only a few are made at a time, so that the game room and the rest of the PC have enough of the processor.</summary>
    private static readonly SemaphoreSlim Makers = new(Math.Clamp(Environment.ProcessorCount / 4, 2, 3));

    private static byte[][] Sizes(byte[] pixels, int w, int h)
    {
        Makers.Wait();
        try
        {
            var sizes = Shrink(pixels, w, h);
            for (var i = 0; i < sizes.Length; i++, w = Math.Max(1, w / 2), h = Math.Max(1, h / 2)) sizes[i] = Pack(sizes[i], w, h);
            return sizes;
        }
        finally { Makers.Release(); }
    }

    /// <summary>To an eighth of the size, in blocks of 4 by 4 with two colours and two between them. The graphics card reads it as it is.</summary>
    internal static byte[] Pack(byte[] p, int w, int h)
    {
        var (bw, bh) = ((w + 3) / 4, (h + 3) / 4);
        var all = new byte[bw * bh * 8];
        Span<Vector3> c = stackalloc Vector3[16];
        for (var by = 0; by < bh; by++)
            for (var bx = 0; bx < bw; bx++)
            {
                var mean = Vector3.Zero;
                for (var i = 0; i < 16; i++)
                {
                    var at = (Math.Min(h - 1, by * 4 + i / 4) * w + Math.Min(w - 1, bx * 4 + i % 4)) * 4;
                    mean += c[i] = new(p[at + 2], p[at + 1], p[at]);
                }
                mean /= 16;
                // The direction in which the colours differ most.
                var axis = new Vector3(0.6f, 1, 0.4f);
                for (var turn = 0; turn < 4; turn++)
                {
                    var next = Vector3.Zero;
                    for (var i = 0; i < 16; i++) { var d = c[i] - mean; next += d * Vector3.Dot(d, axis); }
                    if (next.LengthSquared() < 1e-3f) break;
                    axis = Vector3.Normalize(next);
                }
                var (low, high) = (float.MaxValue, float.MinValue);
                for (var i = 0; i < 16; i++) { var d = Vector3.Dot(c[i] - mean, axis) / axis.LengthSquared(); (low, high) = (Math.Min(low, d), Math.Max(high, d)); }
                var (a, b) = (Small(mean + axis * high), Small(mean + axis * low));
                if (a < b) (a, b) = (b, a);
                var (ca, cb) = (Large(a), Large(b));
                uint bits = 0;
                if (a != b)
                {
                    var line = cb - ca;
                    var len = line.LengthSquared();
                    for (var i = 0; i < 16; i++)
                    {
                        var step = (int)Math.Clamp(MathF.Round(Vector3.Dot(c[i] - ca, line) / len * 3), 0, 3);
                        bits |= (step switch { 0 => 0u, 1 => 2u, 2 => 3u, _ => 1u }) << (i * 2);
                    }
                }
                var o = (by * bw + bx) * 8;
                (all[o], all[o + 1], all[o + 2], all[o + 3]) = ((byte)a, (byte)(a >> 8), (byte)b, (byte)(b >> 8));
                BitConverter.TryWriteBytes(all.AsSpan(o + 4), bits);
            }
        return all;
        static ushort Small(Vector3 v) { v = Vector3.Clamp(v, Vector3.Zero, new(255)); return (ushort)((int)(v.X * 31 / 255 + 0.5f) << 11 | (int)(v.Y * 63 / 255 + 0.5f) << 5 | (int)(v.Z * 31 / 255 + 0.5f)); }
        static Vector3 Large(ushort v) => new((v >> 11) * 255f / 31, (v >> 5 & 63) * 255f / 63, (v & 31) * 255f / 31);
    }

    public void Dispose()
    {
        _end = true;
        lock (_lock) Monitor.PulseAll(_lock);
    }
}
