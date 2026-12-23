using Xunit;

namespace VibeCast.Retro.Tests;

public class MannersTests
{
    /// <summary>A line that sends one thing after the other, a film among them, with time that is only counted.</summary>
    private sealed class Wire
    {
        public long Now = 1000;
        /// <summary>Bytes a second it can send, and those a film takes of them.</summary>
        public double Line, Film;
        /// <summary>How long the way is without anything on it, in milliseconds, and how much that changes by itself.</summary>
        public int Way = 15, Shaky;
        public double Waits;
        public Manners Copy;
        public long Sent;
        public List<double> Delays { get; } = [];
        private long _next, _ask;
        private readonly Random _random = new(5);
        public Wire(double line, double film, double start) { (Line, Film) = (line, film); Copy = new(start, () => Now); }
        private readonly Queue<(long At, int Ms)> _answers = new();
        public void Go(int seconds)
        {
            (Sent, var end) = (0, Now + seconds * 1000L);
            Delays.Clear();
            for (; Now < end; Now++)
            {
                Waits = Math.Clamp(Waits + (Film - Line) / 1000, 0, Line / 2);
                // Nothing more is taken once half a second of it waits.
                while (Now >= _next && Waits < Line / 2 * 0.95) { var n = Copy.Piece; Waits += n; Sent += n; _next = Now + Copy.After(n); if (_next == Now) break; }
                var late = Waits * 1000 / Line;
                Delays.Add(late);
                // The next is only asked for when the last was answered.
                if (Now >= _ask) { var ms = Way + (int)late + _random.Next(Shaky + 1); _answers.Enqueue((Now + ms, ms)); _ask = Now + Math.Max(500, ms); }
                while (_answers.TryPeek(out var a) && a.At <= Now) { _answers.Dequeue(); Copy.Heard(a.Ms); if (Copy.Unsure) _ask = Now + 50; }
            }
        }
        public double Share(double seconds) => Sent / seconds / (Line - Film);
        public double Slowest(double part) => Delays.Order().ElementAt((int)(Delays.Count * part) - 1);
    }

    [Theory]
    [InlineData(1.25, 0.02, 0)]
    [InlineData(5, 0.1, 10)]
    [InlineData(5, 3, 25)] // The film goes the same way and needs most of it.
    [InlineData(40, 1, 5)]
    public void ACopyTakesWhatIsLeftAndNothingWaitsForIt(double line, double film, int shaky)
    {
        var wire = new Wire(line * 1e6, film * 1e6, line * 1e6 / 4) { Shaky = shaky };
        wire.Go(30);
        Assert.True(wire.Delays.Max() < 400, $"{wire.Delays.Max():0} ms at first");
        wire.Go(300);
        var share = wire.Share(300);
        Assert.True(share > 0.55, $"only {share:P0}");
        Assert.True(wire.Slowest(0.98) < 100, $"{wire.Slowest(0.98):0} ms");
        Assert.True(wire.Delays.Max() < 400, $"{wire.Delays.Max():0} ms");
    }

    [Fact]
    public void ItGivesWayWhenTheLineGetsSlowAndComesBack()
    {
        var wire = new Wire(5e6, 0.1e6, 1.25e6) { Shaky = 5 };
        wire.Go(60);
        var before = wire.Copy.Rate;
        wire.Film = 4.5e6;
        wire.Go(20);
        wire.Go(60);
        Assert.True(wire.Slowest(0.95) < 120, $"{wire.Slowest(0.95):0} ms");
        Assert.True(wire.Copy.Rate < 0.6e6, $"{wire.Copy.Rate:0}");
        wire.Film = 0.1e6;
        wire.Go(400);
        Assert.True(wire.Copy.Rate > before * 0.6, $"{wire.Copy.Rate:0} after {before:0}");
    }

    [Fact]
    public void AnAnswerThatAFilmHoldsUpLeavesItItsFairPart()
    {
        var now = 1000L;
        var copy = new Manners(1e6, () => now);
        for (var i = 0; i < 600; i++)
        {
            for (var end = now + 500; now < end;) now += Math.Max(1, copy.After(copy.Piece));
            copy.Heard(i == 0 ? 20 : 400, true);
        }
        Assert.Equal(1e6, copy.Rate);
    }

    [Fact]
    public void ALongerWayThatIsNotItsFaultDoesNotStopIt()
    {
        var wire = new Wire(5e6, 0.1e6, 1.25e6) { Shaky = 5 };
        wire.Go(60);
        wire.Way = 120;
        wire.Go(20);
        wire.Go(300);
        Assert.True(wire.Share(300) > 0.4, $"only {wire.Share(300):P0}");
        Assert.True(wire.Copy.Rate >= Manners.Least);
    }
}
