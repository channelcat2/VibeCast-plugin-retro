using System.Buffers.Binary;
using System.IO;
using System.Text;
using Xunit;

namespace VibeCast.Retro.Tests;

/// <summary>Archives and disks of the Macintosh, made here.</summary>
public sealed class MacPackTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("macpack").FullName;
    public void Dispose() => Directory.Delete(_folder, true);

    private static MacDisk.File File(int folder, string name, string kind, byte[] data, byte[] resources) =>
        new MacDisk.File(folder, Encoding.Latin1.GetBytes(name), StuffIt.Long(Encoding.ASCII.GetBytes(kind), 0), StuffIt.Long(Encoding.ASCII.GetBytes(kind), 4), 0, 1, 2,
            (data.Length, () => new MemoryStream(data)), (resources.Length, () => new MemoryStream(resources)));
    private static byte[] Noise(int length, int seed) { var b = new byte[length]; new Random(seed).NextBytes(b); return b; }
    private static byte[] Written(MacDisk d) { var to = new MemoryStream(); d.Write(to, _ => { }, default); return to.ToArray(); }

    [Fact]
    public void WhatIsWrittenOnADiskIsReadAgain()
    {
        var files = Enumerable.Range(0, 60).Select(i => File(i % 3 - 1, $"File {i}", i == 7 ? "APPLGAME" : "TEXTttxt", Noise(i * 977, i), Noise(i % 5 * 3001, i + 100))).ToList();
        var all = Written(new MacDisk("A Game"u8.ToArray(), [new(-1, "One"u8.ToArray(), 1, 1), new(0, "Two"u8.ToArray(), 1, 1)], files));
        Assert.Equal("A Game", Mac.Look(new MemoryStream(all))!.Name);
        using var disk = new MacVolume(new MemoryStream(all));
        Assert.Equal(60, disk.Files.Count);
        var folders = disk.Folders.ToDictionary(f => MacApps.Text(f.Name), f => (f.Id, f.In));
        Assert.Equal(folders["One"].Id, folders["Two"].In);
        for (var i = 0; i < 60; i++)
        {
            var f = disk.Files.Single(f => MacApps.Text(f.Name) == $"File {i}");
            Assert.Equal(i % 3 == 0 ? 2u : folders[i % 3 == 1 ? "One" : "Two"].Id, f.In);
            Assert.Equal(Noise(i * 977, i), disk.All(f.Data));
            Assert.Equal(Noise(i % 5 * 3001, i + 100), disk.All(f.Resources));
        }
        Assert.Equal("One:File 7", Assert.Single(MacApps.On(new MemoryStream(all))).Path);
    }

    /// <summary>An archive of the first kind, with files that are not packed any further.</summary>
    private static byte[] Archive(params (string Name, string Kind, byte[] Data, byte[] Resources)[] files)
    {
        var all = new MemoryStream();
        var head = new byte[22];
        "SIT!"u8.CopyTo(head);
        BinaryPrimitives.WriteUInt16BigEndian(head.AsSpan(4), (ushort)files.Length);
        BinaryPrimitives.WriteUInt32BigEndian(head.AsSpan(6), (uint)(22 + files.Sum(f => 112 + f.Data.Length + f.Resources.Length)));
        "rLau"u8.CopyTo(head.AsSpan(10));
        head[14] = 1;
        all.Write(head);
        foreach (var (name, kind, data, resources) in files)
        {
            var h = new byte[112];
            h[2] = (byte)name.Length;
            Encoding.Latin1.GetBytes(name).CopyTo(h, 3);
            Encoding.ASCII.GetBytes(kind).CopyTo(h, 66);
            foreach (var (at, v) in new[] { (84, resources.Length), (88, data.Length), (92, resources.Length), (96, data.Length) }) BinaryPrimitives.WriteUInt32BigEndian(h.AsSpan(at), (uint)v);
            BinaryPrimitives.WriteUInt16BigEndian(h.AsSpan(100), StuffIt.Sum(resources));
            BinaryPrimitives.WriteUInt16BigEndian(h.AsSpan(102), StuffIt.Sum(data));
            BinaryPrimitives.WriteUInt16BigEndian(h.AsSpan(110), StuffIt.Sum(h.AsSpan(0, 110)));
            all.Write(h); all.Write(resources); all.Write(data);
        }
        return all.ToArray();
    }

    [Theory]
    [InlineData("My Game.sit"), InlineData("My Game.sit_.bin")]
    public void AnArchiveBecomesADisk(string file)
    {
        var bytes = Archive(("Game", "APPLGAME", [], Noise(5000, 1)), ("Levels", "LEVLGAME", Noise(70000, 2), []));
        if (file.EndsWith(".bin"))
        {
            var head = new byte[128];
            head[1] = 4; "Game"u8.CopyTo(head.AsSpan(2));
            BinaryPrimitives.WriteUInt32BigEndian(head.AsSpan(83), (uint)bytes.Length);
            bytes = [.. head, .. bytes, .. new byte[127 - (bytes.Length + 127) % 128]];
        }
        Assert.True(MacPack.Is(file));
        using var from = new MemoryStream(bytes);
        var made = Assert.Single(MacPack.Disks(from, file));
        var to = new MemoryStream();
        made.Write(to, _ => { }, default);
        Assert.Equal(made.Size, to.Length);
        using var disk = new MacVolume(new MemoryStream(to.ToArray()));
        Assert.Equal(["Game", "Levels"], disk.Files.Select(f => MacApps.Text(f.Name)).Order());
        Assert.Equal(Noise(70000, 2), disk.All(disk.Files.Single(f => f.Data.Length > 0).Data));
    }

    [Fact]
    public void ADamagedArchiveSaysSo()
    {
        var good = Archive(("Game", "APPLGAME", Noise(9000, 4), Noise(5000, 1)));
        var chance = new Random(8);
        for (var i = 0; i < 300; i++)
        {
            var bad = good.ToArray();
            for (var n = 0; n < 6; n++) bad[chance.Next(4, i % 2 == 0 ? 140 : bad.Length)] = (byte)chance.Next(256);
            if (i % 5 == 0) bad = bad[..chance.Next(bad.Length)];
            try { foreach (var d in MacPack.Disks(new MemoryStream(bad), "a.sit")) d.Write(new MemoryStream(), _ => { }, default); }
            catch (Exception e) when (e is InvalidDataException or IOException) { }
        }
    }

    [Fact]
    public void ACdIsReadAsItWasCopied()
    {
        var plain = Written(new MacDisk("Disc"u8.ToArray(), [], [File(-1, "Game", "APPLGAME", Noise(9000, 3), [])]));
        var raw = new byte[(plain.Length + 2047) / 2048 * 2352];
        for (var i = 0; i * 2048 < plain.Length; i++)
        {
            var sector = raw.AsSpan(i * 2352, 2352);
            sector[1..11].Fill(0xFF);
            sector[15] = 1;
            plain.AsSpan(i * 2048, Math.Min(2048, plain.Length - i * 2048)).CopyTo(sector[16..]);
        }
        var path = Path.Combine(_folder, "Disc.bin");
        System.IO.File.WriteAllBytes(path, raw);
        Assert.Equal("Disc", Mac.Look(path)!.Name);
        Assert.Equal("Game", Assert.Single(MacApps.On(path)).Title);
    }

    [Fact]
    public void TheInstalledGameIsFound()
    {
        var start = Path.Combine(_folder, "System.dsk");
        var before = Written(new MacDisk("Macintosh HD"u8.ToArray(), [], [File(-1, "TeachText", "APPLttxt", [1], [])]));
        var after = Written(new MacDisk("Macintosh HD"u8.ToArray(), [], [File(-1, "TeachText", "APPLttxt", [1], []), File(-1, "Catz Installer", "APPLSIAP", [1], []), File(-1, "Catz", "APPLCATZ", [1], [])]));
        System.IO.File.WriteAllBytes(start, before);
        Assert.Null(MacInstall.Installed(start, _folder, "Catz"));
        // As the emulator writes it down.
        using (var w = new BinaryWriter(System.IO.File.Create(Path.Combine(_folder, "disks.mac"))))
        {
            w.Write(0x3144434Du); w.Write(1u); w.Write(10u); w.Write("System.dsk"u8);
            w.Write((uint)after.Length);
            var changed = Enumerable.Range(0, after.Length / 512).Where(i => i * 512 >= before.Length || !after.AsSpan(i * 512, 512).SequenceEqual(before.AsSpan(i * 512, 512))).ToList();
            w.Write((uint)changed.Count);
            foreach (var i in changed) { w.Write((uint)i); w.Write(after, i * 512, 512); }
        }
        var app = MacInstall.Installed(start, _folder, "Catz")!;
        Assert.Equal("Catz", app.Path);
        Assert.False(MacApps.Installs(app));
    }

    [Theory]
    [InlineData("This installs the game.", false), InlineData("Software License Agreement", true)]
    public void AnAgreementIsLeftToThePerson(string text, bool asks)
    {
        var path = Path.Combine(_folder, "Game.dsk");
        System.IO.File.WriteAllBytes(path, Written(new MacDisk("Game"u8.ToArray(), [], [File(-1, "Installer", "APPLSIAP", [], Encoding.ASCII.GetBytes(text))])));
        Assert.Equal(asks, MacInstall.Asks([path], Assert.Single(MacApps.On(path))));
    }

    [Theory]
    [InlineData("DiamondsMore2.0.4"), InlineData("Diamonds & More"), InlineData("Diamonds and More 2.0")]
    public void AVersionInTheNameIsNoOtherGame(string name) => Assert.Equal("Diamonds & More", Game.Split(Facts.Of(GameSystem.All.Single(s => s.Id == Mac.Id)).Alike(name)!.Name).Title);
}
