"""Makes src/data/mac.json.gz: what the plugin knows about games for the first Macintosh computers. They are known by their name alone.

  python tools/facts_mac.py <folder that keeps answers for another run>

Which games there are and what they are about is from the English Wikipedia (CC BY-SA 4.0), makers, years and kinds are from Wikidata (CC0). There is no
collection of their boxes, so a game that came out for DOS as well has the box and the title from there. Run it again after facts.py dos.
"""
import gzip, html, json, os, re, sys, time, unicodedata, urllib.parse, urllib.request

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
out = json.dumps(dict(texts=texts, pictures=pictures, games={f['n']: f for f in more}, more=[]), ensure_ascii=False, separators=(',', ':')).encode()
open(f'{here}/src/data/mac.json.gz', 'wb').write(gzip.compress(out, 9, mtime=0))
print(len(more), 'games', len(texts), 'texts', sum('b' in f for f in more), 'boxes', sum('y' in f for f in more), 'years', sum('d' in f for f in more), 'makers', sum('g' in f for f in more), 'kinds', len(gzip.compress(out, 9)) >> 10, 'KB')
for w in ('Dark Castle', 'SimCity', 'Shufflepuck Café', 'Crystal Quest', 'Prince of Persia', 'Spectre', 'Lemmings'): print([f for f in more if f['n'].startswith(w)][:1])
