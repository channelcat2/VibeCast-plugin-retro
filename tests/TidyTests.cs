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
        Assert.True(first.Has(Skin.Of("drive")) && second.Has(Skin.Of("drive")));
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
