"""Makes the small .7z files in tests/archives, with invented discs in them. Nothing in .NET writes such files. Needs 7-Zip.

  python tools/archives.py "C:\\Program Files\\7-Zip\\7z.exe"
"""
import os, random, shutil, struct, subprocess, sys, tempfile

def disc(text, sectors=60):
    """A disc with one file on it, SYSTEM.CNF, and everything around each piece of it. The rest is noise, a little of it."""
    plain = bytearray(sectors * 2048)
    def entry(at, sector, size, name):
        struct.pack_into("<BxI4xI", plain, at, 33 + len(name) + (len(name) + 1) % 2, sector, size)
        plain[at + 32] = len(name)
        plain[at + 33:at + 33 + len(name)] = name
    plain[16 * 2048:16 * 2048 + 6] = b"\x01CD001"
    entry(16 * 2048 + 156, 18, 2048, b"\0")
    entry(18 * 2048, 18, 2048, b"\0")
    entry(18 * 2048 + plain[18 * 2048], 19, len(text), b"SYSTEM.CNF;1")
    plain[19 * 2048:19 * 2048 + len(text)] = text
    plain[30 * 2048:33 * 2048] = random.randbytes(3 * 2048)
    return b"".join(b"\0" + b"\xff" * 10 + b"\0\0\0\0\2" + bytes(8) + plain[i * 2048:(i + 1) * 2048] + bytes(280) for i in range(sectors))

def put(path, data):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f: f.write(data)

def cue(*bins):
    return "".join(f'FILE "{b}" BINARY\r\n  TRACK {i + 1:02} {"AUDIO" if i else "MODE2/2352"}\r\n    INDEX 01 00:00:00\r\n' for i, b in enumerate(bins)).encode()

seven, here = sys.argv[1], os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "tests", "archives")
random.seed(3)
shutil.rmtree(here, ignore_errors=True)
os.makedirs(here)
def pack(name, fill, *how):
    with tempfile.TemporaryDirectory() as at:
        fill(at)
        subprocess.run([seven, "a", "-mx=5", "-mtm=off", *how, os.path.join(here, name), "."], cwd=at, check=True, stdout=subprocess.DEVNULL)

def tracks(at):
    names = [f"Ball (Track {i:02}).bin" for i in range(1, 13)]
    for i, n in enumerate(names): put(f"{at}/Ball/{n}", disc(b"BOOT = cdrom:\\SLUS_000.01;1") if i == 0 else random.randbytes(1500) + bytes([i]) * 2352 * 5)
    put(f"{at}/Ball/Ball.cue", cue(*names))
    put(f"{at}/Ball/read me.txt", b"not needed")
def two(at):
    for n in 1, 2:
        put(f"{at}/Long (USA) (Disc {n}).bin", disc(b"BOOT = cdrom:\\SLUS_000.%02d;1" % (n + 1)))
        put(f"{at}/Long (USA) (Disc {n}).cue", cue(f"Long (USA) (Disc {n}).bin"))
pack("tracks.7z", tracks)
pack("discs.7z", two)
pack("locked.7z", tracks, "-psecret")
