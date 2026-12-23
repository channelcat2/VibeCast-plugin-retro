"""Makes src/data/manuals/<system>.json.gz: which scan in the Internet Archive is the manual of each game that facts.py knows.

  python tools/manuals.py <folder that keeps what was read for another run> [system ...]

Only the names of the files are kept. The plugin fetches one manual when somebody opens it. Run it again after facts.py.
"""
import collections, json, os, re, sys, time, urllib.parse, urllib.request
from matching import AMERICA, EUROPE, JAPAN, lands, near, names, plain, tries, turned, write

# Whole collections, one file for each game, most of them named as facts.py does. The sharpest come first.
PACKS = {
    'snes': ['kirklands_manual_labor_-_super_nintendo_-_usa_-_2k_version', 'SNESManuals'], 'nes': ['NESManuals', 'Game-Manuals-NES_032023'], 'gb': ['kirklands-manual-labor-nintendo-game-boy-usa-4k-version', 'NintendoGameBoyManuals'], 'gbc': ['kirklands-manual-labor-nintendo-game-boy-color-usa-4k-version', 'NintendoGameBoyColorManuals'], 'gba': ['kirklands-manual-labor-nintendo-game-boy-advance-usa-4k-version', 'NintendoGameBoyAdvanceManuals', 'Game-Manuals-GBA_032023'],
    'genesis': ['SEGAGenesisMegaDriveManuals'], 'sms': ['SEGAMasterSystemManuals'], 'n64': ['N64-manuals', 'N64Manuals'], 'psx': ['SonyPlaystationManuals'], 'ps2': ['kirklands-manual-labor-sony-playstation-2-usa-4k-version', 'SonyPlaystation2Manuals_201812'], 'gc': ['NintendoGameCubeManuals'], 'xbox': ['MicrosoftXboxManuals'], 'x360': ['xbox-360-marketplace-game-manuals', 'xbox-360-marketplace-game-manuals-global'], 'dc': ['SEGADreamcastManuals_201812'],
    'wii': ['wii-manuals_202508'],
}
# Those that have a page of their own. Which file it is on that page is looked up when somebody opens it.
SINGLES = {
    'gba': 'collection:(tabor62gbamanual OR gameboyadvancemanuals) OR (title:("game boy advance" OR gba) AND title:manual)', 'genesis': 'collection:segagenesismanuals', 'n64': 'collection:nintendo64manuals OR (title:("nintendo 64" OR n64) AND title:manual)',
    'gg': 'title:"game gear" AND title:manual', 'ps3': 'title:("playstation 3" OR ps3) AND title:manual', 'gc': 'title:gamecube AND title:manual', 'snes': 'collection:manuals_snes OR (title:("super nintendo" OR snes) AND title:manual)', 'gbc': 'title:"game boy color" AND title:manual',
    'psx': 'collection:playstationmanuals', 'ps2': 'collection:sonyplaystation2manuals', 'xbox': 'collection:xboxmanuals', 'x360': 'title:("xbox 360" OR xbox360) AND title:manual', 'sms': 'collection:sega_master_system_manuals', 'dc': 'collection:segadreamcastmanuals',
    'wii': 'title:(wii) AND title:manual AND NOT title:"wii u"', 'wiiu': 'title:"wii u" AND title:manual',
}
# The shop of the Xbox 360 had one for each language. Those in none of these are left out.
TONGUES = {'en-US': 'North America', 'en-GB': 'Europe', 'de-DE': 'Germany', 'fr-FR': 'France', 'es-ES': 'Spain', 'it-IT': 'Italy', 'ja-JP': 'Japan'}
MOST = 300 << 20  # A page with more than this has raw scans of many hundred megabytes.
# What is in a title beside the name of the game.
NOISE = re.compile(r"""\b(instruction booklet|instruction manual|instructions?|user manual|user guide|users? manual|manual scans?|manuals?|manuel|booklet|scans?|box and|nintendo wii|wii|sega genesis|sega mega drive|mega drive|genesis|sega game gear|game gear|sega master system|sega dreamcast|dreamcast|master system|
    nintendo game boy advance|game boy advance|gameboy advance|gba|nintendo game boy color|game boy color|gameboy color|gbc|nintendo 64|n64|super nintendo entertainment system|super nintendo|super nes|snes|nintendo gamecube|gamecube|gcn|ngc|
    nintendo wii u|wii u|sony playstation 3|playstation 3|ps3|sony playstation 2|playstation 2|ps2|sony playstation|playstation|psx|ps1|(?:microsoft )?xbox ?360|microsoft xbox|xbox|us|usa|ntsc u|digital|color|colour|grayscale|hd|complete|600dpi|300dpi|1200dpi|english)\b""".replace('\n    ', ''), re.I)
FOREIGN = re.compile(r'\b(jpn?|japan(ese)?|noe|frah?|fra|esp|ger(man)?|french|spanish|spanisch|portugu\w+|pt[- /]?(br|pt)|ptbr|korean?|kor|slovak\w*|spielanleitung|anleitung|mode d.emploi|ital\w+|ita|traducao|manuais|service|repair|hardware|system|console|wireless|controller|retro-?bit)\b|[\u3040-\u30ff\u4e00-\u9fff]', re.I)


def ask(url, kept):
    if not os.path.exists(kept):
        with urllib.request.urlopen(urllib.request.Request(url, headers={'User-Agent': 'retro-manual-index/1.0'}), timeout=60) as r: data = r.read()
        os.makedirs(os.path.dirname(kept), exist_ok=True)
        open(kept, 'wb').write(data)
        time.sleep(1)
    return json.load(open(kept, encoding='utf8'))


def region(name):
    at = lands(name)
    if at & {'USA', 'Canada'}: return 'North America'
    if at & {'World'}: return 'World'
    if at & {'Europe', 'Australia', 'UK'}: return 'Europe'
    if at & {'Japan', 'Korea', 'China', 'Taiwan'}: return 'Japan'
    return next(('' if l in ('Brazil',) else l for l in at if l in ('Germany', 'France', 'Spain', 'Italy', 'Sweden', 'Brazil', 'Netherlands')), '')


def packs(system, cache):
    """Of each file: its order, what its game may be called, its region, and where it is."""
    for n, item in enumerate(PACKS.get(system, [])):
        for f in ask(f'https://archive.org/metadata/{item}', f'{cache}/{item}.json').get('files', []):
            name, end = os.path.splitext(f['name'])
            if end.lower() != '.pdf' or f.get('source') != 'original' or not 40 << 10 < int(f.get('size', 0)) < 80 << 20 or 'map' in name.lower().split() or name.endswith('_text'): continue
            tongue = re.search(r'\((\w\w-\w\w)\)$', name) if system == 'x360' else None
            if tongue and tongue[1] not in TONGUES: continue
            called = re.sub(r'\s*[\(\[].*', '', name)
            keys = {plain(turned(called))}
            if '(' not in name:
                # Written together, with the region at its end: CruisnUsau, NflFever2002usa, ThingTheusa.
                short = re.sub(r'(_-_\d{4}_-_.*|usa(en|es|fr)*|[uea])$', '', called)
                keys |= {plain(short), plain(re.sub(r'(The|A)$', '', short)), plain(re.sub(r'^\w+?-', '', short))}
            # Those written together only have a letter for their region, and it decides: an American manual comes before a page of its own from elsewhere.
            where = TONGUES[tongue[1]] if tongue else region(name)
            if item == 'N64-manuals' and '(' not in name and where == '' and (end := re.search(r'(?:(usa)(?:en|es|fr)*|([ue]))$', called)): where = 'Europe' if end[2] == 'e' else 'North America'
            yield n, keys, where, (item, f['name'])


def singles(system, cache):
    if system not in SINGLES: return
    ours = {t for n in names(system) for t in tries(n)}
    ask_for = urllib.parse.urlencode([('q', f'mediatype:texts AND ({SINGLES[system]})'), ('rows', 3000), ('output', 'json')] + [('fl[]', f) for f in ('identifier', 'title', 'item_size', 'downloads')])
    found = ask('https://archive.org/advancedsearch.php?' + ask_for, f'{cache}/singles_{system}.json')['response']['docs']
    for d in sorted(found, key=lambda d: -d.get('downloads', 0)):
        called = d['title'] if isinstance(d.get('title'), str) else ''
        if not called or d.get('item_size', 0) > MOST or FOREIGN.search(called) or re.search(r'[-_](jpn?|noe|cn|eur?-(ger|fr|slo)\w*)(?=[-_]|$)', d['identifier'], re.I): continue
        europe = re.search(r'\b(eur?|europe|pal|uk|bles|bces|eng?-eu)\b', called + ' ' + d['identifier'].replace('_', ' '), re.I)
        name = NOISE.sub(' ', re.sub(r'\s*[\(\[][^)\]]*[\)\]]', ' ', called))
        name = re.sub(r'\s+', ' ', name).strip(' -–:|')
        key = plain(turned(name))
        # The year it came out, unless that is a part of the name, as with games of sports.
        if key not in ours: key = plain(turned(re.sub(r'\b(19|20)\d\d$', '', name).strip(' -–:|')))
        if len(key) > 2: yield 9, {key}, 'Europe' if europe else 'North America', (d['identifier'], None)


if __name__ == '__main__':
    cache = sys.argv[1]
    for ID in sys.argv[2:] or list(dict.fromkeys([*PACKS, *SINGLES])):
        by = collections.defaultdict(list)
        for order, keys, where, file in [*packs(ID, cache), *singles(ID, cache)]:
            for k in keys: by[k].append((order, where, file))
        items, files, index, games, titles, found = [], [], {}, {}, set(), set()
        for name in names(ID):
            titles.add(tries(name)[0])
            shown = next((sorted(by[t], key=lambda x: x[0]) for t in tries(name) if t in by), None)
            if not shown: continue
            exact = next((s for s in shown if s[2][1] == name + '.pdf'), None)
            best = exact or next((s for group in near(name) for s in shown if s[1] in group), None)
            # Better one in another language that somebody can read here than none.
            if best is None and not lands(name) & {'Japan', 'Korea', 'China', 'Taiwan'}: best = next((s for s in shown if s[1] not in JAPAN), None)
            if best is None: continue
            found.add(tries(name)[0])
            item, file = best[2]
            if best[2] not in index:
                if item not in items: items.append(item)
                index[best[2]] = len(files)
                files.append([items.index(item)] + ([file] if file else []))
            games[name] = index[best[2]]
        size = write('manuals', ID, dict(source='Internet Archive', items=items, files=files, games=games))
        print(f'{ID}: {len(files)} manuals, for {len(games)} of {len(names(ID))} versions, {len(found)} of {len(titles)} games, {size} KB')
