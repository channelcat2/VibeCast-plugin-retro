namespace VibeCast.Retro.Room;

/// <summary>
/// The screen, which the room and the game that runs in it draw on in turns: never both at once. While the room has it, the game gives its
/// pictures here.
/// </summary>
internal sealed class Lent(Stage stage)
{
    private readonly object _lock = new();
    private volatile bool _room = true, _asked;
    private Action? _wake;
    private byte[] _picture = [];
    private (int W, int H, float Aspect, int Lines, (float, float, float, float) Edges) _size;
    private long _number, _taken;

    /// <summary>Another one takes its place when the graphics card was gone.</summary>
    public volatile Stage Stage = stage;
    /// <summary>The room may draw.</summary>
    public bool Room => _room;
    /// <summary>How many pictures the game has given.</summary>
    public long Number { get { lock (_lock) return _number; } }

    public void Bind(Action wake) => _wake = wake;

    // ---- For the room ----

    public void ToGame() { _asked = false; _room = false; _wake?.Invoke(); }
    /// <summary>Asks for the screen. It comes between two pictures of the game.</summary>
    public void Ask() { _asked = true; _wake?.Invoke(); }

    /// <summary>Puts the last picture of the game on the stage. False when there is no new one.</summary>
    /// <param name="again">Also when it was there before, for something else was shown since.</param>
    public unsafe bool Take(out float aspect, bool again = false)
    {
        lock (_lock)
        {
            aspect = _size.Aspect;
            if (_number == _taken && !again || _number == 0) return false;
            _taken = _number;
            fixed (byte* p = _picture) Stage.Take((nint)p, _size.W, _size.H, _size.W * 4, _size.Lines, _size.Edges);
            return true;
        }
    }

    // ---- For the game ----

    /// <summary>Between two pictures: whether the room has the screen from now on.</summary>
    public bool Look() { if (_asked && !_room) _room = true; return _room; }

    public void Give(byte[] picture, int w, int h, float aspect, int lines, (float, float, float, float) edges)
    {
        lock (_lock)
        {
            if (_picture.Length != picture.Length) _picture = new byte[picture.Length];
            Buffer.BlockCopy(picture, 0, _picture, 0, picture.Length);
            (_size, _number) = ((w, h, aspect, lines, edges), _number + 1);
        }
    }

    public void End() => _room = true;
}
