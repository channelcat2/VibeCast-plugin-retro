using Xunit;

namespace VibeCast.Retro.Tests;

public class TurnsTests
{
    /// <summary>A screen that takes a picture every 16 ms and gives a turn back for each, as Windows does.</summary>
    private sealed class Screen
    {
        public const int Period = 16;
        private int _free = 1, _time, _next;
        public int Waiting { get; private set; }
        /// <summary>It is off, and takes nothing.</summary>
        public bool Off;
        /// <summary>It is off, and forgets what it is given.</summary>
        public bool Blind;

        public bool Wait(uint ms)
        {
            for (var until = _time + (int)ms; ; Pass(1))
            {
                if (_free > 0) { _free--; return true; }
                if (_time >= until) return false;
            }
        }

        public void Pass(int ms)
        {
            for (; ms > 0; ms--)
                if (++_time >= _next && !Off && Waiting > 0) { (Waiting, _free, _next) = (Waiting - 1, _free + 1, _time + Period); }
        }

        /// <summary>No more than three find room, as with the pictures of a chain. The next one is held up.</summary>
        public void Show() { while (Waiting >= 3) Pass(1); if (!Blind) Waiting++; }
    }

    private static int Play(Screen s, Turns t, int pictures)
    {
        var most = 0;
        for (var i = 0; i < pictures; i++)
        {
            t.Take();
            if (i > pictures / 2) most = Math.Max(most, s.Waiting);
            s.Pass(5);
            Show(s, t);
        }
        return most;
    }
    private static void Show(Screen s, Turns t) { t.Take(); s.Show(); t.Used(); }

    [Fact]
    public void PicturesShownWithoutWaitingLeaveNoLine()
    {
        var s = new Screen();
        var t = new Turns(s.Wait);
        Assert.Equal(0, Play(s, t, 60));
        for (var i = 0; i < 10; i++) { Show(s, t); s.Pass(100); } // The still picture behind a menu.
        Assert.Equal(0, Play(s, t, 60));
        for (var i = 0; i < 10; i++) { t.Take(); s.Pass(100); } // And turns that nobody uses.
        Assert.Equal(0, Play(s, t, 60));
    }

    [Fact]
    public void AScreenThatWasOffLeavesNoLine()
    {
        var s = new Screen();
        var t = new Turns(s.Wait);
        Play(s, t, 60);
        s.Off = true;
        for (var i = 0; i < 2; i++) Show(s, t);
        s.Off = false;
        Assert.Equal(0, Play(s, t, 60));

        s.Blind = true;
        for (var i = 0; i < 20; i++) Show(s, t);
        s.Blind = false;
        Assert.Equal(0, Play(s, t, 60));
        Assert.Equal(0, t.Ended);
    }

    [Fact]
    public void ALineFromElsewhereIsEnded()
    {
        var s = new Screen();
        var t = new Turns(s.Wait);
        Play(s, t, 10);
        for (var i = 0; i < 2; i++) { s.Show(); s.Pass(100); } // Somebody who knows nothing of turns.
        Assert.True(Play(s, t, 60) > 0);
        for (var i = 0; i < 40; i++) { t.Take(); t.Watch(s.Waiting > 0 ? 0.075 : 0.024, 1 / 60.0); Show(s, t); s.Pass(5); }
        Assert.Equal(1, t.Ended);
        Assert.Equal(0, Play(s, t, 60));
    }

    [Fact]
    public void WhatEndsNoLineIsTriedSeldom()
    {
        var s = new Screen();
        var t = new Turns(s.Wait);
        for (var i = 0; i < 60 * 60 * 10; i++) { t.Take(); t.Watch(0.075, 1 / 60.0); Show(s, t); }
        Assert.InRange(t.Ended, 1, 4);
    }

    [Fact]
    public void FewerMayWait()
    {
        var s = new Screen();
        var t = new Turns(s.Wait);
        s.Show(); s.Pass(50); // Two may.
        for (var i = 0; i < 30; i++) Show(s, t);
        t.Drop(1);
        Assert.Equal(0, Play(s, t, 60));
    }
}
