using Xunit;
using VibeCast.Retro.Far;
using Vortice.Direct3D;
using Vortice.Direct3D11;

namespace VibeCast.Retro.Tests;

/// <summary>The people of a shared game as characters with the controller of its console.</summary>
public class HandsTests
{
    [Fact]
    public void ACharacterPlaysWithTheControllerOfEachConsole()
    {
        D3D11.D3D11CreateDevice(null, DriverType.Warp, DeviceCreationFlags.BgraSupport, [FeatureLevel.Level_11_0], out ID3D11Device? device, out ID3D11DeviceContext? context).CheckError();
        using var painter = new AvatarPainter(device!.NativePointer, context!.NativePointer);
        var shots = new List<AvatarShot>();
        foreach (var (console, i) in GameSystem.All.Select((c, i) => (c, i)))
        {
            var who = new Avatar(Avatar.All[i % Avatar.All.Count].Id, i) { Act = AvatarAct.Play, Pad = PadSketch.InHand(console) };
            who.Press(-1, 1, -1, -1, 1); // Everything at once.
            shots.Add(new(who, i * 48, 0, 48, 48, AvatarFrame.Bust));
        }
        var made = false;
        for (var t = 0; t < 600 && !made; t++) { made = painter.Draw(shots, shots.Count * 48, 48, t / 60.0); if (!made) Thread.Sleep(50); }
        Assert.True(made);
        Assert.NotEqual(0, painter.Picture);
        context.Dispose();
        device.Dispose();
    }

    /// <summary>Made ahead by several at once, each controller is there and stays the same one.</summary>
    [Fact]
    public async Task ControllersAreMadeAheadOfAGame()
    {
        await AvatarPainter.Warm("fox");
        await Task.WhenAll(GameSystem.All.Concat(GameSystem.All).Select(PadSketch.Ahead));
        foreach (var console in GameSystem.All)
        {
            var pad = PadSketch.InHand(console);
            Assert.Same(pad, PadSketch.InHand(console));
            Assert.True(AvatarPainter.Made(new("fox", 0) { Pad = pad }), console.Id);
        }
    }

    [Fact]
    public void EveryCharacterHasAnIconForOlderVersions()
    {
        Assert.All(Avatar.All, a => Assert.Contains(Faces.Near(a.Id), Faces.All));
        Assert.All(Faces.All, f => Assert.Equal(f, Avatar.IdOf(null, f)));
        Assert.Equal("koala", Avatar.IdOf("koala:hat", "bear"));
        Assert.Equal("bear", Avatar.IdOf("from-a-newer-version", "bear"));
        Assert.Contains(Avatar.IdOf(null, ""), Avatar.All.Select(a => a.Id));
    }
}
