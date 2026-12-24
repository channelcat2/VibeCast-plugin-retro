using Windows.Devices.Enumeration;
using Windows.Media.Audio;
using Windows.Media.Devices;

namespace VibeCast.Retro.Room;

/// <summary>What Windows plays through: its id and its name, whether it says that it is headphones, and whether Windows already places sounds around the head itself.</summary>
internal sealed record Output(string Id, string Name, bool Phones, bool Placed)
{
    /// <summary>What somebody may say about it: go by Windows, or they know better. A DAC or an amplifier doesn't know what is plugged into it.</summary>
    public const string Auto = "auto", On = "on", Off = "off";
    public static readonly (string Id, string Name)[] Ways = [(Auto, "Automatic"), (On, "On"), (Off, "Off")];

    /// <summary>Whether sounds are placed for headphones, with what was chosen for this output.</summary>
    public bool For(string? chosen) => chosen switch { On => true, Off => false, _ => Phones };

    /// <summary>The last answer, which may be a moment old.</summary>
    public static Output? Last { get; private set; }
    /// <summary>What the last output says about itself.</summary>
    private static volatile bool _phones;

    /// <summary>Asks Windows. It takes some milliseconds, so not on the interface thread. Null without any output.</summary>
    public static Output? Ask()
    {
        try
        {
            var id = MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default);
            if (string.IsNullOrEmpty(id)) return Last = null;
            var how = SpatialAudioDeviceConfiguration.GetForDeviceId(id).ActiveSpatialAudioFormat;
            var placed = new[] { SpatialAudioFormatSubtype.WindowsSonic, SpatialAudioFormatSubtype.DolbyAtmosForHeadphones, SpatialAudioFormatSubtype.DTSHeadphoneX }.Any(f => Guid.TryParse(f, out var a) && Guid.TryParse(how, out var b) && a == b);
            if (Last is { } was && was.Id == id) return Last = was with { Phones = _phones || placed, Placed = placed };
            // PKEY_AudioEndpoint_FormFactor: 3 is headphones, 5 a headset.
            const string kind = "{1DA5D803-D492-4EDD-8C23-E0C0FFEE7F0E} 0";
            var about = DeviceInformation.CreateFromIdAsync(id, [kind]).AsTask().GetAwaiter().GetResult();
            _phones = about.Properties.TryGetValue(kind, out var k) && k is uint and (3 or 5);
            return Last = new(id, about.Name, _phones || placed, placed);
        }
        // An output can disappear at any moment.
        catch (Exception) { return Last = null; }
    }
}
