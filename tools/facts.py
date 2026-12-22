"""Makes src/data/<system>.json.gz: what the plugin knows about each game of a system, so that nothing has to be looked up while it runs.

  python tools/facts.py <checkout of github.com/libretro/libretro-database> <folder that keeps answers for another run> <system> [--list]

The systems are those in SYSTEMS below.

Names, makers, years, genres and players are from libretro-database, descriptions from the English Wikipedia. Both are CC BY-SA 4.0, and so is the result.
"""
import collections, gzip, html, json, os, re, sys, time, unicodedata, urllib.parse, urllib.request

db = sys.argv[1]
cache = sys.argv[2]
ID = sys.argv[3]
# The name in libretro's collections, and the lists of its games on Wikipedia.
SYSTEMS = {
    'snes': ('Nintendo - Super Nintendo Entertainment System', ['List of Super Nintendo Entertainment System games']),
    'nes': ('Nintendo - Nintendo Entertainment System', ['List of Nintendo Entertainment System games']),
    'gb': ('Nintendo - Game Boy', ['List of Game Boy games']),
    'gbc': ('Nintendo - Game Boy Color', ['List of Game Boy Color games']),
    'gba': ('Nintendo - Game Boy Advance', ['List of Game Boy Advance games']),
    'genesis': ('Sega - Mega Drive - Genesis', ['List of Sega Genesis games']),
    'sms': ('Sega - Master System - Mark III', ['List of Master System games']),
    'gg': ('Sega - Game Gear', ['List of Game Gear games']),
    'n64': ('Nintendo - Nintendo 64', ['List of Nintendo 64 games']),
    'psx': ('Sony - PlayStation', ['List of PlayStation games (A–L)', 'List of PlayStation games (M–Z)']),
}
NAME, LISTS = SYSTEMS[ID]
SYSTEM = NAME + '.dat'
DISCS = ID == 'psx'  # Its games are known by the number on the disc, not by a checksum.


def api(**q):
    q |= dict(format='json', formatversion='2')
    key = re.sub(r'\W+', '_', json.dumps(q))[:60] + format(__import__('zlib').crc32(json.dumps(q).encode()), '08x')
    if cache and os.path.exists(f'{cache}/{key}'): return json.load(open(f'{cache}/{key}', encoding='utf8'))
    request = urllib.request.Request('https://en.wikipedia.org/w/api.php', urllib.parse.urlencode(q).encode(), {'User-Agent': 'retro-games-facts/1.0 (python-urllib)'})
    for wait in (5, 20, 60, None):
        try:
            with urllib.request.urlopen(request, timeout=30) as r: answer = json.load(r)
            break
        except urllib.error.HTTPError as e:
            if e.code != 429 or wait is None: raise
            after = e.headers.get('Retry-After') or ''
            time.sleep(max(wait, int(after) if after.isdigit() else 0))
    if cache: json.dump(answer, open(f'{cache}/{key}', 'w', encoding='utf8'))
    time.sleep(2)  # Wikipedia asks for patience.
    return answer


def plain(name):
    """The name without what differs between two ways to write it."""
    name = unicodedata.normalize('NFKD', html.unescape(name).replace('×', 'x').replace('&', ' and '))
    name = ''.join(c for c in name if not unicodedata.combining(c)).lower()
    name = re.sub(r"['’.!?]", '', re.sub(r' rev \w+$', '', name))
    words = re.sub(r'[^a-z0-9]+', ' ', name).split()
    roman = dict(ii='2', iii='3', iv='4', v='5', vi='6', vii='7', viii='8')
    return ' '.join(roman.get(w, w) for w in words if w not in ('the', 'a', 'and'))


# ---- Descriptions ----
text = '\n'.join(api(action='parse', page=page, prop='wikitext', redirects='1')['parse']['wikitext'] for page in LISTS)
articles = {}
for row in text.split('\n|-'):
    cell = re.search(r"\n[|!](?:[^\n|\[]*\|)?\s*(''.*)", row)
    if not cell: continue
    cell = re.sub(r'<ref.*?(</ref>|/>)', '', cell[1])
    links = re.findall(r'\[\[([^\]|]+)(?:\|([^\]]*))?\]\]', cell)
    links = [(t, s) for t, s in links if '#' not in t]
    if not links: continue
    target = links[0][0][0].upper() + links[0][0][1:].replace('_', ' ')
    names = [s or t for t, s in links] + [re.sub(r'\s*\([^)]*\)$', '', target)]
    names += re.split(r'<br\s*/?>|\{\{|\}\}|\||•|\n', re.sub(r"\[\[(?:[^\]|]*\|)?([^\]]*)\]\]", r'\1', cell))
    for n in names:
        n = re.sub(r"<[^>]*>|'''?|\b(JP|NA|PAL|EU|vgrelease|vgrtbl|efn.*)\b", '', n)
        if len(plain(n)) > 1: articles.setdefault(plain(n), target)

if ID == 'snes':
  for name, target in (('Final Fantasy III', 'Final Fantasy VI'), ('Final Fantasy II', 'Final Fantasy IV'), ('Street Fighter II Turbo', 'Street Fighter II: Hyper Fighting')):
    articles[plain(name)] = target
targets = sorted(set(articles.values()))
extracts = {}
for i in range(0, len(targets), 20):
    q = dict(action='query', prop='extracts', exintro='1', explaintext='1', exlimit='20', redirects='1', titles='|'.join(targets[i:i + 20]))
    answer = api(**q)['query']
    pages = {p['title']: p.get('extract', '') for p in answer['pages']}
    moved = {m['from']: m['to'] for m in answer.get('normalized', []) + answer.get('redirects', [])}
    for t in targets[i:i + 20]:
        end = t
        for _ in range(3): end = moved.get(end, end)
        extracts[t] = (end, pages.get(end, ''))


def shorten(t, most=620):
    t = re.sub(r'\s*\((?=[^)]*(?:Japanese|Hepburn|lit\.|stylized|pronounced|;|[^\x00-\u024f]))[^()]*(?:\([^()]*\)[^()]*)*\)', '', t)
    t = re.sub(r'\s+', ' ', t.replace(' ,', ',')).strip()
    if len(t) <= most: return t
    cut = t[:most]
    ends = [m.end() for m in re.finditer(r'[.!?]["”]?(?= [A-Z0-9"“])', cut) if not re.search(r'(\b[A-Z]|\b(Dr|Mr|vs|Vs|St|No|Jr|Co|al))$', cut[:m.start()])]
    return cut[:ends[-1]] if ends and ends[-1] > 80 else cut[:cut.rfind(' ')] + '…'


# ---- Facts ----
def read(folder):
    path = f'{db}/metadat/{folder}/{SYSTEM}'.replace('//', '/')
    if not os.path.exists(path): return
    for block in re.findall(r'\ngame \((.*?)\n\)', open(path, encoding='utf8').read(), re.S):
        fields = dict((k, v.strip('"')) for k, v in re.findall(r'^\s*(\w+) ("[^\n]*"|\d+)\s*$', block, re.M))
        if DISCS:
            for n in set(re.findall(r'\bserial "([A-Z]{4}-\d{5})', block)): yield n, fields
        else:
            for crc in re.findall(r'\bcrc ([0-9A-Fa-f]{8})', block): yield crc.upper(), fields


GENRES = {'Role-playing (RPG)': 'Role-playing', "Beat'em Up": "Beat 'em up", "Shoot'em Up": "Shoot 'em up", 'Sports with Animals': 'Sports', 'Hunting and Fishing': 'Sports',
          'Lightgun Shooter': 'Light gun', 'Various': None, 'Adult': None, 'Casual Game': 'Puzzle', 'Music / Dancing': 'Music', 'Board': 'Board and cards', 'Card': 'Board and cards', 'Gambling': 'Board and cards',
          'Gun': 'Light gun', 'Dancing': 'Music', 'Chess': 'Board and cards', 'Shogi': 'Board and cards', 'Mahjong': 'Board and cards', 'Basketball': 'Sports', 'Football': 'Sports', 'Tennis': 'Sports',
          'Boxing': 'Sports', 'Wrestling': 'Sports', 'Mini Games': 'Party', 'Interactive Comic': 'Adventure', 'Interactive Movie': 'Adventure', 'Sound Novel': 'Adventure', 'Breakout': 'Puzzle', 'Data': None}
games = collections.OrderedDict()
for folder in ('redump', 'no-intro', 'libretro-dats', 'homebrew', 'tosec'):
    if os.path.exists(f'{db}/metadat/{folder}/{SYSTEM}'):
        for crc, f in read(folder):
            if 'name' in f: games.setdefault(crc, {'n': f['name']})
for folder, field, key in (('developer', 'developer', 'd'), ('publisher', 'publisher', 'p'), ('genre', 'genre', 'g'), ('releaseyear', 'releaseyear', 'y'),
                           ('maxusers', 'users', 'u'), ('franchise', 'franchise', 's'), ('enhancement_hw', 'enhancement_hw', 'h'),
                           *([('', k, k[0]) for k in ('developer', 'publisher', 'genre', 'releaseyear', 'users')] if DISCS else [])):
    if key == 'r': key = 'y'
    for crc, f in read(folder):
        if crc in games and field in f:
            value = f[field]
            if key == 'g': value = GENRES.get(value.split(' / ')[0], value.split(' / ')[0])
            if key in 'yu': value = int(value) if value.isdigit() else None
            if value: games[crc].setdefault(key, value)

if DISCS:
    # Which games know a controller with sticks.
    for block in re.findall(r'\ngame \((.*?)\n\)', open(f'{db}/metadat/{SYSTEM}', encoding='utf8').read(), re.S) + re.findall(r'\ngame \((.*?)\n\)', open(f'{db}/metadat/analog/{SYSTEM}', encoding='utf8').read(), re.S):
        if re.search(r'\n\s*analog 1', block):
            for n in re.findall(r'\bserial "([A-Z]{4}-\d{5})', block):
                if n in games: games[n]['a'] = 1

# Versions of one game share what is known about any of them.
def title(name): return re.sub(r'\s*[\(\[].*', '', name)
def turned(t):
    m = re.match(r'(.*?), (The|A|An|Les|Le|La|Der|Die|Das)\b(.*)', t)
    return f'{m[2]} {m[1]}{m[3]}' if m else t
joined = {k.replace(' ', ''): v for k, v in articles.items()}
def article(names):
    for x in names:
        if x in articles: return articles[x]
        if x.replace(' ', '') in joined: return joined[x.replace(' ', '')]
    # A name that is only the start of a longer one, when no other game starts like it and no number tells them apart.
    x = names[0]
    longer = {articles[k] for k in articles if k.startswith(x + ' ') and not re.match(r'\d', k[len(x) + 1:])}
    return longer.pop() if len(longer) == 1 and (' ' in x or len(x) > 6) else None
known = {}
for g in games.values():
    for k in 'dpguysh':
        if k in g: known.setdefault(plain(turned(title(g['n']))), {}).setdefault(k, g[k])
texts, places, found, names = [], {}, set(), set()
for g in games.values():
    t = plain(turned(title(g['n'])))
    names.add(t)
    for k in 'dpgus':
        if k in known.get(t, {}): g.setdefault(k, known[t][k])
    tries = [t] + [plain(x) for x in re.split(r' - ', turned(title(g['n']))) if len(plain(x)) > 9]
    target = article(tries)
    if target:
        end, extract = extracts[target]
        if not re.search(r'\bgames?\b|\bRPG\b|shooter|platformer|simulat', extract[:700]): continue
        found.add(t)
        if end not in places: places[end] = len(texts); texts.append([end, shorten(extract)])
        g['t'] = places[end]

# ---- Pictures ----
# Which ones the collection of libretro has. A version without its own gets those of another version, best of the same country.
THUMBS = 'https://api.github.com/repos/libretro-thumbnails/' + NAME.replace(' ', '_') + '/git/trees/'
def tree(sha):
    file = f'{cache}/tree_{ID}_{sha}' if cache else None
    if file and os.path.exists(file): return json.load(open(file, encoding='utf8'))
    with urllib.request.urlopen(urllib.request.Request(THUMBS + sha, headers={'User-Agent': 'retro-games-facts'}), timeout=60) as r: answer = json.load(r)['tree']
    if file: json.dump(answer, open(file, 'w', encoding='utf8'))
    return answer
folders = {t['path']: t['sha'] for t in tree('master')}
pictures, index = [], {}
for key, folder in (('b', 'Named_Boxarts'), ('c', 'Named_Snaps'), ('i', 'Named_Titles'), ('l', 'Named_Logos')):
    files = {t['path'][:-4] for t in tree(folders[folder]) if t['path'].endswith('.png') and t['mode'] == '100644' and t.get('size', 0) > 300}
    by = {}
    for f in sorted(files): by.setdefault(plain(turned(title(f))), []).append(f)
    count = 0
    for g in games.values():
        own = re.sub(r'[&*/:`<>?\\|"]', '_', g['n'])
        best = own if own in files else None
        if best is None and (others := by.get(plain(turned(title(g['n']))))):
            land = next((c for c in ('USA', 'Europe', 'Japan') if c in g['n']), 'USA')
            best = min(others, key=lambda f: (land not in f, 'USA' not in f, len(f)))
        if best is None: continue
        count += 1
        if best not in index: index[best] = len(pictures); pictures.append(best)
        g[key] = index[best]
    print(folder, len(files), 'files, for', count, 'of', len(games))
out = dict(pictures=pictures, source='libretro-database and Wikipedia, CC BY-SA 4.0', texts=texts, games=games)
raw = json.dumps(out, ensure_ascii=False, separators=(',', ':')).encode()
here = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
os.makedirs(f'{here}/src/data', exist_ok=True)
with open(f'{here}/src/data/{ID}.json.gz', 'wb') as f: f.write(gzip.compress(raw, 9, mtime=0))
print(len(games), 'files,', len(names), 'games,', len(found), 'with a description,', len(texts), 'articles,', len(raw) >> 10, 'KB,', os.path.getsize(f'{here}/src/data/{ID}.json.gz') >> 10, 'KB packed')
if '--list' in sys.argv: print('\n'.join(sorted(names - found)))
