using System.Buffers.Binary;
using System.IO;
using System.Text;
using Xunit;

namespace VibeCast.Retro.Tests;

/// <summary>What the games of the Wii U come in, and the touch screen in its controller. All files here are made up.</summary>
public class WiiUTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("retro wiiu ").FullName;
    public void Dispose() => Directory.Delete(_folder, true);
    private string At(string name) => Path.Combine(_folder, name);
    private string Put(string name, byte[] what)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(name))!);
        File.WriteAllBytes(At(name), what);
        return At(name);
    }

    private static byte[] Disc(string number)
    {
        var b = new byte[0x10010];
        Encoding.ASCII.GetBytes(number).CopyTo(b, 0);
        ((byte[])[0xCC, 0x54, 0x9E, 0xB9]).CopyTo(b, 0x10000);
        return b;
    }

    /// <summary>The first piece of the disc is not the first in the file.</summary>
    private static byte[] Packed(string number)
    {
        var b = new byte[0x8000 * 4];
        ((byte[])[0x57, 0x55, 0x58, 0x30, 0x2E, 0xD0, 0x99, 0x10]).CopyTo(b, 0);
        BitConverter.GetBytes(0x8000).CopyTo(b, 8);
        BitConverter.GetBytes(0x18000L).CopyTo(b, 16);
        BitConverter.GetBytes(2).CopyTo(b, 32);
        Encoding.ASCII.GetBytes(number).CopyTo(b, 0x8000 * 3);
        return b;
    }

    private static byte[] Archive(params string[] folders)
    {
        var names = new List<byte>();
        var tree = new byte[16 * (folders.Length + 1)];
        void Number(int at, uint n) => BinaryPrimitives.WriteUInt32BigEndian(tree.AsSpan(at), n);
        (var none, _) = (0x7FFFFFFFu, 0);
        Number(0, none); Number(4, 1); Number(8, (uint)folders.Length);
        foreach (var (i, f) in folders.Index())
        {
            Number(16 * (i + 1), (uint)names.Count);
            if (f.Length > 127) names.AddRange([(byte)(f.Length & 0x7F | 0x80), (byte)(f.Length >> 7)]);
            else names.Add((byte)f.Length);
            names.AddRange(Encoding.ASCII.GetBytes(f));
        }
        var foot = new byte[144];
        void Part(int n, long at, long size) { BinaryPrimitives.WriteInt64BigEndian(foot.AsSpan(n * 16), at); BinaryPrimitives.WriteInt64BigEndian(foot.AsSpan(n * 16 + 8), size); }
        Part(2, 100, names.Count);
        Part(3, 100 + names.Count, tree.Length);
        BinaryPrimitives.WriteUInt32BigEndian(foot.AsSpan(140), 0x169F52D6);
        return [.. new byte[100], .. names, .. tree, .. foot];
    }

    private static byte[] Title(ulong id)
    {
        var b = new byte[0x200];
        BinaryPrimitives.WriteUInt64BigEndian(b.AsSpan(0x18C), id);
        return b;
    }
    private static readonly byte[] Program = [0x7F, 0x45, 0x4C, 0x46, 1, 2, 1, 0xCA, 0xFE, 0, 0, 0];

    [Fact]
    public void Discs_are_known_by_their_number()
    {
        Assert.Equal(("wiiu", "ARDE"), DiscFile.Look(Put("a.wud", Disc("WUP-P-ARDE-00-000"))));
        Assert.Equal(("wiiu", "ARDE"), DiscFile.Look(Put("a.iso", Disc("WUP-P-ARDE-00-000"))));
        Assert.Equal(("wiiu", "AMKE"), DiscFile.Look(Put("a.wux", Packed("WUP-P-AMKE-00-000"))));
        Assert.Null(DiscFile.Look(Put("b.wud", new byte[0x10010])));
        Assert.Null(DiscFile.Look(Put("c.wux", new byte[10])));
        Assert.Null(DiscFile.Look(Put("d.iso", Encoding.ASCII.GetBytes("WUP-P-ARDE".PadRight(0x10010)))));
        Assert.Contains("Mario", Facts.Of(GameSystem.Of("wiiu")!).Games["ARDE"].Name);
    }

    [Fact]
    public void Archives_are_known_by_the_game_in_them()
    {
        // Updates and additions are beside it, in any order.
        Assert.Equal(("wiiu", "0005000010145C00"), DiscFile.Look(Put("a.wua", Archive("0005000c10145c00_v16", "0005000e10145c00_v32", "0005000010145c00_v0"))));
        Assert.Equal(("wiiu", "0005000010145C00"), DiscFile.Look(Put("b.wua", Archive(new string('x', 300), "0005000010145c00_v0"))));
        Assert.Null(DiscFile.Look(Put("c.wua", Archive("0005000e10145c00_v32"))));
        Assert.Null(DiscFile.Look(Put("d.wua", new byte[500])));
        Assert.Null(DiscFile.Look(Put("e.wua", [])));
    }

    [Fact]
    public void Titles_and_programs()
    {
        Assert.Equal(("wiiu", "0005000010145C00"), DiscFile.Look(Put("game/title.tmd", Title(0x0005000010145C00))));
        Assert.Null(DiscFile.Look(Put("update/title.tmd", Title(0x0005000E10145C00))));
        Assert.Null(DiscFile.Look(Put("game/other.tmd", Title(0x0005000010145C00))));
        Assert.Equal(("wiiu", null), DiscFile.Look(Put("homebrew.rpx", Program)));
        Assert.Null(DiscFile.Look(Put("other.rpx", new byte[20])));
        Assert.Equal(("wiiu", null), DiscFile.Look(Put("homebrew.wuhb", [.. "WUHB"u8, 0, 0, 0, 0])));
    }

    [Fact]
    public async Task A_folder_is_one_game()
    {
        Put("My game/code/main.rpx", Program);
        Put("My game/code/second.rpx", Program);
        Put("My game/content/old.gba", new byte[0x8000]);
        Put("My game/meta/meta.xml", Encoding.UTF8.GetBytes("<menu><longname_en>Made up\nfor this</longname_en><product_code>WUP-P-ZZZE</product_code></menu>"));
        Put("Bought/title.tmd", Title(0x0005000010145C00));
        Put("Bought/00000000.app", new byte[100]);
        Put("Alone.rpx", Program);
        Put("keys.txt", "# mine\n00112233445566778899aabbccddeeff # none\n"u8.ToArray());
        Assert.Equal(("wiiu", "ZZZE"), DiscFile.Look(At("My game/code/main.rpx")));
        var library = new Library(Directory.CreateDirectory(At("data")).FullName, _ => { });
        await library.Look(_folder);
        Assert.Equal(["Alone", "Bought", "Made up for this"], library.Games.Select(g => g.Title).Order());
        Assert.All(library.Games, g => Assert.Equal("wiiu", g.Console.Id));
        Assert.Equal([At("keys.txt")], library.Programs["wiiu"]);
        Assert.False(WiiU.IsKeys(new(Put("other/keys.txt", "nothing in here"u8.ToArray()))));
    }

    [Fact]
    public void Each_other_player_has_a_Pro_Controller()
    {
        var g = new Game("1", "a.wua", null, 1, 1) { Console = GameSystem.Of("wiiu")! };
        Assert.Equal(Device.Controller, Fit.First(g, new()));
        Assert.Equal(Device.None, Fit.Second(g, new(), 1));
        Assert.Equal(Device.WiiUPro, Fit.Second(g, new(), 2));
        Assert.Equal("3", Fit.Options(g, new(), 3)[WiiU.Pads]);
        Assert.Equal("GamePad Screen", Fit.Options(g, new() { Screens = "GamePad Screen" }, 1)["cemu_screen_layout1"]);
        Assert.Equal("2x", Fit.Options(g, new(), 1)["cemu_internal_resolution"]);
        Assert.False(new GameSettings { Screens = "Side by Side" }.Empty);
    }

    [Fact]
    public void The_button_goes_to_the_GamePad_and_back()
    {
        Assert.Equal("GamePad Screen", WiiU.Swapped(null, null));
        Assert.Null(WiiU.Swapped("GamePad Screen", null));
        Assert.Equal("Side by Side", WiiU.Swapped("GamePad Screen", "Side by Side"));
        Assert.Null(WiiU.Swapped("GamePad Screen", "GamePad Screen"));
    }

    [Fact]
    public void The_right_stick_touches()
    {
        const int In = 1 << (int)Button.R3, Back = 1 << (int)Button.Select, A = 1 << (int)Button.A;
        var t = new GamePadTouch();
        (bool Swap, bool Down) Go(int held, string? screens, out int left, float x = 0)
        {
            var sticks = (0f, 0f, x, 0f);
            var said = t.Look(ref held, ref sticks, screens, default);
            Assert.Equal(t.Pointing ? 0 : x, sticks.Item3);
            left = held;
            return said;
        }
        // On the television, the game has all of it.
        Go(In, null, out var left);
        Assert.Equal(In, left);
        Assert.False(t.Pointing);
        Go(0, null, out _);
        // Both together change the screen, once, and the game sees neither.
        Assert.True(Go(In | Back, null, out left).Swap);
        Assert.Equal(0, left);
        Assert.False(Go(In | Back, "GamePad Screen", out left).Swap);
        Assert.Equal(0, left);
        Go(0, "GamePad Screen", out _);
        Assert.False(Go(A, "GamePad Screen", out left, 1).Down);
        Assert.Equal(A, left);
        // On its own it turns the pointer on.
        Go(In, "GamePad Screen", out _);
        Go(0, "GamePad Screen", out _, 1);
        Assert.True(t.Pointing && t.At.X > 0.5f);
        Assert.True(Go(A, "GamePad Screen", out left).Down);
        Assert.Equal(0, left);
        for (var i = 0; i < 200; i++) Go(0, "GamePad Screen", out _, 1);
        Assert.Equal(1, t.At.X);
        Go(0, null, out _);
        Assert.False(t.Pointing);
    }
}
