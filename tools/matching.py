"""How the scripts here find the same game in lists that others made: names without what differs between two ways to write them, and regions."""
import gzip, html, json, os, re, unicodedata

HERE = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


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


def title(name):
    """Without its brackets, and with its article in front."""
    return turned(re.sub(r'\s*[\(\[].*', '', name))


# Those that go by another name elsewhere.
ALSO = {'NFL Football Game (USA) (Proto)': 'NFL Football (Proto)', "Dragon's Lair (USA) (Proto)": "Dragon's Lair: The Adventure Continues", 'Glider 4': 'Glider 4.0'}

# Versions that are in no list of libretro, by the checksum of their file.
EXTRA = {
    'snes': {'240442EA': 'Mick & Mack as the Global Gladiators (USA) (Proto)', '7BC95444': 'SNES Burn-in Test Cartridge (USA) (Rev D)'},
    'genesis': {'5DF93F11': 'Sega Channel (USA) (General Instrument)', 'BC79B6ED': 'Sega Channel (USA) (Scientific Atlanta)', '2ABAE889': 'Sega Channel (USA) (Demo)'},
}


def tries(name):
    """How a game may be called elsewhere, the likeliest first."""
    t = title(name)
    return [plain(t)] + ([plain(t.split(' - ')[0] + t.split(' - ')[-1])] if t.count(' - ') > 1 else []) + ([plain(ALSO[name])] if name in ALSO else [])


# How the regions are called, by ours. The nearest come first. No region means the first one that somebody had, mostly the American.
AMERICA, EUROPE, JAPAN, REST = ['North America', 'United States', 'Canada'], ['Europe', 'United Kingdom', 'Germany', 'France', 'Spain', 'Italy', 'The Netherlands', 'Sweden', 'Oceania', 'Australia'], ['Japan', 'Asia', 'Korea', 'China', 'Hong Kong'], ['', 'World']


def lands(name):
    return {l for t in re.findall(r'\(([^)]*)\)', name) for l in t.split(', ')}


def near(name):
    at = lands(name)
    if at & {'USA', 'World', 'Canada', 'Brazil'}: return [AMERICA, REST, EUROPE]
    if at & {'Japan', 'Korea', 'Asia', 'China', 'Taiwan', 'Hong Kong'}: return [JAPAN, REST]
    own = [{'UK': 'United Kingdom'}.get(l, l) for l in at]
    return [[l for l in own if l in EUROPE], ['Europe'], EUROPE, REST, AMERICA] if at & {'Europe', 'UK', 'Germany', 'France', 'Spain', 'Italy', 'Australia', 'Sweden', 'Netherlands'} else [REST, AMERICA, EUROPE]


def names(system):
    """All games of a console that facts.py knows."""
    return sorted({f['n'] for f in json.load(gzip.open(f'{HERE}/src/data/{system}.json.gz'))['games'].values()})


def write(folder, system, what):
    os.makedirs(f'{HERE}/src/data/{folder}', exist_ok=True)
    file = f'{HERE}/src/data/{folder}/{system}.json.gz'
    with open(file, 'wb') as f: f.write(gzip.compress(json.dumps(what, ensure_ascii=False, separators=(',', ':')).encode(), 9, mtime=0))
    return os.path.getsize(file) >> 10
