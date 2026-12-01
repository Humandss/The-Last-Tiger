"""
티거 포탑 내부(TigerInteriorView) 텍스처 → Assets/Resources/Interior/
 - int_paint.png : 아이보리(Elfenbein) 도색 — 칠이 벗겨져 쇠가 드러난 자국, 아래로 흘러내린 때, 손때
 - int_steel.png : 때 탄 강철 (회청색 도장 + 닳은 모서리 느낌의 얼룩)
 - int_floor.png : 미끄럼 방지 줄무늬 바닥판 + 흙·기름 얼룩
 - int_canvas.png: 탄피 자루·주머니용 거친 천
모두 이어 붙여도 이음매가 안 보이게(타일) 만듦. 실행: python Tools/make_interior_textures.py
"""
import os
import numpy as np
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__))) + "/"
OUT = ROOT + "Assets/Resources/Interior/"
os.makedirs(OUT, exist_ok=True)
N = 512
rng = np.random.default_rng(1944)


def tile_noise(cells, seed):
    """타일되는 부드러운 잡음 (격자 값 + 코사인 보간, 가장자리 감김)"""
    r = np.random.default_rng(seed)
    g = r.random((cells, cells))
    x = np.arange(N) * cells / N
    i0 = np.floor(x).astype(int) % cells
    i1 = (i0 + 1) % cells
    t = x - np.floor(x)
    t = (1 - np.cos(t * np.pi)) / 2
    a = g[i0][:, i0] * (1 - t)[None, :] + g[i0][:, i1] * t[None, :]
    b = g[i1][:, i0] * (1 - t)[None, :] + g[i1][:, i1] * t[None, :]
    return a * (1 - t)[:, None] + b * t[:, None]


def fbm(seed, octs=((4, .5), (8, .25), (16, .15), (32, .07), (64, .03))):
    return sum(w * tile_noise(c, seed + k) for k, (c, w) in enumerate(octs))


def save(name, rgb):
    Image.fromarray((np.clip(rgb, 0, 1) * 255).astype(np.uint8)).save(OUT + name)


# 아이보리 도색
base = np.array([0.88, 0.86, 0.79])
m = fbm(10)
grime = np.clip((fbm(20) - 0.45) * 2.2, 0, 1)
col = base[None, None, :] * (0.92 + 0.12 * m[..., None])
col = col * (1 - 0.35 * grime[..., None]) + np.array([0.42, 0.38, 0.30]) * 0.35 * grime[..., None]
zone = tile_noise(4, 55) > 0.55                                              # 손·장비가 자주 닿는 구역에만
chipn = fbm(50, ((16, .5), (48, .3), (96, .2)))
chip = (chipn > 0.71) & zone                                                 # 칠이 벗겨진 곳 (드문드문)
col = np.where(chip[..., None], np.array([0.30, 0.30, 0.31]) * (0.8 + 0.4 * m[..., None]), col)
edge = (chipn > 0.67) & zone & ~chip                                         # 벗겨진 가장자리의 그늘
col = np.where(edge[..., None], col * 0.82, col)
save("int_paint.png", col)

# 강철
st = np.array([0.36, 0.38, 0.41])
m2 = fbm(60)
col = st[None, None, :] * (0.75 + 0.5 * m2[..., None])
wear = np.clip((fbm(70, ((6, .5), (16, .3), (40, .2))) - 0.62) * 3, 0, 1) * 0.6
col = col * (1 - wear[..., None]) + np.array([0.55, 0.55, 0.55]) * wear[..., None]
oil = np.clip((fbm(80) - 0.55) * 3, 0, 1)
col = col * (1 - 0.5 * oil[..., None])
save("int_steel.png", col)

# 바닥판: 대각선 볼록 무늬 + 얼룩
y, x = np.mgrid[0:N, 0:N]
cell = 32
u, v = (x % cell) / cell, (y % cell) / cell
flip = ((x // cell + y // cell) % 2).astype(bool)
d1 = np.abs((u - v)) < 0.12
d2 = np.abs((u + v - 1)) < 0.12
ridge = np.where(flip, d1, d2) & (np.abs(u - 0.5) < 0.42) & (np.abs(v - 0.5) < 0.42)
fl = np.array([0.24, 0.25, 0.27]) * (0.8 + 0.4 * fbm(90)[..., None])
fl = np.where(ridge[..., None], fl * 1.45, fl)
dirt = np.clip((fbm(95) - 0.45) * 2.5, 0, 1)
fl = fl * (1 - 0.6 * dirt[..., None]) + np.array([0.20, 0.16, 0.11]) * 0.6 * dirt[..., None]
save("int_floor.png", fl)

# 천 (거친 짜임)
wv = ((np.sin(x * np.pi / 2) * np.sin(y * np.pi / 2)) * 0.5 + 0.5)
cv = np.array([0.42, 0.38, 0.27]) * (0.8 + 0.25 * wv[..., None] + 0.2 * fbm(100)[..., None])
save("int_canvas.png", cv)
print("ok")
