namespace VibeCast.Retro;

/// <summary>
/// How a controller opens the menu while a game has it for itself. The button in the middle always does, and Start and Select held together. Because
/// Windows may keep the first for itself and nobody guesses the second, there is a third way that can be chosen, at first to hold Back.
/// </summary>
internal sealed class MenuButton
{
    public const string Back = "back", Trigger = "trigger", Stick = "stick", None = "none";
    public static (string Id, string Name)[] Ways { get; } = [(Back, "Hold Back"), (Trigger, "Left trigger"), (Stick, "Press the right stick"), (None, "Only Start and Select")];
    private const int Select = 1 << (int)Button.Select, Both = Select | 1 << (int)Button.Start;

    /// <summary>A button that this game needs can't open the menu, so holding Back does it there.</summary>
    public static string For(string way, GameSystem console, Pad? pad) => way switch
    {
        Trigger when console.Has(Button.L2) || pad?.Uses(Pad.LeftTrigger) == true => Back,
        Stick when console.Has(Button.R3) && console.Id != "n64" || pad?.Uses(Pad.OtherIn) == true => Back,
        Trigger or Stick when pad?.Known == false => Back,
        _ => way,
    };

    /// <summary>What to do, in words, for a controller or the keyboard.</summary>
    public static string Say(string way, GameSystem console, Pad? pad) => pad is null ? console.Computer && InHand.With is not VibeCast.Core.Hand.Remote ? "Hold Esc for the menu" : $"Press {InHand.Name(Nav.Back)} for the menu" : For(way, console, pad) switch
    {
        Back => $"Hold {(pad.Known ? pad.BackName : "Select")} for the menu",
        Trigger => "Press the left trigger for the menu",
        Stick => "Press the right stick in for the menu",
        _ => $"Hold {(pad.Known ? $"{pad.BackName} and {pad.StartName}" : "Select and Start")} for the menu",
    };

    private int _kind;           // Which of the ways is held: 0 for none.
    private long _since, _tap;
    private bool _asked, _down, _through, _was;

    /// <summary>True once when the menu is asked for. Takes Back out of what is held while it may still become that, and gives a short press to the game when it is let go.</summary>
    public bool Look(Pad pad, ref int held, string way, GameSystem console, long now)
    {
        way = For(way, console, pad);
        var back = pad.Known ? pad.Holds(Pad.Back) : (held & Select) != 0;
        // Together with another button Back belongs to the game, until it is let go.
        if (!back) _through = false;
        else if ((held & ~Select) != 0) _through = true;
        var alone = way == Back && back && !_through;
        var kind = pad.Known && pad.Holds(Pad.Guide) ? 1
            : way == Trigger && pad.Holds(Pad.LeftTrigger) || way == Stick && pad.Holds(Pad.OtherIn) ? 2
            : (held & Both) == Both ? 3 : alone ? 4 : 0;
        if (kind != _kind) (_kind, _since) = (kind, now);
        var ask = kind != 0 && !_asked && now - _since >= kind switch { 3 => 450, 4 => 600, _ => 0 };
        if (ask) _asked = true;
        if (alone)
        {
            if (!_down) _was = (held & Select) != 0;
            (_down, held) = (true, held & ~Select);
        }
        else if (_down)
        {
            if (!back && !_asked && _was) _tap = now + 70;
            _down = false;
        }
        if (kind == 0) _asked = false;
        if (now < _tap) held |= Select;
        return ask;
    }
}
