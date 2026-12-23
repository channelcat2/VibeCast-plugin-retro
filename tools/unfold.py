"""Finds the sides of unfolded boxes in the scans of the Internet Archive, and writes where they are for sides.py.

  python tools/unfold.py <Near_snes_scans_jpg.zip> <a folder with the scans of single boxes, as item@f.jpg and item@b.jpg> <singles.json> <where to write> [folder for pictures to look at]

  Near_snes_scans_jpg.zip   https://archive.org/details/near-snes-scans-jpg, the boxes of nearly all American games for the Super Nintendo, which Near scanned
  singles.json              the items of single boxes: { item: [system, title, [files]] }

A front was scanned with the bottom hanging from it, a back with the top above it and both narrow sides next to it. All boxes were cut alike and lie alike,
so the folds are looked for near where they mostly are: a fold is a line that goes on over the whole side, whatever is printed there. The scans lie flat
and straight, so one line across is enough. This needs numpy and Pillow, and a look at the pictures afterwards.
"""
import io, json, multiprocessing, sys, zipfile
import numpy as np
from PIL import Image, ImageDraw

NEAR = 'near-snes-scans-jpg/Near_snes_scans_jpg.zip/'
# Those that have their narrow side on the left of both scans.
LEFT = {'battle-chess-nes-hiresscans', 'klash-ball-nes-hiresscans', 'pokemon-yellow-version-special-pikachu-edition-gb-hiresscans'}
DEEP = 354  # points of 30 millimetres, with 300 to an inch


# Its box is a larger one, which was scanned from every side as it stood there.
MARIO_PAINT = {k: [NEAR + f'preservation/snes_box_cart_jpg/Mario Paint/box/{f}.jpg', *at] for k, f, at in (
    ('spine', 'left', (0, 0, 8900, 9950, 0)), ('other', 'right', (0, 0, 8950, 9950, 0)), ('top', 'top', (60, 700, 9050, 8700, 2)), ('bottom', 'bottom', (50, 400, 9150, 9500, 2)))}


def lines(a, across, lo, hi):
    """How much of a line goes on along each column, or each row, between these two places."""
    a = a.astype(np.float32)
    if across: a = a.transpose(1, 0, 2)
    a = a[max(0, lo):hi]
    k = 4
    c = np.cumsum(np.pad(a, ((0, 0), (1, 0), (0, 0))), 1)
    m = (c[:, k:] - c[:, :-k]) / k
    d = np.minimum(np.abs(m[:, k:] - m[:, :-k]).max(2), 40)
    r = np.zeros(a.shape[1])
    # Of twelve parts, the one that a third have less than: a word or a picture is only in some of them.
    r[k:k + d.shape[1]] = np.percentile([p.mean(0) for p in np.array_split(d, 12)], 30, axis=0)
    r = np.convolve(r, np.ones(5) / 5, 'same')
    return r - np.median(r)


def fold(p, at, room, pull=0.12):
    lo = max(0, at - room)
    w = p[lo:at + room + 1]
    return lo + int(np.argmax(np.minimum(w, 25) - pull * np.abs(np.arange(lo, lo + len(w)) - at)))


def pair(p, a, b, room, slack):
    """Two folds, of which it is known how far apart they are."""
    best = (-1e9, a, b)
    for i in range(max(0, a - room), a + room + 1):
        lo = i + b - a - slack
        w = p[lo:lo + 2 * slack + 1]
        if len(w):
            j = int(np.argmax(w))
            best = max(best, (min(p[i], 30) + min(w[j], 30) - 0.03 * abs(i - a), i, lo + j))
    return best[1:]


def parts(im, back, top=410):
    """The folds, and where each side is: x, y, w, h in points."""
    a = np.asarray(im.convert('RGB'))
    h, w = a.shape[:2]
    if back:
        x1, x2 = pair(lines(a, False, 480, min(1780, h - 60)), 553, 2656, 40, 24)
        y = fold(lines(a, True, 700, 2500), top, 30, 0.35)
        low = min(h, y + 1500)
        return (x1, x2, y), dict(top=(x1, max(0, y - DEEP), x2 - x1, min(y, DEEP), 2), spine=(x2, y, min(DEEP, w - x2), low - y, 0), other=(max(0, x1 - DEEP), y, min(DEEP, x1), low - y, 0))
    x1, x2 = pair(lines(a, False, 100, 1400), 602, 2708, 40, 24)
    y = fold(lines(a, True, 750, 2550), 1458, 40, 0.35)
    return (x1, x2, y), dict(bottom=(x1, y, x2 - x1, min(DEEP, h - y), 0))


# Of the boxes that stand upright, scanned by themselves: where the fold to the narrow side is, where the flap at the top ends, how high it is, and its depth.
UPRIGHT = {'nes': (1457, 446, 2102, 272), 'gb': (1455, 440, 1476, 283), 'gbc': (1455, 445, 1476, 283), 'gba': (1460, 455, 1476, 283)}


def upright(im, back, ID, left):
    """The same of a box that has one narrow side next to its front and the other next to its back, and a bottom without anything on it."""
    a = np.asarray(im.convert('RGB'))
    h, w = a.shape[:2]
    x, y, high, deep = UPRIGHT[ID]
    if left: x = w - x
    x = fold(lines(a, False, y + 100, y + high - 100), x, 45, 0.3)
    y1, y2 = pair(lines(a, True, 200 + (left and 300), 1300 + (left and 300)), y + 6, y + high + 6, 25, 14)
    side = (max(0, x - deep), y1, min(deep, x), y2 - y1, 0) if left else (x, y1, min(deep, w - x), y2 - y1, 0)
    face = (x, w - x) if left else (0, x)
    sides = {('other' if back else 'spine') if left else ('spine' if back else 'other'): side}
    if back: sides['top'] = (face[0], max(0, y1 - deep), face[1], min(deep, y1), 2)
    return (x, y1, y2), sides


def place(at, size): return [round(at[0] / size[0] * 1e4), round(at[1] / size[1] * 1e4), round(at[2] / size[0] * 1e4), round(at[3] / size[1] * 1e4), at[4]]


def show(im, sides, name):
    """Every side as it is cut, one box to a row."""
    if len(sys.argv) > 5:
        for k, (x, y, w, h, t) in sides.items():
            c = im.crop((x, y, x + w, y + h)).rotate(-90 * t, expand=True)
            if k in ('spine', 'other'): c = c.rotate(90, expand=True)
            c.convert('RGB').resize((420, 71)).save(f'{sys.argv[5]}/{name}-{k}.png')


def box(job):
    """One of those that Near scanned."""
    number, folder = job
    found, folds = {}, []
    with zipfile.ZipFile(sys.argv[1]) as z:
        there = set(z.namelist())
        for f in ('front', 'back'):
            n, over = f'{folder}{f}.jpg', False
            if n not in there: continue
            im = Image.open(io.BytesIO(z.read(n)))
            if not (3100 < im.width < 3350 and 1850 < im.height < 1960):
                # Another box than all others, of which some came in the usual one as well.
                n = f'{folder}{f}-alternate.jpg'
                if n not in there: folds.append((f, im.size, 'left out')); continue
                im = Image.open(io.BytesIO(z.read(n)))
                over = f == 'front'  # Those lie upside down.
                if over: im = im.rotate(180)
            at, sides = parts(im, f == 'back')
            folds.append((f, im.size, at))
            show(im, sides, f'{number:04}')
            for k, (x, y, w, h, t) in sides.items():
                found[k] = [NEAR + n, *place((im.width - x - w, im.height - y - h, w, h, (t + 2) % 4) if over else (x, y, w, h, t), im.size)]
    return folder.split('/')[-3], found, folds


if __name__ == '__main__':
    out, look = {}, {}
    singles = json.load(open(sys.argv[3], encoding='utf8'))
    for i, (item, (ID, title, files)) in enumerate(singles.items()):
        for f in files:
            back = 'Back' in f
            im = Image.open(f"{sys.argv[2]}/{item}@{'b' if back else 'f'}.jpg").convert('RGB')
            im = im.resize((im.width // 2, im.height // 2), Image.LANCZOS)
            folds, sides = parts(im, back, 360) if ID == 'n64' else upright(im, back, ID, item in LEFT)
            for k, v in sides.items(): out.setdefault(ID, {}).setdefault(title.split(' [')[0], {})[k] = [f'{item}/{f}', *place(v, im.size)]
            look.setdefault(item, []).append(folds)
            show(im, sides, f's{i:03}')
    if sys.argv[1] != '-':
        with zipfile.ZipFile(sys.argv[1]) as z: folders = sorted({n[:n.rindex('/') + 1] for n in z.namelist() if n.endswith('/box/back.jpg')})
        with multiprocessing.Pool(4) as p:
            for title, found, folds in p.imap(box, enumerate(folders)):
                if found: out.setdefault('snes', {})[title] = found
                look[title] = folds
        out['snes']['Mario Paint'] = MARIO_PAINT
    json.dump(out, open(sys.argv[4], 'w', encoding='utf8'), ensure_ascii=False)
    json.dump(look, open(sys.argv[4] + '.folds', 'w', encoding='utf8'), ensure_ascii=False)
    print({k: len(v) for k, v in out.items()}, 'left out:', [k for k, v in look.items() if any(len(x) > 2 and x[2] == 'left out' for x in v)])
