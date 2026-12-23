namespace VibeCast.Retro;

/// <summary>
/// The turns in which pictures go to the screen. Windows gives one back for each picture that was shown, whether one was taken for it or not. So a
/// picture that is shown without taking one leaves a turn too many, for good: from then on one more picture always stands in line, and the game
/// answers a picture later. A few of those, and everything that is pressed is seen 50 ms later, also in the next games on the same screen.
/// So here every picture takes exactly one.
/// </summary>
/// <param name="wait">Waits for a turn for so many ms at most, and says whether there was one.</param>
internal sealed class Turns(Func<uint, bool> wait)
{
    /// <summary>In ms. When the screen is off or the window can't be seen, none may come.</summary>
    private const uint Patience = 100;
    private bool _has;
    private int _owed; // Pictures that were shown without a turn, since none came in time. Theirs come later.
    private int _slow, _calm;
    private int _pause = 600;

    /// <summary>How often a line had to be ended.</summary>
    public int Ended { get; private set; }

    /// <summary>Waits for the turn of the next picture. Once is enough for each.</summary>
    public void Take()
    {
        if (_has) return;
        _has = true;
        if (!wait(Patience)) { _owed++; return; }
        // The late ones are taken away, or there would be a line. That holds up one picture, once.
        while (_owed > 0) _owed = wait(Patience / 2) ? _owed - 1 : 0; // What does not come now never will: nobody could see those pictures.
    }

    /// <summary>A picture was shown.</summary>
    public void Used() => _has = false;

    /// <summary>Fewer pictures than before may wait, so that many turns are gone.</summary>
    public void Drop(int turns) { for (; turns > 0; turns--) if (!wait(Patience)) _owed++; }

    /// <summary>
    /// Whatever else may bring a line about: when pictures take far longer to the screen than one alone needs, again and again, all turns are taken, until
    /// nothing is under way. If that doesn't help, something else is slow, and it is tried ever more seldom.
    /// </summary>
    public void Watch(double took, double period)
    {
        if (_calm > 0) { _calm--; return; }
        _slow = took > period * 2.4 ? _slow + 1 : 0;
        if (_slow < 30) return;
        for (var i = 0; i < 16 && wait(Patience / 2); i++) { }
        (_has, _owed, _slow, _calm) = (true, 0, 0, _pause);
        _pause = Math.Min(_pause * 4, 1 << 20);
        Ended++;
    }
}
