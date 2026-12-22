using System.IO;

namespace VibeCast.Retro;

/// <summary>What a cartridge remembers without power, in files beside each other: .srm for its memory and .rtc for its clock.</summary>
/// <param name="path">The files without their ending.</param>
internal sealed class Battery(string path, Action<string> log)
{
    private readonly Dictionary<uint, byte[]> _was = [];

    private string FileOf(uint which) => path + (which == Core.Clock ? ".rtc" : ".srm");

    /// <summary>Gives the game what it wrote down the last time. Before its first picture, as games look for it when they start.</summary>
    public void Give(Core core)
    {
        foreach (var which in new[] { Core.Cartridge, Core.Clock })
        {
            var memory = core.Memory(which);
            try
            {
                // Other emulators may have written a shorter or a longer one.
                if (File.Exists(FileOf(which)) && File.ReadAllBytes(FileOf(which)) is var was) was.AsSpan(0, Math.Min(was.Length, memory.Length)).CopyTo(memory);
                _was[which] = memory.ToArray();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log($"what the cartridge remembers can't be read, so it is left as it is: {e.Message}"); }
        }
    }

    /// <summary>Writes it down when it has changed.</summary>
    public void Keep(Core core)
    {
        foreach (var which in new[] { Core.Cartridge, Core.Clock })
        {
            if (!_was.TryGetValue(which, out var was)) continue;
            var memory = core.Memory(which);
            if (memory.Length == 0 || memory.SequenceEqual(was)) continue;
            try
            {
                var now = memory.ToArray();
                File.WriteAllBytes(FileOf(which) + ".new", now);
                File.Move(FileOf(which) + ".new", FileOf(which), true);
                _was[which] = now;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log($"what the cartridge remembers can't be written: {e.Message}"); }
        }
    }
}
