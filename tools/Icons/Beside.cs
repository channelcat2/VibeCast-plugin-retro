using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast;
using VibeCast.Retro;
using VibeCast.Retro.Far;
using VibeCast.Retro.Room;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

/// <summary>Pictures of the consoles beside the characters of a shared game, without a game and without a window.</summary>
internal static class Beside
{
    public static unsafe void Draw(string folder, string[] only)
    {
        D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, [FeatureLevel.Level_11_0], out ID3D11Device? device, out ID3D11DeviceContext? context).CheckError();
        using var painter = new ShowpiecePainter(device!, context!);
        using var people = new AvatarPainter(device!.NativePointer, context!.NativePointer);
        string[] ids = only.Length > 0 ? only : [.. Kit.All.Keys];
        var plain = new Words(new byte[4], 1, 1);
        using var hint = new Hint(device, plain);
        using var cords = new CordPainter(device);

        // As in the room, where it is made ahead: what is left when a game starts.
        if (Environment.GetEnvironmentVariable("BESIDE_AHEAD") == "1") Task.WaitAll([.. ids.Select(id => PadSketch.Ahead(GameSystem.Of(id)!))]);

        // The controllers in their hands, large.
        const int near = 520, row = 5;
        using (var sheet = Target(near * row, near * ((ids.Length + row - 1) / row)))
        {
            context.ClearRenderTargetView(sheet.View, new(0.2f, 0.2f, 0.23f, 1));
            for (var i = 0; i < ids.Length; i++)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var pad = PadSketch.InHand(GameSystem.Of(ids[i])!);
                var plan = clock.ElapsedMilliseconds;
                var who = new Avatar(Avatar.All[i % Avatar.All.Count].Id, i) { Act = AvatarAct.Play, Pad = pad };
                AvatarPainter.Warm(who.Id, who.Pad).Wait();
                Console.WriteLine($"{ids[i]} in hand: {plan} ms, with its shape {clock.ElapsedMilliseconds} ms");
                var shot = new AvatarShot(who, 0, 0, 1100, 1100, AvatarFrame.Bust, 0, 0.35f);
                for (var t = 0; t < 40; t++) people.Draw([shot], 1100, 1100, t / 30.0);
                hint.Begin(context, sheet.View);
                hint.Put(context, people.Picture, 1100, 1100, i % row * near, i / row * near, new(290, 500, near, near), false, 80);
                hint.End(context);
            }
            Save(sheet, Path.Combine(folder, "held.png"));
        }

        // Each beside a character with its controller, twice as large as on a screen of 1080 lines, on black and on grey.
        const int wide = 480, high = 300, across = 7;
        var (w, h) = (wide * across, high * ((ids.Length + across - 1) / across));
        using (var sheet = Target(w, h))
        {
            context.ClearRenderTargetView(sheet.View, new(0.01f, 0.01f, 0.012f, 1));
            for (var i = 0; i < ids.Length; i++)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var piece = Showpiece.Of(ids[i]).Result!;
                Console.WriteLine($"{ids[i]}: {piece.Order.Length / 3} triangles in {clock.ElapsedMilliseconds} ms");
                var who = new Avatar(Avatar.All[i % Avatar.All.Count].Id, i) { Act = AvatarAct.Play, Pad = PadSketch.InHand(GameSystem.Of(ids[i])!) };
                AvatarPainter.Warm(who.Id, who.Pad).Wait();
                // Every second one sits at the right.
                var right = i % 2 == 1;
                var (x, y) = (i % across * wide + (right ? wide - 20 - 212 : 20), (i / across + 1) * high - 216 - 52);
                var shot = new AvatarShot(who, 0, 0, 212, 216, AvatarFrame.Bust, right ? 0.3f : -0.3f, 0.35f);
                // Those of the lower rows push their stick, for the cable has to follow.
                if (i >= across) who.Press(0, i % 4 < 2 ? 1 : -1, i % 3 - 1, 0, 0);
                for (var t = 0; t < 40; t++) people.Draw([shot], 212, 216, t / 30.0);
                var pose = new GearPose(ids[i], right ? x + 212 - 322 : x + 322, h - (i / across + 1) * high + 54, 2 * (float)Crowd.GearWide, Lands: true);
                painter.Draw(pose, 1);
                hint.Begin(context, sheet.View);
                hint.Put(context, people.Picture, 212, 216, x, y, new(0, 0, 212, 216), false, 80);
                painter.Put(hint, pose, h, 0, false, 80);
                hint.End(context);
                if (ShowpiecePainter.Port(pose, h, 0) is not { } port || AvatarPainter.Cord(shot) is not var (end, way)) continue;
                var pad = new Tip(end + new System.Numerics.Vector2(x, y), way);
                cords.Draw(context, sheet.View, Cord.Between(port, pad, h - pose.Up, 2, 1), 1, false, 80);
            }
            Save(sheet, Path.Combine(folder, "beside.png"));
        }

        // How it goes over, picture after picture.
        const int sw = 960, sh = 540, many = 4;
        using var game = device.CreateTexture2D(new Texture2DDescription(Format.R16G16B16A16_Float, 720, 540, 1, 0, BindFlags.ShaderResource | BindFlags.RenderTarget, miscFlags: ResourceOptionFlags.GenerateMips));
        using var gameTarget = device.CreateRenderTargetView(game);
        using var gameView = device.CreateShaderResourceView(game);
        context.ClearRenderTargetView(gameTarget, new(0.10f, 0.35f, 0.16f, 1));
        context.GenerateMips(gameView);
        foreach (var id in only.Length > 0 ? only : ["n64"])
        {
            Avatar One(string of, int colour) => new(of, colour) { Act = AvatarAct.Idle, Pad = PadSketch.InHand(GameSystem.Of(id)!) };
            var (a, b) = (One("fox", 1), One("cat", 4));
            Task.WaitAll(AvatarPainter.Warm("fox", a.Pad), AvatarPainter.Warm("cat", b.Pad), ShowpiecePainter.Ready(id));
            var passing = new Passing(a, b, Colors.Orange, Colors.DeepSkyBlue, plain, id);
            using var over = new PassingPainter(device, context, passing);
            using var one = Target(sw, sh);
            using var all = Target(sw * many, sh * 4);
            var landed = false;
            for (var i = 0; i < many * 4; i++)
            {
                var at = passing.Since + 0.15 + i * 0.16;
                while (Entrance.Now < at) { over.Prepare(sw, sh, 120); Thread.Sleep(8); }
                if (!landed && Entrance.Now > passing.Since + 1.3) { landed = true; passing.Land(); }
                over.Prepare(sw, sh, 120);
                context.ClearRenderTargetView(one.View, new(0, 0, 0, 1));
                over.Draw(context, one.View, sw, sh, (gameView, 120, 0, 720, 540), false, 80);
                context.CopySubresourceRegion(all.Picture, 0, (uint)(i % many * sw), (uint)(i / many * sh), 0, one.Picture, 0);
            }
            Save(all, Path.Combine(folder, $"over-{id}.png"));
        }

        Sheet Target(int width, int height)
        {
            var t = device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)width, (uint)height, 1, 1, BindFlags.RenderTarget));
            return new(t, device.CreateRenderTargetView(t), width, height);
        }
        void Save(Sheet s, string file)
        {
            using var read = device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)s.Width, (uint)s.Height, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
            context.CopyResource(read, s.Picture);
            var map = context.Map(read, 0, MapMode.Read);
            var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(BitmapSource.Create(s.Width, s.Height, 96, 96, PixelFormats.Bgr32, null, map.DataPointer, (int)map.RowPitch * s.Height, (int)map.RowPitch)) } };
            using (var f = File.Create(file)) png.Save(f);
            context.Unmap(read, 0);
        }
    }

    private sealed record Sheet(ID3D11Texture2D Picture, ID3D11RenderTargetView View, int Width, int Height) : IDisposable { public void Dispose() { View.Dispose(); Picture.Dispose(); } }
}
