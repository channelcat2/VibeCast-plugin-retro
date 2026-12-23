"""Makes src/data/covers/mac/*: covers for Macintosh games that never came in a box, out of pictures of the games themselves.

  python tools/mac_covers.py [folder for a sheet with all of them]

Most of these games were shareware and went from hand to hand on disks. Each cover says in small print that it was made for VibeCast, so that nobody takes it
for a real one. The pictures in tools/mac-screens were taken from the emulator. The name of a cover is the name that the game has in src/data/mac.json.gz.
"""
import io, os, sys
from PIL import Image, ImageChops, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
W, H, EDGE = 960, 1216, 56
OUT = f'{HERE}/src/data/covers/mac'
FONTS = dict(impact='impact', black='ariblk', heavy='seguibl', slab='georgiab', serif='georgia', lean='georgiaz', round='trebucbd', plain='bahnschrift', type='consolab')
BAYER = [[0]]
for _ in range(3):
    n = len(BAYER)
    BAYER = [[4 * BAYER[y % n][x % n] + (0, 2, 3, 1)[(y // n) * 2 + x // n] for x in range(2 * n)] for y in range(2 * n)]


def font(name, size): return ImageFont.truetype(f'C:/Windows/Fonts/{FONTS[name]}.ttf', size)
def rgb(c): return tuple(int(c[i:i + 2], 16) for i in (1, 3, 5)) if isinstance(c, str) else c


class Cover:
    def __init__(self, *colours, cell=4):
        """A ground that goes from one colour to the next, in the way of a screen that has only a few."""
        self.i = i = Image.new('RGB', (W // cell, H // cell))
        p, (w, h), parts = i.load(), i.size, len(colours) - 1
        for y in range(h):
            at = y / (h - 1) * parts
            n = min(int(at), max(parts - 1, 0))
            for x in range(w): p[x, y] = rgb(colours[min(n + (at - n > (BAYER[y % 8][x % 8] + 0.5) / 64), parts)])
        self.i = i.resize((W, H), Image.NEAREST)
        self.d = ImageDraw.Draw(self.i)

    def screen(self, name, crop, width, x=None, y=0, tint=None, clear=None, wipe=(), only=None, line=None, shade=None, trim=False, keep=None):
        """A piece of a picture of the game. Its points stay sharp at any size.
        tint: what black and white become. clear: these colours are not drawn. wipe: places that become empty first, and their colour. only: tells which colours are drawn. keep: only what is dark is drawn, in this colour."""
        s = Image.open(f'{HERE}/tools/mac-screens/{name}.png').convert('RGB').crop(crop)
        for x0, y0, x1, y1, c in wipe: ImageDraw.Draw(s).rectangle((x0 - crop[0], y0 - crop[1], x1 - crop[0], y1 - crop[1]), fill=c)
        if trim: s = s.crop(ImageChops.difference(s, Image.new('RGB', s.size, s.getpixel((0, 0)))).getbbox())
        height = round(s.height * width / s.width)
        times = -(-width // s.width) if width >= s.width else 1
        def large(i): return i.resize((i.width * times, i.height * times), Image.NEAREST).resize((width, height), Image.BOX)
        mask = None
        if clear or only:
            none = [rgb(c) for c in ([clear] if isinstance(clear, str) else clear or [])]
            mask = Image.new('L', s.size)
            mask.putdata([255 if v not in none and (only is None or only(*v)) else 0 for v in s.get_flattened_data()])
            mask = large(mask)
        if keep: mask = large(s.convert('L').point(lambda v: 255 if v < 128 else 0)); s = Image.new('RGB', s.size, rgb(keep))
        if tint:
            a, b = map(rgb, tint)
            g = s.convert('L')
            s = Image.merge('RGB', [g.point(lambda v, a=a[c], b=b[c]: round(a + (b - a) * v / 255)) for c in range(3)])
        s = large(s)
        x = (W - width) // 2 if x is None else x
        if shade: self.d.rectangle((x + 14, y + 14, x + width + 13 + (line and 6 or 0), y + height + 13 + (line and 6 or 0)), fill=shade)
        if line: self.d.rectangle((x - 6, y - 6, x + width + 5, y + height + 5), fill=line)
        self.i.paste(s, (x, y), mask)
        return y + height

    def text(self, words, name, size, y, fill='#FFFFFF', shade='#000000', deep=6, x=None, most=W - 2 * EDGE, space=0, edge=0):
        """As large as it is wished, or as fits. Several lines are set close together."""
        for n, line in enumerate(words.split('\n')):
            s = size
            while self.d.textlength(line, font(name, s)) > most: s -= 2
            f = font(name, s)
            box = self.d.textbbox((0, 0), line, font=f, stroke_width=edge)
            at = ((W - box[2] - box[0]) // 2 if x is None else x, y - box[1])
            if shade:
                for k in range(deep, 0, -1): self.d.text((at[0] + k, at[1] + k), line, font=f, fill=shade, stroke_width=edge, stroke_fill=shade)
            self.d.text(at, line, font=f, fill=fill, stroke_width=edge, stroke_fill=shade)
            y += box[3] - box[1] + 22 + space
        return y - 22 - space

    def foot(self, maker, ink='#FFFFFF', ground=None, small=None):
        """Who made the game, and that this is no box of the time."""
        if ground: self.d.rectangle((0, H - 116, W, H), fill=ground)
        self.text(maker, 'round', 40, H - 98, ink, None)
        self.text('Cover made for VibeCast from the game’s own screen', 'round', 22, H - 44, small or ink, None)

    def bars(self, y, h, *colours):
        for n, c in enumerate(colours): self.d.rectangle((0, y + n * h, W, y + (n + 1) * h - 1), fill=c)


ALL = {}
def cover(name):
    def add(f): ALL[name] = f; return f
    return add


@cover('Angband')
def _():
    c = Cover('#000000', '#1A0804', '#5C1408', '#C04410')
    c.text('ANGBAND', 'slab', 190, 84, '#F0B040', '#701808', 8)
    c.text('The Pits of Angband', 'lean', 58, 250, '#E8D8B8', '#000000', 3)
    c.screen('angband', (92, 40, 484, 292), 820, y=370, line='#B08040', shade='#000000')
    c.text('A hundred levels down,\nsomething is waiting.', 'lean', 50, 950, '#F0D8A8', '#000000', 3)
    c.foot('Robert Ruehlmann and many others')
    return c

@cover('Bachman')
def _():
    c = Cover('#000000', '#000000', '#001850', '#0048B0')
    c.text('BACHMAN', 'black', 190, 90, '#1AA8FF', '#003070', 10)
    c.screen('bachman', (225, 120, 420, 300), 700, y=310, trim=True, clear='#000000')
    for n in range(5): c.d.ellipse((80 + n * 200 - 14, 1050 - 14, 80 + n * 200 + 14, 1050 + 14), fill='#FFE8A0')
    c.foot('Ingemar Ragnemalm')
    return c

@cover('Battle Tanks')
def _():
    c = Cover('#04061C', '#101850', '#5A2060', '#E06020', '#F8C050')
    c.text('BATTLE\nTANKS', 'impact', 230, 84, '#F8E8B0', '#101008', 12)
    y = c.screen('battanks', (0, 295, 640, 480), W, x=0, y=800, clear='#000000')
    c.d.rectangle((0, y, W, H), fill='#008800')
    c.screen('battanks-bar', (62, 55, 578, 85), 840, y=690, line='#101008')
    c.screen('battanks', (0, 278, 24, 302), 150, x=60, y=742, clear=('#000000', '#008800'))
    c.foot('Niklas Frykholm')
    return c

@cover('Bert')
def _():
    c = Cover('#000000', '#000030', '#3030A0', '#C04010', '#F8B820')
    c.screen('bert-title', (130, 210, 510, 320), 800, y=70, trim=True, clear='#000000')
    c.screen('bert', (62, 90, 574, 414), 860, y=430, line='#FFE030', shade='#000000')
    c.foot('Ingemar Ragnemalm')
    return c

@cover('Bolo')
def _():
    c = Cover('#0098D0', '#0098D0', '#006898', '#003048')
    c.text('BOLO', 'black', 330, 70, '#FFFFFF', '#002838', 14)
    c.screen('bolo', (145, 105, 385, 346), 650, y=370, line='#101010', shade='#002838')
    c.foot('Stuart Cheshire')
    return c

@cover("Cap'n Magneto")
def _():
    c = Cover('#F8D838', '#F09020', '#D02818')
    c.screen('capnmagn', (10, 295, 299, 336), 860, y=70, tint=('#180808', '#FFF8E0'), line='#180808', shade='#701008')
    c.screen('capnmagn', (10, 22, 422, 288), 860, y=290, tint=('#180808', '#FFF8E0'), line='#180808', shade='#701008')
    c.text('A graphic adventure\namong the stars', 'black', 52, 950, '#FFF8E0', '#701008', 4)
    c.foot('Al Evans')
    return c

@cover('Classic Daleks')
def _():
    c = Cover('#CCCCCC', '#A8B8D0', '#4868A8', '#182858')
    c.screen('cdaleks', (60, 145, 580, 400), 850, y=90, clear='#CCCCCC')
    c.text('They come closer\nwith every step.', 'impact', 100, 640, '#FFFFFF', '#101830', 7)
    for n, (x, y) in enumerate(((157, 80), (317, 117), (98, 217))): c.screen('cdaleks-game', (x - 9, y - 11, x + 9, y + 11), 200, x=100 + n * 280, y=850 - n % 2 * 30, clear='#CCCCCC')
    c.foot('Ingemar Ragnemalm')
    return c

@cover('Continuum')
def _():
    c = Cover('#000000', '#181818', '#606060', '#C0C0C0')
    c.screen('continum', (6, 28, 502, 154), W, x=0, y=60)
    c.screen('continum-game', (32, 86, 502, 384), 830, y=430, line='#000000', shade='#202020')
    c.foot('The Wilson Brothers', '#000000')
    return c

@cover('Diamonds')
def _():
    c = Cover('#280000', '#600000', '#180000', '#000000')
    c.screen('diamonds-title', (180, 133, 384, 178), 860, y=70, clear='#000000')
    c.screen('diamonds', (16, 32, 624, 416), 860, y=360, line='#58E0FF', shade='#000000')
    c.text('Match the colors. Mind the skulls.', 'round', 46, 970, '#FFE0A0', '#000000', 3)
    c.foot('Varcon Systems')
    return c

@cover('Escape!')
def _():
    c = Cover('#0000C8', '#0000C8', '#000060', '#000000')
    c.text('ESCAPE!', 'impact', 300, 80, '#FFF040', '#D01020', 12)
    c.screen('escape', (74, 96, 570, 350), 860, y=440, line='#FFFFFF', shade='#000000')
    c.text('Robots on every side, and one way out.', 'round', 46, 960, '#FFFFFF', '#000000', 3)
    c.foot('John V. Holder')
    return c

@cover('Galactic Frontiers')
def _():
    c = Cover('#000000')
    c.screen('galfront', (257, 82, 540, 377), W + 220, x=-110, y=0)
    c.text('Galactic\nFrontiers', 'slab', 180, 90, '#FF2818', '#000000', 8)
    c.text('One galaxy. Four species.', 'round', 50, 960, '#FFFFFF', '#000000', 4)
    c.foot('Human Media', ground='#000000')
    return c

@cover('GNU Chess')
def _():
    c = Cover('#0C2818', '#184830', '#2C7850')
    c.text('GNU CHESS', 'slab', 160, 90, '#F8F0D8', '#041008', 7)
    c.screen('chess', (182, 46, 454, 318), 780, y=270, tint=('#101810', '#F8F0D8'), line='#041008', shade='#041008')
    c.foot('The GNU Chess team')
    return c

@cover('Gold Digger - The Lost Mines')
def _():
    c = Cover('#000060', '#201000', '#201000', cell=4)
    c.text('Gold Digger', 'slab', 160, 66, '#FFC828', '#401800', 8)
    c.text('The Lost Mines', 'lean', 84, 218, '#FFF0C0', '#401800', 4)
    c.screen('golddig', (24, 64, 438, 438), 800, y=326, line='#FFC828')
    c.foot('T&T Software')
    return c

@cover('Golf')
def _():
    c = Cover('#58B8F0', '#A8E0F8', '#F8F8E8')
    c.text('GOLF', 'black', 320, 90, '#FFFFFF', '#105828', 12)
    c.d.rectangle((0, 830, W, H), fill='#189038')
    c.d.ellipse((560, 860, 900, 960), fill='#30B850')
    c.screen('golf', (175, 210, 212, 250), 420, x=80, y=430, keep='#101810')
    c.screen('golf', (464, 220, 484, 250), 210, x=690, y=600, keep='#D02020')
    c.text('Nine holes. No two rounds alike.', 'round', 50, 990, '#FFFFFF', '#105828', 4)
    c.foot('David Hjelle')
    return c

@cover('HeartQuest')
def _():
    c = Cover('#68F8F8', '#68F8F8', '#FFFFFF')
    c.screen('heartqst', (100, 20, 640, 480), 1430, x=-210, y=0)
    def pink(r, g, b): return r > 190 and g < 150 and 60 < b < 235
    for x, y, w, at in ((575, 217, 210, (690, 640)), (575, 249, 260, (90, 830))): c.screen('heartqst-game', (x, y, x + 32, y + 28), w, x=at[0], y=at[1], only=pink)
    c.screen('heartqst-game', (296, 240, 332, 270), 330, x=300, y=560, only=lambda r, g, b: g < 60 and b < 70)
    c.text('HeartQuest', 'lean', 170, 90, '#FF2878', '#FFFFFF', 4, edge=4)
    c.foot('Ingemar Ragnemalm', '#FFFFFF', '#D01868')
    return c

@cover('Hexmines')
def _():
    c = Cover('#FFD040', '#F8B830', '#A05820', '#603010')
    c.text('HEXMINES', 'impact', 230, 90, '#603010', '#FFF0B0', 6)
    c.screen('hexmines', (110, 110, 530, 365), 1560, x=-300, y=400, line='#603010')
    c.foot('Ingemar Ragnemalm', ground='#603010')
    return c

@cover("Ingemar's Skiing Game")
def _():
    c = Cover('#FFFFFF', '#E8F4FF', '#80B8F0', '#2060B8')
    c.text("Ingemar’s\nSkiing Game", 'heavy', 140, 70, '#D01828', '#102848', 5)
    c.screen('isg', (172, 65, 574, 410), 820, y=374, clear='#FFFFFF', wipe=[(172, 65, 196, 96, '#FFFFFF'), (172, 372, 250, 402, '#FFFFFF')])
    c.foot('Ingemar Ragnemalm')
    return c

@cover('Invaders!')
def _():
    c = Cover('#000000', '#0000C8', '#0000C8', '#404040')
    c.text('INVADERS!', 'impact', 230, 80, '#40F060', '#003008', 10)
    c.screen('invaders', (64, 114, 576, 410), 870, y=370, line='#C0C0C0', shade='#000000')
    c.text('They came for the Earth. Again.', 'round', 50, 960, '#FFFFFF', '#000000', 4)
    c.foot('Simone Bettini')
    return c

@cover('Klondike')
def _():
    c = Cover('#98FF98', '#60D070', '#187838')
    c.text('Klondike', 'slab', 210, 80, '#FFFFFF', '#0C4820', 8)
    c.screen('klondike', (24, 138, 480, 240), 1380, x=-60, y=380, clear='#99FF99')
    c.screen('klondike-title', (355, 60, 425, 160), 270, y=668, trim=True, line='#0C4820', shade='#0C4820')
    c.foot('Michael A. Casteel')
    return c

@cover('Lunar Phantom')
def _():
    c = Cover('#080818', '#080818')
    c.screen('lnrphntm', (64, 90, 440, 370), 1260, x=0, y=330, tint=('#080818', '#C0D8F8'))
    c.d.rectangle((0, 0, W, 330), fill='#080818')
    c.text('LUNAR\nPHANTOM', 'impact', 190, 50, '#F8F0A0', '#404890', 8)
    c.foot('Rolf Staflin', ground='#080818')
    return c

@cover('Mac Pong II')
def _():
    c = Cover('#101010', '#101010', '#505050', '#D0D0D0')
    c.text('MAC PONG', 'black', 190, 90, '#FFFFFF', '#606060', 8)
    c.text('II', 'slab', 250, 260, '#F04028', '#000000', 8)
    c.screen('macpong2', (4, 44, 504, 334), 860, y=520, line='#000000', shade='#282828')
    c.foot('David L. O’Connor', '#000000')
    return c

@cover('MacSokoban')
def _():
    c = Cover('#585858', '#404040', '#282828', '#181008')
    c.screen('macsokob', (6, 38, 516, 298), 880, y=80, clear='#555555')
    c.screen('macsokob', (240, 104, 304, 140), 620, y=640, line='#F0D890', shade='#101010')
    c.foot('Ingemar Ragnemalm', '#F8E8B8')
    return c

@cover('Missile')
def _():
    c = Cover('#100000', '#480008', '#A81810', '#F87820', '#FFE070')
    c.screen('missile', (190, 20, 640, 440), 1130, x=-60, y=0, keep='#FFE890')
    c.text('MISSILE', 'impact', 300, 330, '#FFFFFF', '#380000', 12)
    c.foot('Robert P. Munafo', '#FFFFFF', '#380000')
    return c

@cover("Ray's Maze")
def _():
    c = Cover('#7030A0', '#C03890', '#F8A030')
    c.text("Ray’s Maze", 'heavy', 190, 70, '#FFF060', '#301048', 8)
    c.screen('raysmaze', (20, 50, 312, 316), 840, y=290, tint=('#201028', '#FFFFFF'), line='#201028', shade='#301048')
    c.foot('Ray Dunakin', '#201028')
    return c

@cover('Same Game')
def _():
    c = Cover('#6040C0', '#3860D8', '#28A060')
    c.screen('samegame', (60, 74, 540, 314), W + 420, x=-210, y=420)
    c.text('SAME\nGAME', 'black', 210, 40, '#FFFFFF', '#201048', 10)
    c.foot('Takahiro Sumiya', ground='#201048')
    return c

@cover('Scarab of Ra')
def _():
    c = Cover('#2050A0', '#E09030', '#F8D070', '#C88028')
    c.text('Scarab\nof Ra', 'slab', 210, 60, '#FFE890', '#402008', 9)
    c.d.polygon([(480, 440), (-160, 1100), (1120, 1100)], fill='#E8B048')
    c.d.polygon([(480, 440), (620, 1100), (1120, 1100)], fill='#A86820')
    c.screen('scarabra', (110, 155, 190, 225), 460, y=640, trim=True, keep='#301808')
    c.foot('Rick Holzgrafe', ground='#402008')
    return c

@cover('SideMinder!')
def _():
    c = Cover('#FFFFFF', '#D8E8F8', '#58C8D8', '#2030A8')
    c.text('SideMinder!', 'heavy', 170, 90, '#E02818', '#201060', 7)
    for n, (x, y, w) in enumerate(((270, 330, 420), (90, 730, 260), (610, 790, 240))): c.screen('sidemind', ((304, 239, 332, 267), (112, 359, 140, 387), (502, 359, 530, 387))[n], w, x=x, y=y, clear=('#FFFFFF', '#BBBBBB'))
    c.foot('John V. Holder')
    return c

@cover('Slime Invaders')
def _():
    c = Cover('#0000A0', '#0000A0', '#004878', '#00A898')
    c.screen('slimeinv', (137, 94, 503, 268), W, x=0, y=0)
    c.screen('slimeinv-game', (64, 90, 508, 380), 760, y=580, line='#A8A800', shade='#000030')
    c.d.rectangle((0, H - 116, W, H), fill='#303010')
    c.foot('Ingemar Ragnemalm', '#F0F060')
    return c

@cover('Solarian II')
def _():
    c = Cover('#000000', '#000000', '#200838', '#802060')
    c.screen('solarian-title', (60, 65, 600, 190), 920, y=80, clear='#000000')
    c.screen('solarian', (200, 70, 440, 310), 900, y=300, clear='#FFFFFF')
    for n in range(260): c.d.rectangle(((x := n * 7919 % 953), (y := 260 + n * 6101 % 830), x + n % 3, y + n % 3), fill='#8090C0' if n % 4 else '#FFFFFF')
    c.foot('Stick Software')
    return c

@cover('Spacestation Pheta')
def _():
    c = Cover('#FFFFFF', '#FFFFFF', '#A8E8F8', '#2890D0')
    c.screen('pheta', (108, 88, 534, 136), 880, y=90, clear='#FFFFFF')
    c.screen('pheta', (102, 135, 385, 365), 920, y=320, clear='#FFFFFF', wipe=[(376, 135, 385, 192, '#FFFFFF')])
    c.foot('T&T Software', '#FFFFFF', '#104878')
    return c

@cover("System's Twilight")
def _():
    c = Cover('#000000')
    c.screen('systwi', (62, 42, 358, 186), 2060, x=0, y=130)
    c.d.rectangle((0, 0, W, 680), fill='#000000')
    c.text("System’s\nTwilight", 'black', 170, 90, '#E01038', None)
    c.text('An Abstract Fairy Tale', 'round', 62, 490, '#8828D8', None)
    c.foot('Andrew Plotkin', ground='#003800')
    return c

@cover('The Dungeon of Doom')
def _():
    c = Cover('#100000', '#400808', '#881810', '#200000')
    c.text('The Dungeon\nof Doom', 'slab', 140, 60, '#F0C060', '#100000', 7)
    c.screen('dofd', (32, 42, 476, 330), 1180, x=-90, y=350, tint=('#0C0404', '#F8E8D0'))
    c.foot('John Raymonds', ground='#100000')
    return c


if __name__ == '__main__':
    os.makedirs(OUT, exist_ok=True)
    for f in os.listdir(OUT): os.remove(f'{OUT}/{f}')
    sheet, total = [], 0
    for name, make in sorted(ALL.items()):
        i = make().i
        tries = []
        for kind, how in (('png', dict(optimize=True)), ('jpg', dict(quality=90, subsampling=0))):
            b = io.BytesIO()
            (i.quantize(256, dither=0) if kind == 'png' else i).save(b, 'PNG' if kind == 'png' else 'JPEG', **how)
            tries.append((b.tell(), kind, b.getvalue()))
        size, kind, all = min(tries)
        open(f"{OUT}/{name}.{kind}", 'wb').write(all)
        total += size
        sheet.append(i.resize((384, 486), Image.LANCZOS))
    print(len(sheet), 'covers', total >> 10, 'KB')
    if len(sys.argv) > 1:
        for p in range(0, len(sheet), 10):
            s = Image.new('RGB', (5 * 394, 2 * 496), '#303030')
            for k, i in enumerate(sheet[p:p + 10]): s.paste(i, (k % 5 * 394 + 5, k // 5 * 496 + 5))
            s.save(f'{sys.argv[1]}/covers{p // 10}.png')
