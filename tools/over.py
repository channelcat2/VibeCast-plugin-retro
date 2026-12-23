"""Which scans of single edges show the other narrow side of a box, where the same is printed upside down: <folder>/over.json for sides.py.

  python tools/over.py <the folder with pairs.json, which sides.py wrote> <Near_snes_scans_jpg.zip> <the folder with the scans of single boxes>

Each picture is laid next to both sides of the unfolded box. This needs numpy and Pillow.
"""
import io, json, os, sys, time, urllib.request, zipfile
import numpy as np
from PIL import Image
from sides import HOSTS

SIZE = (36, 160)


def plainly(im):
    """Its light and its colours, on their own, small."""
    a = np.asarray(im.convert('RGB').resize(SIZE, Image.LANCZOS)).astype(np.float32)
    a = np.stack([a.mean(2), a[..., 0] - a[..., 2]], 2)
    a -= a.mean((0, 1))
    return a / (np.sqrt((a * a).sum()) + 1)


def likeness(a, b):
    """One may be cut a little higher than the other."""
    return max(float((np.roll(a, n, 0) * b).sum()) for n in range(-6, 7))


if __name__ == '__main__':
    folder, archive, singles = sys.argv[1:4]
    pairs, file = json.load(open(f'{folder}/pairs.json', encoding='utf8')), f'{folder}/over.json'
    known = json.load(open(file)) if os.path.exists(file) else {}
    z = zipfile.ZipFile(archive)

    def side(at):
        name = at[0].split('.zip/')[1] if '.zip/' in at[0] else f"{singles}/{at[0].split('/')[0]}@{'b' if 'Back' in at[0] else 'f'}.jpg"
        im = Image.open(io.BytesIO(z.read(name)) if '.zip/' in at[0] else name)
        x, y, w, h = (a * b / 1e4 for a, b in zip(at[1:5], im.size * 2))
        return plainly(im.crop((int(x), int(y), int(x + w), int(y + h))).rotate(-90 * at[5], expand=True))
    left = [(n, p) for n, p in pairs.items() if n not in known]
    print(len(left), 'pictures are compared', flush=True)
    for n, (name, (spine, other)) in enumerate(left):
        b = None
        for host in HOSTS:
            try: b = urllib.request.urlopen(urllib.request.Request(host + name, headers={'User-Agent': 'VibeCast-Retro/1.0'}), timeout=30).read(); break
            except OSError as e: print(name, e, flush=True)
        time.sleep(0.4)
        if b is None: continue
        im = Image.open(io.BytesIO(b)).convert('RGB')
        if im.width > im.height: im = im.rotate(-90, expand=True)  # As the plugin does it.
        a, spine, other = plainly(im), side(spine), side(other)
        upside = a[::-1, ::-1]
        known[name] = [round(max(likeness(a, spine), likeness(upside, other)), 3), round(max(likeness(a, other), likeness(upside, spine)), 3)]
        if n % 25 == 24 or n == len(left) - 1: json.dump(known, open(file, 'w')); print(n + 1, flush=True)
