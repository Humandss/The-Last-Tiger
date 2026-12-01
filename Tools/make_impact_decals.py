"""
장갑 피탄 자국 데칼 텍스처 (RGBA, 512) → Assets/Textures/Decal/
 - impact_pen.png     관통: 구경만 한 깔끔한 둥근 구멍(속은 캄캄), 바깥으로 살짝 말린 반짝이는 테,
                      도료가 벗겨져 맨 쇠가 드러난 고리(열에 푸르스름·갈색으로 변색), 그을음, 튄 도료 조각
                      (데칼 폭 = 구경의 4.5배 → 구멍 지름이 폭의 22%)
 - impact_nopen.png   비관통: 얕게 패여 반짝이는 홈(한쪽은 그늘, 한쪽은 빛), 솟은 테, 부서진 탄의 구리띠 자국,
                      벗겨진 도료 고리와 옅은 그을음 (폭 = 구경의 3.5배)
 - impact_ricochet.png 도탄: 포탄이 스친 방향(텍스처 위쪽)으로 길게 긁힌 홈. 처음엔 얕고 끝에서 깊어지며 솟은 끝,
                      길게 늘어진 쇠 결, 찢긴 도료 가장자리 (데칼은 폭 2.5×구경, 길이 8×구경으로 늘여 씀)
알파: 덮는 정도(가장자리는 부드럽게). 셰이더(ImpactDecal.hlsl)가 밝고 무채색인 곳을 맨 쇠로 보고 금속처럼 반짝이게 함.
실행: python Tools/make_impact_decals.py
"""
import os
import numpy as np
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__))) + "/"
OUT = ROOT + "Assets/Textures/Decal/"
os.makedirs(OUT, exist_ok=True)
N = 512
yy, xx = np.mgrid[0:N, 0:N]
u = (xx + 0.5) / N - 0.5          # -0.5..0.5 (가로)
v = 0.5 - (yy + 0.5) / N          # -0.5..0.5 (세로, 위가 +)
r = np.sqrt(u * u + v * v)
ang = np.arctan2(v, u)


def noise(cells, seed, aniso=(1.0, 1.0)):
    rng = np.random.default_rng(seed)
    gx, gy = int(cells * aniso[0]) + 2, int(cells * aniso[1]) + 2
    g = rng.random((gy, gx))
    im = Image.fromarray((g * 255).astype(np.uint8)).resize((N, N), Image.BICUBIC)
    return np.asarray(im, np.float32) / 255


def fbm(seed, octs=((4, .5), (9, .27), (20, .15), (48, .08)), aniso=(1.0, 1.0)):
    return sum(w * noise(c, seed + i, aniso) for i, (c, w) in enumerate(octs))


def angular(seed, k=12, amp=1.0):
    """각도에 따라 부드럽게 변하는 값 (-amp..amp) → 원 모양 테두리를 들쭉날쭉하게"""
    rng = np.random.default_rng(seed)
    pts = rng.uniform(-1, 1, k)
    a = (ang + np.pi) / (2 * np.pi) * k
    i0 = np.floor(a).astype(int) % k; i1 = (i0 + 1) % k; f = a - np.floor(a)
    f = f * f * (3 - 2 * f)
    return (pts[i0] * (1 - f) + pts[i1] * f) * amp


def ss(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def save(name, rgb, a):
    img = np.concatenate([np.clip(rgb, 0, 1), np.clip(a, 0, 1)[..., None]], -1)
    Image.fromarray((img * 255).astype(np.uint8), "RGBA").save(OUT + name)


STEEL = np.array([0.50, 0.51, 0.52])
BRIGHT = np.array([0.72, 0.73, 0.74])
SOOT = np.array([0.07, 0.065, 0.06])
HEAT_BLUE = np.array([0.30, 0.34, 0.45])
HEAT_BROWN = np.array([0.42, 0.33, 0.22])
COPPER = np.array([0.62, 0.38, 0.22])

# ── 관통 ──────────────────────────────────────────
n1, n2, n3 = fbm(1), fbm(2), fbm(3, ((30, .6), (80, .4)))
wob = (n1 - 0.5) * 0.05                       # 테두리 들쭉날쭉
hole_r = 0.111 * (1 + angular(41, 9, 0.06)) + (noise(14, 4) - 0.5) * 0.006
lip_r = hole_r + 0.012 + 0.016 * (0.5 + 0.5 * angular(42, 14, 1.0))
bare_r = 0.19 * (1 + angular(43, 10, 0.18)) + wob * 1.6
soot_r = 0.32 * (1 + angular(44, 8, 0.15)) + wob * 2.2
rgb = np.zeros((N, N, 3), np.float32)
a = np.zeros((N, N), np.float32)
# 그을음 (가장 바깥)
soot = 1 - ss(soot_r - 0.11, soot_r, r)
rgb[:] = SOOT * (0.8 + 0.5 * n2[..., None])
a = soot * (0.55 + 0.35 * n2)
# 벗겨진 맨 쇠 고리 (열 변색: 안쪽 갈색 → 바깥 푸르스름)
bare = 1 - ss(bare_r - 0.02, bare_r + 0.01, r)
t_heat = ss(lip_r, bare_r, r)[..., None]
metal = STEEL * (0.8 + 0.4 * n3[..., None])
metal = metal * (1 - 0.35 * t_heat * n1[..., None]) + (HEAT_BROWN * (1 - t_heat) + HEAT_BLUE * t_heat) * 0.25
rgb = rgb * (1 - bare[..., None]) + metal * bare[..., None]
a = np.maximum(a, bare)
# 말린 테 (반짝임, 빛 받는 쪽이 더 밝게)
lip = ss(hole_r - 0.004, hole_r + 0.004, r) * (1 - ss(lip_r - 0.006, lip_r + 0.004, r))
shade = 0.75 + 0.35 * np.cos(ang - 2.3)
rgb = rgb * (1 - lip[..., None]) + (BRIGHT * shade[..., None] * (0.85 + 0.3 * n3[..., None])) * lip[..., None]
# 구멍 (안쪽 벽이 테 쪽으로 조금 보임 → 가장자리만 살짝 밝게)
hole = 1 - ss(hole_r - 0.004, hole_r + 0.002, r)
wall = ss(hole_r * 0.6, hole_r, r)
rgb = rgb * (1 - hole[..., None]) + (np.array([0.02, 0.02, 0.02]) + wall[..., None] * 0.12) * hole[..., None]
a = np.maximum(a, hole)
# 튄 도료 조각·작은 파편 자국 (바깥쪽 흩어진 맨 쇠 점)
chips = (noise(55, 9) > 0.86) & (r > bare_r) & (r < 0.36) & (noise(8, 19) > 0.45)   # 드문드문, 한쪽으로 몰리게
cm = chips.astype(np.float32) * (1 - ss(0.28, 0.36, r))
rgb = rgb * (1 - cm[..., None]) + STEEL[None, None, :] * 0.9 * cm[..., None]
a = np.maximum(a, cm * 0.9)
a *= 1 - ss(0.44, 0.5, r)
save("impact_pen.png", rgb, a)

# ── 비관통 ─────────────────────────────────────────
n1, n2, n3 = fbm(11), fbm(12), fbm(13, ((30, .6), (80, .4)))
wob = (n1 - 0.5) * 0.05
pit_r = 0.13 * (1 + angular(51, 9, 0.12)) + wob * 0.3
lip_r = pit_r + 0.018 + 0.022 * (0.5 + 0.5 * angular(52, 13, 1.0))
bare_r = 0.24 + wob * 1.6
soot_r = 0.34 + wob * 2.0
rgb = np.zeros((N, N, 3), np.float32)
soot = 1 - ss(soot_r - 0.12, soot_r, r)
rgb[:] = SOOT * 1.6 * (0.8 + 0.5 * n2[..., None])
a = soot * (0.3 + 0.25 * n2)
bare = 1 - ss(bare_r - 0.02, bare_r + 0.01, r)
metal = STEEL * (0.82 + 0.35 * n3[..., None])
rgb = rgb * (1 - bare[..., None]) + metal * bare[..., None]
a = np.maximum(a, bare)
# 구리띠 자국 (부서진 탄이 남긴 주황빛 문지른 자국, 한쪽으로 쏠림)
cop = ss(0.55, 0.75, fbm(14, ((6, .6), (16, .4)))) * (1 - ss(lip_r, bare_r, r)) * ss(pit_r * 0.7, lip_r, r)
rgb = rgb * (1 - 0.8 * cop[..., None]) + COPPER * 0.8 * cop[..., None]
# 솟은 테
lip = ss(pit_r - 0.01, pit_r, r) * (1 - ss(lip_r - 0.012, lip_r, r)) * (0.55 + 0.45 * ss(0.3, 0.7, fbm(53, ((10, .6), (24, .4)))))
shade = 0.8 + 0.25 * np.cos(ang - 2.3)
rgb = rgb * (1 - 0.7 * lip[..., None]) + BRIGHT * 0.9 * shade[..., None] * 0.7 * lip[..., None]
# 패인 홈: 반짝이는 쇠, 위왼쪽 벽은 그늘·아래오른쪽 벽은 빛 (오목하게 보이게)
pit = 1 - ss(pit_r - 0.006, pit_r, r)
depth = 1 - (r / np.maximum(pit_r, 1e-3)) ** 2
lightdir = np.cos(ang - 2.3)
pshade = 0.85 - 0.35 * lightdir * (1 - depth) + 0.15 * depth
scr = fbm(54, ((60, .6), (120, .4)), aniso=(1.0, 0.25))                        # 탄이 밀며 남긴 긁힘
pitcol = BRIGHT * pshade[..., None] * (0.78 + 0.22 * n3[..., None]) * (0.85 + 0.25 * scr[..., None])
rgb = rgb * (1 - pit[..., None]) + pitcol * pit[..., None]
a = np.maximum(a, pit)
a *= 1 - ss(0.44, 0.5, r)
save("impact_nopen.png", rgb, a)

# ── 도탄 ──────────────────────────────────────────
# 텍스처 세로(위 = 포탄이 간 쪽)로 긴 홈. 데칼이 세로로 3.2배 늘어나므로 무늬는 세로로 압축해서 만듦
n1 = fbm(21, aniso=(1.0, 0.35))
streak = fbm(22, ((40, .6), (90, .4)), aniso=(1.0, 0.12))    # 길게 늘어진 쇠 결
t = (v + 0.5)                                                  # 0(아래, 처음 닿은 곳) → 1(위, 빠져나간 곳)
groove_w = 0.10 + 0.16 * ss(0.05, 0.75, t) * (1 - 0.5 * ss(0.85, 1.0, t))   # 처음엔 좁고 점점 넓어짐
edge = np.abs(u) - groove_w * (0.9 + 0.25 * (n1 - 0.5))
inside = (1 - ss(-0.01, 0.01, edge)) * ss(0.04, 0.12, t) * (1 - ss(0.88, 0.95, t))
torn = (1 - ss(0.0, 0.06 + 0.05 * n1, edge)) * ss(0.02, 0.1, t) * (1 - ss(0.9, 0.98, t))   # 찢긴 도료 가장자리
rgb = np.zeros((N, N, 3), np.float32)
rgb[:] = STEEL * (0.75 + 0.3 * n1[..., None])
a = torn * 0.9
chips = ((noise(60, 25, (1.0, 0.5)) > 0.7) & (edge > 0) & (edge < 0.09) & (t > 0.1) & (t < 0.9)).astype(np.float32)
a = np.maximum(a, chips * 0.85)
deep = ss(0.3, 0.8, t)                                          # 끝으로 갈수록 깊고 밝게
gcol = BRIGHT * (0.7 + 0.45 * streak[..., None]) * (0.85 + 0.2 * deep[..., None])
side_shade = 1 - 0.35 * np.clip(u / np.maximum(groove_w, 1e-3), -1, 1) * deep   # 한쪽 벽은 그늘
rgb = rgb * (1 - inside[..., None]) + gcol * side_shade[..., None] * inside[..., None]
a = np.maximum(a, inside)
# 끝의 솟은 테 + 옅은 그을음 꼬리
endlip = ss(0.82, 0.86, t) * (1 - ss(0.88, 0.92, t)) * (1 - ss(0.0, 0.02, edge + 0.02))
rgb = rgb * (1 - endlip[..., None]) + BRIGHT * 1.05 * endlip[..., None]
tail = ss(0.85, 0.92, t) * (1 - ss(0.95, 1.0, t)) * (1 - ss(-0.02, 0.1, np.abs(u) - groove_w))
rgb = rgb * (1 - 0.6 * tail[..., None]) + SOOT * 0.6 * tail[..., None]
a = np.maximum(a, tail * 0.5)
a *= 1 - ss(0.46, 0.5, np.abs(u))
save("impact_ricochet.png", rgb, a)

# ── 안쪽 면 (내 전차가 관통당했을 때 포탑 내부 벽에) ───────────────────
# 탄이 나간 자리 둘레의 쇠가 안쪽으로 떨어져 나간 거친 구덩이(스캐빙, 지름 ≈ 2.2×구경),
# 가운데 구멍(구경, 바깥 빛이 살짝 비침), 찢긴 가장자리, 열에 그을리고 들떠 벗겨진 아이보리 도료
# (데칼 폭 = 구경의 4배 → 구멍 지름 25%, 구덩이 지름 55%)
n1, n2, n3 = fbm(31), fbm(32), fbm(33, ((30, .6), (80, .4)))
IVORY = np.array([0.86, 0.83, 0.73])
PRIMER = np.array([0.50, 0.24, 0.17])     # 적갈색 방청 도료
hole_r = 0.125 * (1 + angular(61, 11, 0.10))
crater_r = 0.27 * (1 + angular(62, 7, 0.22) + (n1 - 0.5) * 0.25)
flake_r = 0.36 * (1 + angular(63, 9, 0.2)) + (n2 - 0.5) * 0.06
burn_r = 0.47 * (1 + angular(64, 6, 0.08))
rgb = np.zeros((N, N, 3), np.float32)
# 그을린 도료 (가장 바깥): 갈색으로 탄 아이보리
burn = 1 - ss(burn_r - 0.12, burn_r, r)
rgb[:] = IVORY * 0.55 * (0.8 + 0.4 * n2[..., None]) * np.array([1.0, 0.9, 0.75])
a = burn * (0.45 + 0.3 * n2)
# 들떠 벗겨진 도료: 적갈색 방청 도료와 쇠가 드러남
flake = (1 - ss(flake_r - 0.03, flake_r, r)) * ss(0.35, 0.55, fbm(65, ((14, .5), (40, .5))) + (1 - r / 0.5) * 0.3)
fcol = np.where((n3 > 0.55)[..., None], STEEL * 0.8, PRIMER * (0.8 + 0.3 * n1[..., None]))
rgb = rgb * (1 - flake[..., None]) + fcol * flake[..., None]
a = np.maximum(a, flake)
# 스캐빙 구덩이: 거친 쇠, 안쪽으로 갈수록 깊고 그늘짐, 방사형으로 찢긴 결
radial = noise(40, 66, (1.0, 1.0))
crater = 1 - ss(crater_r - 0.015, crater_r + 0.005, r)
depth = 1 - np.clip((r - hole_r) / np.maximum(crater_r - hole_r, 1e-3), 0, 1)
ccol = STEEL * (0.55 + 0.35 * (1 - depth[..., None])) * (0.75 + 0.45 * n3[..., None]) * (0.85 + 0.3 * radial[..., None])
ccol = ccol * (1 - 0.25 * np.cos(ang - 2.3)[..., None] * depth[..., None])           # 오목하게 보이게 한쪽 그늘
rgb = rgb * (1 - crater[..., None]) + ccol * crater[..., None]
a = np.maximum(a, crater)
# 찢긴 테 (꽃잎처럼 들쭉날쭉, 밝게)
petal = ss(crater_r - 0.03, crater_r - 0.012, r) * (1 - ss(crater_r - 0.005, crater_r + 0.01, r)) * ss(0.5, 0.7, noise(22, 67))
rgb = rgb * (1 - petal[..., None]) + BRIGHT * 0.9 * petal[..., None]
# 가운데 구멍: 캄캄, 가장자리만 바깥 빛이 살짝
hole = 1 - ss(hole_r - 0.006, hole_r + 0.002, r)
rim = ss(hole_r * 0.55, hole_r, r)
rgb = rgb * (1 - hole[..., None]) + (np.array([0.03, 0.03, 0.03]) + rim[..., None] * np.array([0.10, 0.10, 0.09])) * hole[..., None]
a = np.maximum(a, hole)
a *= 1 - ss(0.46, 0.5, r)
INNER = os.path.join(ROOT, "Assets", "Resources", "Interior")
os.makedirs(INNER, exist_ok=True)
img = np.concatenate([np.clip(rgb, 0, 1), np.clip(a, 0, 1)[..., None]], -1)
Image.fromarray((img * 255).astype(np.uint8), "RGBA").save(os.path.join(INNER, "int_breach.png"))
Image.fromarray((img * 255).astype(np.uint8), "RGBA").save(OUT + "impact_inner.png")

# 미리보기 (도료 위에 얹은 모습, 도탄은 실제 비율로 늘임)
try:
    bg = np.ones((N, N, 3), np.float32) * np.array([0.43, 0.40, 0.28])
    tiles = []
    for name, stretch in (("impact_pen.png", 1), ("impact_nopen.png", 1), ("impact_ricochet.png", 3.2), ("impact_inner.png", 1)):
        im = np.asarray(Image.open(OUT + name), np.float32) / 255
        comp = bg * (1 - im[..., 3:]) + im[..., :3] * im[..., 3:]
        t = Image.fromarray((comp * 255).astype(np.uint8))
        if stretch != 1: t = t.resize((int(N / stretch * 1.0), N))
        tiles.append(t)
    W = sum(t.size[0] for t in tiles) + 40
    sheet = Image.new("RGB", (W, N), (110, 104, 80))
    x = 0
    for t in tiles: sheet.paste(t, (x, 0)); x += t.size[0] + 20
    sheet.save(os.path.join(os.path.dirname(__file__), "preview_impact_decals.png"))
except Exception as e:
    print(e)
print("ok")
