"""Makes src/data/arcade.json.gz, boxes/arcade.json.gz and media/arcade.json.gz: what the plugin knows about each arcade game that our build of MAME runs.

  python tools/arcade.py <checkout of github.com/libretro/libretro-database> <folder that keeps answers> <sources of MAME> <LaunchBox' Metadata.zip>

The games are those in the files of core/arcade.txt. Their names, makers and years are read from MAME's own sources, how they are played from its older lists
in libretro-database, kinds of games and scans from the LaunchBox Games Database, and descriptions from the English Wikipedia (CC BY-SA 4.0).
"""
import collections, gzip, html, json, os, re, sys, time, unicodedata, urllib.error, urllib.parse, urllib.request, zipfile, zlib
import xml.etree.ElementTree as ET

db, cache, mame, launchbox = sys.argv[1:5]
here = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
os.makedirs(cache, exist_ok=True)


def api(**q):
    q |= dict(format='json', formatversion='2')
    key = re.sub(r'\W+', '_', json.dumps(q))[:60] + format(zlib.crc32(json.dumps(q).encode()), '08x')
    if os.path.exists(f'{cache}/{key}'): return json.load(open(f'{cache}/{key}', encoding='utf8'))
    request = urllib.request.Request('https://en.wikipedia.org/w/api.php', urllib.parse.urlencode(q).encode(), {'User-Agent': 'retro-games-facts/1.0 (python-urllib)'})
    for wait in (5, 20, 60, None):
        try:
            with urllib.request.urlopen(request, timeout=30) as r: answer = json.load(r)
            break
        except urllib.error.HTTPError as e:
            if e.code != 429 or wait is None: raise
            after = e.headers.get('Retry-After') or ''
            time.sleep(max(wait, int(after) if after.isdigit() else 0))
    json.dump(answer, open(f'{cache}/{key}', 'w', encoding='utf8'))
    time.sleep(1)  # Wikipedia asks for patience.
    return answer


def plain(name):
    name = unicodedata.normalize('NFKD', html.unescape(name).replace('×', 'x').replace('&', ' and '))
    name = ''.join(c for c in name if not unicodedata.combining(c)).lower()
    words = re.sub(r'[^a-z0-9]+', ' ', re.sub(r"['’.!?]", '', name)).split()
    roman = dict(ii='2', iii='3', iv='4', v='5', vi='6', vii='7', viii='8')
    return ' '.join(roman.get(w, w) for w in words if w not in ('the', 'a', 'and'))


def shorten(t, most=620):
    t = re.sub(r'\s*\((?=[^)]*(?:Japanese|Hepburn|lit\.|stylized|pronounced|;|[^\x00-\u024f]))[^()]*(?:\([^()]*\)[^()]*)*\)', '', t)
    t = re.sub(r'\s+', ' ', t.replace(' ,', ',')).strip()
    if len(t) <= most: return t
    cut = t[:most]
    ends = [m.end() for m in re.finditer(r'[.!?]["”]?(?= [A-Z0-9"“])', cut) if not re.search(r'(\b[A-Z]|\b(Dr|Mr|vs|Vs|St|No|Jr|Co|al))$', cut[:m.start()])]
    return cut[:ends[-1]] if ends and ends[-1] > 80 else cut[:cut.rfind(' ')] + '…'


# ---- What the sources say ----
def pieces(inside):
    """What stands between the commas."""
    all, now, deep, quoted, before = [], '', 0, False, ''
    for c in inside:
        if c == '"' and before != '\\': quoted = not quoted
        elif not quoted: deep += (c == '(') - (c == ')')
        if c == ',' and not quoted and deep == 0: all.append(now.strip()); now = ''
        else: now += c
        before = c
    return all + [now.strip()]


def words(piece): return ''.join(re.findall(r'"((?:[^"\\]|\\.)*)"', piece)).replace('\\"', '"')


sets, disks = {}, set()
for file in open(f'{here}/core/arcade.txt', encoding='utf8').read().split():
    text = open(f'{mame}/{file}', encoding='utf8', errors='replace').read()
    text = re.sub(r'(?m)^\s*//.*$', '', re.sub(r'/\*.*?\*/', '', text, flags=re.S))
    disks |= {m[1] for m in re.finditer(r'ROM_START\(\s*(\w+)\s*\)(.*?)ROM_END', text, re.S) if 'DISK_IMAGE' in m[2]}
    for m in re.finditer(r'(?m)^\s*GAMEL?\s*\((.*?)\)\s*(?:$|//|(?=GAME))', text, re.S):
        a = pieces(m[1])
        if len(a) < 11: continue
        sets[a[1]] = dict(year=a[0], parent=None if a[2] == '0' else a[2], turned=a[7], by=words(a[8]), name=words(a[9]), flags=a[10])
bios = {k for k, v in sets.items() if 'BIOS_ROOT' in v['flags']}

# ---- How they are played ----
older = {}
with zipfile.ZipFile(f'{db}/metadat/mame/MAME 2015 XML.zip') as z, z.open('mame2015.xml') as f:
    for _, e in ET.iterparse(f):
        if e.tag not in ('game', 'machine'): continue
        if e.get('name') in sets and (i := e.find('input')) is not None:
            ways = [c.get('type') for c in i.findall('control')]
            older[e.get('name')] = dict(u=int(i.get('players') or 0), k=int(i.get('buttons') or 0), w=ways)
        e.clear()

kinds, books, pictures, others = {}, {}, collections.defaultdict(list), []
kept = f'{cache}/launchbox.json'
if os.path.exists(kept): kinds, books = json.load(open(kept, encoding='utf8'))
else:
    with zipfile.ZipFile(launchbox) as z:
        with z.open('Mame.xml') as f:
            for _, e in ET.iterparse(f):
                if e.tag == 'MameFile':
                    if g := e.findtext('Genre'): kinds[e.findtext('FileName')] = g
                    e.clear()
        with z.open('Metadata.xml') as f:
            steps = ET.iterparse(f, events=('start', 'end'))
            _, root = next(steps)
            for event, e in steps:
                if event != 'end': continue
                if e.tag == 'Game':
                    if e.findtext('Platform') == 'Arcade': books[e.findtext('DatabaseID')] = dict(names=[e.findtext('Name') or ''], wiki=e.findtext('WikipediaURL'), players=e.findtext('MaxPlayers'), year=(e.findtext('ReleaseDate') or '')[:4], pictures=[])
                elif e.tag == 'GameAlternateName': others.append((e.findtext('DatabaseID'), e.findtext('AlternateName') or ''))
                elif e.tag == 'GameImage': pictures[e.findtext('DatabaseID')].append((e.findtext('Type'), e.findtext('FileName'), e.findtext('Region') or ''))
                else: continue
                root.clear()
    for i, n in others:
        if i in books: books[i]['names'].append(n)
    for i in books: books[i]['pictures'] = pictures[i]
    json.dump([kinds, books], open(kept, 'w', encoding='utf8'))

by = {}
for rank in (0, 1):
    for b in books.values():
        for n in b['names'][:1] if rank == 0 else b['names'][1:]: by.setdefault(plain(n), b)

GENRES = {'Shooter': 'Shooter', 'Fighter': 'Fighting', 'Platform': 'Platform', 'Sports': 'Sports', 'Maze': 'Maze', 'Puzzle': 'Puzzle', 'Driving': 'Racing', 'Ball & Paddle': 'Ball and paddle', 'Climbing': 'Platform', 'Tabletop': 'Board game',
          'Casino': 'Casino', 'Quiz': 'Quiz', 'Rhythm': 'Music', 'MultiGame': 'Collection', 'Multiplay': 'Collection'}


def bare(name): return re.sub(r'\s*[\(\[].*', '', name)
def ways(name):
    """MAME gives every name a game had, as "Art of Fighting / Ryuuko no Ken"."""
    whole = bare(name)
    return [whole, *whole.split(' / '), whole.replace(' / ', ' '), whole.split(' / ')[0].split(' - ')[0]]


games, shown = {}, {}
for k, v in sets.items():
    if k in bios or 'IS_BIOS' in v['flags'] or v['name'] == '': continue
    root = v['parent'] if v['parent'] in sets and v['parent'] not in bios else k
    whole = v['name']
    # Only the first of its names is shown.
    title = bare(whole).split(' / ')[0].strip()
    tags = re.findall(r'\([^)]*\)', whole)
    g = dict(n=' '.join([title, *tags]), z=k)
    maker = re.sub(r'\s*\((.*?)\)', '', v['by'].replace('bootleg', '')).split(' / ')[0].strip()
    if maker and maker != '<unknown>': g['d'] = maker
    if v['year'][:4].isdigit(): g['y'] = int(v['year'][:4])
    if g0 := kinds.get(k) or kinds.get(root):
        g['g'] = ('Beat \'em up' if 'Scrolling' in g0 and g0.startswith('Fighter') else GENRES.get(g0.split('/')[0].strip(), g0.split('/')[0].strip()))
    old = older.get(k) or older.get(root) or {}
    book = next((by[plain(n)] for name in (whole, sets[root]['name']) for n in ways(name) if plain(n) in by), None)
    if old.get('u'): g['u'] = old['u']
    elif book and (book['players'] or '').isdigit() and int(book['players']): g['u'] = int(book['players'])
    if old.get('k'): g['k'] = old['k']
    if any(w in ('lightgun', 'trackball', 'paddle', 'dial', 'pedal', 'stick') for w in old.get('w', [])): g['w'] = next(w for w in old['w'] if w in ('lightgun', 'trackball', 'paddle', 'dial', 'pedal', 'stick'))
    if v['turned'] in ('ROT90', 'ROT270'): g['v'] = 1
    if v['parent'] in sets or v['parent']: g['r'] = v['parent']
    if k in disks: g['o'] = 1
    # What MAME itself says does not work yet.
    if re.search(r'NOT_WORKING|SKELETON', v['flags']): g['x'] = 1
    games[k], shown[k] = g, book

# ---- Descriptions ----
targets = {}
for k, b in shown.items():
    if b and (m := re.match(r'https?://en\.(?:m\.)?wikipedia\.org/wiki/([^#?]+)', b['wiki'] or '')): targets[k] = urllib.parse.unquote(m[1]).replace('_', ' ')
wanted, extracts = sorted(set(targets.values())), {}
for i in range(0, len(wanted), 20):
    answer = api(action='query', prop='extracts', exintro='1', explaintext='1', exlimit='20', redirects='1', titles='|'.join(wanted[i:i + 20]))['query']
    pages = {p['title']: p.get('extract', '') for p in answer['pages']}
    moved = {m['from']: m['to'] for m in answer.get('normalized', []) + answer.get('redirects', [])}
    for t in wanted[i:i + 20]:
        end = t
        for _ in range(3): end = moved.get(end, end)
        extracts[t] = (end, pages.get(end, ''))
texts, places = [], {}
for k, t in targets.items():
    end, extract = extracts[t]
    if not re.search(r'\bgames?\b|shooter|platformer|simulat', extract[:700]): continue
    if end not in places: places[end] = len(texts); texts.append([end, shorten(extract)])
    games[k]['t'] = places[end]

# ---- Pictures of the collection of libretro ----
def tree(sha):
    file = f'{cache}/tree_{sha}'
    if os.path.exists(file): return json.load(open(file, encoding='utf8'))
    with urllib.request.urlopen(urllib.request.Request('https://api.github.com/repos/libretro-thumbnails/MAME/git/trees/' + sha, headers={'User-Agent': 'retro-games-facts'}), timeout=60) as r: answer = json.load(r)['tree']
    json.dump(answer, open(file, 'w', encoding='utf8'))
    return answer


folders = {t['path']: t['sha'] for t in tree('master')}
found, index = [], {}
for key, folder in (('b', 'Named_Boxarts'), ('c', 'Named_Snaps'), ('i', 'Named_Titles'), ('l', 'Named_Logos')):
    if folder not in folders: continue
    files = {t['path'][:-4] for t in tree(folders[folder]) if t['path'].endswith('.png') and t['mode'] == '100644' and t.get('size', 0) > 300}
    near = {}
    for f in sorted(files, key=len, reverse=True): near[plain(bare(f).replace(' _ ', ' '))] = f
    count = 0
    for k, g in games.items():
        root = games.get(g.get('r'), g)
        tries = [sets[k]['name'], sets[root['z']]['name']]
        best = next((o for n in tries if (o := re.sub(r'[&*/:`<>?\\|"]', '_', n)) in files), None) or next((near[plain(w)] for n in tries for w in ways(n) if plain(w) in near), None)
        if best is None: continue
        count += 1
        if best not in index: index[best] = len(found); found.append(best)
        g[key] = index[best]
    print(folder, len(files), 'files, for', count, 'of', len(games))

# ---- Scans ----
def write(name, all):
    raw = json.dumps(all, ensure_ascii=False, separators=(',', ':')).encode()
    os.makedirs(os.path.dirname(f'{here}/src/data/{name}'), exist_ok=True)
    with open(f'{here}/src/data/{name}.json.gz', 'wb') as f: f.write(gzip.compress(raw, 9, mtime=0))
    return os.path.getsize(f'{here}/src/data/{name}.json.gz') >> 10


def scans(book, *want):
    for kind in want:
        own = [p for p in book['pictures'] if p[0] == kind]
        if own: return min(own, key=lambda p: ('United States', 'North America', '', 'World', 'Europe', 'Japan').index(p[2]) if p[2] in ('United States', 'North America', '', 'World', 'Europe', 'Japan') else 9)[1]


boxes, media = (([], {}, {}), ([], {}, {}))
def put(to, name):
    if name is None: return -1
    if name not in to[1]: to[1][name] = len(to[0]); to[0].append(name)
    return to[1][name]
for k, g in games.items():
    if not (b := shown[k]): continue
    sides = [put(boxes, scans(b, 'Advertisement Flyer - Front', 'Fanart - Box - Front')), put(boxes, scans(b, 'Advertisement Flyer - Back')), -1]
    if max(sides) >= 0: boxes[2][g['n']] = sides
    if (m := put(media, scans(b, 'Arcade - Marquee'))) >= 0: media[2][g['n']] = m
print('flyers', len(boxes[2]), 'marquees', len(media[2]))
# What is no game: the shared chips of a board, and the programs that boards of several games start with.
parts = sorted(bios | set(re.findall(r'\w+', open(f'{here}/tools/arcade-parts.txt').read())))
for g in games.values(): g['n'] = g['n'][:120]
a = write('arcade', dict(pictures=found, source='MAME, libretro-database, LaunchBox Games Database and Wikipedia, CC BY-SA 4.0', texts=texts, parts=parts, games={format(zlib.crc32(k.encode()), '08X'): g for k, g in games.items()}))
b, c = write('boxes/arcade', dict(source='LaunchBox Games Database', pictures=boxes[0], games=boxes[2])), write('media/arcade', dict(source='LaunchBox Games Database', pictures=media[0], games=media[2]))
print(len(games), 'sets,', sum('t' in g for g in games.values()), 'with a description,', len(texts), 'articles,', a, b, c, 'KB')
