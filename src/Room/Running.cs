namespace VibeCast.Retro.Room;

/// <summary>A game on the television of the room, whether it runs here or at somebody else's. As a page of its own it does without all of this.</summary>
internal abstract class Running : Screen
{
    /// <summary>What it waits for, and how much of that is done when it is known. Null when the game runs, or can't.</summary>
    public abstract (string What, double? Share)? Doing { get; }
    /// <summary>The first picture is there.</summary>
    public abstract bool Began { get; }
    /// <summary>How its picture is drawn, as it is chosen now.</summary>
    public abstract Showing Showing();
    /// <summary>Its console was turned on.</summary>
    public abstract void Power();
    /// <summary>Somebody is sure and presses the button of the console. Until <see cref="Arrive"/> the buttons are for the room.</summary>
    public virtual void Again() { }
    /// <summary>The button of the console is down.</summary>
    public virtual void Reset() { }
    /// <summary>It fills the screen, so from now on the buttons are for it.</summary>
    public abstract void Arrive();
    /// <summary>The camera goes back into the room.</summary>
    public abstract void Leave();
}
