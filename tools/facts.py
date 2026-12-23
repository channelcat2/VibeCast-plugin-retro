"""Makes src/data/<system>.json.gz: what the plugin knows about each game of a system, so that nothing has to be looked up while it runs.

  python tools/facts.py <checkout of github.com/libretro/libretro-database> <folder that keeps answers for another run> <system> [--list]

The systems are those in SYSTEMS below.

Names, makers, years, genres and players are from libretro-database, descriptions from the English Wikipedia. Both are CC BY-SA 4.0, and so is the result.
"""
import collections, gzip, html, json, os, re, sys, time, unicodedata, urllib.parse, urllib.request
from matching import EXTRA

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
    'ps2': ('Sony - PlayStation 2', ['List of PlayStation 2 games (A–K)', 'List of PlayStation 2 games (L–Z)']),
    'gc': ('Nintendo - GameCube', ['List of GameCube games']),
    'wii': ('Nintendo - Wii', ['List of Wii games']),
    'xbox': ('Microsoft - Xbox', ['List of Xbox games']),
    'x360': ('Microsoft - Xbox 360', ['List of Xbox 360 games (A–L)', 'List of Xbox 360 games (M–Z)']),
    'ps3': ('Sony - PlayStation 3', ['List of PlayStation 3 games (A–C)', 'List of PlayStation 3 games (D–I)', 'List of PlayStation 3 games (J–P)', 'List of PlayStation 3 games (Q–Z)']),
    'dc': ('Sega - Dreamcast', ['List of Dreamcast games']),
    'wiiu': ('Nintendo - Wii U', ['List of Wii U games']),
    # Its games are known by the checksum of their program.
    'dos': ('DOS', ['Index of DOS games (0–9)'] + [f'Index of DOS games ({c})' for c in 'ABCDEFGHIJKLMNOPQRSTUVWXYZ']),
}
NAME, LISTS = SYSTEMS[ID]
SYSTEM = NAME + '.dat'
DISCS = ID in ('psx', 'ps2', 'gc', 'wii', 'xbox', 'x360', 'ps3', 'dc', 'wiiu')  # Their games are known by the number on the disc, not by a checksum.
NUMBER = r'\n\tserial "([A-Z0-9]{4})[A-Z0-9]{2}"' if ID == 'wiiu' else r'\bserial "(?:DL-)?DOL-([A-Z0-9]{4})\b' if ID == 'gc' else r'\bserial "RVL-([A-Z0-9]{4})\b' if ID == 'wii' else r'\bserial "([A-Z0-9]{2}-\d{3})\b' if ID == 'xbox' else r'\bserial "([A-Z0-9]{2}-\d{4})\b' if ID == 'x360' else r'\bserial "([^"]+)"' if ID == 'dc' else r'\bserial "([A-Z]{4}-\d{5})'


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
    # Its list lies in another folder, and has everything in one.
    path = f'{db}/dat/{SYSTEM}' if ID == 'wiiu' and not folder else f'{db}/{folder}/{SYSTEM}' if ID == 'dos' else f'{db}/metadat/{folder}/{SYSTEM}'.replace('//', '/')
    if not os.path.exists(path): return
    for block in re.findall(r'\ngame \((.*?)\n\)', open(path, encoding='utf8').read(), re.S):
        # Disks are not programs, and a name nobody here can read helps nobody.
        if ID == 'dos' and (re.search(r'rom \( name "?[^"]*\.im[ag]\b', block, re.I) or 'Adult' in block or re.search(r'\n\s*name "[^"]*[^\x00-\u024f\u2000-\u206f"]', block)): continue
        fields = dict((k, v.strip('"')) for k, v in re.findall(r'^\s*(\w+) ("[^\n]*"|\d+)\s*$', block, re.M))
        if ID == 'wiiu' and 'name' in fields: fields['name'] = re.sub(r'\.wux$', '', fields['name']).replace(': ', ' - ')  # As the other lists write it.
        if DISCS:
            # On a Dreamcast disc itself, the number has its parts in other places than on its case.
            for n in {re.sub(r'^MK|\W', '', n) if ID == 'dc' else n for n in re.findall(NUMBER, block)}: yield n, fields
        else:
            for crc in re.findall(r'\bcrc ([0-9A-Fa-f]{8})', block): yield crc.upper(), fields


GENRES = {'Role-playing (RPG)': 'Role-playing', "Beat'em Up": "Beat 'em up", "Shoot'em Up": "Shoot 'em up", 'Sports with Animals': 'Sports', 'Hunting and Fishing': 'Sports',
          'Lightgun Shooter': 'Light gun', 'Various': None, 'Adult': None, 'Casual Game': 'Puzzle', 'Music / Dancing': 'Music', 'Board': 'Board and cards', 'Card': 'Board and cards', 'Gambling': 'Board and cards',
          'Gun': 'Light gun', 'Dancing': 'Music', 'Chess': 'Board and cards', 'Shogi': 'Board and cards', 'Mahjong': 'Board and cards', 'Basketball': 'Sports', 'Football': 'Sports', 'Tennis': 'Sports',
          'Boxing': 'Sports', 'Wrestling': 'Sports', 'Mini Games': 'Party', 'Interactive Comic': 'Adventure', 'Interactive Movie': 'Adventure', 'Sound Novel': 'Adventure', 'Breakout': 'Puzzle', 'Data': None}
games = collections.OrderedDict()
# The first disc names a game, not a later one that has the number of another game (Halo 3 and the second of ODST), and then the American name.
first = lambda name: (not re.search(r'\(Dis\w+ [2-9]', name), '(USA' in name)
for folder in ('dat',) if ID == 'dos' else ('',) if ID == 'wiiu' else ('redump', 'no-intro', 'libretro-dats', 'homebrew', 'tosec'):
    if ID in ('dos', 'wiiu') or os.path.exists(f'{db}/metadat/{folder}/{SYSTEM}'):
        for crc, f in read(folder):
            # Two countries can share a number.
            if 'name' in f and (crc not in games or '(Korea)' in games[crc]['n'] or ID in ('xbox', 'x360') and first(f['name']) > first(games[crc]['n'])): games[crc] = {'n': f['name']}
for folder, field, key in (('developer', 'developer', 'd'), ('publisher', 'publisher', 'p'), ('genre', 'genre', 'g'), ('releaseyear', 'releaseyear', 'y'),
                           ('maxusers', 'users', 'u'), ('franchise', 'franchise', 's'), ('enhancement_hw', 'enhancement_hw', 'h'),
                           *([('', k, k[0]) for k in ('developer', 'publisher', 'genre', 'releaseyear', 'users')] if DISCS else [('dat', k, k[0]) for k in ('developer', 'genre', 'releaseyear')] if ID == 'dos' else [])):
    if key == 'r': key = 'y'
    for crc, f in read(folder):
        if crc in games and field in f:
            value = f[field]
            if key == 'g' and ID == 'wiiu' and value.startswith('Action / '): value = value.split(' / ', 1)[1] if value != 'Action / Adventure' else 'Action'
            if key == 'g': value = GENRES.get(value.split(' / ')[0], value.split(' / ')[0])
            if key in 'yu': value = int(value) if value.isdigit() else None
            if value: games[crc].setdefault(key, value)
if ID == 'x360':
    # Games that were only downloaded: the name of the file starts with the number of the game and with what it is.
    for block in re.findall(r'\ngame \((.*?)\n\)', open(f'{db}/metadat/no-intro/{NAME} (Digital).dat', encoding='utf8').read(), re.S):
        name, rom = re.search(r'\n\s*name "([^"]*)"', block), re.search(r'name "([0-9A-F]{8})(000D0000|00007000)', block)
        if not name or not rom or re.search(r'\((Addon|Demo|Update)', name[1]): continue
        n = bytes.fromhex(rom[1][:4])
        if n.isalnum(): games.setdefault(f'{n.decode()}-{int(rom[1][4:], 16):04}', {'n': name[1]})

if ID in ('gc', 'wii', 'xbox', 'x360', 'ps3', 'dc'):
    # The database has only names for these. Makers and years are in the list on Wikipedia, kinds and some numbers of players in Wikidata (CC0). A game that
    # came out for the PlayStation 2 as well has as many players there, and the rest is written down here.
    KINDS = [('fighter', 'Fighting'), ('action role-playing', 'Role-playing'), ('role-playing', 'Role-playing'), ('fighting', 'Fighting'), ("beat 'em up", "Beat 'em up"), ('hack and slash', "Beat 'em up"), ("shoot 'em up", "Shoot 'em up"), ('shooter', 'Shooter'), ('racing', 'Racing'),
             ('racer', 'Racing'), ('driving', 'Racing'), ('vehicular', 'Racing'), ('party', 'Party'), ('puzzle', 'Puzzle'), ('maze', 'Puzzle'), ('platform', 'Platform'), ('football', 'Sports'), ('sports', 'Sports'), ('basketball', 'Sports'), ('baseball', 'Sports'), ('hockey', 'Sports'),
             ('boxing', 'Sports'), ('tennis', 'Sports'), ('skateboarding', 'Sports'), ('surfing', 'Sports'), ('golf', 'Sports'), ('pinball', 'Pinball'), ('strategy', 'Strategy'), ('tactic', 'Strategy'), ('music', 'Music'), ('rhythm', 'Music'), ('life sim', 'Simulation'),
             ('simulat', 'Simulation'), ('survival horror', 'Adventure'), ('stealth', 'Action'), ('action-adventure', 'Action'), ('action', 'Action'), ('adventure', 'Adventure')]
    PLAYERS = {'Super Smash Bros. Melee': 4, 'Mario Kart: Double Dash': 4, 'Mario Party 4': 4, 'Mario Party 5': 4, 'Mario Party 6': 4, 'Mario Party 7': 8, 'F-Zero GX': 4, "Luigi's Mansion": 1, 'Super Mario Sunshine': 1, 'The Legend of Zelda: The Wind Waker': 1,
               'The Legend of Zelda: Twilight Princess': 1, 'The Legend of Zelda: Four Swords Adventures': 4, 'Metroid Prime': 1, 'Metroid Prime 2: Echoes': 4, 'Pikmin': 1, 'Pikmin 2': 2, 'Animal Crossing': 4, 'Star Fox Adventures': 1, 'Star Fox: Assault': 4,
               'Paper Mario: The Thousand-Year Door': 1, 'Mario Power Tennis': 4, 'Mario Golf: Toadstool Tour': 4, 'Super Mario Strikers': 4, 'Mario Superstar Baseball': 2, 'Wave Race: Blue Storm': 4, '1080° Avalanche': 4, 'Kirby Air Ride': 4,
               'Donkey Konga': 4, 'Donkey Kong Jungle Beat': 1, 'Fire Emblem: Path of Radiance': 1, 'Eternal Darkness': 1, 'Super Monkey Ball': 4, 'Super Monkey Ball 2': 4, 'Chibi-Robo!': 1, 'Pokémon Colosseum': 4, 'Pokémon XD: Gale of Darkness': 2,
               'Final Fantasy Crystal Chronicles': 4, 'Tales of Symphonia': 4, 'Skies of Arcadia': 1, 'Baten Kaitos: Eternal Wings and the Lost Ocean': 1, 'Baten Kaitos Origins': 1, 'Phantasy Star Online': 4, 'Star Wars Rogue Squadron II: Rogue Leader': 1,
               'Star Wars Rogue Squadron III: Rebel Strike': 2, 'Custom Robo': 4, 'WarioWare, Inc.: Mega Party Games!': 4, 'Wario World': 1, 'Resident Evil': 1, 'Resident Evil 4': 1, 'Resident Evil Zero': 1, 'Metal Gear Solid: The Twin Snakes': 1, 'Battalion Wars': 1, 'Geist': 4}
    if ID == 'xbox':
        PLAYERS = {'Halo: Combat Evolved': 4, 'Halo 2': 4, 'Fable': 1, 'Ninja Gaiden': 1, 'Ninja Gaiden Black': 1, 'Jade Empire': 1, 'Star Wars: Knights of the Old Republic': 1, 'Panzer Dragoon Orta': 1, 'Jet Set Radio Future': 4,
                   'Project Gotham Racing': 4, 'Project Gotham Racing 2': 4, 'Forza Motorsport': 2, 'RalliSport Challenge': 4, 'RalliSport Challenge 2': 4, 'Crimson Skies: High Road to Revenge': 4, 'MechAssault': 2, 'Dead or Alive 3': 2, 'Dead or Alive Ultimate': 4,
                   'Fuzion Frenzy': 4, 'Psychonauts': 1, 'Conker: Live & Reloaded': 4, 'The Elder Scrolls III: Morrowind': 1}
    if ID == 'x360':
        PLAYERS = {'Halo 3': 4, 'Halo 3: ODST': 2, 'Halo: Reach': 4, 'Halo 4': 4, 'Halo: Combat Evolved Anniversary': 2, 'Gears of War': 2, 'Gears of War 2': 2, 'Gears of War 3': 2, 'Gears of War: Judgment': 2, 'Fable II': 2, 'Fable III': 2, 'Forza Motorsport 2': 2,
                   'Forza Motorsport 3': 2, 'Forza Motorsport 4': 2, 'Forza Horizon': 1, 'Mass Effect': 1, 'Mass Effect 2': 1, 'Mass Effect 3': 1, 'BioShock': 1, 'BioShock Infinite': 1, 'Portal 2': 2, 'Left 4 Dead': 2, 'Left 4 Dead 2': 2, 'Red Dead Redemption': 1,
                   'Grand Theft Auto IV': 1, 'Grand Theft Auto V': 1, 'The Elder Scrolls IV: Oblivion': 1, 'The Elder Scrolls V: Skyrim': 1, 'Fallout 3': 1, 'Fallout: New Vegas': 1, 'Dark Souls': 1, 'Dark Souls II': 1, 'Lost Odyssey': 1, 'Blue Dragon': 1, 'Alan Wake': 1,
                   'Crackdown': 1, 'Dead Rising': 1, 'Viva Piñata': 2, 'Banjo-Kazooie: Nuts & Bolts': 4, 'Kameo': 2, 'Perfect Dark Zero': 4, 'Castle Crashers': 4, 'Minecraft': 4, 'Rock Band 3': 7, 'Street Fighter IV': 2, 'Project Gotham Racing 3': 2, 'Project Gotham Racing 4': 2}
    if ID == 'dc':
        PLAYERS = {'ChuChu Rocket!': 4, 'Crazy Taxi': 1, 'Crazy Taxi 2': 1, 'Sonic Adventure': 1, 'Sonic Adventure 2': 2, 'Soulcalibur': 2, 'Jet Set Radio': 1, 'Power Stone': 2, 'Power Stone 2': 4, 'Shenmue': 1, 'Shenmue II': 1, 'Skies of Arcadia': 1,
                   'Phantasy Star Online': 1, 'Phantasy Star Online Ver. 2': 4, 'Virtua Tennis': 4, 'Virtua Tennis 2': 4, 'NFL 2K': 4, 'NFL 2K1': 4, 'NFL 2K2': 4, 'NBA 2K': 4, 'NBA 2K1': 4, 'NBA 2K2': 4, 'Samba de Amigo': 2, 'Space Channel 5': 1, 'Space Channel 5: Part 2': 2,
                   'Marvel vs. Capcom: Clash of Super Heroes': 2, 'Marvel vs. Capcom 2: New Age of Heroes': 2, 'Ikaruga': 2, 'Rez': 1, 'Seaman': 1, 'Resident Evil – Code: Veronica': 1, 'Grandia II': 1, 'Ecco the Dolphin: Defender of the Future': 1, 'Metropolis Street Racer': 2,
                   'Quake III Arena': 4, 'Unreal Tournament': 4, 'Toy Commander': 4, 'Re-Volt': 4, 'Sega Rally 2': 2, 'Daytona USA 2001': 2, 'The House of the Dead 2': 2, 'Typing of the Dead': 2, 'Zombie Revenge': 2, 'Dynamite Cop': 2, 'Dead or Alive 2': 4, 'Virtua Fighter 3tb': 2,
                   "Tony Hawk's Pro Skater": 2, "Tony Hawk's Pro Skater 2": 2, 'Mr. Driller': 2, 'Puyo Puyo Fever': 2, 'Bomberman Online': 4, 'Wacky Races': 4, 'Sega Bass Fishing': 1, 'Confidential Mission': 2, 'Border Down': 1, 'Under Defeat': 2, 'Bangai-O': 1}
    if ID == 'wii':
        PLAYERS = {'Wii Sports': 4, 'Wii Sports Resort': 4, 'Wii Play': 2, 'Wii Party': 4, 'Mario Kart Wii': 4, 'Super Smash Bros. Brawl': 4, 'New Super Mario Bros. Wii': 4, 'Super Mario Galaxy': 2, 'Super Mario Galaxy 2': 2, 'Super Paper Mario': 1,
                   'The Legend of Zelda: Twilight Princess': 1, 'The Legend of Zelda: Skyward Sword': 1, 'Metroid Prime 3: Corruption': 1, 'Metroid: Other M': 1, 'Donkey Kong Country Returns': 2, "Kirby's Epic Yarn": 2, "Kirby's Return to Dream Land": 4,
                   'Punch-Out!!': 2, 'Xenoblade Chronicles': 1, 'The Last Story': 4, "Pandora's Tower": 1, 'Mario Party 8': 4, 'Mario Party 9': 4, 'Mario Strikers Charged': 4, 'Excite Truck': 2, 'Excitebots: Trick Racing': 2, 'Fire Emblem: Radiant Dawn': 1,
                   'WarioWare: Smooth Moves': 5, 'Wario Land: Shake It!': 1, 'Rhythm Heaven Fever': 2, 'Animal Crossing: City Folk': 4, 'No More Heroes': 1, "No More Heroes 2: Desperate Struggle": 1, 'MadWorld': 2, 'Okami': 1, 'Resident Evil 4': 1, 'Zack & Wiki: Quest for Barbaros\' Treasure': 1,
                   'Muramasa: The Demon Blade': 1, 'Sin and Punishment: Star Successor': 2, 'A Boy and His Blob': 1, 'Little King\'s Story': 1, 'Red Steel': 4, 'Red Steel 2': 1, 'Boom Blox': 4, 'Boom Blox Bash Party': 4, 'Tatsunoko vs. Capcom: Ultimate All-Stars': 4,
                   'Sonic Colors': 2, 'Sonic Unleashed': 1, 'Sonic and the Secret Rings': 4, 'Mario & Sonic at the Olympic Games': 4, 'Super Mario All-Stars': 2, 'Epic Mickey': 1, 'GoldenEye 007': 4, 'Kororinpa: Marble Mania': 2, 'Endless Ocean': 1, 'Pikmin': 1, 'Pikmin 2': 2,
                   'Link\'s Crossbow Training': 4, 'Mario Sports Mix': 4, 'Mario Super Sluggers': 4, 'Wii Fit': 1, 'Wii Fit Plus': 1, 'Wii Music': 4, 'Disaster: Day of Crisis': 1, 'Battalion Wars 2': 2, 'Bully': 2, 'Trauma Center: Second Opinion': 1, 'De Blob': 4}
    if ID == 'ps3':
        PLAYERS = {'LittleBigPlanet': 4, 'LittleBigPlanet 2': 4, 'LittleBigPlanet Karting': 4, 'Uncharted: Drake\'s Fortune': 1, 'Uncharted 2: Among Thieves': 1, 'Uncharted 3: Drake\'s Deception': 2, 'The Last of Us': 1, 'God of War III': 1, 'God of War: Ascension': 1,
                   'Demon\'s Souls': 1, 'Dark Souls': 1, 'Metal Gear Solid 4: Guns of the Patriots': 1, 'Gran Turismo 5': 2, 'Gran Turismo 6': 2, 'Heavy Rain': 1, 'Infamous': 1, 'Infamous 2': 1, 'Resistance: Fall of Man': 4, 'Killzone 2': 1, 'Killzone 3': 2,
                   'Portal 2': 2, 'Rock Band 3': 7, 'Journey': 1, 'Ni no Kuni': 1, 'Valkyria Chronicles': 1, 'Street Fighter IV': 2, 'Red Dead Redemption': 1, 'Grand Theft Auto V': 1, 'Grand Theft Auto IV': 1}
    more = {}
    for row in text.split('\n|-'):
        lines = [re.sub(r'<ref.*?(</ref>|/>)|<!--.*?-->', '', l) for l in row.strip().split('\n|')]
        name = re.search(r"''(.+?)''(?!')", lines[0])
        if not name or len(lines) < (3 if ID == 'ps3' else 4): continue
        def cell(t):
            t = re.sub(r'\[\[(?:[^\]|]*\|)?([^\]]*)\]\]', r'\1', re.sub(r'<sup>.*?</sup>', '', t))
            m = re.search(r'\{\{(?:hlist|ubl|plainlist|unbulleted list)[\s|*]*([^|}\n]+)', t, re.I)
            t = re.split(r'<br|\{\{', m[1] if m else t)[0].split('|')[-1].strip(" '\n")
            return t if 1 < len(t) < 60 else None
        if ID == 'x360':
            if len(lines) < 5: continue
            genre = lines.pop(1).lower()
        year = re.findall(r'\b(199[89]|20[01]\d)\b' if ID == 'dc' else r'\b(20[012]\d)\b' if ID == 'wii' else r'\b(20[01]\d)\b', ' '.join(lines[3:7]) if ID == 'x360' else lines[2 if ID == 'ps3' else 3])
        article_ = re.search(r'\[\[([^\]|]+)', name[1])
        more[(article_ or name)[1]] = dict(d=cell(lines[1]), p=None if ID == 'ps3' else cell(lines[2]), y=int(min(year)) if year else None)
        if ID == 'x360': more[(article_ or name)[1]]['g'] = next((kind for part, kind in KINDS if part in genre), None)
    answer = f'{cache}/wikidata_{ID}'
    if not os.path.exists(answer):
        q = 'SELECT ?t ?max ?g WHERE { ?i wdt:P400 wd:' + {'gc': 'Q182172', 'wii': 'Q8079', 'xbox': 'Q132020', 'x360': 'Q48263', 'ps3': 'Q10683', 'dc': 'Q184198'}[ID] + ' . ?a schema:about ?i ; schema:isPartOf <https://en.wikipedia.org/> ; schema:name ?t . OPTIONAL { ?i wdt:P1873 ?max } OPTIONAL { ?i wdt:P136 ?gi . ?gi rdfs:label ?g . FILTER(lang(?g)="en") } }'
        with urllib.request.urlopen(urllib.request.Request('https://query.wikidata.org/sparql', urllib.parse.urlencode(dict(query=q)).encode(), {'User-Agent': 'retro-games-facts/1.0', 'Accept': 'application/sparql-results+json'}), timeout=90) as r: open(answer, 'wb').write(r.read())
    kinds = {}
    for x in json.load(open(answer, encoding='utf8'))['results']['bindings']:
        if 'g' in x: kinds.setdefault(x['t']['value'], set()).add(x['g']['value'].lower())
        if 'max' in x and int(x['max']['value']) <= 4: more.setdefault(x['t']['value'], {})['u'] = int(x['max']['value'])
    for t, k in kinds.items():
        kind = next((name for part, name in KINDS if any(part in x for x in k)), None)
        if kind or 'g' not in more.get(t, {}): more.setdefault(t, {})['g'] = kind
    others = {}
    for block in re.findall(r'\ngame \((.*?)\n\)', open(f'{db}/metadat/Sony - PlayStation 2.dat', encoding='utf8').read(), re.S):
        n, u, k = (re.search(rf'\n\s*{f} "([^"]*)"', block) for f in ('name', 'users', 'genre'))
        if n and u and u[1].isdigit(): others.setdefault(plain(re.sub(r'\s*[\(\[].*', '', n[1])), (min(4, int(u[1])), GENRES.get(k[1], k[1]) if k else None))
    for t, n in PLAYERS.items(): more.setdefault(articles.get(plain(t), t), {})['u'] = n
    for g in games.values():
        name = re.sub(r'\s*[\(\[].*', '', g['n'])
        m = re.match(r'(.*?), (The|A|An)\b(.*)', name)
        t = plain(f'{m[2]} {m[1]}{m[3]}' if m else name)
        for k, v in more.get(articles.get(t), {}).items():
            if v: g[k] = v
        if t in others:
            g.setdefault('u', others[t][0])
            if others[t][1]: g.setdefault('g', others[t][1])

if ID == 'psx':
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
# The collection of libretro, read below for the pictures.
THUMBS = 'https://api.github.com/repos/libretro-thumbnails/' + NAME.replace(' ', '_') + '/git/trees/'
def tree(sha):
    file = f'{cache}/tree_{ID}_{sha}' if cache else None
    if file and os.path.exists(file): return json.load(open(file, encoding='utf8'))
    with urllib.request.urlopen(urllib.request.Request(THUMBS + sha, headers={'User-Agent': 'retro-games-facts'}), timeout=60) as r: answer = json.load(r)['tree']
    if file: json.dump(answer, open(file, 'w', encoding='utf8'))
    return answer

if ID == 'dos':
    # A game for Windows that ScummVM plays, which src/Myst.cs knows by its files.
    games['MYST'] = dict(n='Myst', d='Cyan', g='Adventure', y=1993, u=1)
    # The list knows few games that came on a CD, so more are known by name alone: those with a box in the collection, and those on Wikipedia.
    have = {plain(turned(title(g['n']))) for g in games.values()}
    have |= {plain(turned(title(n))) for b in re.findall(r'\ngame \((.*?)\n\)', open(f'{db}/dat/{SYSTEM}', encoding='utf8').read(), re.S) if 'Adult' in b for n in re.findall(r'\n\s*name "([^"]*)"', b)}
    rows = {}
    for row in text.split('\n|-'):
        cells = [re.sub(r'<ref.*?(</ref>|/>)|<!--.*?-->', '', c).strip() for c in re.split(r'\n\s*\|', row.strip().lstrip('|'))]
        if len(cells) < 3 or '{{' in cells[0]: continue
        name = re.sub(r"'''?", '', re.sub(r'\[\[(?:[^\]|]*\|)?([^\]]*)\]\]', r'\1', cells[0])).strip()
        year, maker = re.search(r'\b(19[89]\d|200\d)\b', cells[1]), re.sub(r'\[\[(?:[^\]|]*\|)?([^\]]*)\]\]', r'\1', cells[2]).split('<br')[0].strip()
        if 0 < len(name) < 90 and not re.search(r'[\[\]{}<>|]', name): rows.setdefault(plain(name), dict(n=name, **({'y': int(year[1])} if year else {}), **({'d': maker} if 1 < len(maker) < 60 and not re.search(r'[\[\]{}<>|]', maker) else {})))
    boxes = [t['path'][:-4] for t in tree(next(t['sha'] for t in tree('master') if t['path'] == 'Named_Boxarts')) if t['path'].endswith('.png') and t.get('size', 0) > 300]
    for f in sorted(boxes, key=lambda f: ('(' in f, f)):
        name = re.sub(r'_$', '?', re.sub(r'_(?= )', ':', f))
        t = plain(turned(title(name)))
        if t and t not in have: have.add(t); games['=' + name] = {'n': name, **{k: v for k, v in rows.get(t, {}).items() if k != 'n'}}
    for t, row in rows.items():
        if t and t not in have: have.add(t); games['=' + row['n']] = dict(row)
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
folders = {t['path']: t['sha'] for t in tree('master')}
pictures, index = [], {}
for key, folder in (('b', 'Named_Boxarts'), ('c', 'Named_Snaps'), ('i', 'Named_Titles'), ('l', 'Named_Logos')):
    if folder not in folders: continue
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
for crc, n in EXTRA.get(ID, {}).items(): games.setdefault(crc, {'n': n})
# Those without a program that tells them.
more = [games.pop(k) for k in [k for k in games if k[0] == '=']]
out = dict(pictures=pictures, source='libretro-database and Wikipedia, CC BY-SA 4.0', texts=texts, games=games)
if more: out['more'] = more
raw = json.dumps(out, ensure_ascii=False, separators=(',', ':')).encode()
here = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
os.makedirs(f'{here}/src/data', exist_ok=True)
with open(f'{here}/src/data/{ID}.json.gz', 'wb') as f: f.write(gzip.compress(raw, 9, mtime=0))
print(len(games), 'files,', len(names), 'games,', len(found), 'with a description,', len(texts), 'articles,', len(raw) >> 10, 'KB,', os.path.getsize(f'{here}/src/data/{ID}.json.gz') >> 10, 'KB packed')
if '--list' in sys.argv: print('\n'.join(sorted(names - found)))
