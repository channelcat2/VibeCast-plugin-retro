using System.IO;

namespace VibeCast.Retro;

/// <summary>
/// Some games come as an installer alone, which puts the game on the hard disk of the Mac. The first time, a Mac that nobody sees runs it and takes
/// what it suggests. The game is then on the startup disk, among what is kept of the changes on it, and is opened from there.
/// </summary>
internal static partial class MacInstall
{
    /// <summary>A disk with what a game wrote on it. The file itself never changes.</summary>
    private sealed class Changed(Stream disk, long from, long length, Dictionary<uint, byte[]> blocks) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get; set; }
        public override int Read(byte[] buffer, int offset, int count)
        {
            var (block, at) = ((uint)(Position / 512), (int)(Position % 512));
            count = (int)Math.Min(Math.Min(count, 512 - at), length - Position);
            if (count <= 0) return 0;
            if (blocks.TryGetValue(block, out var mine)) mine.AsSpan(at, count).CopyTo(buffer.AsSpan(offset));
            else { disk.Position = from + Position; count = disk.Read(buffer, offset, count); }
            Position += count;
            return count;
        }
        public override long Seek(long offset, SeekOrigin origin) => Position = origin switch { SeekOrigin.Begin => offset, SeekOrigin.Current => Position + offset, _ => Length + offset };
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool all) { if (all) disk.Dispose(); }
    }

    private const string Written = "disks.mac";

    /// <summary>A disk as it is in a game, as core/mac/libretro.cpp writes it down. Null when nothing was written on it.</summary>
    internal static Stream? Open(string disk, string saves)
    {
        var place = Path.Combine(saves, Written);
        if (!File.Exists(place)) return null;
        using var f = new BinaryReader(File.OpenRead(place));
        if (f.BaseStream.Length < 8 || f.ReadUInt32() != 0x3144434D) return null;
        for (var left = f.ReadUInt32(); left > 0; left--)
        {
            var name = System.Text.Encoding.UTF8.GetString(f.ReadBytes((int)Math.Min(4096, f.ReadUInt32())));
            var (size, count) = (f.ReadUInt32(), f.ReadUInt32());
            if (name != Path.GetFileName(disk)) { f.BaseStream.Position += count * 516L; continue; }
            var flat = Mac.Flat(DiscFile.Open(disk));
            if (count == 0 || Mac.Begin(flat) is not { } from) { flat.Dispose(); return null; }
            var blocks = new Dictionary<uint, byte[]>();
            for (; count > 0; count--) { var number = f.ReadUInt32(); blocks[number] = f.ReadBytes(512); }
            return new Changed(flat, from, size, blocks);
        }
        return null;
    }

    /// <summary>The game that was put on the startup disk, or null.</summary>
    public static MacApps.App? Installed(string start, string saves, string title)
    {
        try
        {
            using var now = Open(start, saves);
            if (now is null) return null;
            var before = MacApps.On(start).Select(a => a.Path).ToHashSet();
            return MacApps.Sort(MacApps.On(now).Where(a => !before.Contains(a.Path) && !MacApps.Installs(a)), title).FirstOrDefault(a => !MacApps.IsBeside(a));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The installer shows an agreement. Only the person can agree to that, so they see the installer then.</summary>
    internal static bool Asks(IEnumerable<string> disks, MacApps.App installer)
    {
        foreach (var disk in disks)
            try
            {
                using var on = new MacVolume(disk);
                if (!on.About.AsSpan(36, 28).StartsWith((byte[])[(byte)installer.Disk.Length, .. installer.Disk])) continue;
                // It can also be in the script that lies beside the installer.
                foreach (var f in on.Files.Where(f => f.In == installer.Folder && f.Resources.Length < 8 << 20))
                {
                    var text = System.Text.Encoding.Latin1.GetString(on.All(f.Resources)) + (f.Data.Length < 1 << 20 ? System.Text.Encoding.Latin1.GetString(on.All(f.Data)) : "");
                    if (Agreement().IsMatch(text)) return true;
                }
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { return true; }
        return false;
    }
    [System.Text.RegularExpressions.GeneratedRegex(@"licen[sc]e agreement|terms of (this|the) (licen[sc]e|agreement)|\bdisagree\b|\bI (agree|accept)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)] private static partial System.Text.RegularExpressions.Regex Agreement();

    /// <summary>Lets the installer run. False when the game is not there afterwards, and then nothing is kept of it.</summary>
    /// <param name="options">How the emulator opens the installer.</param>
    public static bool Run(string library, IReadOnlyList<string> disks, string saves, string system, Dictionary<string, string> options, string title, Action<string> log, CancellationToken ct)
    {
        var place = Path.Combine(saves, "installing");
        if (Directory.Exists(place)) Directory.Delete(place, true);
        Directory.CreateDirectory(place);
        try
        {
            var written = Path.Combine(saves, Written);
            if (File.Exists(written)) File.Copy(written, Path.Combine(place, Written));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var core = Core.Load(library, Mac.List(place, disks), place, system, options, Device.Controller, Device.Controller);
            if (core is null) return false;
            ulong last = 0;
            int still = 0, pressed = 0;
            var there = false;
            unsafe
            {
                // What blinks in the menu bar is left out.
                core.OnPicture = (p, w, h, pitch) =>
                {
                    var sum = 14695981039346656037UL;
                    for (var y = 24; y < h; y += 2) foreach (var v in new ReadOnlySpan<uint>((byte*)p + y * pitch, w)) sum = (sum ^ v) * 1099511628211;
                    if (sum != last) (last, still) = (sum, 0);
                };
            }
            void Turn(double seconds) { for (var i = 0; i < seconds * core.Fps && !core.Ended; i++) { ct.ThrowIfCancellationRequested(); core.Run(); still++; } }
            try
            {
                // When nothing has moved for a while it waits for an answer. The button that Return presses is the one it suggests.
                while (!core.Ended && pressed < 16 && clock.Elapsed.TotalMinutes < 6)
                {
                    Turn(1);
                    if (still < 7 * core.Fps) continue;
                    var before = there;
                    there = Installed(disks[0], place, title) is not null;
                    if (before && there) break;
                    core.Type(13, true); Turn(0.15); core.Type(13, false); Turn(0.15);
                    (pressed, still) = (pressed + 1, 0);
                }
            }
            finally { core.Close(); }
            var game = Installed(disks[0], place, title);
            log($"{title}: {(game is null ? "the installer left no game" : "installed " + game.Path)}, {pressed} times Return, {clock.Elapsed.TotalSeconds:0} s");
            if (game is null) return false;
            File.Move(Path.Combine(place, Written), written, true);
            return true;
        }
        finally { try { Directory.Delete(place, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    }
}
