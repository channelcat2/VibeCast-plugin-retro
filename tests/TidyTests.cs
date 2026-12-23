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
