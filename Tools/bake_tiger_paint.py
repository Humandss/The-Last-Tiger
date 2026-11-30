"""
티거 300호 도색 굽기 → Assets/Prefab/tank/Markings/Tiger300_Albedo.png, Tiger300_Normal.png
 1944년 505대대 후기형 티거 느낌의 베테랑 전차:
  - 기본색: 다크옐로(Dunkelgelb), 원본 텍스처의 녹·때·명암은 그대로 살림
  - 3색 위장: 올리브 그린 + 레드 브라운 얼룩 (분무기로 뿌린 부드러운 가장자리)
  - 치메리트(대자기 지뢰 방지 코팅): 차체·포탑의 세로 장갑면에 가로 골 무늬 + 블록 틈 (색 + 노멀맵)
  - 낡은 느낌: 아래쪽 흙·진흙, 윗면 먼지, 모서리 페인트 벗겨짐, 뒤 배기구 그을음
 위장 무늬는 텍스처 공간이 아니라 실제 3D 모양 위에서 계산 → UV 조각이 갈라져도 무늬가 이어짐.
사용: python Tools/bake_tiger_paint.py [--preview]
"""
import os, sys
import numpy as np
from PIL import Image, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.join(HERE, "..")
SRC = os.path.join(ROOT, "Assets", "WW2 Armed Forces Demo")
OUTDIR = os.path.join(ROOT, "Assets", "Prefab", "tank", "Markings")
sys.path.insert(0, HERE)
import fbx_reader

S = 2048
GREEN_COVER, RED_COVER, CHIP_COVER = 0.26, 0.27, 0.014
STRIPE_FREQ, STRIPE_LEN = 3.4, 0.42
FRONT_GREEN = 0.085                                            # 정면 쪽 초록을 늘리는 정도                             # 줄무늬 촘촘함(가로), 길이(작을수록 김)          # 올리브·갈색 위장, 벗겨짐이 차지하는 면적
rng = np.random.default_rng(300)

# ---------------- 3D 노이즈 ----------------
_PERM = rng.permutation(256)
_PERM = np.concatenate([_PERM, _PERM])
_VAL = rng.random(256)


def _h(ix, iy, iz):
    return _VAL[_PERM[_PERM[_PERM[ix & 255] + (iy & 255)] + (iz & 255)]]


def vnoise(p):
    f = np.floor(p).astype(np.int64)
    t = p - f
    t = t * t * (3 - 2 * t)
    x, y, z = f[:, 0], f[:, 1], f[:, 2]
    u, v, w = t[:, 0], t[:, 1], t[:, 2]
    c = lambda a, b, c_: _h(x + a, y + b, z + c_)
    l = lambda a, b, s: a + (b - a) * s
    return l(l(l(c(0, 0, 0), c(1, 0, 0), u), l(c(0, 1, 0), c(1, 1, 0), u), v),
             l(l(c(0, 0, 1), c(1, 0, 1), u), l(c(0, 1, 1), c(1, 1, 1), u), v), w)


def fbm(p, oct=4, lac=2.03, gain=0.5):
    s, a, tot = 0.0, 1.0, 0.0
    for i in range(oct):
        s = s + a * vnoise(p * (lac ** i) + i * 17.31)
        tot += a
        a *= gain
    return s / tot


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


# ---------------- UV 공간에 3D 위치 굽기 ----------------
def bake_geometry(fbx=None):
    meshes = fbx_reader.load_meshes(fbx or os.path.join(SRC, "Models", "Panzer_VI_E.fbx"))
    pos = np.zeros((S, S, 3), np.float32)
    nrm = np.zeros((S, S, 3), np.float32)
    tan = np.zeros((S, S, 3), np.float32)
    bit = np.zeros((S, S, 3), np.float32)
    part = np.full((S, S), -1, np.int16)
    cover = np.zeros((S, S), np.int16)
    names = []
    for pi, (name, P, UV, TP, TU) in enumerate(meshes):
        names.append(name)
        if "Track" in name:
            continue
        for (a, b, c), (ua, ub, uc) in zip(TP, TU):
            p0, p1, p2 = P[a], P[b], P[c]
            t0, t1, t2 = UV[ua] * S, UV[ub] * S, UV[uc] * S
            # 이미지 y는 위가 0 → v 뒤집기
            t0 = np.array([t0[0], S - t0[1]]); t1 = np.array([t1[0], S - t1[1]]); t2 = np.array([t2[0], S - t2[1]])
            n = np.cross(p1 - p0, p2 - p0)
            ln = np.linalg.norm(n)
            if ln < 1e-12:
                continue
            n /= ln
            # 탄젠트 프레임 (dP/du, dP/dv)
            e1, e2 = p1 - p0, p2 - p0
            d1, d2 = (UV[ub] - UV[ua]), (UV[uc] - UV[ua])
            det = d1[0] * d2[1] - d2[0] * d1[1]
            if abs(det) < 1e-14:
                T = np.array([1.0, 0, 0]); B = np.array([0, 1.0, 0])
            else:
                r = 1.0 / det
                T = (e1 * d2[1] - e2 * d1[1]) * r
                B = (e2 * d1[0] - e1 * d2[0]) * r
            x0 = int(max(0, np.floor(min(t0[0], t1[0], t2[0]) - 1)))
            x1 = int(min(S - 1, np.ceil(max(t0[0], t1[0], t2[0]) + 1)))
            y0 = int(max(0, np.floor(min(t0[1], t1[1], t2[1]) - 1)))
            y1 = int(min(S - 1, np.ceil(max(t0[1], t1[1], t2[1]) + 1)))
            if x1 < x0 or y1 < y0:
                continue
            xs, ys = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
            den = (t1[1] - t2[1]) * (t0[0] - t2[0]) + (t2[0] - t1[0]) * (t0[1] - t2[1])
            if abs(den) < 1e-9:
                continue
            w0 = ((t1[1] - t2[1]) * (xs - t2[0]) + (t2[0] - t1[0]) * (ys - t2[1])) / den
            w1 = ((t2[1] - t0[1]) * (xs - t2[0]) + (t0[0] - t2[0]) * (ys - t2[1])) / den
            w2 = 1 - w0 - w1
            eps = -1.2 / max(1.0, np.sqrt(abs(den)))           # 가장자리 한 픽셀 넉넉히 (이음매 틈 방지)
            m = (w0 >= eps) & (w1 >= eps) & (w2 >= eps)
            if not m.any():
                continue
            yy, xx = (ys[m] - 0.5).astype(int), (xs[m] - 0.5).astype(int)
            inside = (w0[m] >= 0) & (w1[m] >= 0) & (w2[m] >= 0)
            cover[yy[inside], xx[inside]] += 1
            pos[yy, xx] = (w0[m, None] * p0 + w1[m, None] * p1 + w2[m, None] * p2)
            nrm[yy, xx] = n
            tan[yy, xx] = T
            bit[yy, xx] = B
            part[yy, xx] = pi
    return pos, nrm, tan, bit, part, cover, names


def main(preview=False):
    pos, nrm, tan, bit, part, cover, names = bake_geometry()
    has = part >= 0
    print("covered texels %.1f%%, overlapped %.1f%%" % (has.mean() * 100, (cover > 1).mean() * 100))

    orig = np.asarray(Image.open(os.path.join(SRC, "Textures", "Panzer_VI_E", "Panzer_VI_E_AlbedoTransparency_1.png")).convert("RGB"), np.float32) / 255
    onorm = np.asarray(Image.open(os.path.join(SRC, "Textures", "Panzer_VI_E", "Panzer_VI_E_Normal.png")).convert("RGB"), np.float32) / 255
    lum = orig @ np.array([0.299, 0.587, 0.114])
    mx, mn = orig.max(-1), orig.min(-1)
    sat = (mx - mn) / np.maximum(mx, 1e-3)

    # 원본의 회색 기준 (바탕 페인트)
    grey_ref = np.median(lum[(sat < 0.12) & (lum > 0.2) & (lum < 0.6)])
    print("grey ref", grey_ref)

    # ------- 칠하지 않고 그대로 둘 곳: 고무 테두리·검은 부분, 하얀 십자, 나무 손잡이 -------
    keep = (lum < 0.13) | ((lum > 0.62) & (sat < 0.15)) | ((sat > 0.35) & (orig[..., 0] > orig[..., 2] + 0.15) & (lum > 0.4))
    keep = keep.astype(np.float32)
    keep = np.asarray(Image.fromarray((keep * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.8)), np.float32) / 255

    P = pos.reshape(-1, 3).astype(np.float64)
    N = nrm.reshape(-1, 3).astype(np.float64)
    pidx = part.reshape(-1)
    pname = np.array([names[i] if i >= 0 else "" for i in range(-1, len(names))])[pidx + 1]
    is_hull = np.char.find(pname.astype(str), "Hull") >= 0
    is_turret = (np.char.find(pname.astype(str), "Turret") >= 0) | (np.char.find(pname.astype(str), "Mantlet") >= 0)
    is_wheel = (np.char.find(pname.astype(str), "Wheel") >= 0) | (np.char.find(pname.astype(str), "Sprocket") >= 0) | (np.char.find(pname.astype(str), "Idler") >= 0)

    # ------- 기본 다크옐로 + 원본 명암·녹 -------
    dunkelgelb = np.array([0.57, 0.53, 0.39])
    shade = (lum / grey_ref)[..., None]
    chroma = orig / np.maximum(lum[..., None], 1e-3)          # 원본 색조 (녹은 붉게)
    tint = 1 + (chroma - 1) * 0.55
    base = dunkelgelb * shade * tint

    # ------- 3색 위장 (3D) -------
    q = P.copy()
    q[:, 0] = np.abs(q[:, 0]) * 0.97 + 0.3 * np.sign(q[:, 0])   # 좌우가 똑같지 않게
    # 사선 줄무늬 (1944년 티거에 흔한 방식: 분무기로 비스듬히 길게 쓸어 올린 초록·갈색 띠)
    #  along = 띠가 흐르는 방향(위·뒤쪽으로 비스듬히), across = 띠를 가로지르는 방향. 띠 방향으로는 길게, 가로로는 촘촘하게
    along = q[:, 1] * 0.75 + q[:, 2] * 0.66
    across = -q[:, 1] * 0.66 + q[:, 2] * 0.75
    across = across + 0.42 * (fbm(q * 0.9 + 9.9, 2) - 0.5) * 2 + 0.12 * (fbm(q * 2.6 + 55.0, 2) - 0.5) * 2   # 손으로 뿌린 듯 휘어짐
    sq = np.stack([q[:, 0] * 0.45, along * STRIPE_LEN, across * STRIPE_FREQ], 1)
    g = fbm(sq + 3.1, 3, gain=0.42)
    r = fbm(sq * np.array([1.0, 1.1, 1.2]) + 41.7, 3, gain=0.42)
    spray = 0.02                                                # 분무 경계 부드러움
    hv = has.reshape(-1)
    gt = np.quantile(g[hv], 1 - GREEN_COVER)                    # 칠할 면적 비율로 기준을 정함
    rt = np.quantile(r[hv], 1 - RED_COVER)
    # 정면(차체 앞쪽)은 초록을 더: 앞에서 보면 바탕색만 넓게 보여 사막 도색 같아서
    frontness = smooth(-1.85, -2.2, P[:, 2])
    g = g + FRONT_GREEN * frontness
    green_m = smooth(gt - spray, gt + spray, g)
    red_m = smooth(rt - spray, rt + spray, r) * (1 - green_m)
    # 분무 경계에 미세한 점 (뿌린 느낌)
    speck = vnoise(P * 140.0)
    green_m = np.clip(green_m + (speck - 0.5) * 0.25 * (green_m * (1 - green_m) * 4), 0, 1)
    red_m = np.clip(red_m + (speck - 0.5) * 0.25 * (red_m * (1 - red_m) * 4), 0, 1)
    # 초록은 한 가지가 아니라 여러 톤: 같은 올리브 도료라도 묽게 탄 정도·덧칠·햇볕 바램에 따라 달라짐
    #  - 짙은 올리브 / 기본 올리브 / 누런 풀색(묽게 뿌린 곳) / 푸른 기 도는 짙은 초록(나중에 덧칠한 곳)
    g_dark = np.array([0.17, 0.23, 0.12])
    g_mid = np.array([0.25, 0.30, 0.16])
    g_light = np.array([0.36, 0.38, 0.20])
    g_blue = np.array([0.18, 0.27, 0.17])
    tone = fbm(q * 1.9 + 71.3, 3)                               # 큰 덩어리의 농담
    tone = (tone - np.quantile(tone[hv], 0.05)) / (np.quantile(tone[hv], 0.95) - np.quantile(tone[hv], 0.05))
    tone = np.clip(tone, 0, 1)[:, None]
    olive = np.where(tone < 0.5, g_dark + (g_mid - g_dark) * (tone * 2), g_mid + (g_light - g_mid) * ((tone - 0.5) * 2))
    over = smooth(0.58, 0.68, fbm(q * 1.3 + 113.0, 3))[:, None] # 덧칠한 구역
    olive = olive * (1 - over * 0.7) + g_blue * over * 0.7
    olive = olive * (1 + (fbm(P * 11.0 + 5.0, 2)[:, None] - 0.5) * 0.18)   # 붓·분무 얼룩
    # 얼룩 둘레로 묽게 번진 초록 안개 (분무기 가장자리)
    haze = smooth(gt - 0.07, gt, g) * (1 - green_m) * (1 - red_m) * 0.35
    brown_tone = fbm(q * 2.3 + 201.0, 3)[:, None]
    brown = np.array([0.30, 0.18, 0.12]) + (np.array([0.40, 0.25, 0.15]) - np.array([0.30, 0.18, 0.12])) * np.clip((brown_tone - 0.35) / 0.3, 0, 1)
    camo = np.where(True, 0, 0)
    base_m = (1 - green_m - red_m)[:, None]
    camo_col = dunkelgelb * base_m * (1 - haze[:, None]) + g_light * base_m * haze[:, None] + olive * green_m[:, None] + brown * red_m[:, None]
    camo_col = camo_col.reshape(S, S, 3) / dunkelgelb
    col = base * camo_col

    # ------- 치메리트: 차체·포탑 세로면, 가로 골 + 블록 -------
    vertical = smooth(0.62, 0.45, np.abs(N[:, 1]))              # 세로면일수록 1
    y = P[:, 1]
    zim_zone = (is_hull & (y > 0.95) & (y < 1.86)) | (is_turret & ~(np.char.find(pname.astype(str), "Mantlet") >= 0) & (y > 1.85) & (y < 2.62))
    zim = (vertical * zim_zone).astype(np.float64)
    # 표면 가로 방향 좌표: 위쪽과 법선에 수직인 방향
    up = np.array([0, 1.0, 0])
    hor = np.cross(up, N)
    hn = np.linalg.norm(hor, axis=1, keepdims=True)
    hor = hor / np.maximum(hn, 1e-6)
    # 블록마다 살짝 다른 골 (손으로 바른 느낌)
    along = (P * hor).sum(1) if False else (P[:, 0] * np.abs(N[:, 2]) + P[:, 2] * np.abs(N[:, 0]))
    block = np.floor(along / 0.16)
    jitter = _h(block.astype(np.int64), np.floor(y / 0.5).astype(np.int64), 7) * 0.012
    ridge_y = (y + jitter) / 0.034
    ph = ridge_y - np.floor(ridge_y)
    ridge = np.abs(ph - 0.5) * 2                                # 골 단면 (0=골 바닥, 1=마루)
    gapx = along / 0.16 - block
    gap = smooth(0.0, 0.08, gapx) * smooth(1.0, 0.92, gapx)     # 블록 사이 홈
    rough = vnoise(P * 60.0)
    zshade = (0.74 + 0.30 * ridge ** 0.7 + 0.10 * (rough - 0.5)) * (0.70 + 0.30 * gap)
    zshade = 1 + (zshade - 1) * zim
    col = col * zshade.reshape(S, S, 1)

    # ------- 먼지·흙·진흙 -------
    dust_col = np.array([0.62, 0.55, 0.43])
    mud_col = np.array([0.24, 0.19, 0.13])
    low = smooth(1.25, 0.35, y)                                 # 아래로 갈수록
    mud_n = fbm(P * np.array([2.5, 6.0, 2.5]) + 9.0, 4)
    mud = np.clip(low * smooth(0.35, 0.6, mud_n + low * 0.25), 0, 1)
    mud = np.where(is_wheel, np.clip(mud + 0.25 * smooth(0.4, 0.6, mud_n), 0, 0.95), mud)
    top = smooth(0.55, 0.9, N[:, 1])
    dust_n = fbm(P * 3.0 + 23.0, 3)
    dust = np.clip(top * 0.45 * smooth(0.35, 0.7, dust_n) + 0.18 * smooth(1.6, 0.6, y) * dust_n, 0, 0.6)
    col = col * (1 - dust.reshape(S, S, 1)) + dust_col * dust.reshape(S, S, 1)
    col = col * (1 - mud.reshape(S, S, 1)) + mud_col * mud.reshape(S, S, 1) * shade

    # ------- 페인트 벗겨짐 (위쪽·모서리 근처에 더) -------
    chip_n = fbm(P * 24.0 + 77.0, 4) + 0.06 * top - 0.04 * zim
    ct = np.quantile(chip_n[has.reshape(-1)], 1 - CHIP_COVER)
    chip_bias = 0.0
    chip = smooth(ct, ct + 0.01, chip_n) * (1 - mud)
    primer = np.array([0.36, 0.20, 0.15])                       # 붉은 방청 도료
    steel = np.array([0.22, 0.22, 0.21])
    chip_core = smooth(ct + 0.03, ct + 0.04, chip_n)
    chip_c = primer * (1 - chip_core)[:, None] + steel * chip_core[:, None]
    chip = (chip * (1 - zim * 0.6)).reshape(S, S, 1)
    col = col * (1 - chip) + chip_c.reshape(S, S, 3) * shade * chip

    # ------- 배기구 그을음 (뒤판 위쪽 가운데) -------
    rear = smooth(2.6, 3.2, P[:, 2]) * smooth(0.3, 0.8, N[:, 2])
    soot_n = fbm(P * np.array([4, 2, 4]) + 5.0, 3)
    soot = np.clip(rear * smooth(1.1, 1.8, y) * smooth(1.2, 0.2, np.abs(np.abs(P[:, 0]) - 0.45)) * (0.6 + 0.6 * soot_n), 0, 0.85)
    col = col * (1 - soot.reshape(S, S, 1) * 0.8)

    # 칠 안 하는 곳은 원본 그대로, 메시가 안 쓰는 곳은 바탕색
    col = np.where(has[..., None], col, base)
    col = col * (1 - keep[..., None]) + orig * keep[..., None]
    out = (np.clip(col, 0, 1) * 255).astype(np.uint8)
    os.makedirs(OUTDIR, exist_ok=True)
    Image.fromarray(out).save(os.path.join(OUTDIR, "Tiger300_Albedo.png"))

    # ------- 노멀맵: 치메리트 골을 원본 노멀에 더함 -------
    # 골 높이 h(y) 기울기 → 세로 방향(위쪽)으로 기울어진 법선. 탄젠트 공간으로 투영
    dh = np.where(ph < 0.5, 1.0, -1.0) * 2.2 * zim               # 마루로 올라가는/내려가는 기울기
    upS = up - N * N[:, 1:2]                                    # 표면 위 '위쪽'
    upS = upS / np.maximum(np.linalg.norm(upS, axis=1, keepdims=True), 1e-6)
    T = tan.reshape(-1, 3).astype(np.float64); B = bit.reshape(-1, 3).astype(np.float64)
    T = T / np.maximum(np.linalg.norm(T, axis=1, keepdims=True), 1e-9)
    B = B / np.maximum(np.linalg.norm(B, axis=1, keepdims=True), 1e-9)
    nx = -(upS * T).sum(1) * dh * 0.25
    ny = -(upS * B).sum(1) * dh * 0.25
    gapd = (smooth(0.0, 0.08, gapx) - smooth(1.0, 0.92, gapx)) * zim * 0.5
    nx += -(hor * T).sum(1) * gapd * 0.0
    on = onorm * 2 - 1
    add = np.stack([nx, ny], -1).reshape(S, S, 2)
    add = np.where(has[..., None], add, 0)
    nn = on.copy()
    nn[..., 0] += add[..., 0]; nn[..., 1] += add[..., 1]
    nn = nn / np.linalg.norm(nn, axis=-1, keepdims=True)
    Image.fromarray(((nn * 0.5 + 0.5) * 255).clip(0, 255).astype(np.uint8)).save(os.path.join(OUTDIR, "Tiger300_Normal.png"))
    print("saved")
    if preview:
        np.savez_compressed(os.path.join(os.environ.get("TLT_SCRATCH", "."), "tiger_bake.npz"), col=out)


if __name__ == "__main__":
    main("--preview" in sys.argv)
