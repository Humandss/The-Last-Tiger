"""
최종 보스 IS-2의 베테랑 도색 굽기 → Assets/Prefab/tank/Markings/IS2_Veteran_Albedo.png
 1944년 소련 근위 중전차연대 느낌 (위장 무늬 없는 4BO 녹색 단색, 대신 많이 싸운 흔적):
  - 햇볕에 바랜 녹색 (윗면일수록), 얼룩덜룩한 농담, 세로면의 빗물 자국
  - 먼지(전체 얇게 + 아래쪽 두껍게), 아래쪽·바퀴의 진흙, 뒤쪽 배기 그을음, 페인트 벗겨짐
  - 포탑 옆 흰 구호 "За Родину!"(조국을 위하여), 전술 번호, 격파 표시 별 (손으로 칠해 닳은 흰 페인트)
  - 포탑 정면·차체 앞의 도탄 자국 (긁혀 드러난 쇠 + 그을린 테두리), 포방패의 얕은 탄흔
 표시와 흔적은 텍스처 공간이 아니라 실제 3D 위치에서 계산 → 좌우 어느 쪽에서 봐도 글자가 바로 읽힘.
사용: python Tools/bake_is2_paint.py
"""
import os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import bake_tiger_paint as B
from bake_tiger_paint import fbm, vnoise, smooth, S

ROOT = os.path.join(HERE, "..")
PACK = os.path.join(ROOT, "Assets", "WW2 Russian Armed Forces")
OUTDIR = os.path.join(ROOT, "Assets", "Prefab", "tank", "Markings")
rng = np.random.default_rng(1944)

SLOGAN = "За Родину!"
NUMBER = "217"
KILL_STARS = 9
WHITE = np.array([0.80, 0.78, 0.71])


def text_art(text, font_file, px, bold_blur=0.0):
    f = ImageFont.truetype(os.path.join("C:/Windows/Fonts", font_file), px)
    l, t, r, b = f.getbbox(text)
    im = Image.new("L", (r - l + 24, b - t + 24), 0)
    ImageDraw.Draw(im).text((12 - l, 12 - t), text, font=f, fill=255)
    if bold_blur:
        im = im.filter(ImageFilter.GaussianBlur(bold_blur)).point(lambda v: 255 if v > 90 else 0)
    return im.filter(ImageFilter.GaussianBlur(0.8))


def stars_art(n, px=64, cols=5):
    rows = (n + cols - 1) // cols
    im = Image.new("L", (cols * px, rows * px), 0)
    d = ImageDraw.Draw(im)
    for i in range(n):
        cx, cy = (i % cols + 0.5) * px, (i // cols + 0.5) * px
        pts = []
        for k in range(10):
            a = -np.pi / 2 + k * np.pi / 5
            rr = px * (0.42 if k % 2 == 0 else 0.17)
            pts.append((cx + rr * np.cos(a), cy + rr * np.sin(a)))
        d.polygon(pts, fill=255)
    return im.filter(ImageFilter.GaussianBlur(0.7))


def sample(art, u, v):
    a = np.asarray(art, np.float32) / 255
    h, w = a.shape
    ok = (u >= 0) & (u < 1) & (v >= 0) & (v < 1)
    x = np.clip((u * w).astype(int), 0, w - 1)
    y = np.clip(((1 - v) * h).astype(int), 0, h - 1)
    return np.where(ok, a[y, x], 0.0)


def main():
    pos, nrm, tan, bit, part, cover, names = B.bake_geometry(os.path.join(PACK, "Models", "Tanks", "IS_2.fbx"))
    has = part >= 0
    orig = np.asarray(Image.open(os.path.join(PACK, "Textures", "Tanks", "IS_2", "IS_2_AlbedoTransparency_1.png")).convert("RGB"), np.float32) / 255
    P = pos.reshape(-1, 3).astype(np.float64)
    N = nrm.reshape(-1, 3).astype(np.float64)
    hv = has.reshape(-1)
    pname = np.array([""] + list(names))[part.reshape(-1) + 1].astype(str)
    is_turret = np.char.find(pname, "Turret") >= 0
    is_mantlet = np.char.find(pname, "Mantlet") >= 0
    is_hull = np.char.find(pname, "Hull") >= 0
    is_wheel = (np.char.find(pname, "Wheel") >= 0) | (np.char.find(pname, "Roller") >= 0) | (np.char.find(pname, "Sprocket") >= 0) | (np.char.find(pname, "Idler") >= 0)
    x, y, z = P[:, 0], P[:, 1], P[:, 2]
    col = orig.reshape(-1, 3).astype(np.float64).copy()
    lum0 = col @ np.array([0.299, 0.587, 0.114])
    # 원본에 그려진 붉은 별·나무 등은 건드리지 않음
    red = (col[:, 0] > 0.55) & (col[:, 1] < 0.3)
    keep = red | ((col.max(1) - col.min(1)) / np.maximum(col.max(1), 1e-3) > 0.55)

    # ---- 바랜 칠 + 얼룩덜룩한 농담 ----
    top = smooth(0.45, 0.9, N[:, 1])
    fade = np.clip(0.10 + 0.22 * top + 0.20 * (fbm(P * 1.3 + 4.0, 3) - 0.5) * 2, 0, 0.45)[:, None]
    grey = lum0[:, None] * np.array([1.02, 1.03, 0.90])
    faded = (col * 0.55 + grey * 0.45) * 1.22
    col = col * (1 - fade) + faded * fade
    col *= (1 + (fbm(P * 2.6 + 30.0, 3)[:, None] - 0.5) * 0.22)
    # 세로면의 빗물 자국 (가로로는 촘촘, 세로로는 길게)
    vert = smooth(0.7, 0.4, np.abs(N[:, 1]))
    along = x * np.abs(N[:, 2]) + z * np.abs(N[:, 0])
    streak = vnoise(np.stack([along * 26.0, y * 1.2, np.zeros_like(y)], 1)) - 0.5
    col *= (1 + streak[:, None] * 0.16 * vert[:, None])

    # ---- 흰 페인트 표시: 포탑 옆 (좌우 모두 바로 읽히게) ----
    # 원본의 붉은 별 위치를 찾아 그 뒤쪽에 배치
    sel = red & is_turret & hv
    star_z = float(np.median(z[sel])) if sel.sum() > 50 else -1.3
    star_y = float(np.median(y[sel])) if sel.sum() > 50 else 2.0
    print("red star at z=%.2f y=%.2f (%d texels)" % (star_z, star_y, sel.sum()))
    side = is_turret & (np.abs(N[:, 0]) > 0.3) & hv
    sgn = np.sign(x)
    a = np.where(sgn > 0, -z, z)                     # 읽는 방향 좌표 (오른쪽 면은 앞쪽으로, 왼쪽 면은 뒤쪽으로 읽힘)

    def stamp(art, z0, y0, height):
        """z0 = 표시 가운데의 앞뒤 위치(전차 좌표), y0 = 높이, height = 표시 높이(m)"""
        w = height * art.size[0] / art.size[1]
        a0 = np.where(sgn > 0, -z0, z0)
        u = (a - a0) / w + 0.5
        v = (y - y0) / height + 0.5
        return sample(art, u, v) * side

    slogan = text_art(SLOGAN, "segoeprb.ttf", 150)
    number = text_art(NUMBER, "arialbd.ttf", 190, bold_blur=1.5)
    stars = stars_art(KILL_STARS)
    back = star_z + 0.38                                 # 별 뒤쪽에서 시작
    m = np.zeros(len(P))
    m = np.maximum(m, stamp(slogan, back + 0.52, star_y + 0.17, 0.21))
    m = np.maximum(m, stamp(stars, back + 0.30, star_y - 0.13, 0.20))
    m = np.maximum(m, stamp(number, back + 0.98, star_y - 0.10, 0.27))
    wear = smooth(0.30, 0.42, fbm(P * 22.0 + 90.0, 3))   # 닳아서 군데군데 빠진 칠
    m = (m * (0.35 + 0.65 * wear) * 0.92)[:, None]
    col = col * (1 - m) + WHITE * m

    # ---- 페인트 벗겨짐 ----
    chip_n = fbm(P * 26.0 + 77.0, 4) + 0.05 * top
    ct = np.quantile(chip_n[hv], 1 - 0.016)
    chip = smooth(ct, ct + 0.01, chip_n)[:, None]
    core = smooth(ct + 0.03, ct + 0.04, chip_n)[:, None]
    chip_c = np.array([0.27, 0.16, 0.11]) * (1 - core) + np.array([0.20, 0.20, 0.19]) * core
    col = col * (1 - chip) + chip_c * chip

    # ---- 그을음 (뒤쪽 위) ----
    soot = np.clip(smooth(2.2, 3.0, z) * smooth(1.0, 1.4, y) * (0.5 + 0.7 * fbm(P * 3.0 + 5.0, 3)), 0, 0.8)[:, None]
    col *= (1 - soot * 0.75)

    # ---- 먼지·진흙 ----
    dust_col = np.array([0.47, 0.42, 0.31])
    mud_col = np.array([0.20, 0.16, 0.11])
    dn = fbm(P * 2.8 + 23.0, 3)
    dust = np.clip(0.10 + 0.30 * top * smooth(0.35, 0.65, dn) + 0.38 * smooth(1.5, 0.5, y) * (0.4 + dn), 0, 0.7)[:, None]
    col = col * (1 - dust) + dust_col * dust
    mn = fbm(P * np.array([2.5, 6.0, 2.5]) + 9.0, 4)
    low = smooth(1.15, 0.3, y)
    mud = np.clip(low * smooth(0.36, 0.6, mn + low * 0.28), 0, 1)
    mud = np.where(is_wheel, np.clip(mud + 0.3 * smooth(0.4, 0.6, mn), 0, 0.95), mud)[:, None]
    col = col * (1 - mud) + mud_col * mud

    # ---- 도탄 자국: 표면 위의 한 점에서 표면을 따라 긁힌 홈 ----
    up = np.array([0.0, 1.0, 0.0])
    steel = np.array([0.52, 0.51, 0.49])
    burnt = np.array([0.09, 0.08, 0.07])

    def gouges(mask, count, len_range, wid):
        nonlocal col
        idx = np.where(mask & hv)[0]
        if len(idx) == 0:
            return
        for k in rng.choice(idx, size=count, replace=False):
            c, n = P[k], N[k]
            d = np.cross(n, up)
            if np.linalg.norm(d) < 1e-3:
                d = np.array([1.0, 0, 0])
            d /= np.linalg.norm(d)
            ang = np.radians(rng.uniform(-30, 30))
            d = d * np.cos(ang) + np.cross(n, d) * np.sin(ang)       # 대체로 가로, 살짝 비스듬히
            L = rng.uniform(*len_range)
            rel = P - c
            near = (np.abs(rel).max(1) < L + 0.12) & hv
            r = rel[near]
            t = np.clip(r @ d, -L, L)
            dist = np.linalg.norm(r - t[:, None] * d, axis=1)
            w = wid * (0.25 + 0.75 * np.sqrt(np.clip(1 - (t / L) ** 2, 0, 1)))
            halo = smooth(w * 2.6, w, dist)[:, None]
            rim = smooth(w * 1.1, w * 0.8, dist)[:, None]
            core = smooth(w * 0.6, w * 0.4, dist)[:, None]
            cc = col[near]
            cc = cc * (1 - halo * 0.55)                                 # 그을린 둘레
            cc = cc * (1 - rim) + burnt * rim
            shine = steel * (0.75 + 0.5 * vnoise(P[near] * 120.0))[:, None]
            cc = cc * (1 - core) + shine * core
            col[near] = cc

    front_turret = (is_turret | is_mantlet) & (N[:, 2] < -0.45) & (y > 1.75) & (y < 2.4)
    gouges(front_turret, 5, (0.07, 0.16), 0.016)
    gouges(is_turret & (np.abs(N[:, 0]) > 0.6) & (z < star_z - 0.15) & (y > 1.8) & (y < 2.3), 2, (0.08, 0.14), 0.014)
    gouges(is_hull & (z < -2.0) & (y > 1.2) & (N[:, 2] < -0.2), 3, (0.08, 0.18), 0.017)
    gouges(is_hull & (np.abs(N[:, 0]) > 0.6) & (y > 1.25) & (z < 0), 2, (0.06, 0.12), 0.013)
    # 포방패의 얕은 탄흔 (둥근 자국)
    idx = np.where(is_mantlet & (N[:, 2] < -0.5) & hv)[0]
    if len(idx):
        c = P[rng.choice(idx)]
        dist = np.linalg.norm(P - c, axis=1)
        ring = (smooth(0.05, 0.035, dist) * smooth(0.018, 0.03, dist))[:, None]
        pit = smooth(0.026, 0.016, dist)[:, None]
        col = col * (1 - smooth(0.11, 0.04, dist)[:, None] * 0.5)
        col = col * (1 - ring) + steel * ring
        col = col * (1 - pit) + burnt * pit

    out = col.reshape(S, S, 3)
    o = orig
    keepm = keep.reshape(S, S, 1)
    out = np.where(keepm, o * 0.85, out)                                # 붉은 별 등은 살짝만 바래게
    out = np.where(has[..., None], out, o)
    os.makedirs(OUTDIR, exist_ok=True)
    Image.fromarray((np.clip(out, 0, 1) * 255).astype(np.uint8)).save(os.path.join(OUTDIR, "IS2_Veteran_Albedo.png"))
    print("saved")


if __name__ == "__main__":
    main()
