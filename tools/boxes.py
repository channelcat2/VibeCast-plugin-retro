"""Makes src/data/boxes/<system>.json.gz: which pictures of the LaunchBox Games Database show the front, the back and the spine of each box that facts.py knows.

  python tools/boxes.py <Metadata.zip from https://gamesdb.launchbox-app.com/Metadata.zip> <folder that keeps what was read for another run> [system ...]

Only the names of the pictures are kept. The plugin fetches those of one game when somebody takes its box into the hand. Run it again after facts.py.
"""
import collections, json, os, sys, zipfile
import xml.etree.ElementTree as ET
from matching import near, names, plain, tries, turned, write

PLATFORMS = {
    'snes': 'Super Nintendo Entertainment System', 'nes': 'Nintendo Entertainment System', 'gb': 'Nintendo Game Boy', 'gbc': 'Nintendo Game Boy Color', 'gba': 'Nintendo Game Boy Advance',
    'genesis': 'Sega Genesis', 'sms': 'Sega Master System', 'gg': 'Sega Game Gear', 'n64': 'Nintendo 64', 'psx': 'Sony Playstation', 'ps2': 'Sony Playstation 2', 'gc': 'Nintendo GameCube', 'wii': 'Nintendo Wii',
    'xbox': 'Microsoft Xbox', 'x360': 'Microsoft Xbox 360', 'ps3': 'Sony Playstation 3', 'dos': 'MS-DOS', 'dc': 'Sega Dreamcast', 'wiiu': 'Nintendo Wii U', 'mac': 'Apple Mac OS',
}
# Pictures that are called a box there and are none, but one of the screen or one that somebody painted.
NONE = {'567db34f', 'b3b9099c', 'cec3fef1', '603b821d', '7fe69a8e', 'd24bc2c1'}
# Scans of a real box first, then those that somebody mended, then those that somebody drew anew.
KINDS = {'Box - Front': 'f0', 'Box - Front - Reconstructed': 'f1', 'Fanart - Box - Front': 'f2', 'Box - Back': 'b0', 'Box - Back - Reconstructed': 'b1', 'Fanart - Box - Back': 'b2', 'Box - Spine': 's0'}


def load(source, cache):
    kept = f'{cache}/boxes_source.json'
    if os.path.exists(kept) and os.path.getmtime(kept) > os.path.getmtime(source): return json.load(open(kept, encoding='utf8'))
    ours = {v: k for k, v in PLATFORMS.items()}
    games, others, pictures = {}, [], []
    with zipfile.ZipFile(source) as z, z.open('Metadata.xml') as f:
        steps = ET.iterparse(f, events=('start', 'end'))
        _, root = next(steps)
        for event, e in steps:
            if event != 'end': continue
            if e.tag == 'Game':
                if e.findtext('Platform') in ours: games[e.findtext('DatabaseID')] = dict(system=ours[e.findtext('Platform')], names=[e.findtext('Name') or ''], pictures=[])
            elif e.tag == 'GameAlternateName': others.append((e.findtext('DatabaseID'), e.findtext('AlternateName') or ''))
            elif e.tag == 'GameImage':
                if kind := KINDS.get(e.findtext('Type')): pictures.append((e.findtext('DatabaseID'), kind, e.findtext('FileName'), e.findtext('Region') or ''))
            else: continue
            root.clear()
    for i, n in others:
        if i in games: games[i]['names'].append(n)
    for i, *p in pictures:
        if i in games and p[1][:8] not in NONE: games[i]['pictures'].append(p)
    out = [g for g in games.values() if g['pictures']]
    os.makedirs(cache, exist_ok=True)
    json.dump(out, open(kept, 'w', encoding='utf8'))
    return out


if __name__ == '__main__':
    everything = load(*sys.argv[1:3])
    for ID in sys.argv[3:] or list(PLATFORMS):
        by = collections.defaultdict(list)
        for g in everything:
            if g['system'] == ID:
                for n, name in enumerate(g['names']): by[plain(turned(name))].append((n > 0, g['pictures']))
        every, index, games, count = [], {}, {}, collections.Counter()
        for name in names(ID):
            shown = next(([p for _, ps in sorted(by[t], key=lambda x: x[0]) for p in ps] for t in tries(name) if t in by), None)
            if not shown: continue
            sides = []
            for side in 'fbs':
                best = next((p[1] for group in near(name) for p in sorted((p for p in shown if p[0][0] == side), key=lambda p: p[0]) if p[2] in group), None)
                if best is not None:
                    count[side] += 1
                    if best not in index: index[best] = len(every); every.append(best)
                sides.append(-1 if best is None else index[best])
            if max(sides) >= 0: games[name] = sides
        if ID == 'dos' and 'Myst' not in games: # It was for Windows, so only its box for the Macintosh is in these lists.
            mac = [p for g in everything if g['system'] == 'mac' and 'Myst' in g['names'] for p in g['pictures']]
            sides = [next((p[1] for p in sorted(p for p in mac if p[0][0] == side)), None) for side in 'fbs']
            games['Myst'] = [-1 if s is None else (every.append(s), len(every) - 1)[1] for s in sides]
        size = write('boxes', ID, dict(source='LaunchBox Games Database', pictures=every, games=games))
        print(f"{ID}: of {len(names(ID))} versions {count['f']} have a front, {count['b']} a back, {count['s']} a spine, {size} KB")
