using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using VibeCast.Retro.Room;
using Xunit;

namespace VibeCast.Retro.Tests;

public class TidyTests
{
    [Fact]
    public void OnlyAComputerThatHasPromisedNearlyAllItsMemoryIsShort()
    {
        Assert.True(Tidy.Short((19_170, 19_965)));
        Assert.False(Tidy.Short((71_000, 118_418)));
        Assert.False(Tidy.Short(default)); // Windows did not say.
    }

    [Theory]
    [InlineData(70, 60_000, 60_000, 1e9, false)] // There is plenty.
    [InlineData(85, 1_600, 1_600, 1e9, false)] // The menu has only just come up.
    [InlineData(85, 11_000, 300, 1e9, false)] // Somebody moves in it.
    [InlineData(85, 11_000, 2_000, 1e9, true)]
    [InlineData(85, 11_000, 2_000, 300_000, false)] // It was done five minutes ago.
    [InlineData(97, 1_600, 1_600, 1e9, true)] // Programs are about to crash.
    [InlineData(97, 2_000, 300, 1e9, false)]
    [InlineData(97, 6_000, 300, 1e9, true)]
    [InlineData(97, 6_000, 6_000, 30_000, false)]
    public void EverythingStandsStillOnlyWhileNobodyMovesInTheMenu(long used, double paused, double idle, double since, bool now) =>
        Assert.Equal(now, Tidy.Thorough((used, 100), paused, idle, since));

    [Fact]
    public void ALargeDiskKeepsMorePictures()
    {
        Assert.Equal(4L << 30, ArtShelf.Most(20L << 30));
        Assert.Equal(20L << 30, ArtShelf.Most(200L << 30));
        Assert.Equal(24L << 30, ArtShelf.Most(4000L << 30));
    }

    /// <summary>What is let go is made again, and whoever is still using it keeps it.</summary>
    [Fact]
    public async Task ShapesThatWereLetGoAreMadeAgain()
    {
        var first = await Models.Ready(Skin.Of("drive"));
        Models.Let(() => true);
        Assert.Same(first, await Models.Ready(Skin.Of("drive")));
        Models.Let(() => false);
        var second = await Models.Ready(Skin.Of("drive"));
        Assert.NotSame(first, second);
        // Also the other looks, which nobody had asked for yet.
        await Task.Run(() => AllModels.Merge(first)).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.All(Skins.All, s => Assert.True(first.Has(s)));
    }

    /// <summary>The thread that made them waits for whoever uses them, and must not be what keeps them. It looks every five seconds.</summary>
    [Fact]
    public async Task ShapesThatNobodyUsesDoNotStay()
    {
        var made = await Task.Run(Made);
        await Task.Delay(6000);
        for (var i = 0; i < 10 && made.TryGetTarget(out _); i++) { await Task.Delay(100); GC.Collect(); GC.WaitForPendingFinalizers(); }
        Assert.False(made.TryGetTarget(out _));

        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference<Models> Made()
        {
            Models.Let(() => false);
            var made = new WeakReference<Models>(Models.Ready(Skin.Of("drive")).GetAwaiter().GetResult());
            Models.Let(() => false);
            return made;
        }
    }

    /// <summary>It takes less room, and is the same for whoever looks at it.</summary>
    [Fact]
    public void AFinishedShapeStaysAsItIs()
    {
        var m = new Mesh().Block(default, new(1, 1, 1), 0.1f, Matter.Decal);
        var (points, corners) = (m.Vertices.ToArray(), m.Indices.ToArray());
        Assert.Same(m, m.Press().Press());
        Assert.Equal((points.Length, corners.Length), m.Count);
        Assert.Equal(corners, m.Indices);
        Assert.Equal(MemoryMarshal.AsBytes(points.AsSpan()).ToArray(), MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(m.Vertices)).ToArray());
        Assert.Equal((0, 0), new Mesh().Press().Count);
        Assert.Empty(new Mesh().Press().Vertices);
    }

    [Fact]
    public unsafe void WritingThatIsKeptInStripsStaysAsItIs()
    {
        var (whole, size) = (new uint[512 * 512], 512);
        var chance = new Random(1);
        for (var i = 0; i < 40_000; i++) whole[chance.Next(whole.Length / 2)] = (uint)chance.Next();
        var strips = new Strips(size, [.. Enumerable.Range(0, size / Strips.High).Select(i => Pressed.Of<uint>(whole.AsSpan(i * Strips.High * size, Strips.High * size)))]);
        var back = new uint[whole.Length];
        fixed (uint* p = back) strips.CopyTo((byte*)p);
        Assert.Equal(whole, back);
        Assert.InRange(strips.Bytes, 1, whole.Length * 2);
    }
}
