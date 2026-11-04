# 第 1 章房屋缺失贴图：按现有贴图风格（平涂、少色、1 像素暗边、上左亮下右暗）程序化绘制，32 px/m。
# 用法：python -I gen_ch01_house_textures.py <输出目录> [预览目录] [interior | cloth | foliage]（只画室内、晾晒衣物或楼间的树皮与树叶）
import os, random, sys
from PIL import Image

OUT = sys.argv[1]
PREVIEW = sys.argv[2] if len(sys.argv) > 2 else None


def shade(c, k):
    return tuple(max(0, min(255, round(v * k))) for v in c[:3])


class Canvas:
    def __init__(self, w, h, fill=(0, 0, 0)):
        self.w, self.h = w, h
        self.px = [[tuple(fill) for _ in range(w)] for _ in range(h)]

    def set(self, x, y, c, wrap=True):
        if wrap:
            x %= self.w; y %= self.h
        elif not (0 <= x < self.w and 0 <= y < self.h):
            return
        self.px[y][x] = tuple(c[:3])

    def get(self, x, y):
        return self.px[y % self.h][x % self.w]

    def rect(self, x0, y0, x1, y1, c, wrap=True):
        for y in range(y0, y1):
            for x in range(x0, x1):
                self.set(x, y, c, wrap)

    def save(self, name):
        im = Image.new('RGBA', (self.w, self.h))
        im.putdata([p + (255,) for row in self.px for p in row])
        im.save(os.path.join(OUT, name + '.png'))
        return im


# ---------- 石材 ----------

STONE = [(62, 64, 70), (70, 72, 78), (78, 80, 86), (56, 58, 63)]   # 煤烟熏黑的灰石，略偏冷
MORTAR = (40, 41, 46)


def block(c, x0, y0, w, h, tone, rng, bevel=1, chips=2):
    """一块石头：底色 + 上左亮边 + 下右暗边 + 几处碎点，(x0, y0) 为左上角，坐标环绕。"""
    c.rect(x0, y0, x0 + w, y0 + h, tone)
    hi, lo = shade(tone, 1.14), shade(tone, .82)
    for b in range(bevel):
        for x in range(x0 + b, x0 + w - b):
            if rng.random() < .85: c.set(x, y0 + b, hi)
        for y in range(y0 + b, y0 + h - b):
            if rng.random() < .6: c.set(x0 + b, y, hi)
        for x in range(x0 + b, x0 + w - b): c.set(x, y0 + h - 1 - b, lo)
        for y in range(y0 + b, y0 + h - b): c.set(x0 + w - 1 - b, y, lo)
    for _ in range(chips):
        if w < 5 or h < 4: break
        cx, cy = rng.randrange(x0 + 1, x0 + w - 2), rng.randrange(y0 + 1, y0 + h - 2)
        col = shade(tone, rng.choice((.86, .9, 1.1)))
        c.set(cx, cy, col); c.set(cx + 1, cy, col)
        if rng.random() < .5: c.set(cx, cy + 1, col)
    if rng.random() < .18 and w > 8 and h > 6:   # 细裂缝
        x, y = rng.randrange(x0 + 2, x0 + w - 3), y0 + 1
        for _ in range(rng.randrange(3, h - 1)):
            c.set(x, y, shade(tone, .74)); y += 1; x += rng.choice((-1, 0, 0, 1))


def coursed(name, w, courses, lengths, palette, seed, mortar=MORTAR, joint=1, bevel=1, soot=.0, chips=2):
    """成层砌筑：每层高度取自 courses，块长在 lengths 内随机，横向环绕、错缝。"""
    rng = random.Random(seed)
    c = Canvas(w, sum(courses), mortar)
    y = 0
    for ch in courses:
        x = rng.randrange(w)
        end = x + w
        while x < end:
            L = rng.randint(*lengths)
            if end - (x + L) < lengths[0]: L = end - x
            tone = rng.choice(palette)
            block(c, x + joint, y + joint, L - joint, ch - joint, tone, rng, bevel, chips)
            x += L
        y += ch
    # 煤烟：自顶向下的几道竖向暗带
    for _ in range(int(soot * w / 8)):
        sx, sw = rng.randrange(w), rng.randint(2, 5)
        for yy in range(rng.randrange(c.h // 3, c.h)):   # 平涂压暗，不做逐像素噪点
            for xx in range(sx, sx + sw):
                c.set(xx, yy, shade(c.get(xx, yy), .92))
    return c.save(name)


def trim(name):
    rng = random.Random(7)
    base = (96, 98, 103)
    c = Canvas(32, 32, base)
    for y in (0, 16):
        for x in range(32): c.set(x, y, shade(base, 1.1))
        for x in range(32): c.set(x, y + 15, shade(base, .86))
    for x0 in (0,):
        for y in range(32): c.set(x0, y, shade(base, .78))
    for y in range(32):
        for x in range(1, 32):
            if rng.random() < .05: c.set(x, y, shade(base, rng.choice((.92, 1.06))))
    for y in (5, 9, 21, 26):
        for x in range(rng.randrange(2, 8), rng.randrange(20, 31)):
            if rng.random() < .7: c.set(x, y, shade(base, .95))
    return c.save(name)


# ---------- 木作 ----------

def planks(name, w, h, heights, palette, gap, seed, vertical=False, nails=False):
    rng = random.Random(seed)
    c = Canvas(w, h, gap)
    pos = 0
    for i, ph in enumerate(heights):
        tone = palette[i % len(palette)] if rng.random() < .7 else rng.choice(palette)
        for a in range(pos + 1, pos + ph):
            for b in range(w if not vertical else h):
                x, y = (b, a) if not vertical else (a, b)
                c.set(x, y, tone)
        hi, lo = shade(tone, 1.12), shade(tone, .84)
        for b in range(w if not vertical else h):
            x, y = (b, pos + 1) if not vertical else (pos + 1, b)
            c.set(x, y, hi)
            x, y = (b, pos + ph - 1) if not vertical else (pos + ph - 1, b)
            c.set(x, y, lo)
        for _ in range(3):   # 木纹
            g = rng.randrange(pos + 2, max(pos + 3, pos + ph - 1))
            s, L = rng.randrange(w if not vertical else h), rng.randint(5, 14)
            for b in range(s, s + L):
                x, y = (b, g) if not vertical else (g, b)
                c.set(x, y, shade(tone, .9))
        if nails:
            for b in (2, (w if not vertical else h) - 4):
                x, y = (b, pos + ph // 2) if not vertical else (pos + ph // 2, b)
                c.set(x, y, (30, 30, 32))
        pos += ph
    return c


# ---------- 整件 ----------

def close_dark(name):
    w, h = 42, 86
    c = Canvas(w, h, (20, 20, 24))
    fx0, fx1, fy0, fy1 = 15, 27, 30, 72          # 远处院子的光
    for y in range(h):
        t = max(0., min(1., (y - fy0) / (fy1 - fy0)))
        for x in range(w):
            if x < fx0:   # 左墙：越近越暗
                k = x / fx0
                c.set(x, y, shade((54, 55, 60), .55 + .45 * k))
            elif x >= fx1:
                k = (w - 1 - x) / (w - fx1)
                c.set(x, y, shade((54, 55, 60), .45 + .45 * k))
    for y in range(fy1, h):   # 地面石板
        k = (y - fy1) / (h - fy1)
        for x in range(w):
            c.set(x, y, shade((48, 46, 46), .9 - .4 * k))
        if (y - fy1) % 4 == 0:
            for x in range(w): c.set(x, y, (30, 29, 30))
    for y in range(0, fy0):
        for x in range(w): c.set(x, y, shade(c.get(x, y), .7))
    for x in range(fx0, fx1):   # 院子：亮灰，下方一截晾衣与墙影
        for y in range(fy0, fy1):
            c.set(x, y, (104, 106, 110) if y < fy1 - 10 else (78, 80, 84))
    for x in range(fx0 + 2, fx1 - 2): c.set(x, fy0 + 12, (66, 66, 70))
    c.rect(fx0 + 3, fy0 + 13, fx0 + 6, fy0 + 18, (150, 146, 136), wrap=False)
    for y in range(4, fy1, 6):   # 侧墙石缝
        for x in range(0, fx0):
            c.set(x, y + x * 0 // 1, shade(c.get(x, y), .75))
        for x in range(fx1, w):
            c.set(x, y, shade(c.get(x, y), .75))
    for y in range(h):
        c.set(fx0, y, shade(c.get(fx0, y), .8)); c.set(fx1 - 1, y, shade(c.get(fx1 - 1, y), .85))
    return c.save(name)


GLYPH_RNG = random.Random(11)


def glyph(c, x, y, col, tall=5):
    wd = GLYPH_RNG.choice((3, 3, 4))
    pat = GLYPH_RNG.choice(('stem', 'box', 'arch', 'cross', 'step'))
    for yy in range(tall):
        for xx in range(wd):
            on = {
                'stem': xx == 0 or (yy in (0, tall // 2) and xx < wd - 1),
                'box': xx in (0, wd - 1) or yy in (0, tall - 1),
                'arch': (yy == 0 and 0 < xx < wd - 1) or (yy > 0 and xx in (0, wd - 1)) or yy == tall // 2,
                'cross': xx == wd // 2 or yy == 0,
                'step': xx == 0 or yy == tall - 1 or (xx == wd - 1 and yy < 2),
            }[pat]
            if on: c.set(x + xx, y + yy, col, wrap=False)
    return wd


def text_line(c, x0, x1, y, col, tall=5):
    x = x0
    while x < x1 - 4:
        word = GLYPH_RNG.randint(2, 6)
        for _ in range(word):
            if x > x1 - 4: break
            x += glyph(c, x, y, col, tall) + 1
        x += 3


def sign(name):
    w, h = 128, 15
    board, gold = (40, 36, 34), (156, 128, 74)
    c = Canvas(w, h, board)
    for x in range(w):
        c.set(x, 0, shade(board, 1.3)); c.set(x, h - 1, shade(board, .7))
        c.set(x, 2, shade(gold, .7)); c.set(x, h - 3, shade(gold, .7))
    for y in range(h):
        c.set(0, y, shade(board, 1.2)); c.set(w - 1, y, shade(board, .7))
        if 2 <= y <= h - 3: c.set(2, y, shade(gold, .7)); c.set(w - 3, y, shade(gold, .7))
    # 居中的一行假字
    tmp = Canvas(w, h, board)
    text_line(tmp, 0, 96, 0, gold)
    used = max((x for x in range(w) for y in range(5) if tmp.get(x, y) == gold), default=0) + 1
    off = (w - used) // 2
    for y in range(5):   # 字右下角一像素阴影，再描字
        for x in range(used):
            if tmp.get(x, y) == gold: c.set(x + off + 1, y + 6, shade(board, .6), wrap=False)
    for y in range(5):
        for x in range(used):
            if tmp.get(x, y) == gold: c.set(x + off, y + 5, gold, wrap=False)
    return c.save(name)


def sign_hanging(name):
    w, h = 29, 22
    board, gold, frame = (44, 38, 36), (156, 128, 74), (30, 30, 32)
    c = Canvas(w, h, board)
    for x in range(w): c.set(x, 0, frame); c.set(x, h - 1, frame); c.set(x, 1, shade(board, 1.25))
    for y in range(h): c.set(0, y, frame); c.set(w - 1, y, frame)
    # 酒杯
    for y in range(4, 13):
        for x in range(10, 17): c.set(x, y, (120, 96, 60) if x > 10 else (96, 76, 48))
    for x in range(10, 17): c.set(x, 4, (186, 180, 164)); c.set(x, 5, (170, 164, 150))
    for y in range(6, 11): c.set(17, y, gold); c.set(19, y, gold)
    c.set(18, 6, gold); c.set(18, 10, gold)
    text_line(c, 4, 26, 15, gold, tall=4)
    return c.save(name)


def lamp(name):
    w, h = 10, 15
    iron, glass, flame = (30, 30, 33), (150, 138, 104), (214, 184, 120)
    c = Canvas(w, h, iron)
    for y in range(4, 13):
        for x in range(1, w - 1):
            c.set(x, y, glass)
    for y in range(4, 13): c.set(w // 2 - 1, y, iron)   # 中间窗棂
    for y in range(7, 11):
        for x in range(2, 4): c.set(x, y, flame)
        for x in range(5, 7): c.set(x, y, flame)
    for x in range(1, w - 1): c.set(x, 4, shade(glass, 1.15))
    for x in range(3, 7): c.set(x, 1, (46, 46, 50))
    return c.save(name)


def laundry(name):
    w, h = 13, 18
    sheet = (168, 164, 152)
    c = Canvas(w, h, sheet)
    for x in range(w): c.set(x, 0, (120, 116, 108)); c.set(x, h - 1, shade(sheet, .8))
    for x in (3, 9): c.set(x, 0, (86, 72, 58)); c.set(x, 1, (86, 72, 58))
    for x in (2, 6, 10):
        for y in range(2, h - 1): c.set(x, y, shade(sheet, .86))
    for y in range(5, 10):
        for x in range(7, 10): c.set(x, y, (132, 120, 98))   # 补丁
    for y in range(2, h - 1): c.set(w - 1, y, shade(sheet, .78))
    return c.save(name)


def chimney_pot(name):
    w, h = 8, 16
    clay = (112, 80, 62)
    c = Canvas(w, h, clay)
    for y in range(h):
        k = .55 + .45 * (y / (h - 1))     # 顶部熏黑
        for x in range(w): c.set(x, y, shade(clay, k))
        c.set(0, y, shade(clay, k * 1.1)); c.set(w - 1, y, shade(clay, k * .78))
    for x in range(w):
        c.set(x, 0, (36, 34, 34)); c.set(x, 1, shade(clay, .6)); c.set(x, 2, shade(clay, .5))
        c.set(x, h - 3, shade(clay, .82)); c.set(x, h - 2, shade(clay, 1.05)); c.set(x, h - 1, shade(clay, .75))
    return c.save(name)


def downpipe(name):
    w, h = 4, 32
    c = Canvas(w, h, (50, 53, 58))
    for y in range(h):
        c.set(0, y, (32, 34, 38)); c.set(1, y, (72, 76, 82)); c.set(3, y, (36, 38, 42))
    for y in (0, 1):
        for x in range(w): c.set(x, y, (64, 67, 72))
    for x in range(w): c.set(x, 2, (30, 32, 36))
    return c.save(name)


def shop_window(name):
    w, h = 32, 32
    glass, bar = (40, 47, 55), (52, 40, 34)
    c = Canvas(w, h, glass)
    for y in range(h):   # 室内隐约的货架
        for x in range(w):
            if y % 8 == 5: c.set(x, y, (46, 52, 58))
    for i in range(-h, w):   # 斜向反光
        for d in range(3):
            x, y = i + d, h - 1 - (i + h) % h
            if 0 <= x < w: c.set(x, (y + 0) % h, (60, 70, 78))
    for y in range(h):
        for x in (0, 1, 16): c.set(x, y, bar)
        c.set(2, y, shade(bar, .7)); c.set(17, y, shade(bar, .7))
    for x in range(w):
        c.set(x, 0, bar); c.set(x, 1, shade(bar, 1.2)); c.set(x, 2, shade(glass, .8))
    return c.save(name)


def poster(name):
    w, h = 96, 64
    rng = random.Random(5)
    wall = (60, 61, 66)
    c = Canvas(w, h, wall)
    papers = [(150, 142, 122), (170, 162, 142), (124, 66, 56), (134, 120, 84), (96, 108, 112), (158, 150, 130)]
    # 整面贴满：按 4 × 3 的格子各贴一张，再随机叠几张，留少量撕开处露墙
    spots = [(gx * 24 + rng.randrange(-4, 3), gy * 22 + rng.randrange(-4, 3)) for gy in range(3) for gx in range(4)]
    spots += [(rng.randrange(-6, w - 8), rng.randrange(-6, h - 8)) for _ in range(8)]
    for x0, y0 in spots:
        pw, ph = rng.randint(22, 32), rng.randint(20, 28)
        col = rng.choice(papers)
        ink = (44, 40, 38) if sum(col) > 330 else (186, 178, 158)
        c.rect(x0, y0, x0 + pw, y0 + ph, col, wrap=False)
        for x in range(x0, x0 + pw): c.set(x, y0 + ph - 1, shade(col, .75), wrap=False)
        for y in range(y0, y0 + ph): c.set(x0 + pw - 1, y, shade(col, .8), wrap=False)
        for yy in range(y0 + 3, y0 + ph - 3, 4):   # 字行：首行粗大
            big = yy == y0 + 3
            x = x0 + 2
            while x < x0 + pw - 4:
                L = rng.randint(2, 6) * (2 if big else 1)
                for xx in range(x, min(x + L, x0 + pw - 3)):
                    c.set(xx, yy, ink, wrap=False)
                    if big: c.set(xx, yy + 1, ink, wrap=False)
                x += L + 2
        for _ in range(rng.randint(2, 6)):   # 撕掉的角
            tx, ty = rng.randrange(x0, x0 + pw), rng.randrange(y0, y0 + ph)
            for yy in range(ty, ty + rng.randint(2, 5)):
                for xx in range(tx, tx + rng.randint(2, 6)):
                    c.set(xx, yy, wall, wrap=False)
    for y in range(h):   # 雨渍：整体压暗、下部更暗
        for x in range(w):
            k = .82 - .12 * (y / h) + (.05 if rng.random() < .1 else 0)
            c.set(x, y, shade(c.get(x, y), k))
    return c.save(name)


def awning(name):
    w, h = 16, 16
    a, b = (58, 74, 60), (128, 120, 100)
    c = Canvas(w, h, a)
    for y in range(h):
        col = a if y < 8 else b
        for x in range(w): c.set(x, y, col)
        if y in (0, 8):
            for x in range(w): c.set(x, y, shade(col, .8))
    for x in range(0, w, 4):
        for y in range(h): c.set(x, y, shade(c.get(x, y), .93))
    return c.save(name)


def boarded(name):
    c = planks(name, 32, 32, [7, 6, 7, 6, 6], [(88, 76, 62), (78, 67, 55), (98, 86, 70)], (36, 32, 30), 3, nails=True)
    for i in range(32):   # 一道斜撑
        y = 31 - i
        for d in range(3):
            c.set(i, y - d, (70, 60, 50) if d else (54, 46, 40))
    return c.save(name)


def wood_dark(name):
    c = planks(name, 32, 32, [8, 8, 8, 8], [(58, 44, 36), (52, 40, 33), (62, 48, 38)], (32, 25, 22), 4, vertical=True)
    return c.save(name)


def timber(name):
    c = planks(name, 64, 32, [6, 5, 7, 5, 6, 3], [(74, 68, 62), (64, 58, 53), (84, 77, 69)], (34, 31, 30), 9, nails=True)
    return c.save(name)


# ---------- 室内 ----------

def stain(c, rng, count, k=.88):
    """几块平涂的水渍：自下而上的不规则暗斑。"""
    for _ in range(count):
        x0, w = rng.randrange(c.w), rng.randint(4, 10)
        top = rng.randrange(c.h // 2, c.h)
        for y in range(top, c.h + top // 3):
            for x in range(x0, x0 + w):
                c.set(x, y, shade(c.get(x, y), k))
            x0 += rng.choice((-1, 0, 0, 1)); w = max(2, w + rng.choice((-1, 0, 1)))


def wallpaper_stripes(name):
    rng = random.Random(21)
    base, stripe, dot = (86, 96, 84), (74, 84, 74), (100, 108, 94)
    c = Canvas(32, 32, base)
    for x in range(32):
        if x % 8 in (0, 1): c.rect(x, 0, x + 1, 32, stripe)
    for y in range(2, 32, 6):
        for x in range(4, 32, 8): c.set(x, y, dot); c.set(x + 1, y + 1, dot)
    stain(c, rng, 2)
    return c.save(name)


def wallpaper_damask(name):
    rng = random.Random(22)
    base, motif = (106, 82, 78), (92, 70, 68)
    c = Canvas(32, 32, base)
    for oy, ox in ((0, 0), (16, 16)):
        for d in range(5):   # 菱形花
            for x, y in ((8 - d, 6 + d), (8 + d, 6 + d), (8 - d, 16 - d), (8 + d, 16 - d)):
                c.set(x + ox, y + oy, motif)
        c.set(8 + ox, 11 + oy, shade(base, 1.12))
    stain(c, rng, 2)
    return c.save(name)


def wallpaper_sprig(name):
    rng = random.Random(23)
    base, leaf, stem = (118, 106, 82), (98, 98, 70), (104, 90, 66)
    c = Canvas(32, 32, base)
    for gy in range(0, 32, 10):
        for gx in range(0, 32, 10):
            x, y = gx + (gy // 10 % 2) * 5 + 2, gy + 2
            c.set(x, y + 3, stem); c.set(x, y + 2, stem); c.set(x - 1, y + 1, leaf); c.set(x + 1, y + 1, leaf); c.set(x, y, leaf)
    stain(c, rng, 3)
    return c.save(name)


def plaster(name):
    rng = random.Random(24)
    base = (128, 124, 114)
    c = Canvas(64, 64, base)
    for _ in range(30):   # 抹灰的深浅块
        x, y, w, h = rng.randrange(64), rng.randrange(64), rng.randint(3, 10), rng.randint(2, 6)
        c.rect(x, y, x + w, y + h, shade(base, rng.choice((.95, 1.04))))
    for _ in range(3):   # 裂缝
        x, y = rng.randrange(64), rng.randrange(64)
        for _ in range(rng.randint(6, 14)):
            c.set(x, y, shade(base, .7)); x += rng.choice((-1, 0, 1)); y += 1
    x0, y0 = rng.randrange(64), rng.randrange(64)   # 一块剥落、露出石头
    for yy in range(7):
        for xx in range(10):
            c.set(x0 + xx, y0 + yy, (70, 70, 74) if (xx + (yy // 3) * 3) % 6 else (52, 52, 56))
    stain(c, rng, 3, .9)
    return c.save(name)


def floorboards(name):
    c = planks(name, 64, 30, [6, 6, 6, 6, 6], [(92, 70, 52), (84, 64, 48), (100, 77, 56)], (40, 30, 24), 25, nails=True)
    return c.save(name)


def blanket(name):
    rng = random.Random(26)
    cols = [(96, 70, 62), (78, 84, 92), (108, 98, 78), (70, 78, 64), (88, 60, 56)]
    c = Canvas(32, 32, cols[0])
    for gy in range(0, 32, 8):
        for gx in range(0, 32, 8):
            col = rng.choice(cols)
            c.rect(gx, gy, gx + 8, gy + 8, col)
            for i in range(8):
                c.set(gx + i, gy, shade(col, .82)); c.set(gx, gy + i, shade(col, .82))
            if rng.random() < .4:
                for i in range(1, 7, 2): c.set(gx + i, gy + 4, shade(col, 1.15))
    return c.save(name)


def fireplace(name):
    stone, iron, ember = (118, 116, 110), (30, 30, 33), (176, 92, 46)
    c = Canvas(32, 32, stone)
    for x in range(32): c.set(x, 0, shade(stone, 1.12)); c.set(x, 31, shade(stone, .75))
    for y in range(32): c.set(0, y, shade(stone, 1.1)); c.set(31, y, shade(stone, .78))
    for y in range(10, 31):   # 炉口
        for x in range(8, 24): c.set(x, y, (24, 22, 24))
    for x in range(9, 23): c.set(x, 10, shade(stone, .7))
    for y in range(22, 30):   # 铁炉栅与余火
        for x in range(10, 22):
            c.set(x, y, iron if (x % 3 == 0 or y in (22, 29)) else (ember if y > 25 and (x + y) % 4 else (60, 40, 34)))
    for y in (5, 6):
        for x in range(4, 28, 6): c.set(x, y, shade(stone, .85))
    return c.save(name)


def shelf(name):
    rng = random.Random(28)
    wood, back = (74, 56, 42), (46, 40, 38)
    c = Canvas(38, 32, back)
    for row in range(3):
        y = 10 * row + 9
        c.rect(0, y, 38, y + 2, wood); c.rect(0, y + 2, 38, y + 3, shade(wood, .7))
        x = 2
        while x < 34:
            kind = rng.choice(('jar', 'book', 'bottle', 'gap'))
            if kind == 'jar':
                col = rng.choice([(120, 112, 96), (96, 104, 100), (130, 90, 70)])
                c.rect(x, y - 5, x + 4, y, col); c.rect(x, y - 6, x + 4, y - 5, shade(col, .7)); x += 6
            elif kind == 'book':
                for _ in range(rng.randint(2, 5)):
                    col = rng.choice([(110, 50, 44), (60, 70, 90), (90, 84, 60), (70, 50, 40)])
                    h = rng.randint(5, 8); c.rect(x, y - h, x + 2, y, col); c.set(x, y - h + 1, shade(col, 1.3)); x += 2
                x += 1
            elif kind == 'bottle':
                col = rng.choice([(60, 84, 64), (90, 74, 50)])
                c.rect(x, y - 6, x + 2, y, col); c.set(x, y - 8, col); c.set(x, y - 7, col); x += 4
            else:
                x += 3
    for y in range(32): c.set(0, y, shade(wood, .8)); c.set(37, y, shade(wood, .8))
    return c.save(name)


def wardrobe(name):
    wood = (72, 54, 42)
    c = Canvas(32, 62, wood)
    for x in range(32):
        c.set(x, 0, shade(wood, .7)); c.set(x, 1, shade(wood, 1.2)); c.set(x, 2, shade(wood, 1.2))
        for y in (58, 59, 60, 61): c.set(x, y, shade(wood, .75))
    for y in range(3, 58): c.set(15, y, shade(wood, .6)); c.set(16, y, shade(wood, .6))
    for x0 in (2, 18):   # 门上的凸板
        for (y0, y1) in ((6, 28), (32, 55)):
            for x in range(x0, x0 + 12):
                c.set(x, y0, shade(wood, 1.15)); c.set(x, y1, shade(wood, .8))
            for y in range(y0, y1 + 1):
                c.set(x0, y, shade(wood, 1.15)); c.set(x0 + 11, y, shade(wood, .8))
    for y in (29, 30): c.set(13, y, (150, 128, 80)); c.set(18, y, (150, 128, 80))
    return c.save(name)


def picture(name):
    frame, canvas = (120, 98, 58), (64, 70, 66)
    c = Canvas(13, 16, frame)
    for y in range(2, 14):
        for x in range(2, 11): c.set(x, y, canvas)
    for y in range(4, 10):   # 椭圆的肖像
        for x in range(4, 9):
            if (x - 6) ** 2 / 4 + (y - 7) ** 2 / 9 <= 1: c.set(x, y, (140, 118, 98))
    for x in range(3, 10): c.set(x, 12, (40, 44, 46)); c.set(x, 13, (40, 44, 46))
    for x in range(13): c.set(x, 0, shade(frame, 1.2)); c.set(x, 15, shade(frame, .7))
    return c.save(name)


# ---------- 晾晒衣物（带透明，裁切材质用） ----------

PEG = (86, 72, 58)


class Sprite(Canvas):
    """透明底的整件贴图：只画 mask 里的像素；透明像素的颜色取最近的不透明像素，避免平滑采样时边缘发黑。"""

    def __init__(self, w, h):
        super().__init__(w, h)
        self.mask = [[False] * w for _ in range(h)]

    def set(self, x, y, c, wrap=False):
        if 0 <= x < self.w and 0 <= y < self.h:
            self.px[y][x] = tuple(c[:3])
            self.mask[y][x] = True

    def save(self, name):
        px = [row[:] for row in self.px]
        known = [row[:] for row in self.mask]
        for _ in range(4):
            grown = [row[:] for row in known]
            for y in range(self.h):
                for x in range(self.w):
                    if known[y][x]: continue
                    for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                        u, v = x + dx, y + dy
                        if 0 <= u < self.w and 0 <= v < self.h and known[v][u]:
                            px[y][x] = px[v][u]; grown[y][x] = True; break
            known = grown
        im = Image.new('RGBA', (self.w, self.h))
        im.putdata([px[y][x] + ((255,) if self.mask[y][x] else (0,)) for y in range(self.h) for x in range(self.w)])
        im.save(os.path.join(OUT, name + '.png'))
        return im


def cloth(name, w, h, base, inside, seed, pegs, folds=(), patch=None):
    """inside(x, y) 决定形状；左缘亮、右缘与下缘暗，竖向褶皱，顶边夹两只木夹。"""
    rng = random.Random(seed)
    c = Sprite(w, h)
    for y in range(h):
        for x in range(w):
            if inside(x, y): c.set(x, y, base)
    for y in range(h):
        for x in range(w):
            if not c.mask[y][x]: continue
            left = x == 0 or not c.mask[y][x - 1]
            right = x == w - 1 or not c.mask[y][x + 1]
            bottom = y == h - 1 or not c.mask[y + 1][x]
            if right or bottom: c.px[y][x] = shade(base, .74)
            elif left: c.px[y][x] = shade(base, 1.1)
            elif x in folds and y > 1: c.px[y][x] = shade(base, .86 if rng.random() < .85 else .8)
    if patch:
        x0, y0, x1, y1, col = patch
        for y in range(y0, y1):
            for x in range(x0, x1):
                if c.mask[y][x]: c.px[y][x] = col
    for x in range(w):
        if c.mask[0][x]: c.px[0][x] = shade(base, .82)
    for x in pegs:
        c.set(x, 0, PEG); c.set(x, 1, PEG)
    return c.save(name)


def cloth_set():
    out = {}
    out['T_Ch01_Cloth_Shirt'] = cloth('T_Ch01_Cloth_Shirt', 18, 19, (150, 150, 146),
                                      lambda x, y: (y < 7) or (3 <= x <= 14), 11, (1, 16), folds=(6, 11),
                                      patch=(8, 1, 10, 4, (118, 118, 114)))
    out['T_Ch01_Cloth_Trousers'] = cloth('T_Ch01_Cloth_Trousers', 13, 27, (92, 80, 66),
                                         lambda x, y: y < 4 or x <= 5 or x >= 7, 12, (1, 11), folds=(3, 9),
                                         patch=(1, 18, 4, 21, (110, 98, 80)))
    out['T_Ch01_Cloth_Sheet'] = cloth('T_Ch01_Cloth_Sheet', 28, 32, (168, 164, 152),
                                      lambda x, y: y < 30 or (x * 7 + 3) % 5 != 0, 13, (3, 14, 24), folds=(7, 13, 20),
                                      patch=(17, 9, 21, 14, (132, 120, 98)))
    out['T_Ch01_Cloth_Apron'] = cloth('T_Ch01_Cloth_Apron', 14, 18, (124, 92, 84),
                                      lambda x, y: (4 <= x <= 9) if y < 6 else True, 14, (4, 9), folds=(5, 9))
    out['T_Ch01_Cloth_Socks'] = cloth('T_Ch01_Cloth_Socks', 7, 10, (110, 110, 112),
                                      lambda x, y: (1 <= x <= 4 and y < 7) or (1 <= x <= 6 and 6 <= y <= 9), 15, (2,))
    out['T_Ch01_Cloth_Dress'] = cloth('T_Ch01_Cloth_Dress', 16, 30, (70, 76, 96),
                                      lambda x, y: (4 <= x <= 11) if y < 10 else (abs(x - 7.5) <= 3.5 + (y - 10) * .22), 16, (5, 10),
                                      folds=(6, 9, 12))
    return out


# ---------- 楼间的树（配色取自 Tree/T_Ch01_Tree_Dark_*：灰紫描边、灰褐树干、赭黄与橄榄绿的秋叶） ----------

TREE_LINE = (51, 50, 72)
TREE_BARK = [(79, 80, 73), (98, 82, 61), (72, 72, 68)]
TREE_LEAF = {'shade': [(44, 73, 55), (54, 90, 55)], 'mid': [(128, 100, 24), (97, 101, 40)], 'light': [(147, 116, 28)]}


def bark(name):
    """可平铺的树皮：竖向的灰褐条纹，深色裂纹左右摆动。"""
    w, h = 32, 32
    rng = random.Random(21)
    c = Canvas(w, h, TREE_BARK[0])
    for x in range(w):
        tone = TREE_BARK[(x // 3 + (x * 7) % 5) % 3]
        for y in range(h): c.set(x, y, tone)
    for k in range(6):
        x = k * 5 + rng.randrange(3)
        for y in range(h):
            if rng.random() < .3: x += rng.choice((-1, 1))
            c.set(x, y, TREE_LINE)
            if rng.random() < .5: c.set(x + 1, y, shade(TREE_BARK[1], .8))
    for _ in range(3):   # 树疤
        x, y = rng.randrange(w), rng.randrange(h)
        for dx, dy in ((0, 0), (1, 0), (0, 1), (1, 1), (-1, 0)): c.set(x + dx, y + dy, shade(TREE_BARK[1], .7))
        c.set(x, y, TREE_LINE)
    return c.save(name)


def leaves(name, w, h, seed, blobs):
    """透明底的一团秋叶：几个椭圆叠成团，右下暗、左上亮，1 像素灰紫描边，边缘带碎叶。"""
    rng = random.Random(seed)
    c = Sprite(w, h)
    shapes = [(rng.uniform(.25, .75) * w, rng.uniform(.35, .7) * h, rng.uniform(.22, .38) * w, rng.uniform(.25, .4) * h) for _ in range(blobs)]
    inside = [[any(((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2 < 1 for cx, cy, rx, ry in shapes) for x in range(w)] for y in range(h)]
    for y in range(h):
        for x in range(w):
            if not inside[y][x]:
                continue
            # 离团心越偏右下越暗
            light = sum(((x - cx) / rx) * -.6 + ((y - cy) / ry) * -.8 for cx, cy, rx, ry in shapes) / len(shapes) + rng.uniform(-.12, .12)
            group = 'light' if light > .35 else 'mid' if light > -.4 else 'shade'
            tones = TREE_LEAF[group]
            c.set(x, y, tones[-1] if len(tones) > 1 and (x * 7 + y * 13) % 9 < 2 else tones[0])
    # 每一小团的下沿一道暗弧，叶团一层压一层
    for cx, cy, rx, ry in shapes:
        for x in range(w):
            dx = (x - cx) / rx
            if abs(dx) >= .95: continue
            y = int(cy + ry * (1 - dx * dx) ** .5)
            for yy in (y, y - 1):
                if 0 <= yy < h and inside[yy][x] and yy + 2 < h and inside[yy + 2][x]:
                    c.set(x, yy, TREE_LEAF['shade'][0] if yy == y else TREE_LEAF['shade'][1])
    for y in range(h):
        for x in range(w):
            if not inside[y][x]:
                continue
            edge = any(not (0 <= x + dx < w and 0 <= y + dy < h and inside[y + dy][x + dx]) for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)))
            if edge: c.set(x, y, TREE_LINE)
    for _ in range(w * h // 60):   # 外沿的碎叶
        x, y = rng.randrange(w), rng.randrange(h)
        if not inside[y][x] and any(0 <= x + dx < w and 0 <= y + dy < h and inside[y + dy][x + dx] for dx, dy in ((2, 0), (-2, 0), (0, 2), (0, -2))):
            c.set(x, y, rng.choice(TREE_LEAF['mid']))
    return c.save(name)


def foliage_set():
    return {
        'T_Ch01_Bark': bark('T_Ch01_Bark'),
        'T_Ch01_Leaves_A': leaves('T_Ch01_Leaves_A', 96, 64, 31, 7),
        'T_Ch01_Leaves_B': leaves('T_Ch01_Leaves_B', 56, 38, 32, 5),
        'T_Ch01_Leaves_C': leaves('T_Ch01_Leaves_C', 32, 22, 33, 3),
    }


made = {}
if 'foliage' in sys.argv:
    made = foliage_set()
    for n, im in made.items(): print(n, im.size)
    if PREVIEW:
        k = 6
        tiles = [im.resize((im.width * k, im.height * k), Image.NEAREST) for im in made.values()]
        W = sum(t.width + 12 for t in tiles); H = max(t.height for t in tiles)
        sheet = Image.new('RGBA', (W, H), (110, 120, 130, 255)); x = 0
        for t in tiles: sheet.alpha_composite(t, (x, 0)); x += t.width + 12
        sheet.save(os.path.join(PREVIEW, 'gen_foliage_preview.png'))
    sys.exit(0)
if 'cloth' in sys.argv:
    made = cloth_set()
    for n, im in made.items(): print(n, im.size)
    if PREVIEW:
        k = 8
        tiles = [im.resize((im.width * k, im.height * k), Image.NEAREST) for im in made.values()]
        W = sum(t.width + 12 for t in tiles); H = max(t.height for t in tiles)
        sheet = Image.new('RGBA', (W, H), (110, 120, 130, 255)); x = 0
        for t in tiles: sheet.alpha_composite(t, (x, 0)); x += t.width + 12
        sheet.save(os.path.join(PREVIEW, 'gen_cloth_preview.png'))
    sys.exit(0)
if 'interior' in sys.argv:
    made['T_Ch01_Int_Wallpaper_A'] = wallpaper_stripes('T_Ch01_Int_Wallpaper_A')
    made['T_Ch01_Int_Wallpaper_B'] = wallpaper_damask('T_Ch01_Int_Wallpaper_B')
    made['T_Ch01_Int_Wallpaper_C'] = wallpaper_sprig('T_Ch01_Int_Wallpaper_C')
    made['T_Ch01_Int_Plaster'] = plaster('T_Ch01_Int_Plaster')
    made['T_Ch01_Int_Floor'] = floorboards('T_Ch01_Int_Floor')
    made['T_Ch01_Int_Blanket'] = blanket('T_Ch01_Int_Blanket')
    made['T_Ch01_Int_Fireplace'] = fireplace('T_Ch01_Int_Fireplace')
    made['T_Ch01_Int_Shelf'] = shelf('T_Ch01_Int_Shelf')
    made['T_Ch01_Int_Wardrobe'] = wardrobe('T_Ch01_Int_Wardrobe')
    made['T_Ch01_Int_Picture'] = picture('T_Ch01_Int_Picture')
    for n, im in made.items(): print(n, im.size)
    if PREVIEW:
        k = 6
        tiles = [im.resize((im.width * k, im.height * k), Image.NEAREST) for im in made.values()]
        W = sum(t.width + 12 for t in tiles); H = max(t.height for t in tiles)
        sheet = Image.new('RGBA', (W, H), (128, 128, 128, 255)); x = 0
        for t in tiles: sheet.alpha_composite(t, (x, 0)); x += t.width + 12
        sheet.save(os.path.join(PREVIEW, 'gen_interior_preview.png'))
    sys.exit(0)
made['T_Ch01_Ashlar_A'] = coursed('T_Ch01_Ashlar_A', 64, [12, 12, 12, 12, 12], (18, 34), STONE, 1, soot=.6)
made['T_Ch01_Ashlar_B'] = coursed('T_Ch01_Ashlar_B', 64, [10, 10, 10, 10, 10, 10], (12, 22),
                                  [(70, 70, 74), (78, 77, 80), (64, 64, 68), (84, 83, 86)], 2, soot=.4)
made['T_Ch01_Stone_Side'] = coursed('T_Ch01_Stone_Side', 64, [10, 8, 12, 9, 11, 10], (8, 18),
                                    [(60, 62, 67), (68, 70, 74), (54, 56, 60), (74, 75, 78)], 3, mortar=(44, 45, 49), chips=1, soot=.3)
made['T_Ch01_Stone_Rubble'] = coursed('T_Ch01_Stone_Rubble', 64, [14, 14], (18, 28),
                                      [(56, 57, 62), (62, 63, 68), (50, 51, 56)], 4, mortar=(30, 31, 35), joint=2, bevel=2, chips=3)
made['T_Ch01_Stone_Patch'] = coursed('T_Ch01_Stone_Patch', 32, [7, 9, 8, 8], (5, 11),
                                     [(74, 70, 66), (66, 63, 60), (82, 78, 72), (58, 56, 54)], 5, mortar=(42, 40, 40), chips=1)
made['T_Ch01_Stone_Trim'] = trim('T_Ch01_Stone_Trim')
made['T_Ch01_Timber'] = timber('T_Ch01_Timber')
made['T_Ch01_Wood_Dark'] = wood_dark('T_Ch01_Wood_Dark')
made['T_Ch01_Window_Boarded'] = boarded('T_Ch01_Window_Boarded')
made['T_Ch01_ShopWindow'] = shop_window('T_Ch01_ShopWindow')
made['T_Ch01_Downpipe'] = downpipe('T_Ch01_Downpipe')
made['T_Ch01_Awning'] = awning('T_Ch01_Awning')
made['T_Ch01_ChimneyPot'] = chimney_pot('T_Ch01_ChimneyPot')
made['T_Ch01_Lamp'] = lamp('T_Ch01_Lamp')
made['T_Ch01_Laundry'] = laundry('T_Ch01_Laundry')
made['T_Ch01_Close_Dark'] = close_dark('T_Ch01_Close_Dark')
made['T_Ch01_Sign'] = sign('T_Ch01_Sign')
made['T_Ch01_Sign_Hanging'] = sign_hanging('T_Ch01_Sign_Hanging')
made['T_Ch01_Poster'] = poster('T_Ch01_Poster')

for n, im in made.items():
    print(n, im.size)

if PREVIEW:
    k = 6
    tiles = []
    for n, im in made.items():
        tiled = n in ('T_Ch01_Ashlar_A', 'T_Ch01_Ashlar_B', 'T_Ch01_Stone_Side', 'T_Ch01_Stone_Rubble', 'T_Ch01_Stone_Patch',
                      'T_Ch01_Stone_Trim', 'T_Ch01_Timber', 'T_Ch01_Wood_Dark', 'T_Ch01_Window_Boarded', 'T_Ch01_ShopWindow', 'T_Ch01_Awning')
        if tiled:   # 平铺的贴图拼 2×2 看接缝
            big = Image.new('RGBA', (im.width * 2, im.height * 2))
            for i in range(2):
                for j in range(2): big.paste(im, (i * im.width, j * im.height))
            im = big
        tiles.append(im.resize((im.width * k, im.height * k), Image.NEAREST))
    rows, row, x = [], [], 0
    for t in tiles:
        if x + t.width > 1600 and row: rows.append(row); row, x = [], 0
        row.append(t); x += t.width + 12
    rows.append(row)
    W = max(sum(t.width + 12 for t in r) for r in rows); H = sum(max(t.height for t in r) + 12 for r in rows)
    sheet = Image.new('RGBA', (W, H), (128, 128, 128, 255))
    y = 0
    for r in rows:
        x = 0
        for t in r: sheet.alpha_composite(t, (x, y)); x += t.width + 12
        y += max(t.height for t in r) + 12
    sheet.save(os.path.join(PREVIEW, 'gen_textures_preview.png'))
