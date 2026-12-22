using System.Windows.Input;

namespace VibeCast.Retro;

/// <summary>The keys of a real keyboard and of a remote, for games that were made for a keyboard. The numbers are those of the emulators.</summary>
internal static class DosKeys
{
    public const uint Escape = 27, Enter = 13, Space = 32, LeftShift = 304, LeftCtrl = 306;

    private static readonly Dictionary<Key, uint> All = Make();
    private static Dictionary<Key, uint> Make()
    {
        var all = new Dictionary<Key, uint>
        {
            [Key.Back] = 8, [Key.Tab] = 9, [Key.Enter] = Enter, [Key.Pause] = 19, [Key.Escape] = Escape, [Key.Space] = Space, [Key.Delete] = 127,
            [Key.OemQuotes] = 39, [Key.OemComma] = 44, [Key.OemMinus] = 45, [Key.OemPeriod] = 46, [Key.OemQuestion] = 47, [Key.OemSemicolon] = 59, [Key.OemPlus] = 61, [Key.OemOpenBrackets] = 91, [Key.OemPipe] = 92, [Key.OemCloseBrackets] = 93, [Key.OemTilde] = 96, [Key.OemBackslash] = 60,
            [Key.Decimal] = 266, [Key.Divide] = 267, [Key.Multiply] = 268, [Key.Subtract] = 269, [Key.Add] = 270,
            [Key.Up] = 273, [Key.Down] = 274, [Key.Right] = 275, [Key.Left] = 276, [Key.Insert] = 277, [Key.Home] = 278, [Key.End] = 279, [Key.PageUp] = 280, [Key.PageDown] = 281,
            [Key.NumLock] = 300, [Key.CapsLock] = 301, [Key.Scroll] = 302, [Key.RightShift] = 303, [Key.LeftShift] = LeftShift, [Key.RightCtrl] = 305, [Key.LeftCtrl] = LeftCtrl, [Key.RightAlt] = 307, [Key.LeftAlt] = 308,
        };
        for (var i = 0; i < 26; i++) all[Key.A + i] = (uint)('a' + i);
        for (var i = 0; i < 10; i++) (all[Key.D0 + i], all[Key.NumPad0 + i]) = ((uint)('0' + i), (uint)(256 + i));
        // F11 stays with VibeCast, which fills the screen with it.
        for (var i = 0; i < 12; i++) if (i != 10) all[Key.F1 + i] = (uint)(282 + i);
        return all;
    }

    public static uint? Of(Key key) => All.TryGetValue(key, out var k) ? k : null;

    /// <summary>The key that a letter or sign is on, and whether it needs Shift, on the keyboard these old computers had. Null when it is on none.</summary>
    public static (uint Key, bool Shift)? Of(char c)
    {
        const string plain = "`1234567890-=[]\\;',./", shifted = "~!@#$%^&*()_+{}|:\"<>?";
        if (c is >= 'a' and <= 'z' or ' ' || plain.Contains(c)) return (c, false);
        if (c is >= 'A' and <= 'Z') return (char.ToLowerInvariant(c), true);
        return shifted.IndexOf(c) is >= 0 and var at ? (plain[at], true) : null;
    }

    /// <summary>A remote has few buttons. These are the ones that menus and most games ask for.</summary>
    public static uint? Of(Nav key) => key switch
    {
        Nav.Up => 273, Nav.Down => 274, Nav.Right => 275, Nav.Left => 276, Nav.Select => Enter, Nav.PlayPause or Nav.Play => Space, Nav.PageUp => Escape, Nav.PageDown => LeftCtrl, _ => null,
    };
}
