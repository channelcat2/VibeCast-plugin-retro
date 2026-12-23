"""Makes src/data/sides/<system>.json.gz: where the narrow sides of cardboard boxes are shown, their tops, bottoms and both sides, as far as somebody scanned them.

  python tools/sides.py <the folder with boxes_source.json, which boxes.py made> <the scans that unfold.py found, or -> [system ...]

Two kinds of pictures have them. The LaunchBox Games Database has scans of single edges and calls each a spine, so what an edge is, is told by its shape:
the first bytes of each picture say how large it is, and are kept in the same folder. The Internet Archive has unfolded boxes, where a side is a part of
the scan; tools/unfold.py finds those parts. Which pictures show the right side of a box and not the left one is said by over.json in that folder, made by
tools/over.py out of the pairs.json that this writes, so it goes around twice. Only names and places are kept. Run it again after facts.py and boxes.py.
"""
import collections, concurrent.futures, json, os, struct, sys, time, urllib.request
from matching import near, names, plain, tries, turned, write

# The boxes as they stand on the shelf, in millimetres: the same as in src/Room/Kits*.cs.
BOXES = {'snes': (178, 127, 30), 'n64': (178, 127, 30), 'nes': (127, 178, 23), 'gb': (125, 125, 24), 'gbc': (125, 125, 24), 'gba': (125, 125, 24), 'dos': (150, 190, 32)}
# Boxes whose folder has another name than their game.
ALSO = {
    "Bassin's Black Bass with Hank Parker": ["Bassin's Black Bass"], "Brunswick's World Tournament of Champions": ['Brunswick World - Tournament of Champions'],
    'Bubsy - Claws Encounters of the Furred Kind': ['Bubsy in - Claws Encounters of the Furred Kind', 'Bubsy in Claws Encounters of the Furred Kind'],
    "College Football USA '97 - The Road to New Orleans": ['College Football USA 97'], 'Flintstones - The Movie, The': ['Flintstones, The'], 'Fun & Games': ["Fun 'n Games"],
    'Genghis Khan II - Clan of the Grey Wolf': ['Genghis Khan II - Clan of the Gray Wolf'], "Harley's Humungous Adventure": ["Harley's Humongous Adventure"], 'Hey Punk! Are You Tuff E Nuff': ['Tuff E Nuff'],
    'Hit the Ice': ['Hit the Ice - VHL - The Official Video Hockey League'], 'Hole in One Golf': ["HAL's Hole in One Golf"], 'Home Improvement': ['Home Improvement - Power Tool Pursuit!'], 'Jammit!': ['Street Sports - Jammit'],
    'Jeopardy! Featuring Alex Trebek': ['Jeopardy!'], 'Joe & Mac 1 - Caveman Ninjas': ['Joe & Mac'], 'Jurassic Park 2 - The Chaos Continues': ['Jurassic Park Part 2 - The Chaos Continues'], 'Lost Vikings 1, The': ['Lost Vikings, The'],
    'Lufia 1 - The Fortress of Doom': ['Lufia & the Fortress of Doom'], 'Mountain Bike Rally': ['Exertainment Mountain Bike Rally'], 'Mutant Chronicles - Doomtroopers': ['Doom Troopers'], 'NBA Give & Go': ["NBA Give 'n Go"],
    'Newmann Haas Indy Car - Featuring Nigel Mansell': ['Newman Haas IndyCar featuring Nigel Mansell', 'Newman-Haas IndyCar featuring Nigel Mansell'], "Nobunga's Ambition": ["Nobunaga's Ambition"],
    'Operation Logic Bomb': ['Operation Logic Bomb - The Ultimate Search & Destroy'], 'Prince of Persia 2 - The Shadow and the Flame': ['Prince of Persia 2', 'Prince of Persia 2 - The Shadow & The Flames'],
    'Ranma Half - Hard Battle': ['Ranma 1-2 - Hard Battle'], 'Rock & Roll Racing': ["Rock n' Roll Racing", "Rock N' Roll Racing"], 'Simpsons - Virtual Bart, The': ['Virtual Bart'], 'Speed Racer in My Most Dangerous Adventures': ['Speed Racer'],
    'Spider-Man & Venom - Separation Anxiety': ['Separation Anxiety', 'Venom - Spider-Man - Separation Anxiety'], 'Spider-Man - The Animated Series': ['Spider-Man'], 'Star Trek - Deep Space Nice - Crossroads of Time': ['Star Trek - Deep Space Nine - Crossroads of Time'],
    'Star Trek - The Next Generation': ["Star Trek - The Next Generation - Future's Past"], "Street Hockey '95": ["Street Sports - Street Hockey '95"], 'Super Battletank 1 - War in the Gulf': ["Garry Kitchen's Super Battletank - War in the Gulf", 'Super Battletank - War in the Gulf'],
    'Super Conflict - The Mideast': ['Super Conflict'], 'Super Ghouls & Ghosts': ["Super Ghouls 'N Ghosts"], 'Super Goal! Two': ['Super Goal! 2'], 'Super Star Wars 2 - The Empire Strikes Back': ['Super Star Wars - The Empire Strikes Back'],
    'Super Star Wars 3 - Return of the Jedi': ['Super Star Wars - Return of the Jedi', 'Super Star Wars - Return of the Jedi Rev 0'], 'Tecmo Secret of the Stars - A Fantasy': ['Tecmo Secret of the Stars'], 'Terminator 2 - The Arcade Game': ['T2 - The Arcade Game'],
    'True Golf - Wicked 18': ['True Golf Classics - Wicked 18'], 'Ultraman - Towards the Future': ['Ultraman'], 'Uncharted Waters - New Horizons': ['Uncharted Waters - New Horizons'], 'Wanderers From Ys III': ['Ys III - Wanderers from Ys'],
    'Wheel of Fortune - Featuring Vanna White': ['Wheel of Fortune'], 'Wild CATs - Covert Action Teams': ["Jim Lee's WildC.A.T.S - Covert-Action-Teams"]}
# On a box that is as high as it is wide, all edges have the same shape.
SQUARE = ('gb', 'gbc', 'gba')
HOSTS = ['https://gamesdb-images.launchbox.gg/', 'https://images.launchbox-app.com/']


def size(b):
    """The width and the height of a picture, from its first bytes. None when they are not among them."""
    if b[:8] == b'\x89PNG\r\n\x1a\n': return struct.unpack('>II', b[16:24])
    if b[:2] == b'\xff\xd8':
        i = 2
        while i + 9 < len(b):
            if b[i] != 0xFF: return None
            if b[i + 1] in (0xC0, 0xC1, 0xC2): h, w = struct.unpack('>HH', b[i + 5:i + 9]); return w, h
            i += 2 + struct.unpack('>H', b[i + 2:i + 4])[0]
    if b[:4] == b'GIF8': return struct.unpack('<HH', b[6:10])
    return None


def measure(wanted, file):
    known = json.load(open(file)) if os.path.exists(file) else {}
    left = [n for n in wanted if n not in known]
    print(f'{len(left)} pictures are measured', flush=True)

    def one(name):
        for most in (4096, 65536, 400000):
            for host in HOSTS:
                try:
                    ask = urllib.request.Request(host + name, headers={'User-Agent': 'VibeCast-Retro/1.0', 'Range': f'bytes=0-{most - 1}'})
                    b = urllib.request.urlopen(ask, timeout=30).read(most)
                    break
                except Exception as e: b, why = None, e
            time.sleep(0.5)
            if b is None: return name, None if '404' in str(why) else 0
            if s := size(b): return name, s
        return name, None
    with concurrent.futures.ThreadPoolExecutor(2) as two:
        for n, (name, s) in enumerate(two.map(one, left)):
            if s != 0: known[name] = s
            if n % 100 == 99 or n == len(left) - 1: json.dump(known, open(file, 'w')); print(n + 1, flush=True)
    return known


def shown(ID, everything):
    """The edges of the box of each game that were scanned: those of the nearest region that has any."""
    by = collections.defaultdict(list)
    for g in everything:
        if g['system'] == ID:
            for n, name in enumerate(g['names']): by[plain(turned(name))].append((n > 0, g['pictures']))
    for name in names(ID):
        all_ = next(([p for _, ps in sorted(by[t], key=lambda x: x[0]) for p in ps] for t in tries(name) if t in by), [])
        for n, group in enumerate(near(name)):
            # Only those of its own region are more than a spine: a Japanese box stands where an American one lies.
            if edges := [p[1] for p in all_ if p[0] == 's0' and p[2] in group]: yield name, (list(dict.fromkeys(edges)), n == 0 and 'Japan' not in group); break


if __name__ == '__main__':
    everything = json.load(open(f'{sys.argv[1]}/boxes_source.json', encoding='utf8'))
    flat = json.load(open(sys.argv[2], encoding='utf8')) if sys.argv[2] != '-' else {}
    which = sys.argv[3:] or list(BOXES)
    edges = {ID: dict(shown(ID, everything)) for ID in which}
    print({ID: (len(e), len({p for v, _ in e.values() for p in v}), sum(len(v) > 1 for v, _ in e.values())) for ID, e in edges.items()}, flush=True)
    sizes = measure(sorted({p for e in edges.values() for v, _ in e.values() for p in v}), f'{sys.argv[1]}/edges.json')
    looked = json.load(open(f'{sys.argv[1]}/over.json')) if os.path.exists(f'{sys.argv[1]}/over.json') else {}
    wrong, pairs = {n for n, (straight, over) in looked.items() if over > 0.3 and over > straight + 0.08}, {}
    for ID, by in edges.items():
        wide, high, deep = BOXES[ID]
        unfolded = {plain(turned(a)): v for t, v in flat.get(ID, {}).items() for a in ALSO.get(t, [t])}
        pictures, scans, games, count = {}, {}, {}, collections.Counter()

        def whole(name):
            """A picture that is one edge. A top that stands upright is turned to the left; a spine is put upright by the plugin."""
            return None if name is None else [pictures.setdefault(name, len(pictures))]

        def part(at): return at and [-1 - scans.setdefault(at[0], len(scans)), *at[1:]]
        for name in names(ID):
            box = next((unfolded[t] for t in tries(name) if t in unfolded), {}) if 'North America' in (near(name)[0] or []) else {}
            short, long = [], []
            found, own = by.get(name, ([], False))
            for e in found:
                if not (s := sizes.get(e)): continue
                r = min(s) / max(s)
                # Which of both it is nearer to. What is quite another shape shows something else, such as the whole box.
                if not 0.6 * deep / max(wide, high) < r < 1.7 * deep / min(wide, high): continue
                (short if ID in SQUARE or abs(r * high / deep - 1) < abs(r * wide / deep - 1) else long).append(e)
            if ID == 'dos' and short + long:
                # They came in all shapes. The narrowest edge is the spine; one much like it is the other side.
                short = sorted(short + long, key=lambda e: min(sizes[e]) / max(sizes[e]))[:3]
                long = [e for e in short if min(sizes[e]) / max(sizes[e]) > 1.15 * min(sizes[short[0]]) / max(sizes[short[0]])]
                short = [e for e in short if e not in long]
            flap = (short[1:] if ID in SQUARE else long) if own else []

            def lying(e): return e and whole(e) + ([3] if sizes[e][1] > sizes[e][0] else [])
            if short and 'spine' in box and 'other' in box: pairs[short[0]] = [box['spine'], box['other']]
            four = [
                # Without a spine, the long edge has the name of the game on it at least.
                (whole(short[0]) + [2] * (short[0] in wrong)) if short else part(box.get('spine')) or whole(next(iter(long), None)),
                part(box.get('other')) or (whole(short[1]) if own and ID not in SQUARE and len(short) > 1 else None),
                part(box.get('top')) or lying(next(iter(flap), None)),
                part(box.get('bottom')) or lying(next(iter(flap[1:]), None)),
            ]
            for k, v in zip(('spine', 'other', 'top', 'bottom'), four): count[k] += v is not None
            # In the hand, all sides come from the same box.
            if short and 'spine' in box: four.append(part(box['spine']))
            if any(four) or name in by: games[name] = four
        known = {t for n in names(ID) for t in tries(n)}
        lost = [t for t in flat.get(ID, {}) if not any(plain(turned(a)) in known for a in ALSO.get(t, [t]))]
        kb = write('sides', ID, dict(source='LaunchBox Games Database; Internet Archive', pictures=list(pictures), scans=list(scans), games=games))
        print(f"{ID}: of {len(names(ID))} versions {dict(count)}, {len(flat.get(ID, {}))} unfolded boxes, of which these have no game: {lost}, {kb} KB")
    json.dump(pairs, open(f'{sys.argv[1]}/pairs.json', 'w', encoding='utf8'), ensure_ascii=False)
