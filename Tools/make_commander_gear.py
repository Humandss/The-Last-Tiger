"""
전차장(티거 300호) 차림 만들기:
 - 텍스처: 병사 Wehrmacht_C 재킷·바지 텍스처를 낡은 검은 가죽 재킷 / 검은 전차병 바지로 다시 칠함
 - 장구: 정모(크러셔 캡)+고글, 무전 헤드셋(머리띠·이어컵), 후두 마이크, 기사철십자훈장, 선
   → Assets/Resources/Commander/cmd_gear.txt (병사 FBX 좌표, cm. CommanderOutfit.cs가 읽어 메시로 만듦)
실행: python Tools/make_commander_gear.py [미리보기용 npz 경로]
"""
import os
import sys
import numpy as np
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__))) + "/"
SRC = ROOT + "Assets/WW2_German_soilders/Soilders/FBX_soilders/Wehrmacht_C/textures/"
OUT = ROOT + "Assets/Resources/Commander/"
os.makedirs(OUT, exist_ok=True)


# ───────────── 텍스처 ─────────────
def noise(size, cells, seed):
    r = np.random.default_rng(seed)
    g = r.random((cells + 1, cells + 1))
    im = Image.fromarray((g * 255).astype(np.uint8)).resize((size, size), Image.BICUBIC)
    return np.asarray(im, np.float32) / 255


def fbm(size, seed, octaves=((4, .5), (9, .25), (20, .15), (48, .1))):
    return sum(w * noise(size, c, seed + i) for i, (c, w) in enumerate(octaves))


def load(name, size):
    im = Image.open(SRC + name).convert("RGBA").resize((size, size), Image.NEAREST)
    return np.asarray(im, np.float32) / 255


def save(path, rgb, a):
    Image.fromarray((np.clip(np.concatenate([rgb, a], -1), 0, 1) * 255).astype(np.uint8)).save(path)


N = 500
# 재킷: 회색 바탕 → 낡은 검은 가죽 / 갈색 멜빵 → 검갈색 가죽 끈 / 빨간 깃 → 분홍 병과색(어둡게) / 밝은 것 → 쇠 단추
j = load("Wehrmacht_C_jacket.png", N)
rgb, a = j[..., :3], j[..., 3:]
r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
lum = rgb.mean(-1)
red = (r > 0.45) & (g < 0.3) & (b < 0.35)
brown = (r > g + 0.05) & (r > b + 0.1) & ~red
light = (lum > 0.62) & ~brown & ~red
base_l = np.median(lum[~brown & ~red & ~light])
ratio = np.clip(lum / base_l, 0.55, 1.35)[..., None]
mott = fbm(N, 1)[..., None]
wear = fbm(N, 7, ((6, .45), (14, .3), (32, .25)))[..., None]
grain = noise(N, 160, 33)[..., None]
leather = np.array([0.075, 0.077, 0.082]) * (0.75 + 0.6 * mott) * (0.9 + 0.2 * grain)
scuff = np.clip((wear - 0.56) * 5, 0, 1) * 0.55          # 닳아서 회색으로 바랜 곳
leather = leather * (1 - scuff) + np.array([0.30, 0.30, 0.29]) * scuff * (0.8 + 0.4 * grain)
out = leather * ratio
out = np.where(brown[..., None], np.array([0.11, 0.075, 0.05]) * (0.8 + 0.4 * mott) * ratio, out)
out = np.where(red[..., None], np.array([0.50, 0.20, 0.26]) * (0.85 + 0.3 * mott), out)
out = np.where(light[..., None], np.array([0.16, 0.16, 0.16]) * ratio.clip(0, 1.6), out)   # 원래 밝은 천 조각도 가죽 결로 (은색이면 가슴에 번쩍임)
save(OUT + "cmd_jacket.png", out, a)

# 바지: 회색 천 → 물 빠진 검은 전차병 바지 + 흙먼지, 장화는 검은 가죽
t = load("Throusers_Wehrmacht_C.png", N)
rgb, a = t[..., :3], t[..., 3:]
lum = rgb.mean(-1)
cloth = lum > 0.25
ratio = np.clip(lum / np.median(lum[cloth]), 0.6, 1.3)[..., None]
m = fbm(N, 50)[..., None]
dust = np.clip((fbm(N, 60) - 0.5) * 3, 0, 1)[..., None] * 0.35
c = np.array([0.10, 0.10, 0.105]) * (0.8 + 0.45 * m) * ratio
c = c * (1 - dust) + np.array([0.33, 0.30, 0.25]) * dust * ratio
out = np.where(cloth[..., None], c, rgb * 0.55 * (0.85 + 0.3 * m))
save(OUT + "cmd_trousers.png", out, a)

# 피부: 회색 장갑(그리고 같은 회색을 쓰는 가슴 옆 조각) → 검은 가죽 장갑
k = load("Wehrmacht_C_skin.png", N)
rgb, a = k[..., :3], k[..., 3:]
sat = rgb.max(-1) - rgb.min(-1)
grey = (sat < 0.08) & (rgb.mean(-1) > 0.5)
glove = np.array([0.08, 0.075, 0.075]) * (0.8 + 0.5 * fbm(N, 70)[..., None])
save(OUT + "cmd_skin.png", np.where(grey[..., None], glove, rgb), a)

# ───────────── 장구 모양 (병사 FBX 좌표 cm: x 옆, y 위, z 앞) ─────────────
MATS = ["cap", "visor", "piping", "goggleFrame", "lens", "bakelite", "steel",
        "ribbonRed", "ribbonWhite", "ironBlack", "silver", "cord"]
parts = []   # (group, mat, V, T)


CAP_DY = 1.3   # 정모·고글을 이만큼 위로 (머리에 깊게 눌러쓰지 않게)


def add(group, mat, V, T, outward=None, dy=0.0):
    """겉면 방향 맞추기: 삼각형 외적(Unity RecalculateNormals와 같은 방향)이 부품 중심에서 바깥을 보게"""
    V = np.asarray(V, float) + np.array([0, dy, 0])
    T = np.asarray(T, int)
    cen = V.mean(0) if outward is None else np.asarray(outward, float) + np.array([0, dy, 0])
    n = np.cross(V[T[:, 1]] - V[T[:, 0]], V[T[:, 2]] - V[T[:, 0]])
    if (((V[T].mean(1) - cen) * n).sum(1)).sum() < 0:
        T = T[:, ::-1]
    parts.append((group, MATS.index(mat), V, T))


def loft(rings, closed=True, cap0=False, cap1=False):
    rings = [np.asarray(r, float) for r in rings]
    n = len(rings[0])
    V = list(np.concatenate(rings))
    T = []
    m = n if closed else n - 1
    for k in range(len(rings) - 1):
        for i in range(m):
            a_, b_ = k * n + i, k * n + (i + 1) % n
            T += [(a_, b_, b_ + n), (a_, b_ + n, a_ + n)]
    for flag, k in ((cap0, 0), (cap1, len(rings) - 1)):
        if flag:
            V.append(rings[k].mean(0))
            ci = len(V) - 1
            for i in range(m):
                T.append((ci, k * n + i, k * n + (i + 1) % n))
    return np.array(V), np.array(T)


def frame(axis):
    axis = np.asarray(axis, float)
    axis = axis / np.linalg.norm(axis)
    up = np.array([0, 1, 0]) if abs(axis[1]) < 0.9 else np.array([1, 0, 0])
    u = np.cross(axis, up)
    u /= np.linalg.norm(u)
    return axis, u, np.cross(axis, u)


def cylinder(c, axis, rad, length, seg=16, rad2=None):
    ax, u, v = frame(axis)
    c = np.asarray(c, float)
    ang = np.linspace(0, 2 * np.pi, seg, endpoint=False)

    def ring(off, r):
        return [c + ax * off + r * (np.cos(t) * u + np.sin(t) * v) for t in ang]
    return loft([ring(-length / 2, rad), ring(length / 2, rad if rad2 is None else rad2)], cap0=True, cap1=True)


def tube(path, rad, seg=8, flat=None):
    """path를 따라가는 관. flat = (폭 방향, 폭/2, 두께/2)이면 납작한 띠"""
    path = np.asarray(path, float)
    rings = []
    for i, p in enumerate(path):
        ax, u, v = frame(path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)])
        if flat is not None:
            w, hw, ht = flat
            w = np.asarray(w, float)
            w = w - ax * (w @ ax)
            w /= np.linalg.norm(w)
            nr = np.cross(ax, w)
            rings.append([p + w * hw + nr * ht, p - w * hw + nr * ht, p - w * hw - nr * ht, p + w * hw - nr * ht])
        else:
            ang = np.linspace(0, 2 * np.pi, seg, endpoint=False)
            rings.append([p + rad * (np.cos(t) * u + np.sin(t) * v) for t in ang])
    return loft(rings, cap0=True, cap1=True)


def box(c, hx, hy, hz):
    c = np.asarray(c, float)
    V = [c + np.array([sx * hx, sy * hy, sz * hz]) for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1)]
    T = [(0, 1, 3), (0, 3, 2), (4, 6, 7), (4, 7, 5), (0, 4, 5), (0, 5, 1),
         (2, 3, 7), (2, 7, 6), (0, 2, 6), (0, 6, 4), (1, 5, 7), (1, 7, 3)]
    return np.array(V), np.array(T)


def spline(pts, per=6):
    pts = np.asarray(pts, float)
    P = np.vstack([pts[0], pts, pts[-1]])
    out = []
    for i in range(1, len(P) - 2):
        p0, p1, p2, p3 = P[i - 1], P[i], P[i + 1], P[i + 2]
        for s in np.linspace(0, 1, per, endpoint=False):
            out.append(0.5 * (2 * p1 + (-p0 + p2) * s + (2 * p0 - 5 * p1 + 4 * p2 - p3) * s * s
                              + (-p0 + 3 * p1 - 3 * p2 + p3) * s ** 3))
    out.append(pts[-1])
    return np.array(out)


TH = np.linspace(0, 2 * np.pi, 32, endpoint=False)      # 0 = 정면(+z)


def ell(y, rx, rz, cz, lift=0.0, th=TH):
    """수평 타원 고리. lift = 앞쪽만 위로 솟는 높이 (크러셔 캡의 앞이 솟은 모양)"""
    return [np.array([rx * np.sin(t), y + lift * max(0.0, np.cos(t)) ** 1.5, cz + rz * np.cos(t)]) for t in th]


def roll(a):
    """뒤쪽에서 시작하게 고리 순서를 돌림 (열린 띠의 끊긴 곳이 앞에 오게)"""
    a = np.asarray(a)
    return np.vstack([a[len(a) // 2:], a[:len(a) // 2]])


# 정모: 머리에 닿는 띠 → 위로 넓어지는 윗부분 (앞이 솟음)
V, T = loft([ell(165.2, 8.55, 10.75, 0.8), ell(170.2, 8.75, 11.0, 0.9)])
add("head", "cap", V, T, outward=(0, 167.7, 0.8), dy=CAP_DY)
crown = [ell(170.2, 8.75, 11.0, 0.9), ell(171.4, 9.9, 12.2, 1.3, 0.7), ell(172.9, 10.7, 13.0, 1.6, 1.7),
         ell(173.4, 10.5, 12.8, 1.6, 2.1), ell(173.6, 9.2, 11.3, 1.4, 1.6), ell(173.8, 6.0, 7.5, 1.2, 0.7),
         ell(173.9, 2.0, 2.5, 1.0)]
V, T = loft(crown, cap1=True)
add("head", "cap", V, T, outward=(0, 168.0, 1.0), dy=CAP_DY)
pip = ell(173.15, 10.65, 12.95, 1.6, 1.95)
V, T = tube(np.array(pip + [pip[0]]), 0.22, seg=5)               # 은색 테두리
add("head", "piping", V, T, dy=CAP_DY)
# 챙: 띠 아래 앞쪽, 앞으로 6cm 내밀며 아래로 기울어짐 (두께 3.5mm)
vt = np.linspace(-1.35, 1.35, 15)
inner = [np.array([8.6 * np.sin(t), 165.6, 0.8 + 10.8 * np.cos(t)]) for t in vt]
outer = [np.array([9.6 * np.sin(t), 165.6 - 2.3 * np.cos(t * 1.1) ** 0.8,
                   0.8 + 10.8 * np.cos(t) + 6.0 * np.cos(t * 1.1) ** 0.8]) for t in vt]
dn = np.array([0, 0.35, 0])
V1, T1 = loft([inner, outer], closed=False)
V2, T2 = loft([[p - dn for p in inner], [p - dn for p in outer]], closed=False)
add("head", "visor", V1, T1, outward=(0, 180, 0), dy=CAP_DY)
add("head", "visor", V2, T2, outward=(0, 150, 0), dy=CAP_DY)
V, T = tube(np.array([np.array([8.75 * np.sin(t), 166.3, 0.8 + 11.0 * np.cos(t)]) for t in np.linspace(-1.2, 1.2, 12)]), 0.3, seg=5)
add("head", "visor", V, T)                                        # 턱, dy=CAP_DY)

# 고글: 모자 윗부분 앞에 걸침 (고무 테 + 렌즈 둘, 코다리, 뒤로 감은 끈)
gy, gz = 171.6, 13.4
for sx in (-1, 1):
    c = np.array([sx * 3.4, gy, gz])
    ax = np.array([sx * 0.18, 0.25, 1.0])
    V, T = cylinder(c, ax, 2.35, 1.5, 16, rad2=2.0)
    add("head", "goggleFrame", V, T, dy=CAP_DY)
    V, T = cylinder(c + 0.62 * ax / np.linalg.norm(ax), ax, 1.75, 0.35, 16)
    add("head", "lens", V, T, dy=CAP_DY)
V, T = box((0, gy, gz + 0.1), 1.2, 0.45, 0.5)
add("head", "goggleFrame", V, T, dy=CAP_DY)
V, T = tube(roll(ell(gy - 0.4, 10.35, 12.6, 1.4, 0.9)[3:-2]), 0, flat=((0, 1, 0), 0.75, 0.18))
add("head", "goggleFrame", V, T, outward=(0, gy, 1.4), dy=CAP_DY)

# 헤드셋: 모자 위로 넘어가는 쇠 머리띠 + 귀의 이어컵
half = [(10.6, 163.2), (11.2, 167.0), (11.6, 171.0), (11.3, 173.9), (9.6, 175.4), (5.2, 176.2), (0.0, 176.45)]
hb = spline([(-x, y, -0.3) for x, y in half] + [(x, y, -0.3) for x, y in half[::-1][1:]], 5)
V, T = tube(hb, 0, flat=((0, 0, 1), 0.9, 0.22))
add("head", "steel", V, T, outward=(0, 165, -0.3))
for sx in (-1, 1):
    cc = np.array([sx * 9.5, 160.3, -0.3])
    V, T = cylinder(cc, (sx, 0, 0), 3.4, 2.6, 20, rad2=2.9)
    add("head", "bakelite", V, T)                                     # 이어컵
    V, T = cylinder(cc - np.array([sx * 1.45, 0, 0]), (sx, 0, 0), 3.45, 0.5, 20)
    add("head", "goggleFrame", V, T)                                  # 귀에 닿는 고무
    V, T = box(cc + np.array([sx * 0.4, 3.2, 0]), 0.35, 0.9, 0.55)
    add("head", "steel", V, T)                                        # 머리띠 연결쇠
    V, T = cylinder(cc + np.array([sx * 1.45, 0, 0]), (sx, 0, 0), 1.1, 0.5, 12)
    add("head", "steel", V, T)                                        # 바깥 단추

# 후두 마이크: 목 앞 둥근 패드 둘 + 목끈
for sx in (-1, 1):
    V, T = cylinder((sx * 2.1, 147.6, 5.6), (sx * 0.4, 0, 1), 1.3, 1.3, 14, rad2=1.05)
    add("neck", "bakelite", V, T)
V, T = tube(roll(ell(147.6, 4.3, 4.3, 1.0)[4:-3]), 0, flat=((0, 1, 0), 0.5, 0.15))
add("neck", "cord", V, T, outward=(0, 147.6, 1.0))

# 선: 이어컵 아래·마이크에서 가슴 앞 단자로
for sx in (-1, 1):
    V, T = tube(spline([(sx * 9.2, 156.6, -0.2), (sx * 9.0, 152.0, 1.5), (sx * 8.3, 146.5, 5.5),
                        (sx * 6.6, 140.5, 9.6), (sx * 5.2, 134.0, 11.2)], 5), 0.2, seg=5)
    add("neck", "cord", V, T)
    V, T = tube(spline([(sx * 2.2, 146.5, 5.9), (sx * 2.9, 143.5, 8.7), (sx * 3.9, 138.5, 10.9),
                        (sx * 4.8, 134.0, 11.5)], 5), 0.17, seg=5)
    add("neck", "cord", V, T)
V, T = box((0, 133.4, 11.8), 5.6, 0.9, 0.5)
add("neck", "bakelite", V, T)

# 기사철십자훈장: 깃 아래 리본에 걸림 (은 테두리 + 검은 십자)
cy, cz = 142.6, 9.6
for mat, dx in (("ribbonRed", 0), ("ribbonWhite", 0.55), ("ribbonWhite", -0.55)):
    V, T = box((dx, 145.0, cz - 0.15), 0.28 if dx else 0.32, 1.25, 0.12)
    add("neck", mat, V, T)
for mat, s, dz, hw in (("silver", 1.0, 0.0, 0.32), ("ironBlack", 0.82, 0.22, 0.26)):
    for vertical in (True, False):
        for sgn in (-1, 1):
            L = 2.3 * s
            pts = np.array([[-0.45 * s, 0], [0.45 * s, 0], [1.05 * s, sgn * L], [-1.05 * s, sgn * L]])
            if not vertical:
                pts = pts[:, ::-1]
            V = [np.array([p[0], cy + p[1], cz + dz + e]) for e in (-hw, hw) for p in pts]
            T = [(0, 1, 2), (0, 2, 3), (4, 6, 5), (4, 7, 6), (0, 4, 5), (0, 5, 1),
                 (1, 5, 6), (1, 6, 2), (2, 6, 7), (2, 7, 3), (3, 7, 4), (3, 4, 0)]
            add("neck", mat, V, T)

with open(OUT + "cmd_gear.txt", "w", encoding="utf-8", newline="\n") as f:
    f.write("# CommanderOutfit 장구 메시 (Tools/make_commander_gear.py가 만듦). 좌표 = 병사 FBX(cm), x 옆 y 위 z 앞\n")
    f.write("mats " + " ".join(MATS) + "\n")
    for g_, m_, V, T in parts:
        f.write(f"p {g_} {m_} {len(V)} {len(T)}\n")
        f.write(" ".join(f"{v:.3f}" for v in V.ravel()) + "\n")
        f.write(" ".join(str(int(i)) for i in T.ravel()) + "\n")

if len(sys.argv) > 1:   # 미리보기용 (부품별 색)
    COL = [(.10, .10, .105), (.03, .03, .03), (.75, .75, .72), (.08, .07, .06), (.45, .55, .6), (.05, .05, .05),
           (.25, .25, .26), (.6, .08, .08), (.9, .9, .9), (.05, .05, .05), (.8, .8, .8), (.13, .11, .09)]
    arr = np.empty(len(parts), dtype=object)
    for i, (g_, m_, V, T) in enumerate(parts):
        arr[i] = (V, T, [COL[m_]] * len(T))
    np.savez(sys.argv[1], parts=arr)
print("parts", len(parts), "verts", sum(len(p[2]) for p in parts), "tris", sum(len(p[3]) for p in parts))
