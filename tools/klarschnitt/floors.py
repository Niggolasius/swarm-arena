"""Ruhige Flachböden für Klarschnitt (kachelbar, Periode PER Sprite-Pixel).
Regeln: geringer Helligkeitsabstand (Boden tritt zurück), keine Bayer-Dither-Kanten, wenige kleine Details,
Farbton beißt sich nicht mit den Figuren (Schleim grün, Kultist lila, Pilz rot, Ritter stahl).
Ergebnis: Image im Sprite-Pixel-Raster (1 px = 1 Sprite-Pixel); make_atlas skaliert x2."""
from PIL import Image

PER = 396


def _hash(i, j, s):
    M = 0xffffffff
    n = ((i * 374761393) + (j * 668265263) + (s * 982451653)) & M
    n = ((n ^ (n >> 13)) * 1274126177) & M
    return ((n ^ (n >> 16)) & M) / 4294967295


def _vn(x, y, f, s, per=PER):
    cells = per // f; x0, y0 = x // f, y // f; fx, fy = x / f - x0, y / f - y0
    fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy)
    h = lambda i, j: _hash(i % cells, j % cells, s)
    return (h(x0, y0) * (1 - fx) + h(x0 + 1, y0) * fx) * (1 - fy) + (h(x0, y0 + 1) * (1 - fx) + h(x0 + 1, y0 + 1) * fx) * fy


def _rng(seed):
    r = seed * 9301 + 49297
    def rnd():
        nonlocal r; r = (((r * 1103515245) & 0xffffffff) + 12345) & 0xffffffff; return r / 4294967296
    return rnd


def _shade(c, f): return tuple(max(0, min(255, int(v * f))) for v in c)


def _flat(base, patch, blob_f, blob_thr, seed):
    """Zwei Töne, große weiche Flecken mit sauberer (treppiger) Kante, kein Dither."""
    im = Image.new('RGB', (PER, PER)); px = im.load()
    for y in range(PER):
        for x in range(PER):
            n = _vn(x, y, blob_f, seed) * .8 + _vn(x, y, blob_f // 3 or 1, seed + 7) * .2
            px[x, y] = patch if n > blob_thr else base
    return im, px


def _sprinkle(px, rnd, kinds):
    def put(x, y, c): px[x % PER, y % PER] = c
    for kind, cols, count in kinds:
        for _ in range(count):
            x, y = int(rnd() * PER), int(rnd() * PER)
            c = cols[int(rnd() * len(cols))]
            if kind == 'dot': put(x, y, c)
            elif kind == 'pair': put(x, y, c); put(x + 1, y, c)
            elif kind == 'tuft': put(x - 1, y, c); put(x + 1, y, c); put(x, y - 1, c)
            elif kind == 'pebble': put(x, y, c); put(x + 1, y, c); put(x, y + 1, cols[-1]); put(x + 1, y + 1, cols[-1])
            elif kind == 'crack':
                for k in range(3 + int(rnd() * 4)):
                    put(x, y, c); x += 1; y += int(rnd() * 3) - 1


# ---------------------------------------------------------------- Varianten

def moss():
    """B1 Gedämpftes Moos: Grün, aber entsättigt und dunkler als der Schleim."""
    base, patch = (58, 78, 56), (54, 73, 53)
    im, px = _flat(base, patch, 44, .55, 11)
    rnd = _rng(3)
    _sprinkle(px, rnd, [('tuft', [(66, 88, 62)], 260), ('dot', [(68, 90, 64), (50, 67, 50)], 700),
                        ('pebble', [(80, 82, 80), (60, 62, 62)], 40)])
    return im


def dust():
    """B2 Staubige Erde: warm, Brotato-artig, mittelhell, kaum Struktur."""
    base, patch = (98, 84, 72), (92, 79, 68)
    im, px = _flat(base, patch, 50, .56, 21)
    rnd = _rng(5)
    _sprinkle(px, rnd, [('dot', [(106, 92, 79), (86, 73, 63)], 900), ('pebble', [(118, 108, 98), (84, 74, 66)], 70),
                        ('crack', [(84, 71, 61)], 35)])
    return im


def slate():
    """B3 Schieferplatten: kühles Graublau, sehr flache Plattenfugen."""
    base = (62, 64, 74)
    im, px = _flat(base, (59, 61, 71), 60, .57, 31)
    T = 33   # Plattengröße in Sprite-Pixeln (396 = 12 * 33)
    seam = (55, 57, 66)
    for y in range(PER):
        for x in range(PER):
            row = y // T; ox = (T // 2) if row & 1 else 0
            if y % T == 0 or (x + ox) % T == 0: px[x, y] = seam
    rnd = _rng(9)
    _sprinkle(px, rnd, [('dot', [(68, 70, 81), (57, 59, 68)], 700), ('crack', [(55, 57, 66)], 40)])
    return im


def ash():
    """B4 Asche-Moos: dunkles Oliv-Grau, neutral zu allen Figurenfarben."""
    base, patch = (66, 68, 58), (62, 64, 55)
    im, px = _flat(base, patch, 46, .55, 41)
    rnd = _rng(7)
    _sprinkle(px, rnd, [('dot', [(73, 75, 64), (58, 60, 52)], 800), ('tuft', [(70, 78, 60)], 120),
                        ('pebble', [(86, 86, 82), (62, 62, 60)], 45)])
    return im


VARIANTS = [('Moos (gedämpft)', moss), ('Staub', dust), ('Schiefer', slate), ('Asche-Moos', ash)]
