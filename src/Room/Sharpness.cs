namespace VibeCast.Retro.Room;

/// <summary>How many points the room is drawn with, for each of the screen in each direction, so that the graphics card is done in time.</summary>
internal sealed class Sharpness
{
    public const float Least = 0.40f;
    private const float Step = 0.84f;
    /// <summary>What a point takes in memory: four samples of colour and depth, and the pictures for the shadows in corners and for the shine.</summary>
    private const float Bytes = 64;

    public float Scale { get; private set; } = 1;
    /// <summary>What was set last is known to be right for the first pictures.</summary>
    public bool Fits => _slow == 0 && _pictures >= 4;
    private int _slow, _quick, _pictures;
    /// <summary>Pictures until it is tried larger. Short at first: a graphics card that was at rest needs a moment to come up to its speed.</summary>
    private int _patience = 60;
    private bool _grown;

    /// <summary>For a new visit. Something else may hold most of the memory of the graphics card, and what does not fit in there makes everything stutter.</summary>
    /// <param name="spare">What is left for the room, or null when nobody knows.</param>
    public void Begin(long? spare, float points)
    {
        (_slow, _quick, _pictures, _grown) = (0, 0, 0, false);
        if (spare is { } s) Scale = Math.Min(Scale, Math.Clamp(MathF.Sqrt(Math.Max(0, s) * 0.6f / Bytes / points), Least, 1));
    }

    /// <summary>After each picture. True when the next one has another size.</summary>
    /// <param name="took">What a picture took, some pictures ago, in parts of the time there is for one.</param>
    /// <param name="scale">What it was drawn with, which may be less than <see cref="Scale"/> on a very large screen.</param>
    public bool Seen(double took, float scale)
    {
        if (++_pictures < 4) return false; // Not known yet.
        _slow = took > 0.88 ? _slow + 1 : 0;
        // One slow picture in between says little: another program had the graphics card for a moment.
        _quick = took < 0.50 ? _quick + 1 : Math.Max(0, _quick - 8);
        // Far too slow is seen at once, and it goes to what fits in one step.
        var much = took > 1.4;
        if (_slow > (much ? 5 : 12) && scale > Least)
        {
            Scale = Math.Max(Least, much ? scale * Math.Max(0.4f, MathF.Sqrt((float)(0.7 / took))) : scale * Step);
            // It was larger for a moment, and that was too much. The next try waits longer.
            if (_grown) _patience = Math.Min(_patience * 2, 20000);
            (_slow, _quick, _pictures, _grown) = (0, 0, 0, false);
            return true;
        }
        if (_quick > _patience && Scale < 1)
        {
            Scale = Math.Min(1, Scale / Step);
            (_slow, _quick, _pictures, _grown) = (0, 0, 0, true);
            return true;
        }
        return false;
    }
}
