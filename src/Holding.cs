namespace VibeCast.Retro;

/// <summary>How a box or a booklet is held right now, for whatever draws it.</summary>
/// <param name="Reading">The manual is wanted, not the box.</param>
/// <param name="Quarter">How many quarter turns the box has made: 0 is its front, 1 its spine, 2 its back. It goes on past 4, so that it always turns the short way.</param>
/// <param name="Tilt">From -1, its top comes nearer, to 1.</param>
/// <param name="X">What is looked at from near by, from -1 at the left to 1.</param>
/// <param name="Y">The same from -1 at the bottom to 1.</param>
/// <param name="Leaf">How many leaves of the manual lie at the left.</param>
/// <param name="Pages">0 until the manual is there.</param>
/// <param name="Shape">The width of a page by its height.</param>
/// <param name="Got">How much of the manual has come in, to 1, while it is being loaded.</param>
internal readonly record struct Hands(bool Reading, int Quarter, float Tilt, bool Near, float X, float Y, int Leaf, int Pages, float Shape, float Got = 0)
{
    /// <summary>The cartridge or the disc is wanted, out of its box. The tilt is about that then.</summary>
    public bool Loose { get; init; }
    /// <summary>How many quarter turns that has made, counted as those of the box are.</summary>
    public int Spin { get; init; }
    /// <summary>The box is open, so that one can look into it.</summary>
    public bool Open { get; init; }
    /// <summary>The game has a manual, which is seen in there then.</summary>
    public bool Manual { get; init; }
    /// <summary>The metal shutter of the disk is held open.</summary>
    public bool Slid { get; init; }
}

/// <summary>What of a game somebody wants to look at.</summary>
internal enum Wish { Box, Manual, Game }

/// <summary>What there is to be seen of a cartridge or a disc: its narrow sides too, and its contacts from below. A disc has only two sides.</summary>
/// <param name="Slides">A disk with a shutter that can be slid open.</param>
internal readonly record struct Medium(bool Flat, bool Contacts, bool Slides = false);

/// <summary>
/// What the buttons do with a box in the hand and with its manual. The same in the game room and on the ordinary pages, and with nothing about how
/// either looks.
/// </summary>
internal sealed class Holding(Wish what, Medium kind = default)
{
    /// <summary>What came of a press.</summary>
    internal enum Did { Nothing, Moved, Turned, Leafed, Manual, Shut, Taken, Lid, Slid, Away }

    public readonly Wish What = what;
    /// <summary>The manual was asked for alone, so there is no box to go back to.</summary>
    public readonly bool Alone = what == Wish.Manual;
    public bool Reading { get; private set; } = what == Wish.Manual;
    /// <summary>The cartridge or the disc is out of its box.</summary>
    public bool Loose { get; private set; } = what == Wish.Game;
    /// <summary>It was asked for by itself.</summary>
    public readonly bool Direct = what == Wish.Game;
    /// <summary>How it has turned.</summary>
    public int Spin { get; private set; }
    /// <summary>What is held has a shutter, and that is open for as long as the button is held.</summary>
    public bool Slides => Loose && kind.Slides;
    public bool Slid { get; private set; }
    public int Quarter { get; private set; }
    public int Tilt { get; private set; }
    public bool Near { get; private set; }
    public int X { get; private set; }
    public int Y { get; private set; }
    public int Leaf { get; private set; }
    public int Pages { get; private set; }
    public double Shape { get; private set; } = 0.7;
    /// <summary>The box can be opened where it is shown now, and it is open.</summary>
    public bool Opens { get; init; }
    public bool Open { get; private set; }
    /// <summary>The game has a manual.</summary>
    public bool Manual;
    /// <summary>How much of the manual has come in, and whether it takes so long that somebody would wonder.</summary>
    public double Got;
    public bool Slow;
    /// <summary>How wide the screen is by its height.</summary>
    public double Aspect = 16 / 9.0;

    /// <summary>So many leaves can lie at the left.</summary>
    public int Last => Pages / 2;
    /// <summary>The page at the left and the one at the right, from 0. Null where there is none.</summary>
    public (int? Left, int? Right) Seen => (Leaf > 0 ? Leaf * 2 - 1 : null, Leaf * 2 < Pages ? Leaf * 2 : null);
    private bool Both => Seen is { Left: not null, Right: not null };
    /// <summary>From near by, not the whole height of a page is seen.</summary>
    private bool Tall => Sight.Of(Shape * 2, 1, Shape, Aspect).Tall;

    public Hands Now => new(Reading, Quarter, Near ? 0 : Tilt, Near, Reading ? Near && Both ? X : 0 : Near ? X : 0, Near ? Y : 0, Leaf, Pages, (float)Shape, (float)Got) { Loose = Loose, Spin = Spin, Open = Open, Manual = Manual, Slid = Slid };

    /// <summary>The manual is there.</summary>
    /// <param name="from">Where it was open the last time. It counts when nobody has turned a page yet.</param>
    public void Bring(int pages, double shape, int from = 0) => (Pages, Shape, Leaf) = (pages, shape, Math.Clamp(Leaf > 0 ? Leaf : from, 0, pages / 2));
    /// <summary>It can't be had: the box is held again.</summary>
    public void Without() => (Reading, Near, Got, Slow) = (false, false, 0, false);

    /// <summary>Such as "Page 4 and 5 of 28".</summary>
    public string Said => Seen switch
    {
        _ when Pages == 0 => "",
        (null, _) => "Front", (_, null) => "Back",
        (var l, var r) => $"Page {l + 1} and {r + 1} of {Pages}",
    };

    public Did Press(Nav key)
    {
        if (key == Nav.Stop) return Did.Away;
        // The other one comes out while this goes in, also before it was all the way there.
        if (Reading && !Alone && key is (Nav.PlayPause or Nav.Play)) { Front(); (Reading, Loose, Got, Slow) = (false, true, 0, false); return Did.Taken; }
        if (Reading && Pages == 0) return key == Nav.Back ? Close() : Did.Nothing;
        if (key == Nav.Select) { Near = !Near; (X, Y) = Reading ? (Both ? -1 : 0, 1) : (0, 0); return Did.Moved; }
        if (key == Nav.Back && Near) { Near = false; return Did.Moved; }
        return Reading ? Read(key) : Loose ? Turn(key) : Turned(key);
    }

    /// <summary>
    /// It is held as somebody else in the party holds theirs. Says what came of it, as a press does. The place in the manual counts once that is here, so
    /// this is said again then.
    /// </summary>
    public Did Follow(HeldThere to)
    {
        var (was, manual, loose, open, slid, leaf, turns) = (HeldThere.Of(this), Reading, Loose, Open, Slid, Leaf, (Quarter, Spin));
        (Reading, Loose, Quarter, Spin, Tilt) = (to.Reading, to.Loose && !to.Reading, to.Quarter, to.Spin, to.Tilt);
        (Open, Slid) = (Opens && to.Open, Slides && to.Slid);
        if (!Reading || Pages > 0) (Near, X, Y) = (to.Near, to.X, to.Y);
        else (Near, X, Y) = (false, 0, 0);
        if (Pages > 0) Leaf = Math.Min(to.Leaf, Last);
        if (!Reading && manual) (Got, Slow) = (0, false);
        return HeldThere.Of(this) == was ? Did.Nothing : Reading && !manual ? Did.Manual : Loose && !loose ? Did.Taken : !Reading && manual || !Loose && loose ? Did.Shut
            : Open != open ? Did.Lid : Slid != slid ? Did.Slid : Leaf != leaf ? Did.Leafed : (Quarter, Spin) != turns ? Did.Turned : Did.Moved;
    }

    /// <summary>The button is let go that holds the shutter open.</summary>
    public Did Let()
    {
        if (!Slid) return Did.Nothing;
        Slid = false;
        return Did.Slid;
    }

    private Did Close()
    {
        if (Alone) return Did.Away;
        (Reading, Near, Got, Slow) = (false, false, 0, false);
        return Did.Shut;
    }

    /// <summary>The box shows its front before anything comes out of it.</summary>
    private void Front() => (Slid, Near, X, Y, Tilt, Quarter, Spin) = (false, false, 0, 0, 0, (int)Math.Round(Quarter / 4.0) * 4, (int)Math.Round(Spin / 4.0) * 4);

    /// <summary>A press while the cartridge or the disc is held.</summary>
    private Did Turn(Nav key)
    {
        switch (key)
        {
            // Asked for by itself, all of it goes back at once.
            case Nav.Back when Direct: return Did.Away;
            case Nav.Forward when Slides && !Slid: Slid = true; return Did.Slid;
            case Nav.Back or Nav.PlayPause or Nav.Play: Front(); Loose = false; return Did.Shut;
            case Nav.Menu: Front(); (Loose, Reading) = (false, true); return Did.Manual;
            case Nav.Left or Nav.Right or Nav.PageUp or Nav.PageDown:
                var by = key is Nav.Right or Nav.PageDown ? 1 : -1;
                if (Near && key is Nav.Left or Nav.Right && Near && Spin % 2 == 0 && Math.Abs(X + by) <= 1) { X += by; return Did.Moved; }
                // Nothing is to be seen on the edge of a disc.
                Spin += kind.Flat ? 2 * by : by;
                (X, Tilt) = (Near && Spin % 2 == 0 ? -by : 0, 0);
                return Did.Turned;
            case Nav.Up or Nav.Down:
                var up = key == Nav.Up ? 1 : -1;
                if (Near) { if (Math.Abs(Y + up) > 1) return Did.Nothing; Y += up; return Did.Moved; }
                // Twice up is right from below, where its contacts are.
                if (Tilt - up > 1 || Tilt - up < (kind.Contacts ? -2 : -1)) return Did.Nothing;
                Tilt -= up;
                return Did.Moved;
            default: return Did.Nothing;
        }
    }

    private Did Turned(Nav key)
    {
        switch (key)
        {
            case Nav.Back: return Did.Away;
            case Nav.Menu: Front(); Reading = true; return Did.Manual;
            case Nav.Forward when Opens: Front(); Open = !Open; return Did.Lid;
            case Nav.PlayPause or Nav.Play: Front(); (Loose, Spin) = (true, 0); return Did.Taken;
            // The side of a box is so narrow that all of it is seen from near by too.
            case Nav.Left or Nav.Right or Nav.PageUp or Nav.PageDown:
                var by = key is Nav.Right or Nav.PageDown ? 1 : -1;
                if (Near && key is Nav.Left or Nav.Right && Near && Quarter % 2 == 0 && Math.Abs(X + by) <= 1) { X += by; return Did.Moved; }
                // An open box is turned closed.
                if (Open && Near) return Did.Nothing;
                if (Open) { Front(); Open = false; }
                Quarter += by;
                (X, Tilt) = (Near && Quarter % 2 == 0 ? -by : 0, 0);
                return Did.Turned;
            case Nav.Up or Nav.Down:
                var up = key == Nav.Up ? 1 : -1;
                if (Near) { if (Math.Abs(Y + up) > 1) return Did.Nothing; Y += up; }
                else { if (Math.Abs(Tilt - up) > 1) return Did.Nothing; Tilt -= up; }
                return Did.Moved;
            default: return Did.Nothing;
        }
    }

    private Did Read(Nav key)
    {
        switch (key)
        {
            case Nav.Back: return Close();
            case Nav.PageDown: return To(Leaf + 4, true);
            case Nav.PageUp: return To(Leaf - 4, false);
            case Nav.Right:
                if (Near && Both && X < 0) { X = 1; return Did.Moved; }
                return To(Leaf + 1, true);
            case Nav.Left:
                if (Near && Both && X > 0) { X = -1; return Did.Moved; }
                return To(Leaf - 1, false);
            // On to where one reads on: down the page, then to the top of the next one.
            case Nav.Down when Near:
                if (Tall && Y > 0) { Y = -1; return Did.Moved; }
                if (Both && X < 0) { (X, Y) = (1, 1); return Did.Moved; }
                return To(Leaf + 1, true);
            case Nav.Up when Near:
                if (Tall && Y < 0) { Y = 1; return Did.Moved; }
                if (Both && X > 0) { (X, Y) = (-1, -1); return Did.Moved; }
                if (To(Leaf - 1, false) == Did.Nothing) return Did.Nothing;
                Y = -1;
                return Did.Leafed;
            default: return Did.Nothing;
        }
    }

    private Did To(int leaf, bool on)
    {
        leaf = Math.Clamp(leaf, 0, Last);
        if (leaf == Leaf) return Did.Nothing;
        (Leaf, X, Y) = (leaf, on ? -1 : 1, 1);
        return Did.Leafed;
    }

    /// <summary>A click, from -1 to 1 from the left and from below: at the sides it turns, in the middle it goes nearer.</summary>
    public Did Click(float x, float y)
    {
        if (Math.Abs(x) < 0.34f || Reading && Pages == 0)
        {
            if (!Reading || Pages > 0 && !Near) return Press(Nav.Select);
            return Pages == 0 ? Did.Nothing : Press(Nav.Select);
        }
        return Press(x > 0 ? Nav.Right : Nav.Left);
    }
}

/// <summary>How far away something is held so that all of it is seen, and how near for reading. For an eye that sees half of <see cref="Lens"/> of the distance in height, above the words at the bottom.</summary>
internal readonly record struct Sight(float Far, float Near, bool Tall)
{
    public const float Lens = 0.315f;
    /// <summary>The part of the height that is free, and its middle, in halves of the height.</summary>
    public const float High = 0.895f, Middle = 0.085f, Wide = 0.96f;
    /// <summary>A box has some of the room around it. Its small print is read from near by.</summary>
    public const double Air = 1.2;

    /// <param name="part">As much of the width as has to be seen from near by.</param>
    /// <param name="air">How much farther away it is than it has to be. How near it comes does not depend on that.</param>
    public static Sight Of(double w, double h, double part, double aspect, double air = 1)
    {
        var far = Math.Max(h / 2 / (Lens * High), w / 2 / (Lens * aspect * Wide));
        var near = Math.Max(far / 2.1, part / 2 / (Lens * aspect * Wide));
        return new((float)(far * air), (float)near, h / 2 > Lens * near * High * 1.03);
    }
}
