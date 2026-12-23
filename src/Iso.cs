using System.IO;
using System.Text;

namespace VibeCast.Retro;

/// <summary>Reads the files on a CD of a PC, from a copy of it.</summary>
internal sealed class Iso : IDisposable
{
    private readonly Stream _file;
    /// <summary>What the disc is called, by which games know which of theirs is in the drive.</summary>
    public string Label { get; }
    public List<Dos.Piece> Files { get; } = [];

    /// <summary>The file with the data, which a .cue only names. Music comes after it.</summary>
    public static string Data(string path) => path.EndsWith(".cue", StringComparison.OrdinalIgnoreCase) ? DiscFile.Tracks(path).FirstOrDefault() ?? path : path;

    public Iso(string path) : this(DiscFile.Open(Data(path))) { }
    public Iso(Stream file)
    {
        _file = Mac.Flat(file);
        var about = Read(16 * 2048L, 2048);
        if (about[0] != 1 || !about.AsSpan(1, 5).SequenceEqual("CD001"u8)) throw new InvalidDataException("It isn't a disc of a PC.");
        Label = Encoding.ASCII.GetString(about, 40, 32).Trim(' ', '\0');
        Folder(BitConverter.ToUInt32(about, 158), BitConverter.ToUInt32(about, 166), "", 0);
    }

    private byte[] Read(long at, int count) { var b = new byte[count]; _file.Position = at; _file.ReadExactly(b); return b; }

    private void Folder(uint at, uint size, string path, int deep)
    {
        if (size > 1 << 22 || deep > 8 || at * 2048L + size > _file.Length) return;
        var all = Read(at * 2048L, (int)size);
        for (var i = 0; i + 34 <= all.Length && Files.Count < 20_000;)
        {
            int length = all[i], name = all[i + 32];
            if (length == 0) { i = (i / 2048 + 1) * 2048; continue; } // No entry goes over the end of a sector.
            if (length < 34 || i + 33 + name > all.Length) return;
            var (from, count, flags) = (BitConverter.ToUInt32(all, i + 2), BitConverter.ToUInt32(all, i + 10), all[i + 25]);
            // The first two are the folder itself and the one around it.
            if (!(name == 1 && all[i + 33] < 2))
            {
                var called = path + Encoding.Latin1.GetString(all, i + 33, name).Split(';')[0].TrimEnd('.');
                if ((flags & 2) != 0) Folder(from, count, called + "\\", deep + 1);
                else Files.Add(new(called, count, () => new Part(_file, from * 2048L, count)));
            }
            i += length;
        }
    }

    public void Dispose() => _file.Dispose();

    private sealed class Part(Stream disc, long from, long length) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get; set; }
        public override int Read(byte[] buffer, int offset, int count)
        {
            count = (int)Math.Min(count, length - Position);
            if (count <= 0) return 0;
            disc.Position = from + Position;
            count = disc.Read(buffer, offset, count);
            Position += count;
            return count;
        }
        public override long Seek(long offset, SeekOrigin origin) => Position = origin switch { SeekOrigin.Begin => offset, SeekOrigin.Current => Position + offset, _ => length + offset };
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
