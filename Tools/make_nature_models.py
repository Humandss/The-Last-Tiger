"""
1944년 여름 벨라루스 전장 꾸미기 모델 (OBJ + MTL) → Assets/Map/Models  (make_village_models.py의 Mesh를 씀)
 - Birch1~3     : 자작나무 (흰 줄기에 검은 무늬, 위로 갈수록 가늘고, 늘어진 성긴 잎 덩어리)
 - BurntTree1~2 : 포격에 탄 나무 (검게 그을린 줄기, 부러진 꼭대기, 잘린 가지)
 - Stump        : 불탄 그루터기
 - Reeds        : 갈대 덤불 (가는 잎 + 부들 이삭)
 - Haystack     : 큰 건초더미 (가운데 장대)
 - Fence        : 통나무 울타리 한 칸 (4m)
 - Bridge       : 개울을 건너는 나무다리 (12m, 폭 4.4m, 교각·난간)
 - FlowerY/W/V  : 들꽃 한 무더기 (노랑·하양·보라)
 - RyePatch     : 호밀밭 한 칸 (12m, 키 1m, 이삭 끝이 들쭉날쭉)
 - IL2Fly       : 날아가는 Il-2 지상공격기 (하늘 연출용)
실행: python Tools/make_nature_models.py   (미리보기: Tools/preview_nature.png)
"""
import math, os, random, sys
sys.path.insert(0, os.path.dirname(__file__))
import make_village_models as V
from make_village_models import Mesh, rot, add, preview

V.COLORS.update({
    "Map_Leaf": (0.33, 0.45, 0.20), "Map_LeafDark": (0.24, 0.35, 0.16), "Map_Reed": (0.47, 0.50, 0.27),
    "Map_Cattail": (0.30, 0.20, 0.12), "Map_FlowerY": (0.85, 0.72, 0.18), "Map_FlowerW": (0.88, 0.87, 0.82),
    "Map_FlowerV": (0.48, 0.36, 0.62), "Map_Rye": (0.66, 0.57, 0.31), "Map_SkyBlue": (0.55, 0.62, 0.66),
})


def ellipsoid(m, mat, c, rx, ry, n=6):
    prof = [(0.0, -ry), (rx * 0.7, -ry * 0.7), (rx, 0.0), (rx * 0.7, ry * 0.7), (0.0, ry)]
    m.lathe(mat, c, prof, n=n)


def birch(variant):
    rnd = random.Random(100 + variant)
    m = Mesh()
    H = [11.5, 13.5, 9.5][variant]
    m.lathe("Map_Birch", (0, 0, 0), [(0.0, 0.0), (0.19, 0.0), (0.16, H * 0.3), (0.11, H * 0.6), (0.06, H * 0.85), (0.0, H)], n=7)
    for _ in range(14):                                     # 껍질의 검은 가로 무늬
        y = rnd.uniform(0.4, H * 0.75)
        r = 0.19 - 0.15 * y / H
        a = rnd.uniform(0, 360)
        p = rot((r, y, 0), 0, a, 0)
        m.box("Map_Iron", p, (0.05, 0.04, r * 0.9), ry=a)
    for i in range(rnd.randint(7, 9)):                      # 성긴 잎 덩어리 + 가지
        t = rnd.uniform(0.5, 0.95)
        a = rnd.uniform(0, 360)
        off = rnd.uniform(0.4, 1.6) * (1.2 - t)
        c = rot((off, H * t, 0), 0, a, 0)
        rx = rnd.uniform(1.0, 1.9) * (1.25 - t * 0.5)
        ellipsoid(m, "Map_Leaf" if i % 3 else "Map_LeafDark", c, rx, rx * 1.35)
        base = (0, H * t - 0.8, 0)
        mid = ((base[0] + c[0]) / 2, (base[1] + c[1]) / 2, (base[2] + c[2]) / 2)
        L = math.dist(base, c)
        if L > 0.3:
            ang_y = math.degrees(math.atan2(c[0], c[2])) if abs(c[0]) + abs(c[2]) > 1e-3 else 0
            m.box("Map_Birch", mid, (0.06, 0.06, L), ry=ang_y, rx=-math.degrees(math.atan2(c[1] - base[1], math.hypot(c[0], c[2]))))
    return m


def burnt_tree(variant):
    rnd = random.Random(200 + variant)
    m = Mesh()
    H = [6.5, 8.0][variant]
    m.lathe("Map_Charred", (0, 0, 0), [(0.0, 0.0), (0.26, 0.0), (0.22, H * 0.4), (0.15, H * 0.8), (0.08, H)], n=7)
    m.box("Map_Charred", (0.05, H + 0.35, 0), (0.08, 0.8, 0.1), rz=14, rx=-8)        # 부러진 꼭대기의 쪼개진 끝
    for _ in range(rnd.randint(3, 5)):                                                 # 잘린 가지
        y = rnd.uniform(H * 0.35, H * 0.9)
        a = rnd.uniform(0, 360)
        L = rnd.uniform(0.6, 1.8)
        c = rot((L * 0.5 + 0.1, y + L * 0.3, 0), 0, a, 0)
        m.box("Map_Charred", c, (L, 0.09, 0.09), ry=a, rz=rnd.uniform(25, 45))
    return m


def stump():
    m = Mesh()
    m.lathe("Map_Charred", (0, 0, 0), [(0.0, 0.0), (0.34, 0.0), (0.3, 0.55), (0.24, 0.8), (0.0, 0.82)], n=8)
    m.box("Map_Charred", (0.1, 1.0, 0.05), (0.09, 0.5, 0.12), rz=-10)
    m.box("Map_Charred", (-0.12, 0.92, -0.04), (0.08, 0.3, 0.1), rz=12)
    return m


def reeds(seed=0):
    rnd = random.Random(300 + seed)
    m = Mesh()
    for _ in range(18):
        x, z = rnd.uniform(-0.6, 0.6), rnd.uniform(-0.6, 0.6)
        h = rnd.uniform(1.1, 2.0)
        m.box("Map_Reed", (x, h / 2, z), (0.035, h, 0.012), ry=rnd.uniform(0, 180), rx=rnd.uniform(-12, 12), rz=rnd.uniform(-12, 12))
    for _ in range(5):                                       # 부들 이삭
        x, z = rnd.uniform(-0.5, 0.5), rnd.uniform(-0.5, 0.5)
        h = rnd.uniform(1.4, 2.1)
        m.cylinder("Map_Reed", (x, 0, z), 0.012, h, n=4)
        m.cylinder("Map_Cattail", (x, h - 0.05, z), 0.035, 0.22, n=6)
    return m


def haystack():
    m = Mesh()
    m.lathe("Map_Hay", (0, 0, 0), [(0.0, 0.0), (2.2, 0.0), (2.35, 0.8), (2.05, 2.0), (1.25, 3.2), (0.35, 3.9), (0.0, 4.0)], n=10)
    m.cylinder("Map_Wood", (0, 3.6, 0), 0.06, 1.2, n=5)
    return m


def fence():
    m = Mesh()
    for x in (-2.0, 0.0, 2.0):
        m.cylinder("Map_Wood", (x, 0, 0), 0.06, 1.35, n=5)
    m.box("Map_Wood", (0, 0.55, 0.06), (4.1, 0.08, 0.06), rz=1.5)
    m.box("Map_Wood", (0, 1.05, 0.06), (4.1, 0.08, 0.06), rz=-1.0)
    return m


def bridge():
    m = Mesh()
    deck_y = 1.2
    z = -6.0
    while z < 6.0:                                            # 판자 (조금씩 어긋나게)
        m.box("Map_Plank", (((z * 7) % 3 - 1) * 0.03, deck_y, z + 0.16), (4.4, 0.1, 0.3))
        z += 0.34
    for x in (-1.5, 0.0, 1.5):                                # 받침 통나무
        m.cylinder("Map_Wood", (x, deck_y - 0.2, -6.2), 0.16, 12.4, n=6, rx=90)
    for zz in (-3.0, 3.0):                                    # 교각
        for x in (-1.9, -0.6, 0.6, 1.9):
            m.cylinder("Map_Wood", (x, -1.2, zz), 0.14, deck_y + 1.0, n=6)
        m.box("Map_Wood", (0, deck_y - 0.45, zz), (4.6, 0.22, 0.22))
    for sx in (-1, 1):                                        # 난간
        for zz in (-5.8, -2.9, 0.0, 2.9, 5.8):
            m.box("Map_Wood", (sx * 2.15, deck_y + 0.55, zz), (0.1, 1.0, 0.1))
        m.box("Map_Wood", (sx * 2.15, deck_y + 1.0, 0), (0.08, 0.08, 11.8))
    for zz in (-6.6, 6.6):                                    # 양쪽 끝 흙 둔덕(경사)
        m.convex("Map_Dirt", [(-2.4, 0, zz), (2.4, 0, zz), (-2.4, deck_y, zz * 0.92), (2.4, deck_y, zz * 0.92),
                              (-2.4, 0, zz * 0.92), (2.4, 0, zz * 0.92)],
                 [(0, 1, 3, 2), (4, 5, 3, 2), (0, 1, 5, 4), (0, 2, 4), (1, 3, 5)])
    return m


def flowers(mat, seed):
    rnd = random.Random(400 + seed)
    m = Mesh()
    for _ in range(16):
        x, z = rnd.uniform(-0.75, 0.75), rnd.uniform(-0.75, 0.75)
        h = rnd.uniform(0.2, 0.45)
        m.box("Map_Leaf", (x, h / 2, z), (0.015, h, 0.015))
        m.box(mat if rnd.random() < 0.85 else "Map_FlowerW", (x, h, z), (0.09, 0.03, 0.09), ry=rnd.uniform(0, 90))
    return m


def rye_patch(seed=0):
    """12m 호밀밭 한 칸: 높이가 들쭉날쭉한 윗면 + 옆면"""
    rnd = random.Random(500 + seed)
    m = Mesh()
    N, S = 6, 12.0
    hgt = [[1.0 + rnd.uniform(-0.12, 0.12) for _ in range(N + 1)] for _ in range(N + 1)]
    def P(i, j, top=True):
        return (-S / 2 + S * i / N, hgt[i][j] if top else 0.0, -S / 2 + S * j / N)
    for i in range(N):
        for j in range(N):
            a, b, c, d = P(i, j), P(i + 1, j), P(i + 1, j + 1), P(i, j + 1)
            m.tris.append(("Map_Rye", (a, b, c))); m.tris.append(("Map_Rye", (a, c, d)))
    for k in range(N):   # 옆면 4개 (밖을 보게)
        for (p0, p1) in (((k, 0), (k + 1, 0)), ((N, k), (N, k + 1)), ((k + 1, N), (k, N)), ((0, k + 1), (0, k))):
            a, b = P(*p0), P(*p1)
            a0, b0 = P(*p0, top=False), P(*p1, top=False)
            m.tris.append(("Map_Rye", (a0, a, b))); m.tris.append(("Map_Rye", (a0, b, b0)))
    return m


def il2_flying():
    """Il-2 (길이 11.6m, 날개폭 14.6m). +z = 기수"""
    m = Mesh()
    G = "Map_VVS"
    # 동체: 축(y)을 따라 깎은 회전체를 눕혀 z축으로
    body = Mesh()
    body.lathe(G, (0, 0, 0), [(0.0, -5.6), (0.45, -5.2), (0.7, -2.0), (0.85, 0.5), (0.8, 2.6), (0.6, 4.4), (0.32, 5.5), (0.0, 5.8)], n=8)
    for mat, (a, b, c) in body.tris:
        m.tris.append((mat, tuple((p[0], p[2], p[1]) for p in (a, c, b))))
    m.box(G, (0, -0.35, 0.6), (14.6, 0.22, 2.1))                             # 날개 (낮은 날개)
    m.box("Map_SkyBlue", (0, -0.47, 0.6), (14.4, 0.02, 2.0))                  # 날개 아랫면
    m.box(G, (0, 0.15, -5.0), (4.2, 0.14, 1.1))                               # 수평 꼬리날개
    m.box(G, (0, 0.9, -5.1), (0.14, 1.6, 1.2))                                # 수직 꼬리날개
    m.box("Map_Glass", (0, 0.85, 0.2), (0.75, 0.45, 1.9))                     # 조종석 캐노피
    m.cylinder("Map_Iron", (0, 0, 5.75), 0.18, 0.4, n=6, rx=90)              # 스피너
    for k in range(3):                                                        # 프로펠러 날 3개
        m.box("Map_Iron", rot((0, 0.8, 0), 0, 0, k * 120 + 15) if False else (0.8 * math.sin(math.radians(k * 120 + 15)), 0.8 * math.cos(math.radians(k * 120 + 15)), 5.95),
              (0.16, 1.6, 0.04), rz=-(k * 120 + 15))
    for sx in (-1, 1):
        m.box(G, (sx * 2.1, -0.9, 1.2), (0.45, 0.55, 1.6))                    # 바퀴 덮개(나셀)
    m.tris = [(mt, tri) for mt, tri in m.tris]
    return m


if __name__ == "__main__":
    items = [(lambda: birch(0), "Birch1"), (lambda: birch(1), "Birch2"), (lambda: birch(2), "Birch3"),
             (lambda: burnt_tree(0), "BurntTree1"), (lambda: burnt_tree(1), "BurntTree2"), (stump, "Stump"),
             (lambda: reeds(0), "Reeds"), (haystack, "Haystack"), (fence, "Fence"), (bridge, "Bridge"),
             (lambda: flowers("Map_FlowerY", 0), "FlowerY"), (lambda: flowers("Map_FlowerW", 1), "FlowerW"),
             (lambda: flowers("Map_FlowerV", 2), "FlowerV"), (lambda: rye_patch(0), "RyePatch"), (il2_flying, "IL2Fly")]
    tiles = []
    for fn, name in items:
        mm = fn()
        mm.write(name)
        preview(mm, name, yaw=35, pitch=20, size=360)
        tiles.append(name)
    try:
        from PIL import Image
        here = os.path.dirname(__file__)
        cols = 5; rows = (len(tiles) + cols - 1) // cols
        sheet = Image.new("RGB", (cols * 360, rows * 360), (150, 165, 175))
        for i, n in enumerate(tiles):
            p = os.path.join(here, f"preview_{n}.png")
            sheet.paste(Image.open(p), ((i % cols) * 360, (i // cols) * 360))
            os.remove(p)
        sheet.save(os.path.join(here, "preview_nature.png"))
    except ImportError:
        pass
