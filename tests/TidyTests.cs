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

    /// <summary>Only the room for more is gone.</summary>
    [Fact]
    public void AFinishedShapeStaysAsItIs()
    {
        var m = new Mesh().Block(default, new(1, 1, 1), 0.1f, Matter.Decal);
        var (points, corners) = (m.Vertices.ToArray(), m.Indices.ToArray());
        m.Trim();
        Assert.Equal(points.Length, m.Vertices.Capacity);
        Assert.Equal(corners, m.Indices);
        Assert.Equal(MemoryMarshal.AsBytes(points.AsSpan()).ToArray(), MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(m.Vertices)).ToArray());
    }
}
