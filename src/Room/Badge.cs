using System.Buffers.Binary;
using System.IO;
using System.Windows.Media.Imaging;

namespace VibeCast.Retro.Room;

/// <summary>
/// A picture of each console, for the bar above the shelves. They are photographs of the models that stand in the room, made by tools/Icons.
/// </summary>
/// <param name="Wide">In units of a page that is 1080 high.</param>
internal sealed record Badge(string Id, double Wide, double High)
{
    /// <summary>The largest one there is room for.</summary>
    public const double Widest = 124, Highest = 86;
    // All take up about as much of the page, whatever their shape.
    private const double Area = 7400;

    public static Badge? Of(string console) => All.GetValueOrDefault(console);
    /// <summary>A clock, for what was played lately.</summary>
    public static Badge Lately => All["lately"];
    /// <summary>The golden star that favourites have on the shelf as well.</summary>
    public static Badge Favourites => All["favourites"];

    private static readonly Dictionary<string, Badge> All = Load();

    /// <summary>Only how large they are is read here. That stands at the beginning of each file, so it takes no time.</summary>
    private static Dictionary<string, Badge> Load()
    {
        const string before = "icons.";
        var all = new Dictionary<string, Badge>();
        var a = typeof(Badge).Assembly;
        Span<byte> head = stackalloc byte[24];
        foreach (var name in a.GetManifestResourceNames().Where(n => n.StartsWith(before)))
        {
            using var s = a.GetManifestResourceStream(name)!;
            s.ReadExactly(head);
            double w = BinaryPrimitives.ReadInt32BigEndian(head[16..]), h = BinaryPrimitives.ReadInt32BigEndian(head[20..]);
            var scale = Math.Min(Math.Sqrt(Area / (w * h)), Math.Min(Widest / w, Highest / h));
            var id = name[before.Length..];
            all[id] = new(id, w * scale, h * scale);
        }
        return all;
    }

    private BitmapSource? _picture;
    /// <summary>Read when it is painted, which is not on the interface thread.</summary>
    public BitmapSource Picture
    {
        get
        {
            if (_picture is not null) return _picture;
            using var s = typeof(Badge).Assembly.GetManifestResourceStream("icons." + Id)!;
            var b = BitmapFrame.Create(s, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            b.Freeze();
            return _picture = b;
        }
    }
}
