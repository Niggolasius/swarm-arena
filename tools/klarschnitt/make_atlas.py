"""Baut assets/klarschnitt/klarschnitt.png + .tiles aus Nicolas' Ashen-Hollow-Sprites (Klarschnitt v2).
Jedes Sprite-Pixel = 2x2 Atlas-Pixel, Kontur #0d0b10 = 1 Atlas-Pixel (= 1/2 Sprite-Pixel), Kreis-Dilatation wie im Original.
Aufruf: python3 tools/klarschnitt/make_atlas.py   (braucht Pillow)"""
import json, os, math, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__)); ROOT = os.path.dirname(os.path.dirname(HERE))
D = json.load(open(os.path.join(HERE, 'sprites.json')))
PAL = {k: tuple(int(v[i:i+2], 16) for i in (1, 3, 5)) for k, v in D['pal'].items()}
SPR = D['spr']; OL = (13, 11, 16); Z = 2

def hero_frames():
    K = SPR['knight']; W = 26
    def comp(dx, dy, feet=None):
        g = [['.'] * W for _ in range(24)]
        for y in range(24):
            for x in range(24):
                if not (x >= 15 and 5 <= y <= 16): g[y][x] = K[y][x]
        for y in range(5, 17):
            for x in range(15, 24):
                ch = K[y][x]
                if ch == '.': continue
                ny, nx = y + dy, x + dx
                if 0 <= ny < 24 and nx < W: g[ny][nx] = ch
        if feet:
            for k, r in enumerate(feet):
                for x in range(19): g[21 + k][x] = r[x] if x < len(r) else '.'
        return [''.join(r) for r in g]
    fA = ['.......1111.1222', '............1111']; fB = ['.......1222.1111', '.......1111.....']
    return {'idle': comp(0, 0), 'walkA': comp(0, 0, fA), 'walkB': comp(0, 0, fB), 'windup': comp(0, -2), 'release': comp(1, -1)}

def crop(rows):
    ys = [y for y, r in enumerate(rows) if any(c in PAL for c in r)]
    xs = [x for r in rows for x, c in enumerate(r) if c in PAL]
    return rows, (min(xs), min(ys), max(xs), max(ys))

def render(rows, box=None):
    """Sprite -> RGBA-Bild (Z-fach, mit halber Kontur). box = gemeinsamer Ausschnitt für Animationen."""
    if box is None: _, box = crop(rows)
    x0, y0, x1, y1 = box; w, h = x1 - x0 + 1, y1 - y0 + 1; pad = 1
    W, H = w * Z + 2 * pad, h * Z + 2 * pad
    im = Image.new('RGBA', (W, H), (0, 0, 0, 0)); px = im.load()
    fill = [[False] * W for _ in range(H)]
    for y in range(h):
        for x in range(w):
            c = rows[y0 + y][x0 + x]
            if c not in PAL: continue
            for yy in range(Z):
                for xx in range(Z): fill[pad + y * Z + yy][pad + x * Z + xx] = True; px[pad + x * Z + xx, pad + y * Z + yy] = PAL[c] + (255,)
    t = 1
    for Y in range(H):
        for X in range(W):
            if fill[Y][X]: continue
            if any(0 <= Y + dy < H and 0 <= X + dx < W and fill[Y + dy][X + dx] for dy in range(-t, t + 1) for dx in range(-t, t + 1) if dx * dx + dy * dy <= t * t + 1):
                px[X, Y] = OL + (255,)
    return im

def union_box(frames):
    bs = [crop(f)[1] for f in frames]
    return (min(b[0] for b in bs), min(b[1] for b in bs), max(b[2] for b in bs), max(b[3] for b in bs))

# ---- Flachboden A, kachelbar (Rauschen wie im Original, Gitter periodisch gemacht)
def hn3(i, j, s):
    M = 0xffffffff
    def imul(a, b): return ((a & M) * (b & M)) & M
    n = (imul(i, 374761393) + imul(j, 668265263) + imul(s, 982451653)) & M
    n = imul(n ^ (n >> 13), 1274126177)
    return ((n ^ (n >> 16)) & M) / 4294967295
def vnf(x, y, f, s, per):
    cells = per // f; x0, y0 = x // f, y // f; fx, fy = x / f - x0, y / f - y0
    fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy)
    h = lambda i, j: hn3(i % cells, j % cells, s)
    return (h(x0, y0) * (1 - fx) + h(x0 + 1, y0) * fx) * (1 - fy) + (h(x0, y0 + 1) * (1 - fx) + h(x0 + 1, y0 + 1) * fx) * fy
def floor_a(per=396):
    col = lambda k, f: tuple(int(v * f) for v in PAL[k])
    base, patch = col('M', .78), col('M', .7)
    BAY = [[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]
    im = Image.new('RGBA', (per, per)); px = im.load()
    for y in range(per):
        for x in range(per):
            b = BAY[y & 3][x & 3] / 16; n = vnf(x, y, 22, 1, per) * .75 + vnf(x, y, 9, 2, per) * .25
            px[x, y] = (patch if (n > .62 or (n > .56 and b < .5)) else base) + (255,)
    r = 1 * 9301 + 49297
    def rnd():
        nonlocal r; r = (((r * 1103515245) & 0xffffffff) + 12345) & 0xffffffff; return r / 4294967296
    area = per * per / (176 * 104)
    def put(x, y, c): px[x % per, y % per] = c + (255,)
    for kind, cs, cnt in [('tuft', [('L', .9), ('N', 1)], 26), ('flower', [('i', 1), ('M', .78)], 5), ('dot', [('N', 1)], 30)]:
        C = [col(*c) for c in cs]
        for _ in range(round(cnt * area)):
            x, y = int(rnd() * per), int(rnd() * per)
            if kind == 'dot': put(x, y, C[int(rnd() * len(C))])
            elif kind == 'tuft': put(x - 1, y, C[0]); put(x, y - 1, C[0]); put(x + 1, y, C[0]); put(x, y - 2, C[1]); put(x, y, C[1])
            else: put(x, y, C[0]); put(x, y - 1, C[1]); put(x, y + 1, C[1]); put(x - 1, y, C[1]); put(x + 1, y, C[1])
    return im   # 1 px = 1 Sprite-Pixel (Boden braucht keine Kontur, Maßstab 1 im Spiel)

def wall_tile():
    rows = SPR['t_wall']; im = Image.new('RGBA', (24 * Z, 24 * Z)); px = im.load()
    for y in range(24):
        for x in range(24):
            for yy in range(Z):
                for xx in range(Z): px[x * Z + xx, y * Z + yy] = PAL[rows[y][x]] + (255,)
    return im

DROPS = {'coin_gold': ['.ihh.', 'ihhhg', 'ihigg', 'ihhhg', '.ggg.'], 'coin_silver': ['.322.', '32221', '32311', '32221', '.111.']}
KNIFE = ['..3..', '.323.', '.323.', '.323.', '.323.', '.323.', '..2..', '.ggg.', '..w..', '..w..']   # zeigt nach oben
BOLT = ['.j.', 'jfj', 'jfj', 'efe', '.e.']

items = []
hf = hero_frames(); hb = union_box(list(hf.values()))
items.append(('ah_knight_idle_f0', render(hf['idle'], hb)))
for i, k in enumerate(['walkA', 'idle', 'walkB', 'idle']): items.append((f'ah_knight_run_f{i}', render(hf[k], hb)))
for k in ['rat', 'slime', 'imp', 'cultist', 'shroom', 'golem', 'dummy']: items.append((f'ah_{k}', render(SPR[k])))
items.append(('ah_coin_f0', render(DROPS['coin_gold']))); items.append(('ah_coin_f1', render(DROPS['coin_silver'])))
items.append(('ah_knife', render(KNIFE))); items.append(('ah_bolt', render(BOLT)))
items.append(('ah_wall', wall_tile()))
import floors
items.append(('ah_floor_0', floor_a()))
for i, (_, fn) in enumerate(floors.VARIANTS): items.append((f'ah_floor_{i + 1}', fn().convert('RGBA')))

# Regalpacken
items.sort(key=lambda t: -t[1].height)
AW = 1024; x = y = rowh = 0; pos = []
for name, im in items:
    if x + im.width + 2 > AW: x = 0; y += rowh + 2; rowh = 0
    pos.append((name, im, x, y)); x += im.width + 2; rowh = max(rowh, im.height)
atlas = Image.new('RGBA', (AW, y + rowh + 2), (0, 0, 0, 0))
out = os.path.join(ROOT, 'assets', 'klarschnitt'); os.makedirs(out, exist_ok=True)
with open(os.path.join(out, 'klarschnitt.tiles'), 'w') as f:
    f.write('#pixel  Klarschnitt v2 (Ashen Hollow), 2 Atlas-px = 1 Sprite-px\n')
    for name, im, px_, py_ in pos:
        atlas.paste(im, (px_, py_)); f.write(f'{name} {px_} {py_} {im.width} {im.height}\n')
atlas.save(os.path.join(out, 'klarschnitt.png'))
print('ok', atlas.size, len(pos))
