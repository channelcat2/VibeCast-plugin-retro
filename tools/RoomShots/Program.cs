// Draws the game room into pictures, without a window: for looking at a model or a moment while working on it.
//   dotnet run --project tools/RoomShots -- <a folder for the pictures> <1920x1080> <shot> <shot> ...
// "row=F5" is the row of consoles at the top.
// "bar=low,seconds" as a part of a shot is the bar above the shelves with its console chosen, 1 for its letters, that long after it was opened.
// "stickers <folder>" shows what is cut out of the scans in it.
// "instead" shows what stands in for the labels of games without a scan, for each console.
// "missing <games.json of a server> <a list of the pictures it has>" says which of its games have no box, label or print.
// "pages <folder>" shows how the manuals in it are cut into pages, and "pages <folder> all" every page of them.
// "tape=share,seconds,on,fold,swap" as one more part shows what the television shows while a game is on its way, with a share of -1 when nobody knows it.
// "loose=quarter,tilt,near,x,y,time" holds its cartridge or its disc, a time of 0 for all the way out.
// "next=dos,0.5" as one more part goes on to a game of that console and waits so long.
// A shot is console:time[:zoom[:wide]], such as snes:3.2, gb:6.35:1 or nes:0. With "look=x,y,z,x,y,z" instead of the time, the camera is there.
using System.IO;
using System.Net.Http;
using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Retro;
using VibeCast;
using VibeCast.Retro.Room;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

internal static class Shots
{
    private static readonly HttpClient Client = new();

    /// <summary>The games in the list of a server (its games.json) for which a picture is missing, and what they were taken for.</summary>
    private static void Missing(string list, string? art, string folder)
    {
        var there = art is null ? [] : File.ReadAllLines(art).ToHashSet();
        using var open = System.Text.Json.JsonDocument.Parse(File.ReadAllText(list));
        var lines = new List<string>();
        foreach (var f in open.RootElement.GetProperty("Files").EnumerateArray())
        {
            var path = f.GetProperty("Path").GetString()!;
            var of = GameSystem.All.FirstOrDefault(s => s.Name == path.Split('/')[0]);
            if (of is null) { lines.Add($"nosystem\t{path}"); continue; }
            Game g;
            if (f.GetProperty("Roms") is { ValueKind: System.Text.Json.JsonValueKind.Array } roms && roms.GetArrayLength() > 0)
            {
                var r = roms[0];
                var name = r.GetProperty("Name").GetString();
                g = Game.Of(path, name, Library.Sum(name ?? path, r.GetProperty("Crc").GetUInt32(), r.GetProperty("Bare").GetUInt32()), r.GetProperty("Length").GetInt64());
            }
            else g = Game.Of(path, null, 0, 1, null, null, of, DiscFile.Called(path.Split((char)47)[^1]));
            string State(string? a) => a is null ? "none" : there.Contains(ArtShelf.Key(a)) ? "server" : "known";
            lines.Add(string.Join('\t', g.Console.Id, path, g.Crc.ToString("X8"), g.Fact is null ? "unknown" : g.ByName ? "name" : "sure", g.Fact?.Name, State(Art.Address(g.Console, "Named_Boxarts", g.Fact?.Box)), State(Papers.Side(g, BoxSide.Front)), State(Stickers.Address(g)), Art.Address(g.Console, "Named_Boxarts", g.Fact?.Box)));
        }
        File.WriteAllLines(Path.Combine(folder, "missing.tsv"), lines);
    }

    [STAThread]
    private static unsafe void Main(string[] args)
    {
        var folder = Directory.CreateDirectory(args[0]).FullName;
        var (w, h) = args[1].Split('x') is [var a, var b] ? (int.Parse(a), int.Parse(b)) : (1920, 1080);
        if (args.Length > 2 && args[2] == "missing") { Missing(args[3], args.Length > 4 ? args[4] : null, folder); return; }
        D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, [FeatureLevel.Level_11_0], out ID3D11Device? device, out ID3D11DeviceContext? context).CheckError();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var models = new Models();
        var r = new Renderer(device!, context!);
        models.Give(r);
        Console.WriteLine($"{r.Triangles} triangles, built in {clock.ElapsedMilliseconds} ms");
        // Known games stand in for a collection. Their covers are fetched as the app does it, and kept.
        var kept = Directory.CreateDirectory(Path.Combine(folder, "covers")).FullName;
        var many = int.Parse(Environment.GetEnvironmentVariable("ROOM_GAMES") ?? "230");
        var games = GameSystem.All.Where(s => Kit.All.ContainsKey(s.Id)).SelectMany(s => Facts.Of(s).Games.Where(f => s.Id == "mac" ? Papers.Cover(Game.Example(s, f.Key)) is not null : f.Value.Box is not null && (s.Id == "dos" || f.Value.Name.Contains(Environment.GetEnvironmentVariable("ROOM_REGION") ?? "(USA")) && (f.Value.Text is not null || Environment.GetEnvironmentVariable("ROOM_TITLE") is not null)).OrderBy(f => f.Value.Made is null).Take(many)
            .Select(f => Game.Example(s, f.Key)).DistinctBy(g => g.Title).OrderBy(g => g.Sort)).ToList();
        if (args.Length > 2 && args[2] == "list") { foreach (var g in games) Console.WriteLine($"{g.Console.Id} {g.Crc:X8} {g.Console.Endings[0]}"); return; }
        if (args.Length > 3 && args[2] == "stickers")
        {
            // What is cut out of the scans in a folder, whose names begin with the console, such as snes_x.png.
            foreach (var kind in Directory.GetFiles(args[3]).Where(f => Path.GetFileName(f).Contains('_')).GroupBy(f => Path.GetFileName(f).Split('_')[0]).Where(k => Kit.All.ContainsKey(k.Key)))
            {
                var (cut, not) = (new List<byte[]>(), new List<string>());
                foreach (var f in kind.Order())
                    try
                    {
                        if (Fetch("", f, 0).Result is { } scan && Stickers.Cut(scan, Kit.All[kind.Key], GameSystem.Of(kind.Key)!.Discs, Shells.Of(kind.Key, Path.GetFileNameWithoutExtension(f)[(kind.Key.Length + 1)..]).Form) is { } found) cut.Add(found);
                        else not.Add(Path.GetFileName(f));
                    }
                    catch (Exception e) when (e.InnerException is NotSupportedException or FileFormatException) { not.Add(Path.GetFileName(f) + " " + e.InnerException.Message); }
                Console.WriteLine($"{kind.Key}: {cut.Count} cut out, {not.Count} not: {string.Join(' ', not.Take(12))}");
                double high = double.Parse(Environment.GetEnvironmentVariable("ROOM_HIGH") ?? "110"), wide = high * Kit.All[kind.Key].Sticker;
                var across = (int)(1900 / (wide + 4));
                var v = new DrawingVisual();
                RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
                using (var d = v.RenderOpen())
                    for (var i = 0; i < cut.Count; i++) d.DrawImage(BitmapSource.Create(512, 512, 96, 96, PixelFormats.Bgr32, null, cut[i], 2048), new(i % across * (wide + 4), i / across * (high + 4), wide, high));
                var tall = (int)((cut.Count + across - 1) / across * (high + 4));
                if (tall == 0) continue;
                using var o = File.Create(Path.Combine(folder, $"stickers_{kind.Key}.png"));
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(1900, tall, 96, 96, PixelFormats.Bgr32, null, Ink.Pixels(v, 1900, tall), 7600)));
                png.Save(o);
            }
            return;
        }
        if (args.Length > 2 && args[2] == "instead")
        {
            const double high = 230;
            var kinds = games.GroupBy(g => g.Console).ToList();
            var v = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
            using (var d = v.RenderOpen())
                for (var y = 0; y < kinds.Count; y++)
                {
                    var kit = Kit.All[kinds[y].Key.Id];
                    var x = 0.0;
                    foreach (var g in kinds[y].OrderBy(g => g.Crc * 2654435761u))
                    {
                        var wide = Math.Max(kit.Sticker > 3.5 ? 34 : high, 0) * kit.Sticker;
                        if (x + wide > 1900) break;
                        if (Fetch(g, kept).Result is not { } cover) continue;
                        d.DrawImage(BitmapSource.Create(512, 512, 96, 96, PixelFormats.Bgr32, null, Stickers.Instead(Pictures.Fitted(cover, kit), g, kit), 2048), new(x, y * (high + 6), wide, wide / kit.Sticker));
                        x += wide + 6;
                    }
                }
            var tall = (int)(kinds.Count * (high + 6));
            using var o = File.Create(Path.Combine(folder, "instead.png"));
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(1900, tall, 96, 96, PixelFormats.Bgr32, null, Ink.Pixels(v, 1900, tall), 7600)));
            png.Save(o);
            return;
        }
        if (args.Length > 3 && args[2] == "pages")
        {
            // The first pages of every manual in a folder, and the last one, as they are bound.
            foreach (var f in Directory.GetFiles(args[3], "*.pdf").Order())
                try
                {
                    var time = System.Diagnostics.Stopwatch.StartNew();
                    var book = Booklet.Open(f).Result;
                    var opened = time.ElapsedMilliseconds;
                    var (high, wide) = (300, (int)(300 * book.Shape));
                    if (args.Length > 4 && args[4] == "all")
                    {
                        // Every leaf as it lies open: the front by itself on the right, then two and two.
                        const int row = 5;
                        var (leaves, tall) = (book.Count / 2 + 1, 330);
                        var page = (int)(tall * book.Shape);
                        var (cx, cy) = (page * 2 + 14, tall + 24);
                        var sheet = new DrawingVisual();
                        using (var d = sheet.RenderOpen())
                            for (var n = 0; n < book.Count; n++)
                            {
                                var (leaf, right) = ((n + 1) / 2, n % 2 == 0);
                                var (x, y) = (leaf % row * cx + (right ? page : 0), leaf / row * cy);
                                d.DrawImage(book.Page(n, page, tall).Result, new(x, y, page, tall));
                                d.DrawText(Ink.Text($"{n + 1}  {book.Where(n)}", 15, Brushes.White), new(x + 6, y + tall + 2));
                            }
                        var (sw, sh) = (row * cx, ((leaves + row - 1) / row) * cy);
                        using var to = File.Create(Path.Combine(folder, $"all_{Path.GetFileNameWithoutExtension(f)}.png"));
                        var all = new PngBitmapEncoder();
                        all.Frames.Add(BitmapFrame.Create(BitmapSource.Create(sw, sh, 96, 96, PixelFormats.Bgr32, null, Ink.Pixels(sheet, sw, sh), sw * 4)));
                        all.Save(to);
                        Console.WriteLine($"{Path.GetFileName(f)}: {book.Count} pages, shape {book.Shape:0.00} {book.Said}");
                        continue;
                    }
                    var numbers = Enumerable.Range(0, Math.Min(6, book.Count)).Append(book.Count - 1).Distinct().ToList();
                    var v = new DrawingVisual();
                    using (var d = v.RenderOpen()) for (var i = 0; i < numbers.Count; i++) d.DrawImage(book.Page(numbers[i], wide, high).Result, new(i * (wide + 6), 0, wide, high));
                    time.Restart();
                    _ = book.Page(Math.Min(3, book.Count - 1), (int)(2048 * Math.Min(1, book.Shape)), (int)(2048 / Math.Max(1, book.Shape))).Result;
                    var (bw, bh) = Sheets.SizeOf(book.Shape);
                    book.Ahead(bw, bh);
                    time.Restart();
                    long third = 0;
                    for (var i = 0; i < book.Count; i++) { _ = book.Page(i, bw, bh).Result; if (i == Math.Min(2, book.Count - 1)) third = time.ElapsedMilliseconds; }
                    var ahead = time.ElapsedMilliseconds;
                    time.Restart();
                    _ = book.Page(book.Count / 2, bw, bh).Result;
                    Console.WriteLine($"    the first three in {third} ms, all ahead in {ahead} ms, one that is ready in {time.ElapsedMilliseconds} ms");
                    Console.WriteLine($"{Path.GetFileName(f)}: {book.Count} pages, shape {book.Shape:0.00} {book.Said}, opened in {opened} ms, a large page in {time.ElapsedMilliseconds} ms");
                    using var o = File.Create(Path.Combine(folder, $"pages_{Path.GetFileNameWithoutExtension(f)}.png"));
                    var (across, png) = (numbers.Count * (wide + 6), new PngBitmapEncoder());
                    png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(across, high, 96, 96, PixelFormats.Bgr32, null, Ink.Pixels(v, across, high), across * 4)));
                    png.Save(o);
                }
                catch (AggregateException e) { Console.WriteLine($"{Path.GetFileName(f)}: {e.InnerException!.Message} {e.InnerException.InnerException?.Message}"); }
            return;
        }
        var some = games.Where(g => g.Crc % 7 == 0).OrderBy(g => g.Crc * 2654435761u).ToList();
        var shelf = new Shelf(games, some, some.Skip(5).Take(20), Skin.Of(Environment.GetEnvironmentVariable("ROOM_SKIN")).Showcase);
        using var pictures = new Pictures(folder, g => Environment.GetEnvironmentVariable("ROOM_PLAIN") is null ? Fetch(g, kept) : Task.FromResult<BitmapSource?>(null), () => false, Console.WriteLine, g => Environment.GetEnvironmentVariable("ROOM_NOSCAN") is null && Stickers.Address(g) is { } scan ? Fetch(scan, Path.Combine(kept, scan[(scan.LastIndexOf('/') + 1)..]), 0) : Task.FromResult<BitmapSource?>(null), Side) { Now = 2000, Gap = -1 };
        Task<BitmapSource?> Side(Game g, BoxSide side) => Papers.Part(g, side, true) is { } part && Environment.GetEnvironmentVariable("ROOM_NOSCAN") is null ? Taken(part) : Task.FromResult<BitmapSource?>(null);
        Task<BitmapSource?> Taken(Cut part) => Task.Run(() => Fetch(part.Address, Path.Combine(kept, part.Slow ? ArtShelf.Key(part.Address) + ".jpg" : part.Address[(part.Address.LastIndexOf('/') + 1)..]), 0).Result is { } scan ? Art.Taken(scan, part) : null);
        var world = new World(models, shelf, pictures) { Aspect = (float)w / h, Wide = 0 };
        using var target = new Sheet(device!, w, h, Format.B8G8R8A8_UNorm);
        using var read = device!.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)w, (uint)h, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
        using var game = Pretend(device, context!, h * 4 / 3, h, out var meant);
        var (things, motes, panels) = (new List<Thing>(), new List<Mote>(), new List<Panel>());

        void Film(string[] acts)
        {
            var to = Directory.CreateDirectory(Path.Combine(folder, "film")).FullName;
            foreach (var old in Directory.GetFiles(to, "*.jpg")) File.Delete(old);
            var (n, took) = (0, new List<double>());
            // Without pictures it is only measured: ROOM_FILM=0.
            var kept = Environment.GetEnvironmentVariable("ROOM_FILM") != "0";
            var bytes = new byte[w * h * 4];
            void One(Action<float>? moves = null)
            {
                for (var i = 0; i < 4; i++) { moves?.Invoke(1 / 120f); world.Step(1 / 120f); }
                pictures.Take(r, 1 / 30f, 50);
                world.Show(things, motes);
                r.People = world.People;
                r.Draw(target.Target, w, h, 1, world.Camera(), world.Screen(), world.Dark, things, motes, panels, game, false, 80, world.Time, world.Room, 1 / 30f, world.Dim);
                took.Add(r.Took);
                n++;
                context!.CopyResource(read, target.Texture);
                var map = context.Map(read, 0, MapMode.Read);
                for (var y = 0; y < h; y++) new ReadOnlySpan<byte>((byte*)map.DataPointer + y * map.RowPitch, w * 4).CopyTo(bytes.AsSpan(y * w * 4));
                context.Unmap(read, 0);
                if (!kept) return;
                using var f = File.Create(Path.Combine(to, $"{n - 1:00000}.jpg"));
                var jpg = new JpegBitmapEncoder { QualityLevel = 92 };
                jpg.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, bytes, w * 4)));
                jpg.Save(f);
            }
            panels.Clear();
            foreach (var act in acts)
            {
                if (act[0] is '+' or '-') { var at = shelf.Places[Math.Clamp(world.Focus!.Index + int.Parse(act), 0, shelf.Places.Count - 1)]; world.Look(at); pictures.Around(shelf, at); }
                else if (act == "go") { world.Back = false; while (world.T < world.End) One(t => { world.T = Math.Min(world.End, world.T + t); if (world.T >= world.On) world.Warm = Math.Min(1, world.Warm + t / 0.55f); }); }
                else if (act == "near") while (world.Z < 1) One(t => { world.Warm = 1; world.Z = Math.Min(1, world.Z + t / World.Zoom); });
                else if (act == "back")
                {
                    world.Back = true;
                    while (world.Z > 0) One(t => world.Z = Math.Max(0, world.Z - t / 0.75f));
                    while (world.T > 0) One(t => { world.Warm = Math.Max(0, world.Warm - t / 0.3f); world.T = Math.Max(0, world.T - t * World.Homeward(world.T, false)); });
                    world.Back = false;
                }
                else for (var i = 0; i < float.Parse(act) * 30; i++) One();
            }
            Console.WriteLine($"{n} pictures in {to}, {took.Average():0.00} ms on the graphics card, {took.Order().ElementAt(n * 95 / 100):0.00} for the slowest 5%, {took.Max():0.00} at most");
        }
        // ROOM_PEOPLE are the characters in the room, such as "fox:6,cat:2" with the colours of their clothes. The first is whose shelf it is.
        Figures.Waits = true;
        if (Environment.GetEnvironmentVariable("ROOM_PEOPLE") is { Length: > 0 } people)
        {
            var guests = people.Split(',').Select((q, i) => new Guest("", q.Split(':')[0], int.Parse(q.Split(':').ElementAtOrDefault(1) ?? "0"), i == 0) { Key = i == 0 ? "" : $"p{i}" }).ToList();
            foreach (var g in guests) AvatarPainter.Warm(g.Avatar).Wait();
            world.Invite(guests);
        }
        Sheets? sheets = null;
        Tape? tape = null;
        Place? held = null;
        foreach (var shot in args.Skip(2))
        {
            var hand = shot.Split(':').FirstOrDefault(q => q.StartsWith("hand=") || q.StartsWith("book=") || q.StartsWith("wait=") || q.StartsWith("loose=") || q.StartsWith("open=") || q.StartsWith("trade="));
            var (skin, time) = (shot.Split(':').FirstOrDefault(q => q.StartsWith("skin=")), shot.Split(':').FirstOrDefault(q => q.StartsWith("time=")));
            var taped = shot.Split(':').FirstOrDefault(q => q.StartsWith("tape="))?[5..].Split(',').Select(float.Parse).ToArray();
            var bar = shot.Split(':').FirstOrDefault(q => q.StartsWith("bar="))?[4..].Split(',').Select(float.Parse).ToArray();
            var next = shot.Split(':').FirstOrDefault(q => q.StartsWith("next="))?[5..].Split(',');
            var p = shot.Split(':').Where(q => !q.StartsWith("bar=") && !q.StartsWith("row=") && q != hand && q != skin && q != time && !q.StartsWith("film=") && !q.StartsWith("tape=") && !q.StartsWith("next=") && !q.StartsWith("title=")).ToArray();
            var kit = p[0];
            var place = shelf.Places.Where(q => kit is "lately" ? q.Section == Section.Lately : kit is "favourites" ? q.Section == Section.Favourites : !q.Prized && q.Kit.Id == kit).Take(1 + int.Parse(p.ElementAtOrDefault(4) ?? "33")).Last();
            // ROOM_TITLE or "title=" names the game, ROOM_REGION is a part of the names of all, "(USA" unless it is given.
            if ((shot.Split(':').FirstOrDefault(q => q.StartsWith("title="))?[6..] ?? Environment.GetEnvironmentVariable("ROOM_TITLE")) is { } title) place = shelf.Places.FirstOrDefault(q => q.Kit.Id == kit && q.Game.Title.Contains(title, StringComparison.OrdinalIgnoreCase)) ?? place;
            world.Look(place);
            // "skin=drive" is a look of the room, "time=12.5" the moment in it, "from=sea,0.4" how far it has come in the place of another.
            if (Environment.GetEnvironmentVariable("ROOM_SKIN") is { } skinned) world.Skin = Skin.Of(skinned);
            if (skin is not null) world.Skin = Skin.Of(skin[5..]);
            (world.T, world.Z, world.Wide) = (0, 0, 0);
            world.Aspect = (float)w / h;
            world.Step(0.001f);
            foreach (var e in world.Skin.Rooms) Baker.For(e, world.Room.End).Wait();
            for (var i = 0; i < 400; i++) world.Step(0.02f);
            var looking = System.Diagnostics.Stopwatch.StartNew();
            pictures.Around(shelf, place);
            Console.WriteLine($"  {shelf.Places.Count} games, looked around in {looking.Elapsed.TotalMilliseconds:0.0} ms");
            Thread.Sleep(100);
            for (var i = 0; i < 400 && !(pictures.Settled && pictures.Real); i++) { pictures.Take(r, 1, 50); Thread.Sleep(30); }
            pictures.Take(r, 1, 500);
            pictures.AllIn();
            var look = p[1].StartsWith("look=") ? p[1][5..].Split(',').Select(float.Parse).ToArray() : null;
            // "r0.6" is that moment of starting the game again.
            var again = p[1].StartsWith('r') ? float.Parse(p[1][1..]) : -1;
            world.T = 0;
            world.Blow = place.Kit.Blown && Environment.GetEnvironmentVariable("ROOM_BLOW") != "0"; // 0 is a game that was played lately.
            var hour = look is null && again < 0 ? float.Parse(p[1]) : world.End;
            // Whoever is in the room comes along in the time that this takes.
            for (var t = 0f; t < hour && world.Lively; t += 1 / 60f) { world.T = t; world.Step(1 / 60f); }
            world.T = hour;
            world.Step(0.001f);
            world.Z = float.Parse(p.ElementAtOrDefault(2) is { Length: > 0 } z ? z : "0");
            world.Wide = float.Parse(p.ElementAtOrDefault(3) is { Length: > 0 } ww ? ww : "0");
            world.Warm = world.T >= world.On ? 1 : 0;
            world.Off = float.Parse(p.ElementAtOrDefault(5) is { Length: > 0 } off ? off : "0");
            (world.R, world.Reach) = (0, 0);
            if (again >= 0) world.Restart(again);
            // "hand=quarter,tilt,near,x,y" holds the box, "book=leaf,near,x,y,time,shut" its manual, which is ROOM_MANUAL; shut is while it is being closed, with only the small pages there. Together with a time, the game runs behind it.
            world.Hold(null);
            (world.H, world.M, world.C) = (0, 0, 0);
            if (hand is not null)
            {
                sheets ??= new Sheets(Side, g => Fetch(g, kept),
                    g => Art.Address(g.Console, "Named_Snaps", g.Fact?.Scene) is { } url ? Fetch(url, Path.Combine(kept, $"{g.Console.Id}-{g.Id}-scene.png"), 0) : Task.FromResult<BitmapSource?>(null), g => Environment.GetEnvironmentVariable("ROOM_NOSCAN") is null && Stickers.Address(g) is { } scan ? Fetch(scan, Path.Combine(kept, scan[(scan.LastIndexOf('/') + 1)..]), 0) : Task.FromResult<BitmapSource?>(null), Console.WriteLine);
                world.Sheets = sheets;
                var loose = hand.StartsWith("loose");
                var n = hand[(hand.IndexOf('=') + 1)..].Split(',').Select(float.Parse).Concat([0f, 0, 0, 0, 0, 0]).ToArray();
                var book = hand.StartsWith("book") || hand.StartsWith("trade") || hand.StartsWith("open") && n[3] > 0 ? Booklet.Open(Environment.GetEnvironmentVariable("ROOM_MANUAL")!).Result : null;
                if (held != place) sheets.Open((held = place).Game, place.Kit);
                sheets.Read(book);
                sheets.Turn(n[5] > 0 && book is not null ? 0 : (int)n[0]);
                var hands = loose ? new Hands(false, 0, n[1], n[2] > 0, n[3], n[4], 0, 0, 1) { Loose = true, Spin = (int)n[0], Slid = n[6] > 0 } : book is null ? new Hands(false, hand.StartsWith("wait") ? 0 : (int)n[0], n[1], n[2] > 0, n[3], n[4], 0, 0, 1) : new Hands(true, 0, 0, n[1] > 0, n[2], n[3], (int)n[0], book.Count, (float)book.Shape);
                world.Life = 0.7f;
                world.Hold(hands);
                for (var i = 0; i < 200; i++) world.Step(0.02f);
                if (n[4] > 0 && book is not null) world.M = n[4];
                if (n[5] > 0 && loose) world.C = n[5];
                // "open=1,near,x,time" is the box opened to look into it, or its manual at that time on its way out of there.
                if (hand.StartsWith("open"))
                {
                    var into = new Hands(n[3] > 0, 0, 0, n[1] > 0, n[2], 0, 0, book?.Count ?? 0, book is null ? 1 : (float)book.Shape) { Open = true, Manual = true };
                    world.Hold(into);
                    for (var i = 0; i < 200; i++) world.Step(0.02f);
                    (world.O, world.M) = (n[0], n[3]);
                }
                // "trade=1,0.4,open" is so long after the manual was asked for while the cartridge was held, "trade=0,0.4,open,leaf" the other way around, from that leaf, and "trade=-1,0.4,1" from the open box to the cartridge.
                if (hand.StartsWith("trade"))
                {
                    var both = new Hands(false, 0, 0, false, 0, 0, 0, book!.Count, (float)book.Shape) { Manual = true, Open = n[2] > 0 };
                    var (reads, frees) = (both with { Reading = true }, both with { Loose = true });
                    world.Hold(n[0] < 0 ? both : n[0] > 0 ? frees : reads with { Leaf = (int)n[3] });
                    for (var i = 0; i < 400; i++) world.Step(0.02f);
                    world.Hold(n[0] > 0 ? reads : frees);
                    for (var t = 0f; t < n[1]; t += 1 / 240f) world.Step(1 / 240f);
                }
                // "wait=0.4" is the box while so much of the manual has been loaded.
                if (hand.StartsWith("wait")) { world.Hold(hands with { Reading = true, Got = n[0] }); for (var i = 0; i < 200; i++) world.Step(0.02f); }
                // Half a leaf more is the moment at which it is turned.
                if (book is not null && n[0] != (int)n[0]) { world.Hold(hands with { Leaf = (int)n[0] + 1 }); while (world.Leafed < n[0]) world.Step(0.001f); }
                var small = System.Diagnostics.Stopwatch.StartNew();
                do { sheets.Give(r, 1, 200 << 20); Thread.Sleep(20); } while (!sheets.Settled || n[5] > 0 && book is not null && small.ElapsedMilliseconds < 60000 && Enumerable.Range(0, book.Count).Any(i => sheets.Small(i).In <= 0));
                if (n[5] > 0 && book is not null) Console.WriteLine($"  all small pages after {small.ElapsedMilliseconds} ms");
                sheets.Give(r, 1);
                sheets.Give(r, 1);
            }
            world.Time = time is null ? 20 : float.Parse(time[5..]);
            (world.Tape, world.Fold, world.Swap) = taped is null ? (0, 0, 0) : (taped[2], taped[3], taped[4]);
            world.Watch = world.Taped && place.Kit.Handy ? 1 : 0;
            var glass = game;
            if (world.Taped)
            {
                tape ??= new Tape(device, context!) { Light = true };
                tape.Begin(place.Kit.Id);
                tape.Box(Pictures.Front(Fetch(place.Game, kept).Result, place.Game, place.Kit), place.Kit);
                float? share = taped![0] < 0 ? null : taped[0];
                var says = Environment.GetEnvironmentVariable("ROOM_SAYS")?.Replace("\\n", "\n") ?? "Coming from Living room server";
                tape.Words(Ink.Pixels(Tape.Say(place.Game.Title, says, share), Tape.Width, Tape.WordsHigh));
                for (var t = 0f; t < taped[1]; t += 1 / 60f) tape.Draw(1 / 60f, share, world.Swap / World.Caught);
                glass = tape.View;
            }
            // "film=2,+3,1.5,go,2,back,2": seconds, places to go along the shelf, and the game that starts and ends, as pictures of 30 in a second.
            if (shot.Split(':').FirstOrDefault(q => q.StartsWith("film=")) is { } film) { Film(film[5..].Split(',')); continue; }
            // "next=dos,0.5" is so long after somebody went on to a game of that console.
            if (next is not null) { world.Look(shelf.Places.First(q => !q.Prized && q.Kit.Id == next[0])); for (var t = 0f; t < float.Parse(next[1]); t += 1 / 120f) world.Step(1 / 120f); }
            world.Show(things, motes, look is not null);
            r.People = world.People;
            var eye = look is null ? world.Camera() : new Eye { At = new(look[0], look[1], look[2]), To = new(look[3], look[4], look[5]), Lens = World.Lens };
            var baking = System.Diagnostics.Stopwatch.StartNew();
            Baker.For(world.Room.To, world.Room.End).Wait();
            if (baking.ElapsedMilliseconds > 2) Console.WriteLine($"  the light took {baking.ElapsedMilliseconds} ms");
            panels.Clear();
            if (bar is not null)
            {
                var unit = h / 1080f;
                var all = new Browse(shelf, place);
                if (bar[0] == 1) all.Go(Nav.Down, out _);
                Bar.Sheet Paint(string key, Size size, Visual v) { var (sw, sh) = ((int)Math.Ceiling(size.Width * unit), (int)Math.Ceiling(size.Height * unit)); return new(r.Words(Ink.Pixels(v, sw, sh), sw, sh), key); }
                var time2 = System.Diagnostics.Stopwatch.StartNew();
                var (icons, tabs) = (Paint(all.Tabs.Key, Browse.IconsSize(all.Tabs), Browse.Icons(all.Tabs, unit)), Paint(all.Tabs.Key, new(all.Tabs.Wide, Browse.TabsHigh), Browse.Paint(all.Tabs, Browse.TabsHigh, true, unit)));
                Console.WriteLine($"  {all.Tabs.All.Count} choices, {all.Tabs.Wide} wide, painted in {time2.ElapsedMilliseconds} ms");
                var letters = all.Letters is { } l ? Paint(l.Key, new(l.Wide, Browse.LettersHigh), Browse.Paint(l, Browse.LettersHigh, false, unit)) : default;
                var moves = new Bar();
                moves.Show(all.Tabs, all.Tabs.At, all.Tabs.Start, all.Letters, all.Letters?.At ?? 0, all.Letters?.Start ?? 0, all.Low);
                var page = Math.Min(w, h * 16f / 9);
                for (var t = 0f; t < bar[1]; t += 1 / 120f) { panels.Clear(); moves.Step(1 / 120f, Bar.Light(world.Room.To)); moves.Draw(panels, icons, tabs, letters, (w - page) / 2, unit, 1, w, h); }
                if (bar[1] > 3 && !moves.Rests) Console.WriteLine("  the bar never rests");
            }
            // "row=F5" is the row of consoles at the top, with that name for its button. "row=pad" shows the button of a controller.
            if (shot.Split(':').FirstOrDefault(q => q.StartsWith("row="))?[4..] is { } button)
            {
                var unit = h / 1080f;
                var line = Browse.Consoles(shelf, place);
                var row = new Dock(line, button == "pad" ? VibeCast.Core.PadStyle.Xbox : null, button is "pad" or "" ? null : button);
                DockMotion.Sheet Paint(Size size, Visual v) { var (sw, sh) = ((int)Math.Ceiling(size.Width * unit), (int)Math.Ceiling(size.Height * unit)); return new(r.Words(Ink.Pixels(v, sw, sh), sw, sh), 1); }
                var moves = new DockMotion();
                moves.Show(row, line.At);
                moves.Draw(panels, Paint(row.Size, row.Paint(unit)), Paint(row.IconsSize, row.Icons(unit)), Paint(new(Dock.NameWide, Dock.NameHigh), Dock.Name(line.Now.Name, unit)), Bar.Light(world.Room.To), 1, w / 2f, unit, w, h);
            }
            r.Draw(target.Target, w, h, 1, eye, world.Screen(), world.Dark, things, motes, panels, glass, false, 80, world.Time, world.Room, 1, world.Dim);
            var (every, none) = (new List<Thing>(), new List<Mote>());
            while (r.Curious(world.Room)) { world.Show(every, none, true); r.Reflect(every, world.Room); }
            world.Show(things, motes, look is not null);
            // ROOM_IN shows the labels while they come in, from 0 to 1.
            if (Environment.GetEnvironmentVariable("ROOM_IN") is { } part)
                for (var i = 0; i < things.Count; i++) if (things[i].Front >= Renderer.FrontSlots) things[i] = things[i] with { FrontIn = float.Parse(part), Was = things.First(t => t.Front >= 0).Front };
            for (var i = 0; i < 6; i++) r.Draw(target.Target, w, h, 1, eye, world.Screen(), world.Dark, things, motes, panels, glass, false, 80, world.Time, world.Room, 1, world.Dim);
            if (Environment.GetEnvironmentVariable("ROOM_RUNS") is { } runs) for (var i = 0; i < int.Parse(runs); i++) { r.Draw(target.Target, w, h, 1, eye, world.Screen(), world.Dark, things, motes, panels, glass, false, 80, world.Time, world.Room, 1, world.Dim); context!.Flush(); }
            context!.CopyResource(read, target.Texture);
            var map = context.Map(read, 0, MapMode.Read);
            var bytes = new byte[w * h * 4];
            for (var y = 0; y < h; y++) new ReadOnlySpan<byte>((byte*)map.DataPointer + y * map.RowPitch, w * 4).CopyTo(bytes.AsSpan(y * w * 4));
            context.Unmap(read, 0);
            if (world.Z >= 1 && !panels.Any())
            {
                // Now it has to be the picture itself, point for point.
                var (gw, left, most, sum) = (h * 4 / 3, (w - h * 4 / 3) / 2, 0, 0L);
                for (var y = 0; y < h; y++)
                    for (var x = 0; x < gw; x++)
                        for (var c = 0; c < 3; c++) { var d = Math.Abs(bytes[(y * w + left + x) * 4 + c] - meant[(y * gw + x) * 4 + c]); most = Math.Max(most, d); sum += d; }
                Console.WriteLine($"  against the picture itself: at most {most} of 255 away, {(double)sum / (gw * h * 3):0.000} on average");
            }
            var file = Path.Combine(folder, shot.Replace(':', '_').Replace('=', '_').Replace(',', ' ') + ".png");
            using (var f = File.Create(file)) { var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, bytes, w * 4))); png.Save(f); }
            Console.WriteLine($"{Path.GetFileName(file)}: {place.Game.Title}, {things.Count} things, {r.Took:0.00} ms on the graphics card");
        }
    }

    private static Task<BitmapSource?> Fetch(Game g, string kept) => Papers.Cover(g) is { } url
        ? Fetch(url, Path.Combine(kept, $"{g.Console.Id}-{g.Id}.png"), 640) : Task.FromResult<BitmapSource?>(null);

    private static async Task<BitmapSource?> Fetch(string url, string file, int width)
    {
        if (!File.Exists(file))
            try
            {
                // The box and its spine may ask for the same picture at once.
                var part = $"{file}.{Guid.NewGuid():N}";
                byte[] all;
                // Of the two addresses of the scans, the second one mostly answers.
                if (Papers.IsMade(url)) all = Papers.ReadMade(url)!;
                else try { all = await Client.GetByteArrayAsync(Stickers.Other(url)).ConfigureAwait(false); } catch (HttpRequestException) when (Stickers.Other(url) != url) { all = await Client.GetByteArrayAsync(url).ConfigureAwait(false); }
                await File.WriteAllBytesAsync(part, all).ConfigureAwait(false);
                File.Move(part, file, true);
            }
            catch (HttpRequestException) { return null; }
        var bytes = await File.ReadAllBytesAsync(file).ConfigureAwait(false);
        var b = new BitmapImage();
        b.BeginInit();
        (b.CacheOption, b.CreateOptions, b.StreamSource) = (BitmapCacheOption.OnLoad, BitmapCreateOptions.IgnoreColorProfile, new MemoryStream(bytes));
        if (width > 0) b.DecodePixelWidth = width;
        b.EndInit();
        b.Freeze();
        return b;
    }

    /// <summary>Something bright and colourful in place of a game.</summary>
    private static unsafe ID3D11ShaderResourceView Pretend(ID3D11Device device, ID3D11DeviceContext context, int w, int h, out byte[] meant)
    {
        meant = new byte[w * h * 4];
        var p = new Half[w * h * 4];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var (cx, cy) = (x / 32, y / 32);
                var sky = new Vector3(0.10f, 0.28f, 0.85f) * (1 - y / 1400f);
                if ((cx * 7 + cy * 13) % 11 == 0 && cy < 14) sky = new(0.9f);
                if (cy > 17) sky = (cx + cy) % 2 == 0 ? new(0.55f, 0.22f, 0.05f) : new(0.10f, 0.55f, 0.08f);
                if (cx is > 12 and < 16 && cy is > 13 and < 18) sky = new(0.9f, 0.06f, 0.04f);
                sky *= y % 5 < 4 ? 1.1f : 0.25f;
                // The stripes of a tube, each in one colour.
                sky *= (x % 3) switch { 0 => new Vector3(1.6f, 0.4f, 0.4f), 1 => new(0.4f, 1.6f, 0.4f), _ => new(0.4f, 0.4f, 1.6f) };
                for (var c = 0; c < 3; c++) meant[(y * w + x) * 4 + 2 - c] = (byte)(MathF.Pow(Math.Clamp(sky[c], 0, 1), 1 / 2.2f) * 255 + 0.5f);
                for (var c = 0; c < 3; c++) p[(y * w + x) * 4 + c] = (Half)sky[c];
                p[(y * w + x) * 4 + 3] = (Half)1;
            }
        var t = device.CreateTexture2D(new Texture2DDescription(Format.R16G16B16A16_Float, (uint)w, (uint)h, 1, 0, BindFlags.RenderTarget | BindFlags.ShaderResource, miscFlags: ResourceOptionFlags.GenerateMips));
        fixed (Half* q = p) context.UpdateSubresource(t, 0, null, (nint)q, (uint)w * 8, 0);
        var v = device.CreateShaderResourceView(t);
        context.GenerateMips(v);
        return v;
    }
}
