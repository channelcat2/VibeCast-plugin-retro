"""Makes src/data/mac.json.gz: what the plugin knows about games for the first Macintosh computers. They are known by their name alone.

  python tools/facts_mac.py <folder that keeps answers for another run> <Metadata.zip from https://gamesdb.launchbox-app.com/Metadata.zip>

Which games there are and what they are about is from the English Wikipedia (CC BY-SA 4.0), makers, years and kinds are from Wikidata (CC0). There is no
collection of their boxes, so a game that came out for DOS as well has the box and the title from there. The names of games that nobody wrote an article about are from the LaunchBox Games Database, for their boxes, which
boxes.py finds. Those in OWN are from the games themselves, mostly shareware, and tools/mac_covers.py makes a cover for them. Run it again after facts.py
dos, and boxes.py mac after it.
"""
import gzip, html, json, os, re, sys, time, unicodedata, urllib.parse, urllib.request, zipfile
import xml.etree.ElementTree as ET

cache = sys.argv[1]
os.makedirs(cache, exist_ok=True)
here = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


def get(name, url, q):
    file = f'{cache}/mac_{name}'
    if os.path.exists(file): return json.load(open(file, encoding='utf8'))
    request = urllib.request.Request(url, urllib.parse.urlencode(q).encode(), {'User-Agent': 'retro-games-facts/1.0 (python-urllib)', 'Accept': 'application/sparql-results+json' if 'sparql' in url else 'application/json'})
    for wait in (10, 60, None):
        try:
            with urllib.request.urlopen(request, timeout=120) as r: answer = json.load(r)
            break
        except urllib.error.HTTPError as e:
            if e.code not in (429, 502, 503, 504) or wait is None: raise
            time.sleep(wait)
    json.dump(answer, open(file, 'w', encoding='utf8'))
    time.sleep(1)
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


WIKI = 'https://en.wikipedia.org/w/api.php'
titles, after, n = [], {}, 0
while True:
    answer = get(f'list{n}', WIKI, dict(action='query', list='categorymembers', cmtitle='Category:Classic Mac OS games', cmlimit='500', cmnamespace='0', format='json', formatversion='2', **after))
    titles += [m['title'] for m in answer['query']['categorymembers']]
    if 'continue' not in answer: break
    after, n = answer['continue'], n + 1
titles = [t for t in titles if not re.search(r'^List of|\((series|video game series|franchise)\)', t)]

KINDS = [('role-playing', 'Role-playing'), ('fighting', 'Fighting'), ("beat 'em up", "Beat 'em up"), ("shoot 'em up", "Shoot 'em up"), ('shooter', 'Shooter'), ('racing', 'Racing'), ('pinball', 'Pinball'), ('chess', 'Board and cards'), ('board game', 'Board and cards'),
         ('card game', 'Board and cards'), ('puzzle', 'Puzzle'), ('maze', 'Puzzle'), ('platform', 'Platform'), ('football', 'Sports'), ('sport', 'Sports'), ('golf', 'Sports'), ('basketball', 'Sports'), ('baseball', 'Sports'), ('strategy', 'Strategy'), ('tactic', 'Strategy'), ('4x', 'Strategy'),
         ('wargame', 'Strategy'), ('interactive fiction', 'Adventure'), ('graphic adventure', 'Adventure'), ('point-and-click', 'Adventure'), ('simulat', 'Simulation'), ('city-building', 'Simulation'), ('educational', 'Learning'), ('action', 'Action'), ('adventure', 'Adventure'), ('music', 'Music')]
raw = {}
for i in range(0, len(titles), 150):
    names = ' '.join(json.dumps(t, ensure_ascii=False) + '@en' for t in titles[i:i + 150])
    q = 'SELECT ?t ?dev ?pub ?date ?kind ?max WHERE { VALUES ?t { ' + names + ' } ?a schema:name ?t ; schema:isPartOf <https://en.wikipedia.org/> ; schema:about ?i . ' + ' '.join(
        f'OPTIONAL {{ ?i wdt:{p} {v} }}' if p in ('P577', 'P1873') else f'OPTIONAL {{ ?i wdt:{p} {v}_ . {v}_ rdfs:label {v} FILTER(LANG({v}) = "en") }}' for p, v in (('P178', '?dev'), ('P123', '?pub'), ('P577', '?date'), ('P136', '?kind'), ('P1873', '?max'))) + ' }'
    for x in get(f'data{i}', 'https://query.wikidata.org/sparql', dict(query=q))['results']['bindings']:
        e = raw.setdefault(x['t']['value'], {})
        for k in ('dev', 'pub', 'date', 'kind', 'max'):
            if k in x and x[k]['value'] not in e.setdefault(k, []): e[k].append(x[k]['value'])

texts, index = [], {}
for i in range(0, len(titles), 20):
    answer = get(f'text{i}', WIKI, dict(action='query', prop='extracts', exintro='1', explaintext='1', exlimit='20', format='json', formatversion='2', titles='|'.join(titles[i:i + 20])))
    for p in answer['query']['pages']:
        if t := shorten(p.get('extract', '')): index[p['title']] = len(texts); texts.append([p['title'], t])

dos = json.load(gzip.open(f'{here}/src/data/dos.json.gz'))
def title(name):
    name = re.sub(r'\s*[\(\[].*', '', name)
    m = re.match(r'(.*?), (The|A|An)\b(.*)', name)
    return f'{m[2]} {m[1]}{m[3]}' if m else name
boxes = {}
for f in list(dos['games'].values()) + dos['more']:
    if 'b' in f or 'l' in f: boxes.setdefault(plain(title(f['n'])), f)
pictures, places, more, seen = [], {}, [], set()
def picture(n):
    name = dos['pictures'][n]
    if name not in places: places[name] = len(pictures); pictures.append(name)
    return places[name]
# With several, it can't be told which one it was for this computer.
def only(e, k): return e[k][0] if len(e.get(k, [])) == 1 else None
for t in titles:
    if t == 'Bolo (Breakout clone)': continue  # The one with the tanks is the one for these computers.
    e = raw.get(t, {})
    name = re.sub(r'\s*\([^)]*\)$', '', t)
    if plain(name) in seen or not plain(name): continue
    years = sorted(int(d[:4]) for d in e.get('date', []) if re.match(r'\d{4}', d))
    # What came out long after has another system than these computers.
    if years and years[0] > 1999: continue
    seen.add(plain(name))
    years = [y for y in years if y >= 1984]
    kinds = ' '.join(e.get('kind', [])).lower()
    f = dict(n=name, d=only(e, 'dev'), p=only(e, 'pub'), y=years[0] if years else None, g=next((k for part, k in KINDS if part in kinds), None),
             u=min(4, int(float(e['max'][0]))) if e.get('max') else None, t=index.get(t))
    if b := boxes.get(plain(name)):
        for k in 'bl':
            if k in b: f[k] = picture(b[k])
    more.append({k: v for k, v in f.items() if v is not None})

# Games without an article: who made them and what they are, as the games say it themselves. The year is left out where only that of a later version is known.
RAGNEMALM = 'Ingemar Ragnemalm'
OWN = [('Bachman', RAGNEMALM, 'Action', None), ('Battle Tanks', 'Niklas Frykholm', 'Action', None), ('Bert', RAGNEMALM, 'Action', None), ('Classic Daleks', RAGNEMALM, 'Puzzle', None),
       ('Continuum', 'The Wilson Brothers', 'Shooter', None), ('Escape!', 'John V. Holder', 'Puzzle', None), ('GNU Chess', None, 'Board and cards', None), ('Galactic Frontiers', 'Human Media', 'Strategy', None),
       ('Gold Digger - The Lost Mines', 'T&T Software', 'Platform', None), ('Golf', 'David Hjelle', 'Sports', None), ('HeartQuest', RAGNEMALM, None, None), ('Hexmines', RAGNEMALM, 'Puzzle', None),
       ("Ingemar's Skiing Game", RAGNEMALM, 'Sports', None), ('Invaders!', 'Simone Bettini', "Shoot 'em up", None), ('Klondike', 'Michael A. Casteel', 'Board and cards', None), ('Lunar Phantom', 'Rolf Staflin', None, None),
       ('Mac Pong II', "David L. O'Connor", 'Sports', 1987), ('MacSokoban', RAGNEMALM, 'Puzzle', None), ('Missile', 'Robert P. Munafo', "Shoot 'em up", 1984), ('SideMinder!', 'John V. Holder', 'Puzzle', None),
       ('Slime Invaders', RAGNEMALM, "Shoot 'em up", None), ('Solarian II', 'Stick Software', "Shoot 'em up", 1989), ('The Dungeon of Doom', 'John Raymonds', 'Role-playing', 1986), ('Glider 4', None, 'Action', 1991),
       ('Same Game', 'Takahiro Sumiya', 'Puzzle', None), ('Diamonds & More', None, 'Action', 1992)]
by = {f['n']: f for f in more}
# Another edition of a game that has an article, which is about it too.
OF = {'Glider 4': 'Glider', 'Same Game': 'SameGame', 'Diamonds & More': 'Diamonds'}
for n, d, g, y in OWN:
    assert plain(n) not in seen, n
    seen.add(plain(n))
    by[n] = {k: v for k, v in dict(n=n, d=d, y=y, g=g, t=by.get(OF.get(n), {}).get('t')).items() if v is not None}
    more.append(by[n])
# The covers that were made for games that never had a box, by the name of their file.
MADE = {'Same Game': 'Same Game', 'SameGame': 'Same Game', 'Diamonds & More': 'Diamonds'}
for f in os.listdir(f'{here}/src/data/covers/mac'): MADE.setdefault(f.rsplit('.', 1)[0], f.rsplit('.', 1)[0])
for n, cover in MADE.items(): by[n]['m'] = cover

# Only their names: which year it was for this computer, that list does not say.
found, boxed = {}, set()
with zipfile.ZipFile(sys.argv[2]) as z, z.open('Metadata.xml') as f:
    steps = ET.iterparse(f, events=('start', 'end'))
    _, root = next(steps)
    for event, e in steps:
        if event != 'end' or e.tag not in ('Game', 'GameImage', 'GameAlternateName'): continue
        if e.tag == 'Game' and e.findtext('Platform') == 'Apple Mac OS' and '1984' <= (e.findtext('ReleaseDate') or e.findtext('ReleaseYear') or '')[:4] <= '1999': found[e.findtext('DatabaseID')] = e.findtext('Name')
        elif e.tag == 'GameImage' and e.findtext('Type') == 'Box - Front': boxed.add(e.findtext('DatabaseID'))
        root.clear()
for i, n in sorted(found.items(), key=lambda x: x[1]):
    if i in boxed and plain(n) and plain(n) not in seen and plain(re.sub(r'\s*[\(\[].*', '', n)) not in seen: seen.add(plain(n)); more.append(dict(n=n))
out = json.dumps(dict(texts=texts, pictures=pictures, games={f['n']: f for f in more}, more=[]), ensure_ascii=False, separators=(',', ':')).encode()
open(f'{here}/src/data/mac.json.gz', 'wb').write(gzip.compress(out, 9, mtime=0))
print(len(more), 'games', len(texts), 'texts', sum('b' in f for f in more), 'boxes', sum('y' in f for f in more), 'years', sum('d' in f for f in more), 'makers', sum('g' in f for f in more), 'kinds', len(gzip.compress(out, 9)) >> 10, 'KB')
for w in ('Dark Castle', 'SimCity', 'Shufflepuck Café', 'Crystal Quest', 'Prince of Persia', 'Spectre', 'Lemmings'): print([f for f in more if f['n'].startswith(w)][:1])
