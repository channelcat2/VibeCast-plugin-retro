"""Makes src/data/media/<system>.json.gz: which picture of the LaunchBox Games Database shows the cartridge or the disc of each game that facts.py knows.

  python tools/media.py <Metadata.zip from https://gamesdb.launchbox-app.com/Metadata.zip> <folder that keeps what was read for another run> [system ...]

Only the names of the pictures are kept. The plugin fetches the picture of a game when the game room first shows it. Run it again after facts.py.
"""
import collections, gzip, html, json, os, re, sys, unicodedata, zipfile
import xml.etree.ElementTree as ET
from matching import ALSO

PLATFORMS = {
    'snes': 'Super Nintendo Entertainment System', 'nes': 'Nintendo Entertainment System', 'gb': 'Nintendo Game Boy', 'gbc': 'Nintendo Game Boy Color', 'gba': 'Nintendo Game Boy Advance',
    'genesis': 'Sega Genesis', 'sms': 'Sega Master System', 'gg': 'Sega Game Gear', 'n64': 'Nintendo 64', 'psx': 'Sony Playstation', 'ps2': 'Sony Playstation 2', 'gc': 'Nintendo GameCube', 'wii': 'Nintendo Wii',
    'xbox': 'Microsoft Xbox', 'x360': 'Microsoft Xbox 360', 'ps3': 'Sony Playstation 3', 'dc': 'Sega Dreamcast', 'wiiu': 'Nintendo Wii U',
}
DISCS = ('psx', 'ps2', 'gc', 'wii', 'xbox', 'x360', 'ps3', 'dc', 'wiiu')
source, cache = sys.argv[1:3]
wanted = sys.argv[3:] or list(PLATFORMS)
here = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


def plain(name):
    """The name without what differs between two ways to write it."""
    name = unicodedata.normalize('NFKD', html.unescape(name).replace('×', 'x').replace('&', ' and '))
    name = ''.join(c for c in name if not unicodedata.combining(c)).lower()
    name = re.sub(r"['’.!?]", '', name)
    roman = dict(ii='2', iii='3', iv='4', v='5', vi='6', vii='7', viii='8')
    return ''.join(roman.get(w, w) for w in re.sub(r'[^\w]+|_', ' ', name).split() if w not in ('the', 'a', 'an', 'and'))


def turned(t):
    m = re.match(r'(.*?), (The|A|An|Les|Le|La|Der|Die|Das)\b(.*)', t)
    return f'{m[2]} {m[1]}{m[3]}' if m else t


def load():
    """The games of our systems with their names and pictures, out of half a gigabyte."""
    kept = f'{cache}/media_source.json'
    if os.path.exists(kept) and os.path.getmtime(kept) > os.path.getmtime(source): return json.load(open(kept, encoding='utf8'))
    ours = {v: k for k, v in PLATFORMS.items()}
    games, names, pictures = {}, [], []
    with zipfile.ZipFile(source) as z, z.open('Metadata.xml') as f:
        steps = ET.iterparse(f, events=('start', 'end'))
        _, root = next(steps)
        for event, e in steps:
            if event != 'end': continue
            if e.tag == 'Game':
                if e.findtext('Platform') in ours: games[e.findtext('DatabaseID')] = dict(system=ours[e.findtext('Platform')], names=[e.findtext('Name') or ''], pictures=[])
            elif e.tag == 'GameAlternateName': names.append((e.findtext('DatabaseID'), e.findtext('AlternateName') or ''))
            elif e.tag == 'GameImage':
                # Fan art of a cartridge is mostly the real sticker drawn anew, so it is the second choice.
                kind = {'Cart - Front': 'C0', 'Disc': 'D0', 'Fanart - Cart - Front': 'C1', 'Fanart - Disc': 'D1'}.get(e.findtext('Type'))
                if kind: pictures.append((e.findtext('DatabaseID'), kind, e.findtext('FileName'), e.findtext('Region') or ''))
            else: continue
            root.clear()
    for i, n in names:
        if i in games: games[i]['names'].append(n)
    for i, *p in pictures:
        if i in games: games[i]['pictures'].append(p)
    out = [g for g in games.values() if g['pictures']]
    os.makedirs(cache, exist_ok=True)
    json.dump(out, open(kept, 'w', encoding='utf8'))
    return out


# How their regions are called, by ours. The nearest come first. No region means the first one that somebody had, mostly the American.
AMERICA, EUROPE, JAPAN, REST = ['North America', 'United States', 'Canada'], ['Europe', 'United Kingdom', 'Germany', 'France', 'Spain', 'Italy', 'The Netherlands', 'Sweden', 'Oceania', 'Australia'], ['Japan', 'Asia', 'Korea', 'China', 'Hong Kong'], ['', 'World']
def near(name):
    lands = {l for t in re.findall(r'\(([^)]*)\)', name) for l in t.split(', ')}
    if lands & {'USA', 'World', 'Canada', 'Brazil'}: return [AMERICA, REST, EUROPE]
    if lands & {'Japan', 'Korea', 'Asia', 'China', 'Taiwan', 'Hong Kong'}: return [JAPAN, REST]
    own = [{'UK': 'United Kingdom'}.get(l, l) for l in lands]
    return [[l for l in own if l in EUROPE], ['Europe'], EUROPE, REST, AMERICA] if lands & {'Europe', 'UK', 'Germany', 'France', 'Spain', 'Italy', 'Australia', 'Sweden', 'Netherlands'} else [REST, AMERICA, EUROPE]


everything = load()
for ID in wanted:
    kind = 'D' if ID in DISCS else 'C'
    by = collections.defaultdict(list)
    for g in everything:
        if g['system'] != ID: continue
        shown = [p for p in g['pictures'] if p[0][0] == kind]
        if shown:
            for n, name in enumerate(g['names']): by[plain(turned(name))].append((n > 0, shown))
    facts = json.load(gzip.open(f'{here}/src/data/{ID}.json.gz'))['games']
    pictures, index, games, titles, found = [], {}, {}, set(), set()
    for name in sorted({f['n'] for f in facts.values()}):
        title = turned(re.sub(r'\s*[\(\[].*', '', name))
        titles.add(title)
        tries = [plain(title)] + ([plain(title.split(' - ')[0] + title.split(' - ')[-1])] if title.count(' - ') > 1 else []) + ([plain(ALSO[name])] if name in ALSO else [])
        shown = next(([p for _, ps in sorted(by[t], key=lambda x: x[0]) for p in ps] for t in tries if t in by), None)
        if not shown: continue
        best = next((p for group in near(name) for p in sorted(shown, key=lambda p: p[0]) if p[2] in group), None)
        if best is None: continue
        found.add(title)
        if best[1] not in index: index[best[1]] = len(pictures); pictures.append(best[1])
        games[name] = index[best[1]]
    raw = json.dumps(dict(source='LaunchBox Games Database', pictures=pictures, games=games), ensure_ascii=False, separators=(',', ':')).encode()
    os.makedirs(f'{here}/src/data/media', exist_ok=True)
    with open(f'{here}/src/data/media/{ID}.json.gz', 'wb') as f: f.write(gzip.compress(raw, 9, mtime=0))
    print(f"{ID}: {len(pictures)} pictures, for {len(games)} of {len({f['n'] for f in facts.values()})} versions, {len(found)} of {len(titles)} games, {os.path.getsize(f'{here}/src/data/media/{ID}.json.gz') >> 10} KB")
