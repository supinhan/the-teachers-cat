"""House2 沙盒贴图：半木构切片的暖色版、红陶瓦与绿色占位（32 px/m）。

用法：python gen_house2_textures.py  （在任意目录运行，路径按本文件定位）
- 暖色版：美术切片里灰紫色的抹灰改为近白的中性灰阶（每栋由材质颜色染成奶油、米白、浅赭等），木头改为深棕，轮廓线保持深色；
  原图不动，输出到 HalfTimber/Warm/T_HalfTimber_<名>_Warm.png。
- 其余贴图都由现有美术改出（美术交付正式图后同名替换）：
  陶瓦 T_HalfTimber_RoofTile 取自第 1 章 T_Ch01_Roof_Tile_Red 的瓦面（找出重复周期拼成可平铺，压低饱和度）；
  铅条窗 T_HalfTimber_Window 取自第 1 章推拉窗的窗扇，玻璃加菱形铅条、窗框改深棕；
  花箱 T_HalfTimber_FlowerBox 由第 1 章叶团的绿叶与木箱正面的木板拼成；托架 T_HalfTimber_Bracket 为第 1 章深色木作改深棕。
"""
import os, random
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ART = os.path.normpath(os.path.join(HERE, "../../../../../Art/Environment/Shared/Building/HalfTimber"))
WARM = os.path.join(ART, "Warm")
os.makedirs(WARM, exist_ok=True)

def lum(c): return .299 * c[0] + .587 * c[1] + .114 * c[2]

def warm(src, dst):
    im = Image.open(src).convert("RGBA"); px = im.load()
    W, H = im.size
    orig = [[px[x, y] for x in range(W)] for y in range(H)]
    # 抹灰与木头上沿的倒角高光都是灰紫、亮度重叠：按连通区域区分——灰紫像素（非木头、非轮廓）连成 40 像素以上的一片才是抹灰，
    # 木头上细细一两行的高光被轮廓线隔开、连不成片，归为木头
    cand = [[orig[y][x][3] > 0 and orig[y][x][0] <= orig[y][x][2] + 8 and lum(orig[y][x]) >= 70 for x in range(W)] for y in range(H)]
    region = [[False] * W for _ in range(H)]
    seen = [[False] * W for _ in range(H)]
    for sy in range(H):
        for sx in range(W):
            if not cand[sy][sx] or seen[sy][sx]: continue
            stack, comp = [(sx, sy)], []
            seen[sy][sx] = True
            while stack:
                x, y = stack.pop(); comp.append((x, y))
                for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
                    if 0 <= nx < W and 0 <= ny < H and cand[ny][nx] and not seen[ny][nx]:
                        seen[ny][nx] = True; stack.append((nx, ny))
            if len(comp) >= 40:
                for x, y in comp: region[y][x] = True
    def plaster(x, y): return region[y][x]
    for y in range(H):
        for x in range(W):
            r, g, b, a = orig[y][x]
            if a == 0: continue
            L = lum((r, g, b))
            if L < 70:                                    # 轮廓线：深棕
                px[x, y] = (int(L * .55 + 8), int(L * .4 + 5), int(L * .3 + 4), a)
            elif r > b + 8 or not plaster(x, y):          # 木头与木头上的高光：偏灰的深棕
                px[x, y] = (int(L * .5 + 8), int(L * .38 + 7), int(L * .3 + 7), a)
            else:                                         # 抹灰：近白中性灰阶（平均灰紫约 140 → 228）
                v = max(150, min(250, 228 + (L - 140) * 1.1))
                px[x, y] = (int(v), int(v * .985), int(v * .96), a)
    # 透明像素原本存白色；不透明材质与平滑采样的边缘会把它显示出来（白点、白边），改成最近的不透明颜色，透明度不变
    known = [[orig[y][x][3] > 0 for x in range(W)] for y in range(H)]
    while not all(all(r) for r in known):
        grow = []
        for y in range(H):
            for x in range(W):
                if known[y][x]: continue
                near = [px[x + dx, y + dy] for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))
                        if 0 <= x + dx < W and 0 <= y + dy < H and known[y + dy][x + dx]]
                if near: grow.append((x, y, near[0]))
        if not grow: break
        for x, y, c in grow:
            px[x, y] = (c[0], c[1], c[2], 0)
            known[y][x] = True
    im.save(dst)

for name in sorted(os.listdir(ART)):
    placeholders = ("Bracket", "FlowerBox", "RoofTile", "Window")
    if name.endswith(".png") and not any(name == f"T_HalfTimber_{p}.png" for p in placeholders):
        warm(os.path.join(ART, name), os.path.join(WARM, name[:-4] + "_Warm.png"))

CH01 = os.path.normpath(os.path.join(ART, "../../../Ch01_Funeral"))

def timber(c):   # 与暖色版木头同一映射：偏灰的深棕
    L = lum(c)
    return (int(L * .5 + 8), int(L * .38 + 7), int(L * .3 + 7))

# 陶瓦：取第 1 章 T_Ch01_Roof_Tile_Red 中间的瓦面，按自相关找出重复周期，拼成可平铺的一块并压低饱和度
src = Image.open(os.path.join(CH01, "Building/T_Ch01_Roof_Tile_Red.png")).convert("RGBA")
sp = src.load()
def diff(dx, dy):
    t = 0
    for y in range(8, 30):
        for x in range(4, 40):
            a, b = sp[x, y], sp[x + dx, y + dy]
            t += sum(abs(a[i] - b[i]) for i in range(3))
    return t
px = min(range(4, 13), key=lambda k: diff(k, 0))
py = min(range(4, 13), key=lambda k: diff(0, k))
bx, by = 6, 8
nx, ny = max(1, round(32 / px)), max(1, round(32 / py))
roof = Image.new("RGBA", (px * nx, py * ny)); rp = roof.load()
for y in range(roof.height):
    for x in range(roof.width):
        r, g, b, _ = sp[bx + x % px, by + y % py]
        gray = lum((r, g, b))
        r, g, b = (int((v * .62 + gray * .38) * .86) for v in (r, g, b))
        rp[x, y] = (r, g, b, 255)
roof.save(os.path.join(ART, "T_HalfTimber_RoofTile.png"))
print("roof period", px, py, roof.size)

# 铅条窗：取第 1 章推拉窗的窗扇（去掉石过梁与窗台），玻璃上加菱形铅条，窗框改为深棕
sash = Image.open(os.path.join(CH01, "Building/T_Ch01_Window_Sash_01.png")).convert("RGBA")
win = sash.crop((11, 12, 38, 54)); wp = win.load()
for y in range(win.height):
    for x in range(win.width):
        r, g, b, a = wp[x, y]
        if a == 0: continue
        glass = b > r + 6 and lum((r, g, b)) > 55
        if glass:
            wp[x, y] = (38, 36, 40, a) if (x + y) % 7 == 0 or (x - y) % 7 == 0 else (min(255, int(r * 1.15)), min(255, int(g * 1.15)), min(255, int(b * 1.12)), a)
        else:
            wp[x, y] = timber((r, g, b)) + (a,)
win.save(os.path.join(ART, "T_HalfTimber_Window.png"))

# 花箱 32 × 8（1 米 × 0.25 米）：上 3 行为第 1 章叶团的绿叶夹几点花色，下 5 行为第 1 章木箱正面的木板，改深棕
leaves = Image.open(os.path.join(CH01, "Building/T_Ch01_Leaves_A.png")).convert("RGBA")
greens = [c for c in leaves.get_flattened_data() if c[3] > 0 and c[1] > c[0] + 8]
crate = Image.open(os.path.join(CH01, "Prop/T_Ch01_Crate_Front.png")).convert("RGBA").load()
rnd = random.Random(5)
box = Image.new("RGBA", (32, 8)); bp = box.load()
for x in range(32):
    for y in range(8):
        if y < 3:
            c = rnd.choice(greens)[:3]
            if rnd.random() < .12: c = rnd.choice([(150, 72, 62), (168, 140, 70), (140, 96, 120)])
            bp[x, y] = c + (255,)
        else:
            c = timber(crate[2 + x % 30, 12 + (y - 3) * 2][:3])
            bp[x, y] = (tuple(min(255, v + 18) for v in c) if y == 3 else c) + (255,)
box.save(os.path.join(ART, "T_HalfTimber_FlowerBox.png"))

# 托架：第 1 章深色木作的纹理改成浅色橡木（按亮度映射到浅木色，与深色梁柱区分）
def bracket_texture():
    wood = Image.open(os.path.join(CH01, "Building/T_Ch01_Wood_Dark.png")).convert("RGBA")
    wd = wood.load()
    lum = [sum(wd[x, y][:3]) / 3 for y in range(wood.height) for x in range(wood.width) if wd[x, y][3] > 0]
    mean = sum(lum) / max(1, len(lum))
    for y in range(wood.height):
        for x in range(wood.width):
            r, g, b, a = wd[x, y]
            k = max(.75, min(1.2, 1 + ((r + g + b) / 3 - mean) / max(1, mean) * .6))
            wd[x, y] = tuple(min(255, int(v * k)) for v in (200, 162, 112)) + (a,)
    wood.save(os.path.join(ART, "T_HalfTimber_Bracket.png"))
bracket_texture()

# 巨大旗帜：64 × 192 像素（2 × 6 米），燕尾下摆透明；两种底色（压暗的酒红、深蓝），金边、中间菱形纹章与横条，竖向布褶明暗
def banner_texture(name, base, seed):
    rnd = random.Random(seed)
    W, H, tail = 64, 192, 22
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    px = img.load()
    gold, gold_dark = (176, 142, 70), (128, 98, 46)
    for y in range(H):
        for x in range(W):
            cut = H - tail + abs(x - (W - 1) / 2) * tail / (W / 2)   # 燕尾：中间向上凹
            if y >= cut:
                continue
            fold = .9 + .12 * ((x // 8) % 2) - .05 * ((x % 8) in (0, 7))
            c = tuple(int(v * fold) for v in base)
            edge = x < 3 or x >= W - 3 or y < 3
            if edge:
                c = gold if (x in (1, W - 2) or y == 1) else gold_dark
            px[x, y] = c + (255,)
    # 横条与纹章
    for y in (26, 27, 150, 151):
        for x in range(5, W - 5):
            px[x, y] = gold + (255,)
    cx, cy = W // 2, 88
    for y in range(cy - 26, cy + 27):
        for x in range(cx - 18, cx + 19):
            d = abs(x - cx) / 18 + abs(y - cy) / 26
            if d <= 1:
                px[x, y] = (gold if d > .82 else tuple(min(255, int(v * 1.25)) for v in base)) + (255,)
            if d <= .35:
                px[x, y] = gold + (255,)
    # 透明像素的 RGB 取邻近不透明颜色，避免白边
    for y in range(H):
        for x in range(W):
            if px[x, y][3] == 0:
                yy = min(y, H - tail - 1)
                r, g, b, _ = px[x, yy] if px[x, yy][3] else (base + (0,))
                px[x, y] = (r, g, b, 0)
    img.save(os.path.join(ART, name + ".png"))

banner_texture("T_HalfTimber_Banner_01", (118, 40, 38), 1)
banner_texture("T_HalfTimber_Banner_02", (38, 52, 92), 2)
print("ok")
