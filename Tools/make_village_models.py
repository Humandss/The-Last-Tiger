"""
마을 랜드마크 로우폴리 모델 생성기 (OBJ + MTL) → Assets/Map/Models
 - Church.obj  : 벨라루스 시골 목조 정교회 성당 (통나무 본당·제단부·종탑, 양파 돔 2개, 십자가)
 - Windmill.obj: 목조 기둥 풍차 (기둥 다리 위 오두막, 박공지붕, 날개 4장, 꼬리 장대)
재질 이름(usemtl)은 BattlefieldDressingBuilder가 같은 이름의 Map_* 재질로 바꿔 끼움.
실행: python Tools/make_village_models.py   (미리보기 PNG도 Tools/preview_*.png로 저장)
"""
import math, os

OUT = os.path.join(os.path.dirname(__file__), "..", "Assets", "Map", "Models")

COLORS = {  # 미리보기·MTL용 색 (게임에서는 Map_* 재질로 바뀜)
    "Map_Wood": (0.40, 0.31, 0.21), "Map_Plank": (0.45, 0.38, 0.28), "Map_Roof": (0.30, 0.28, 0.24),
    "Map_Dome": (0.30, 0.36, 0.32), "Map_Iron": (0.12, 0.12, 0.12), "Map_Glass": (0.06, 0.07, 0.08),
    "Map_Frame": (0.78, 0.76, 0.68), "Map_Brick": (0.42, 0.22, 0.17), "Map_Sail": (0.62, 0.58, 0.50),
    "Map_Rust": (0.27, 0.15, 0.10), "Map_Sand": (0.46, 0.41, 0.29), "Map_Drum": (0.20, 0.23, 0.18),
    "Map_Birch": (0.82, 0.80, 0.74), "Map_Helmet": (0.22, 0.25, 0.22), "Map_Plaster": (0.62, 0.58, 0.50),
    "Map_Dirt": (0.24, 0.19, 0.13), "Map_Charred": (0.09, 0.08, 0.07),
    "Map_Dunkelgelb": (0.50, 0.44, 0.29), "Map_Tire": (0.07, 0.07, 0.07), "Map_Canvas": (0.35, 0.35, 0.26),
    "Map_Ballast": (0.33, 0.31, 0.29), "Map_Wagon": (0.36, 0.20, 0.16), "Map_VVS": (0.24, 0.30, 0.20),
    "Map_Red": (0.60, 0.08, 0.06), "Map_Hay": (0.58, 0.49, 0.27),
}


class Mesh:
    def __init__(self):
        self.tris = []  # (material, (p0, p1, p2))

    # 볼록한 도형: 면이 바깥을 보도록 중심 기준으로 방향을 맞춤
    def convex(self, mat, verts, faces):
        cx = [sum(v[i] for v in verts) / len(verts) for i in range(3)]
        for f in faces:
            pts = [verts[i] for i in f]
            n = cross(sub(pts[1], pts[0]), sub(pts[2], pts[0]))
            fc = [sum(p[i] for p in pts) / len(pts) for i in range(3)]
            if dot(n, sub(fc, cx)) < 0:
                pts = pts[::-1]
            for k in range(1, len(pts) - 1):
                self.tris.append((mat, (pts[0], pts[k], pts[k + 1])))

    def box(self, mat, c, size, ry=0.0, rx=0.0, rz=0.0):
        sx, sy, sz = [s / 2 for s in size]
        v = [(x, y, z) for x in (-sx, sx) for y in (-sy, sy) for z in (-sz, sz)]
        v = [add(rot(p, rx, ry, rz), c) for p in v]
        f = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
        self.convex(mat, v, f)

    def gable(self, mat, c, w, d, h, ry=0.0):
        """박공지붕 덩어리: x 방향 길이 w, 밑변 폭 d, 높이 h (용마루가 x 방향)"""
        hw, hd = w / 2, d / 2
        v = [(-hw, 0, -hd), (-hw, 0, hd), (-hw, h, 0), (hw, 0, -hd), (hw, 0, hd), (hw, h, 0)]
        v = [add(rot(p, 0, ry, 0), c) for p in v]
        self.convex(mat, v, [(0, 1, 2), (3, 5, 4), (0, 3, 4, 1), (1, 4, 5, 2), (0, 2, 5, 3)])

    def roof_slabs(self, mat, c, w, d, h, t=0.15, overhang=0.5, ry=0.0):
        """처마가 튀어나온 판자 박공지붕 (두 장)"""
        half = d / 2 + overhang
        pitch = math.atan2(h, d / 2)
        slope = half / math.cos(pitch)
        for s in (1, -1):
            cc = add(c, rot((0, h / 2 - overhang * math.tan(pitch) / 2 + t / 2, s * half / 2), 0, ry, 0))
            self.box(mat, cc, (w + 2 * overhang, t, slope), ry=ry, rx=s * math.degrees(pitch))

    def pyramid(self, mat, c, w, d, h):
        hw, hd = w / 2, d / 2
        v = [(-hw, 0, -hd), (hw, 0, -hd), (hw, 0, hd), (-hw, 0, hd), (0, h, 0)]
        v = [add(p, c) for p in v]
        self.convex(mat, v, [(0, 1, 2, 3), (0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)])

    def cylinder(self, mat, c, r, h, n=8, rz=0.0, rx=0.0):
        v = []
        for y in (0, h):
            for i in range(n):
                a = 2 * math.pi * (i + 0.5) / n
                v.append(add(rot((r * math.cos(a), y, r * math.sin(a)), rx, 0, rz), c))
        f = [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]
        self.convex(mat, v, f)

    def lathe(self, mat, c, profile, n=12):
        """회전체 (양파 돔). profile = [(반지름, 높이)] 아래에서 위로. 면은 축에서 바깥쪽을 보게"""
        rings = []
        for r, y in profile:
            rings.append([(c[0] + r * math.cos(2 * math.pi * i / n), c[1] + y, c[2] + r * math.sin(2 * math.pi * i / n)) for i in range(n)])
        for a in range(len(rings) - 1):
            for i in range(n):
                j = (i + 1) % n
                quad = [rings[a][i], rings[a][j], rings[a + 1][j], rings[a + 1][i]]
                fc = [sum(p[k] for p in quad) / 4 for k in range(3)]
                out = (fc[0] - c[0], 0, fc[2] - c[2])
                if profile[a][0] + profile[a + 1][0] < 1e-4:
                    out = (0, 1, 0)
                nrm = cross(sub(quad[1], quad[0]), sub(quad[2], quad[0]))
                if dot(nrm, out) < 0:
                    quad = quad[::-1]
                for k in (1, 2):
                    if dist(quad[0], quad[k]) > 1e-6 and dist(quad[k], quad[k + 1]) > 1e-6:
                        self.tris.append((mat, (quad[0], quad[k], quad[k + 1])))

    def cross_(self, mat, c, h=1.6, w=0.9):
        self.box(mat, add(c, (0, h / 2, 0)), (0.12, h, 0.12))
        self.box(mat, add(c, (0, h * 0.68, 0)), (w, 0.1, 0.1))
        self.box(mat, add(c, (0, h * 0.35, 0)), (w * 0.6, 0.08, 0.08), rz=-18)

    def write(self, name):
        os.makedirs(OUT, exist_ok=True)
        mats = sorted({m for m, _ in self.tris})
        with open(os.path.join(OUT, name + ".mtl"), "w") as f:
            for m in mats:
                r, g, b = COLORS.get(m, (0.5, 0.5, 0.5))
                f.write(f"newmtl {m}\nKd {r:.3f} {g:.3f} {b:.3f}\nKa 0 0 0\nKs 0 0 0\n\n")
        lines = [f"# {name} — generated by Tools/make_village_models.py", f"mtllib {name}.mtl", f"o {name}"]
        vi = 1
        for m in mats:
            lines.append(f"usemtl {m}")
            for mm, (a, b, c) in self.tris:
                if mm != m:
                    continue
                n = norm(cross(sub(b, a), sub(c, a)))
                for p in (a, b, c):
                    lines.append(f"v {p[0]:.4f} {p[1]:.4f} {p[2]:.4f}")
                lines.append(f"vn {n[0]:.4f} {n[1]:.4f} {n[2]:.4f}")
                ni = (vi + 2) // 3
                lines.append(f"f {vi}//{ni} {vi + 1}//{ni} {vi + 2}//{ni}")
                vi += 3
        with open(os.path.join(OUT, name + ".obj"), "w") as f:
            f.write("\n".join(lines) + "\n")
        print(name, len(self.tris), "triangles")


# ── 벡터 ─────────────────────────────────────────
def add(a, b): return (a[0] + b[0], a[1] + b[1], a[2] + b[2])
def sub(a, b): return (a[0] - b[0], a[1] - b[1], a[2] - b[2])
def dot(a, b): return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
def cross(a, b): return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])
def dist(a, b): return math.sqrt(dot(sub(a, b), sub(a, b)))
def norm(a):
    l = math.sqrt(dot(a, a)) or 1.0
    return (a[0] / l, a[1] / l, a[2] / l)
def rot(p, rx, ry, rz):
    x, y, z = p
    a = math.radians(rz); x, y = x * math.cos(a) - y * math.sin(a), x * math.sin(a) + y * math.cos(a)
    a = math.radians(rx); y, z = y * math.cos(a) - z * math.sin(a), y * math.sin(a) + z * math.cos(a)
    a = math.radians(ry); x, z = x * math.cos(a) + z * math.sin(a), -x * math.sin(a) + z * math.cos(a)
    return (x, y, z)


ONION = [(0.0, 0.0), (0.55, 0.0), (0.95, 0.35), (1.15, 0.8), (1.05, 1.3), (0.7, 1.75), (0.3, 2.1), (0.12, 2.4), (0.0, 2.55)]


def onion(m, c, scale):
    m.lathe("Map_Dome", c, [(r * scale, y * scale) for r, y in ONION], n=14)


def church():
    m = Mesh()
    # 본당 (길이 z 방향 11m, 폭 7m, 벽 높이 5.5m) — 통나무 줄무늬는 얇은 띠로
    m.box("Map_Wood", (0, 2.75, 0), (7, 5.5, 11))
    for k in range(1, 11):
        y = k * 0.5
        m.box("Map_Plank", (0, y, 0), (7.08, 0.05, 11.08))
    m.box("Map_Brick", (0, 0.3, 0), (7.4, 0.6, 11.4))                      # 주춧돌
    m.gable("Map_Roof", (0, 5.5, 0), 11.6, 8.2, 3.4, ry=90)               # 용마루가 z 방향
    # 지붕 가운데 팔각 드럼 + 큰 양파 돔 + 십자가
    m.cylinder("Map_Plank", (0, 7.8, 0), 1.25, 2.4, n=8)
    m.cylinder("Map_Roof", (0, 10.2, 0), 1.45, 0.25, n=8)
    onion(m, (0, 10.45, 0), 1.25)
    m.cross_("Map_Iron", (0, 13.6, 0), h=2.0, w=1.1)
    # 제단부 (뒤, 낮은 오각 대신 상자 + 박공)
    m.box("Map_Wood", (0, 2.2, -7.4), (5, 4.4, 3.8))
    m.gable("Map_Roof", (0, 4.4, -7.4), 4.4, 5.8, 2.2, ry=90)
    # 종탑 (앞): 4층으로 좁아짐 → 천막 지붕 → 작은 양파 돔
    m.box("Map_Wood", (0, 3.5, 7.6), (4.4, 7, 4.2))
    m.box("Map_Plank", (0, 8.0, 7.6), (3.6, 2.0, 3.6))
    for sx in (-1, 1):                                                     # 종 매다는 곳 기둥 사이 빈칸 느낌
        m.box("Map_Iron", (sx * 1.81, 8.1, 7.6), (0.02, 1.2, 1.6))
        m.box("Map_Iron", (0, 8.1, 7.6 + sx * 1.81), (1.6, 1.2, 0.02))
    m.pyramid("Map_Roof", (0, 9.0, 7.6), 4.4, 4.4, 3.6)
    m.cylinder("Map_Plank", (0, 12.2, 7.6), 0.45, 0.9, n=8)
    onion(m, (0, 13.1, 7.6), 0.55)
    m.cross_("Map_Iron", (0, 14.45, 7.6), h=1.3, w=0.8)
    # 현관 지붕
    m.box("Map_Plank", (0, 1.4, 10.6), (2.6, 2.8, 1.8))
    m.gable("Map_Roof", (0, 2.8, 10.6), 2.2, 3.2, 1.2, ry=90)
    # 창문 (본당 양옆 3개씩, 종탑 앞 1개) + 하얀 창틀
    for side in (-1, 1):
        for z in (-3.0, 0.0, 3.0):
            m.box("Map_Frame", (side * 3.52, 3.0, z), (0.06, 1.7, 1.15))
            m.box("Map_Glass", (side * 3.56, 3.0, z), (0.05, 1.4, 0.85))
    m.box("Map_Frame", (0, 5.2, 9.72), (1.0, 1.4, 0.06))
    m.box("Map_Glass", (0, 5.2, 9.76), (0.75, 1.15, 0.05))
    m.box("Map_Glass", (0, 1.2, 11.52), (1.3, 2.2, 0.05))                 # 출입문
    m.write("Church")
    return m


def windmill():
    m = Mesh()
    # 기둥 다리 (엇갈린 받침) + 중심 기둥
    for a in (45, 135, 225, 315):
        ra = math.radians(a)
        m.box("Map_Wood", (1.4 * math.cos(ra), 1.0, 1.4 * math.sin(ra)), (0.25, 2.6, 0.25), ry=-a, rz=0, rx=0)
    m.box("Map_Wood", (0, 2.2, 0), (0.5, 4.4, 0.5))
    m.box("Map_Plank", (0, 2.3, 0), (3.6, 0.2, 0.3))
    m.box("Map_Plank", (0, 2.3, 0), (0.3, 0.2, 3.6))
    # 오두막 몸체 (판자) + 판자 띠
    m.box("Map_Plank", (0, 6.6, 0), (3.6, 4.4, 4.6))
    for k in range(9):
        m.box("Map_Wood", (0, 4.6 + k * 0.5, 0), (3.66, 0.05, 4.66))
    m.roof_slabs("Map_Roof", (0, 8.8, 0), 4.6, 3.6, 1.8, overhang=0.35, ry=90)
    m.gable("Map_Plank", (0, 8.8, 0), 4.5, 3.5, 1.75, ry=90)
    # 뒤쪽 계단 + 꼬리 장대
    m.box("Map_Wood", (0, 2.6, -4.2), (1.0, 0.12, 4.6), rx=-38)
    m.box("Map_Wood", (0, 2.4, -4.8), (0.22, 0.22, 6.5), rx=-30)
    # 앞쪽 축 + 날개 4장 (살대 + 가로대 + 돛천)
    hub = (0, 8.0, 2.75)
    m.box("Map_Wood", (0, 8.0, 2.55), (0.35, 0.35, 0.9))
    for k in range(4):
        ang = 20 + k * 90
        arm = 6.6
        mid = add(hub, rot((0, arm / 2, 0.15), 0, 0, ang))
        m.box("Map_Wood", mid, (0.22, arm, 0.16), rz=ang)
        for j in range(1, 9):
            p = add(hub, rot((0.55, 1.0 + j * 0.65, 0.2), 0, 0, ang))
            m.box("Map_Wood", p, (1.15, 0.06, 0.06), rz=ang)
        sail = add(hub, rot((0.6, 1.0 + 2.75, 0.24), 0, 0, ang))
        m.box("Map_Sail", sail, (1.1, 5.2, 0.02), rz=ang)
    m.box("Map_Glass", (1.81, 6.8, 0.8), (0.05, 0.7, 0.6))
    m.write("Windmill")
    return m


def log_stripes(m, c, w, hgt, d, step=0.27, mat="Map_Plank"):
    """통나무 벽 줄무늬 (얇은 띠)"""
    k = 1
    while k * step < hgt - 0.05:
        m.box(mat, (c[0], c[1] + k * step, c[2]), (w + 0.07, 0.04, d + 0.07))
        k += 1


def izba():
    """통나무집: 모서리로 튀어나온 통나무 끝, 박공지붕, 하얀 창틀, 굴뚝, 현관 계단"""
    m = Mesh()
    w, d, hgt, rh = 7.6, 6.2, 2.5, 2.3
    m.box("Map_Brick", (0, 0.12, 0), (w + 0.2, 0.24, d + 0.2))
    m.box("Map_Wood", (0, hgt / 2 + 0.2, 0), (w, hgt, d))
    log_stripes(m, (0, 0.2, 0), w, hgt, d)
    for sx in (-1, 1):
        for sz in (-1, 1):
            for r in range(9):
                y = 0.34 + r * 0.27
                if r % 2 == 0:
                    m.box("Map_Wood", (sx * (w / 2 + 0.16), y, sz * (d / 2 - 0.12)), (0.34, 0.22, 0.24))
                else:
                    m.box("Map_Wood", (sx * (w / 2 - 0.12), y, sz * (d / 2 + 0.16)), (0.24, 0.22, 0.34))
    top = hgt + 0.2
    m.gable("Map_Plank", (0, top, 0), w - 0.05, d, rh)
    m.roof_slabs("Map_Roof", (0, top, 0), w, d, rh, overhang=0.6)
    m.box("Map_Brick", (1.2, top + rh * 0.75, -0.7), (0.6, rh * 0.9, 0.6))
    for x in (-2.3, 0.0, 2.3):
        m.box("Map_Frame", (x, 1.65, d / 2 + 0.05), (1.05, 1.25, 0.08))
        m.box("Map_Glass", (x, 1.65, d / 2 + 0.09), (0.8, 1.0, 0.05))
        m.box("Map_Frame", (x, 1.65, d / 2 + 0.12), (0.06, 1.0, 0.03))
        m.box("Map_Frame", (x, 2.36, d / 2 + 0.09), (1.25, 0.14, 0.12))        # 창 위 장식판
    for sx in (-1, 1):
        m.box("Map_Frame", (sx * (w / 2 + 0.05), 1.65, -0.8), (0.08, 1.25, 1.05))
        m.box("Map_Glass", (sx * (w / 2 + 0.09), 1.65, -0.8), (0.05, 1.0, 0.8))
    m.box("Map_Plank", (w / 2 + 0.06, 1.25, 1.6), (0.08, 2.0, 1.0))             # 문
    m.box("Map_Plank", (w / 2 + 0.75, 0.25, 1.6), (1.3, 0.14, 1.6))             # 현관 단
    m.box("Map_Plank", (w / 2 + 0.75, 2.5, 1.6), (1.5, 0.08, 1.9), rz=-12)      # 현관 지붕
    for sz in (-1, 1):
        m.box("Map_Wood", (w / 2 + 1.3, 1.3, 1.6 + sz * 0.75), (0.12, 2.3, 0.12))
    m.write("Izba")
    return m


def barn():
    """큰 통나무 헛간: 넓은 판자 문, 박공지붕"""
    m = Mesh()
    w, d, hgt, rh = 8.5, 13.0, 3.6, 3.2
    m.box("Map_Wood", (0, hgt / 2, 0), (w, hgt, d))
    log_stripes(m, (0, 0, 0), w, hgt, d, step=0.3)
    m.gable("Map_Plank", (0, hgt, 0), d - 0.05, w, rh, ry=90)
    m.roof_slabs("Map_Roof", (0, hgt, 0), d, w, rh, overhang=0.7, ry=90)
    m.box("Map_Plank", (-1.25, 1.55, d / 2 + 0.06), (2.4, 3.1, 0.1))
    m.box("Map_Plank", (1.55, 1.55, d / 2 + 0.3), (2.4, 3.1, 0.1), ry=-28)     # 한쪽 문은 열려 있음
    for x in (-2.3, -0.2):
        m.box("Map_Wood", (x, 1.55, d / 2 + 0.13), (0.14, 3.1, 0.06))
    m.box("Map_Glass", (1.3, 1.5, d / 2 - 0.05), (2.3, 3.0, 0.05))             # 어두운 안쪽
    m.box("Map_Glass", (0, hgt + 1.2, d / 2 + 0.02), (0.9, 0.9, 0.05))         # 다락 문
    m.write("Barn")
    return m


def wheel(m, c, r=0.5, t=0.09):
    m.cylinder("Map_Wood", (c[0] + t / 2, c[1], c[2]), r, t, n=10, rz=90)
    m.cylinder("Map_Iron", (c[0] + t / 2 + 0.02, c[1], c[2]), 0.1, t + 0.04, n=6, rz=90)


def cart():
    """농가 수레 (말 없이 버려짐)"""
    m = Mesh()
    m.box("Map_Plank", (0, 0.85, 0), (1.25, 0.1, 2.9))
    for sx in (-1, 1):
        m.box("Map_Plank", (sx * 0.72, 1.12, 0), (0.07, 0.5, 2.9), rz=sx * -14)
        m.box("Map_Wood", (sx * 0.74, 1.36, 0), (0.08, 0.08, 3.0))
        for z in (-1.0, 1.0):
            wheel(m, (sx * 0.86 - 0.045, 0.5, z))
    for z in (-1.0, 1.0):
        m.box("Map_Wood", (0, 0.5, z), (1.8, 0.1, 0.1))
    for sx in (-1, 1):
        m.box("Map_Wood", (sx * 0.45, 0.62, 2.9), (0.07, 0.07, 3.0), rx=9)       # 끌채
    m.box("Map_Sand", (0, 1.05, -0.3), (0.95, 0.3, 1.6))                         # 짐(자루)
    m.write("Cart")
    return m


def telegraph_pole():
    m = Mesh()
    m.cylinder("Map_Wood", (0, 0, 0), 0.12, 8.2, n=6)
    for y, wd in ((7.6, 1.7), (7.0, 1.3)):
        m.box("Map_Wood", (0, y, 0.1), (wd, 0.1, 0.1))
        for x in (-wd / 2 + 0.12, -wd / 6, wd / 6, wd / 2 - 0.12):
            m.cylinder("Map_Frame", (x, y + 0.05, 0.1), 0.04, 0.14, n=6)
    m.box("Map_Wood", (0.32, 7.25, 0.1), (0.06, 0.8, 0.06), rz=42)
    m.box("Map_Wood", (-0.32, 7.25, 0.1), (0.06, 0.8, 0.06), rz=-42)
    m.write("TelegraphPole")
    return m


def wayside_cross():
    """길가 나무 십자가 (작은 지붕, 울타리)"""
    m = Mesh()
    m.box("Map_Wood", (0, 2.3, 0), (0.22, 4.6, 0.22))
    m.box("Map_Wood", (0, 3.5, 0), (1.7, 0.2, 0.2))
    m.box("Map_Wood", (0, 2.6, 0), (0.9, 0.14, 0.16), rz=-20)
    for s in (1, -1):
        m.box("Map_Roof", (s * 0.48, 4.45, 0), (1.15, 0.06, 0.5), rz=-s * 35)
    m.box("Map_Frame", (0, 3.0, 0.13), (0.3, 0.42, 0.04))                         # 작은 성화
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.box("Map_Plank", (sx * 0.9, 0.45, sz * 0.9), (0.1, 0.9, 0.1))
    for sx in (-1, 1):
        m.box("Map_Plank", (sx * 0.9, 0.7, 0), (0.05, 0.07, 1.8))
        m.box("Map_Plank", (0, 0.7, sx * 0.9), (1.8, 0.07, 0.05))
    m.write("WaysideCross")
    return m


def signpost():
    """독일군 도로 표지판 (화살 모양 판 3장)"""
    m = Mesh()
    m.box("Map_Wood", (0, 1.5, 0), (0.14, 3.0, 0.14))
    for y, ang, ln in ((2.7, 15, 1.5), (2.3, -150, 1.3), (1.9, 60, 1.1)):
        d = rot((ln / 2 + 0.05, 0, 0), 0, ang, 0)
        m.box("Map_Frame", (d[0], y, d[2] + 0.0), (ln, 0.3, 0.05), ry=ang)
        tip = rot((ln + 0.1, 0, 0), 0, ang, 0)
        m.box("Map_Frame", (tip[0], y, tip[2]), (0.22, 0.22, 0.05), ry=ang, rz=45)
        e = rot((ln / 2 + 0.05, 0, 0.03), 0, ang, 0)
        m.box("Map_Iron", (e[0], y, e[2]), (ln * 0.7, 0.07, 0.01), ry=ang)       # 글씨 자리
    m.write("SignPost")
    return m


def hedgehog():
    """대전차 장애물 (철제 빔 3개를 엇갈려 용접)"""
    m = Mesh()
    for az in (0, 120, 240):
        m.box("Map_Rust", (0, 0.62, 0), (0.16, 2.1, 0.16), rx=54.7, ry=az)
        m.box("Map_Rust", (0, 0.62, 0), (0.05, 2.1, 0.3), rx=54.7, ry=az)        # ㄱ자 형강 느낌
    m.write("Hedgehog")
    return m


def barbed_wire():
    """철조망 한 구간 (8m): X자 말뚝 + 철선"""
    m = Mesh()
    for x in (-4, -2, 0, 2, 4):
        for s in (1, -1):
            m.box("Map_Wood", (x, 0.6, 0), (0.09, 1.5, 0.09), rx=s * 28)
    for y, z in ((1.15, 0.0), (0.75, 0.35), (0.75, -0.35), (0.35, 0.55), (0.35, -0.55)):
        m.box("Map_Iron", (0, y, z), (8.2, 0.025, 0.025))
    for x in (-3, -1, 1, 3):
        m.box("Map_Iron", (x, 0.75, 0), (2.3, 0.025, 0.025), rz=22)
        m.box("Map_Iron", (x, 0.55, 0.3), (2.2, 0.025, 0.025), rz=-12)
    m.write("BarbedWire")
    return m


def sandbags():
    """모래주머니 진지 (반원형, 4단)"""
    m = Mesh()
    r = 2.6
    for row in range(4):
        n = 12 if row < 3 else 9
        span = 105 if row < 3 else 80
        for i in range(n):
            a = -span + (2 * span) * (i + (0.5 if row % 2 else 0.0)) / n
            ra = math.radians(a)
            m.box("Map_Sand", (r * math.sin(ra), 0.12 + row * 0.22, r * math.cos(ra)), (0.72, 0.21, 0.36), ry=a)
    m.box("Map_Plank", (0.9, 0.2, 0.6), (0.7, 0.4, 0.45), ry=20)                 # 탄약 상자
    m.write("Sandbags")
    return m


def dugout():
    """통나무·흙 엄폐호(블린다주): 흙더미, 통나무 앞벽과 문, 지붕 통나무, 연통"""
    m = Mesh()
    b = [(-3.6, 0, -3.2), (3.6, 0, -3.2), (3.6, 0, 3.0), (-3.6, 0, 3.0)]
    t = [(-2.2, 1.75, -1.8), (2.2, 1.75, -1.8), (2.2, 1.75, 2.2), (-2.2, 1.75, 2.2)]
    m.convex("Map_Dirt", b + t, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    m.box("Map_Wood", (0, 0.95, 2.75), (3.2, 1.9, 0.35))
    log_stripes(m, (0, 0, 2.75), 3.2, 1.9, 0.35)
    m.box("Map_Glass", (0.2, 0.8, 2.95), (0.9, 1.6, 0.06))
    m.box("Map_Plank", (-0.75, 0.8, 3.15), (0.9, 1.6, 0.06), ry=55)              # 열린 문
    for i in range(9):
        m.cylinder("Map_Wood", (-1.6 + i * 0.4, 1.98, 3.2), 0.16, 1.5, n=6, rx=-90)
    m.cylinder("Map_Iron", (1.2, 1.7, 0.2), 0.08, 1.1, n=6)
    for sx in (-1, 1):
        m.box("Map_Sand", (sx * 1.9, 0.3, 3.3), (0.7, 0.21, 0.36), ry=sx * 15)
        m.box("Map_Sand", (sx * 1.9, 0.1, 3.35), (0.72, 0.21, 0.38))
    m.write("Dugout")
    return m


def supplies():
    """보급품 더미: 탄약 상자, 연료 드럼통, 제리캔"""
    m = Mesh()
    for (x, y, z, ry, sz) in ((0, 0.2, 0, 0, (1.0, 0.4, 0.5)), (0.05, 0.6, 0.02, 8, (1.0, 0.4, 0.5)), (1.1, 0.2, 0.1, -12, (1.0, 0.4, 0.5)),
                             (0.2, 0.2, 0.65, 3, (1.0, 0.4, 0.5)), (0.4, 0.95, 0.0, 30, (0.6, 0.3, 0.4))):
        m.box("Map_Plank", (x, y, z), sz, ry=ry)
        m.box("Map_Wood", (x, y, z), (sz[0] * 0.08, sz[1] + 0.02, sz[2] + 0.02), ry=ry)
    for (x, z) in ((-1.3, 0.0), (-1.9, 0.15), (-1.55, 0.6)):
        m.cylinder("Map_Drum", (x, 0, z), 0.29, 0.88, n=10)
        m.cylinder("Map_Iron", (x, 0.3, z), 0.3, 0.03, n=10)
        m.cylinder("Map_Iron", (x, 0.6, z), 0.3, 0.03, n=10)
    m.cylinder("Map_Drum", (-0.6, 0.29, 1.5), 0.29, 0.88, n=10, rz=90)           # 쓰러진 드럼통
    for i in range(3):
        m.box("Map_Drum", (1.9 + i * 0.2, 0.24, 0.9), (0.14, 0.48, 0.34), ry=5 * i)
    m.write("Supplies")
    return m


def grave():
    """자작나무 십자가 군인 무덤 (철모)"""
    m = Mesh()
    b = [(-0.5, 0, -1.0), (0.5, 0, -1.0), (0.5, 0, 1.0), (-0.5, 0, 1.0)]
    t = [(-0.3, 0.28, -0.75), (0.3, 0.28, -0.75), (0.3, 0.28, 0.75), (-0.3, 0.28, 0.75)]
    m.convex("Map_Dirt", b + t, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    m.cylinder("Map_Birch", (0, 0, -1.05), 0.055, 1.45, n=6)
    m.cylinder("Map_Birch", (0.4, 1.0, -1.05), 0.045, 0.8, n=6, rz=90)
    for y in (0.35, 0.7, 1.2):
        m.cylinder("Map_Iron", (0, y, -1.05), 0.058, 0.03, n=6)                  # 자작나무 검은 마디
    m.lathe("Map_Helmet", (0, 1.38, -1.05), [(0.17, -0.02), (0.165, 0.03), (0.15, 0.1), (0.1, 0.16), (0.0, 0.19)], n=10)
    m.lathe("Map_Helmet", (0, 1.36, -1.05), [(0.0, 0.0), (0.2, 0.0), (0.17, 0.02), (0.0, 0.02)], n=10)
    m.write("Grave")
    return m


def brick_ruin():
    """포격으로 무너진 벽돌 건물 (콜호스 창고): 높낮이가 다른 벽 조각, 창 구멍, 잔해"""
    import random
    rnd = random.Random(7)
    m = Mesh()
    L, W, T = 14.0, 8.0, 0.5
    def wall(x0, x1, z, hgt, along_x=True):
        ln = x1 - x0
        if along_x: m.box("Map_Brick", ((x0 + x1) / 2, hgt / 2, z), (ln, hgt, T))
        else:       m.box("Map_Brick", (z, hgt / 2, (x0 + x1) / 2), (T, hgt, ln))
    # 뒤 벽: 창 구멍 사이 기둥, 높이 제각각
    x = -L / 2
    for i, hgt in enumerate((4.2, 4.6, 3.1, 4.4, 2.2, 1.2)):
        wall(x, x + 1.5, -W / 2, hgt)
        if i < 5:
            wall(x + 1.5, x + 2.5, -W / 2, 1.0)                                  # 창턱
            if hgt > 3.5 and i != 2: m.box("Map_Brick", (x + 2.0, 3.3, -W / 2), (1.0, 0.6, T))   # 창 위
        x += 2.5
    # 앞 벽: 문 구멍, 한쪽은 거의 무너짐
    for (a, b2, hgt) in ((-7, -4.5, 3.8), (-4.5, -3.3, 1.0), (-3.3, -1.2, 4.3), (0.6, 2.4, 2.6), (2.4, 4.5, 0.9), (5.6, 7, 1.6)):
        wall(a, b2, W / 2, hgt)
    # 옆 벽
    wall(-W / 2, W / 2, -L / 2 + T / 2, 4.0, along_x=False)
    m.gable("Map_Brick", (-L / 2 + T / 2, 4.0, 0), T, W * 0.8, 1.8, ry=0)
    wall(-W / 2, -1.0, L / 2 - T / 2, 2.4, along_x=False)
    wall(1.5, W / 2, L / 2 - T / 2, 0.8, along_x=False)
    # 회벽이 남은 자리
    for (px, py, sx, sy) in ((-5.5, 2.2, 1.6, 1.8), (-0.5, 2.6, 1.2, 1.4), (3.5, 1.6, 1.0, 1.0)):
        m.box("Map_Plaster", (px, py, -W / 2 + T / 2 + 0.02), (sx, sy, 0.04))
    # 무너진 지붕 들보와 잔해
    m.box("Map_Charred", (-2.0, 1.6, 0.5), (0.25, 0.25, 9.0), rx=18, ry=20)
    m.box("Map_Charred", (2.5, 0.9, -0.5), (0.25, 0.25, 7.0), rx=-10, ry=-35)
    for _ in range(26):
        sx, sy, sz = rnd.uniform(0.3, 1.1), rnd.uniform(0.15, 0.5), rnd.uniform(0.3, 0.9)
        m.box("Map_Brick", (rnd.uniform(-L / 2 - 1.5, L / 2 + 1.5), sy / 2, rnd.uniform(-W / 2 - 1.5, W / 2 + 1.5)), (sx, sy, sz),
              ry=rnd.uniform(0, 180), rz=rnd.uniform(-12, 12))
    m.write("BrickRuin")
    return m



# ── 3차: 1944년 여름 민스크 서쪽 전장 (4군 퇴각로의 독일군 차량, 파르티잔 '철도 전쟁', Il-2 지상공격기) ──
def xform(m, start, rx=0.0, ry=0.0, rz=0.0, offset=(0, 0, 0)):
    """start번째 삼각형부터 끝까지 통째로 돌리고 옮김 (기울어진 잔해용)"""
    for i in range(start, len(m.tris)):
        mat, tri = m.tris[i]
        m.tris[i] = (mat, tuple(add(rot(p, rx, ry, rz), offset) for p in tri))


def tire(m, c, r=0.45, t=0.24, hub="Map_Dunkelgelb"):
    m.cylinder("Map_Tire", (c[0] + t / 2, c[1], c[2]), r, t, n=10, rz=90)
    m.cylinder(hub, (c[0] + t / 2 + 0.02, c[1], c[2]), r * 0.45, t + 0.04, n=8, rz=90)


def truck():
    """독일군 3톤 트럭 (오펠 블리츠 풍): 보닛·운전실·짐칸·포장"""
    m = Mesh()
    B = "Map_Dunkelgelb"
    m.box(B, (0, 0.8, 0), (1.9, 0.22, 5.9))
    m.box(B, (0, 1.32, 2.15), (1.45, 0.82, 1.5)); m.box(B, (0, 1.78, 2.15), (1.15, 0.12, 1.4))
    m.box("Map_Iron", (0, 1.3, 2.92), (1.2, 0.7, 0.05))
    for sx in (-1, 1):
        m.box(B, (sx * 0.95, 1.02, 2.1), (0.5, 0.1, 1.5), rx=-6)                # 흙받기
        m.cylinder("Map_Frame", (sx * 0.62, 1.45, 2.96), 0.11, 0.06, n=8, rx=90)  # 전조등
    m.box(B, (0, 1.75, 0.75), (2.0, 1.55, 1.3))
    m.box("Map_Glass", (0, 2.05, 1.42), (1.7, 0.6, 0.05))
    for sx in (-1, 1): m.box("Map_Glass", (sx * 1.01, 2.05, 0.8), (0.04, 0.55, 0.8))
    m.box(B, (0, 1.42, -1.75), (2.25, 0.75, 3.6))
    for z in (-3.4, -2.3, -1.2, -0.1): m.box("Map_Wood", (0, 1.42, z), (2.3, 0.75, 0.06))
    b = [(-1.12, 1.8, -3.55), (1.12, 1.8, -3.55), (1.12, 1.8, 0.05), (-1.12, 1.8, 0.05)]
    t = [(-0.75, 2.85, -3.55), (0.75, 2.85, -3.55), (0.75, 2.85, 0.05), (-0.75, 2.85, 0.05)]
    m.convex("Map_Canvas", b + t, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    for sx in (-1, 1):
        tire(m, (sx * 0.85 - 0.12, 0.45, 2.1))
        tire(m, (sx * 0.8 - 0.12, 0.45, -1.9)); tire(m, (sx * 1.05 - 0.12, 0.45, -1.9))
    m.write("Truck")
    return m


def kubelwagen():
    """퀴벨바겐: 각진 차체, 보닛 위 예비 바퀴, 접은 포장"""
    m = Mesh()
    B = "Map_Dunkelgelb"
    m.box(B, (0, 0.72, -0.2), (1.6, 0.62, 2.9))
    hood = [(-0.8, 0.41, 1.25), (0.8, 0.41, 1.25), (0.8, 1.03, 1.25), (-0.8, 1.03, 1.25), (-0.7, 0.45, 2.0), (0.7, 0.45, 2.0), (0.7, 0.75, 2.0), (-0.7, 0.75, 2.0)]
    m.convex(B, hood, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (3, 2, 6, 7), (0, 3, 7, 4), (1, 2, 6, 5)])
    m.cylinder("Map_Tire", (0, 0.95, 1.6), 0.34, 0.16, n=10, rx=62)
    m.box(B, (0, 1.3, 1.15), (1.5, 0.55, 0.04), rx=-12)
    m.box("Map_Glass", (0, 1.32, 1.13), (1.3, 0.4, 0.03), rx=-12)
    for z in (0.35, -0.6): m.box("Map_Canvas", (0, 1.0, z), (1.35, 0.5, 0.18), rx=-8)   # 좌석
    m.box("Map_Canvas", (0, 1.15, -1.55), (1.55, 0.3, 0.4))                             # 접은 포장
    for sx in (-1, 1):
        for z in (1.35, -1.15):
            tire(m, (sx * 0.72 - 0.09, 0.36, z), r=0.36, t=0.18)
        m.box(B, (sx * 0.8, 0.66, 1.35), (0.25, 0.08, 0.9))
    m.write("Kubelwagen")
    return m


def halftrack():
    """Sd.Kfz. 251 풍 반궤도 장갑차: 경사 장갑, 앞바퀴, 뒤 궤도"""
    m = Mesh()
    B = "Map_Dunkelgelb"
    low = [(-0.95, 0.55, -2.9), (0.95, 0.55, -2.9), (0.95, 0.55, 1.2), (-0.95, 0.55, 1.2), (-1.05, 1.15, -2.9), (1.05, 1.15, -2.9), (1.05, 1.15, 1.2), (-1.05, 1.15, 1.2)]
    m.convex(B, low, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (3, 2, 6, 7), (0, 3, 7, 4), (1, 2, 6, 5)])
    up = [(-1.05, 1.15, -2.9), (1.05, 1.15, -2.9), (1.05, 1.15, 1.2), (-1.05, 1.15, 1.2), (-0.8, 1.75, -2.7), (0.8, 1.75, -2.7), (0.8, 1.75, 0.9), (-0.8, 1.75, 0.9)]
    m.convex(B, up, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (3, 2, 6, 7), (0, 3, 7, 4), (1, 2, 6, 5)])
    hood = [(-0.8, 0.6, 1.2), (0.8, 0.6, 1.2), (0.8, 1.45, 1.2), (-0.8, 1.45, 1.2), (-0.55, 0.65, 2.9), (0.55, 0.65, 2.9), (0.55, 1.05, 2.9), (-0.55, 1.05, 2.9)]
    m.convex(B, hood, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (3, 2, 6, 7), (0, 3, 7, 4), (1, 2, 6, 5)])
    m.box("Map_Glass", (0, 1.5, 1.02), (1.2, 0.14, 0.04), rx=-25)
    m.box(B, (0, 1.95, 0.75), (0.5, 0.35, 0.05), rx=-10)                          # 기관총 방패
    m.cylinder("Map_Iron", (0, 1.95, 0.75), 0.03, 0.9, n=6, rx=85)
    for sx in (-1, 1):
        tire(m, (sx * 0.9 - 0.12, 0.45, 2.3))
        m.box("Map_Iron", (sx * 0.98, 0.45, -1.1), (0.3, 0.75, 3.5))               # 궤도 덩어리
        for z in (-2.5, -1.8, -1.1, -0.4, 0.3):
            m.cylinder("Map_Tire", (sx * 1.14 + 0.03, 0.45, z), 0.36, 0.06, n=10, rz=90)
        m.box(B, (sx * 1.0, 0.95, -1.1), (0.4, 0.06, 3.7))
    m.write("Halftrack")
    return m


def pak40():
    """7.5cm Pak 40 대전차포: 낮은 방패, 긴 포신과 제퇴기, 벌린 포가 다리"""
    m = Mesh()
    B = "Map_Dunkelgelb"
    for sx in (-1, 1):
        tire(m, (sx * 0.85 - 0.08, 0.5, 0), r=0.5, t=0.16)
        m.box(B, (sx * 0.62, 0.42, -1.75), (0.14, 0.14, 3.3), ry=sx * 16)        # 포가 다리
        m.box(B, (sx * 1.1, 0.25, -3.3), (0.35, 0.3, 0.1), ry=sx * 16)           # 스페이드
        m.box(B, (sx * 0.55, 0.95, 0.35), (0.95, 1.05, 0.04), ry=-sx * 14, rx=-12)   # 방패 날개
    m.box(B, (0, 1.0, 0.42), (0.5, 0.9, 0.04), rx=-12)
    m.box(B, (0, 0.92, -0.25), (0.34, 0.3, 0.9))                                  # 포미
    m.cylinder(B, (0, 0.95, 0.2), 0.065, 3.4, n=8, rx=88)
    m.cylinder(B, (0, 1.07, 3.3), 0.11, 0.42, n=8, rx=88)                         # 제퇴기
    m.box(B, (0, 0.78, 0.9), (0.2, 0.14, 1.5))                                    # 요람
    m.write("Pak40")
    return m


def flak88():
    """8.8cm Flak 36 (지상 사격 배치): 십자 받침, 포탑 받침대, 큰 방패, 긴 포신"""
    m = Mesh()
    B = "Map_Dunkelgelb"
    m.box(B, (0, 0.28, 0), (0.45, 0.3, 5.6)); m.box(B, (0, 0.28, 0), (4.4, 0.3, 0.45))
    for (x, z) in ((0, 2.7), (0, -2.7), (2.1, 0), (-2.1, 0)):
        m.cylinder("Map_Iron", (x, 0, z), 0.3, 0.14, n=8)
    m.cylinder(B, (0, 0.4, 0), 0.5, 1.05, n=10)
    m.box(B, (0, 1.75, -0.2), (0.9, 0.7, 1.6))
    m.box(B, (0, 1.75, 0.75), (2.1, 1.75, 0.05), rx=-14)                           # 방패
    m.box(B, (-0.25, 1.75, 0.55), (0.9, 0.05, 0.9), rx=-14, ry=30)
    m.cylinder(B, (0, 1.85, 0.4), 0.095, 4.7, n=8, rx=84)
    m.cylinder(B, (0, 2.08, 0.2), 0.11, 1.6, n=8, rx=84)                           # 복좌기
    m.cylinder(B, (0, 1.62, 0.2), 0.1, 1.3, n=8, rx=84)
    for k, z in enumerate((1.8, 2.25, 2.7)):                                        # 포신의 격파 표시 띠
        m.cylinder("Map_Frame", (0, 1.85 + (z - 0.4) * 0.105, z), 0.1, 0.06, n=8, rx=84)
    for sx in (-1, 1): m.box(B, (sx * 0.75, 1.0, -0.6), (0.3, 0.08, 0.35))         # 사수 좌석
    for i in range(4): m.cylinder("Map_Rust", (1.6 + (i % 2) * 0.22, 0, -1.5 - (i // 2) * 0.22), 0.09, 0.85, n=6)   # 포탄
    m.write("Flak88")
    return m


def rail(broken=False):
    """철길 한 구간 (20m): 자갈 둑, 침목, 레일. broken = 파르티잔 '철도 전쟁'으로 가운데가 폭파돼 레일이 휘어 오름"""
    m = Mesh()
    L = 20.0
    b = [(-2.2, 0, -L / 2), (2.2, 0, -L / 2), (2.2, 0, L / 2), (-2.2, 0, L / 2)]
    t = [(-1.5, 0.35, -L / 2), (1.5, 0.35, -L / 2), (1.5, 0.35, L / 2), (-1.5, 0.35, L / 2)]
    m.convex("Map_Ballast", b + t, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    import random
    rnd = random.Random(3)
    z = -L / 2 + 0.35
    while z < L / 2:
        gap = broken and abs(z) < 2.6
        if not gap:
            m.box("Map_Charred" if broken and abs(z) < 4.5 else "Map_Wood", (0, 0.4, z), (2.5, 0.14, 0.24))
        elif rnd.random() < 0.6:
            m.box("Map_Charred", (rnd.uniform(-2.5, 2.5), 0.3, z + rnd.uniform(-1, 1)), (2.5, 0.14, 0.24), ry=rnd.uniform(-70, 70), rz=rnd.uniform(-15, 15))
        z += 0.7
    for sx in (-1, 1):
        if not broken:
            m.box("Map_Iron", (sx * 0.72, 0.54, 0), (0.07, 0.14, L))
        else:
            for s in (-1, 1):
                m.box("Map_Iron", (sx * 0.72, 0.54, s * (L / 4 + 1.5)), (0.07, 0.14, L / 2 - 3.0))
                m.box("Map_Rust", (sx * 0.72 + s * 0.15, 1.0, s * 2.0), (0.07, 0.14, 2.4), rx=-s * 24, ry=sx * 8)   # 휘어 오른 레일 끝
    if broken:
        m.cylinder("Map_Charred", (0, 0.2, 0), 2.4, 0.2, n=12)
    m.write("RailBroken" if broken else "Rail")
    return m


def boxcar():
    """유개 화차 (독일 국철 G10 풍): 판자 벽, 미닫이문, 둥근 지붕, 완충기"""
    m = Mesh()
    W = "Map_Wagon"
    m.box("Map_Iron", (0, 1.05, 0), (2.5, 0.25, 7.9))
    m.box(W, (0, 2.35, 0), (2.7, 2.35, 7.6))
    for z in [-3.7 + i * 0.925 for i in range(9)]:
        m.box("Map_Iron", (0, 2.35, z), (2.76, 2.35, 0.06))
    roof = [(-1.45, 3.5, -3.9), (1.45, 3.5, -3.9), (1.45, 3.5, 3.9), (-1.45, 3.5, 3.9), (-0.7, 3.85, -3.9), (0.7, 3.85, -3.9), (0.7, 3.85, 3.9), (-0.7, 3.85, 3.9)]
    m.convex("Map_Roof", roof, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (3, 2, 6, 7), (0, 3, 7, 4), (1, 2, 6, 5)])
    for sx in (-1, 1):
        m.box("Map_Plank", (sx * 1.4, 2.3, 0.5), (0.08, 2.1, 1.7))              # 미닫이문
        m.box("Map_Iron", (sx * 1.42, 3.4, 0), (0.05, 0.06, 4.0))
        for z in (-2.3, 2.3):
            m.cylinder("Map_Iron", (sx * 0.72 + 0.06, 0.5, z), 0.5, 0.12, n=10, rz=90)
        for sz in (-1, 1):
            m.cylinder("Map_Iron", (sx * 0.9, 1.05, sz * 3.95), 0.09, 0.45, n=6, rx=sz * 90)
            m.cylinder("Map_Iron", (sx * 0.9, 1.05, sz * 4.4), 0.2, 0.05, n=8, rx=sz * 90)
    for z in (-2.3, 2.3): m.box("Map_Iron", (0, 0.5, z), (1.6, 0.12, 0.12))
    m.write("Boxcar")
    return m


def il2_wreck():
    """불시착한 Il-2 슈투르모빅: 코를 땅에 박고 한쪽 날개가 부러짐, 꼬리날개의 붉은 별"""
    m = Mesh()
    G = "Map_VVS"
    s0 = len(m.tris)
    m.cylinder(G, (0, 0, -4.2), 0.6, 5.2, n=8, rx=90)                  # 동체
    m.cylinder(G, (0, 0, 1.0), 0.66, 2.0, n=8, rx=90)                  # 엔진부 (장갑)
    m.cylinder("Map_Iron", (0, 0, 3.0), 0.3, 0.35, n=8, rx=90)         # 스피너
    for a in (10, 130, 250):
        m.box("Map_Iron", add((0, 0, 3.1), rot((0, 0.75, 0.25), 0, 0, a)), (0.16, 1.5, 0.04), rz=a, rx=28)   # 휜 프로펠러
    m.box("Map_Glass", (0, 0.62, -0.6), (0.62, 0.5, 2.2))              # 조종석
    tail = [(-0.25, 0, -6.9), (0.25, 0, -6.9), (0.25, 0, -4.2), (-0.25, 0, -4.2), (-0.1, 0.25, -6.9), (0.1, 0.25, -6.9), (0.45, 0.5, -4.2), (-0.45, 0.5, -4.2)]
    m.convex(G, tail, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (3, 2, 6, 7), (0, 3, 7, 4), (1, 2, 6, 5)])
    m.box(G, (0, 0.95, -6.3), (0.08, 1.5, 1.3), rx=-12)                # 수직 꼬리날개
    m.box("Map_Red", (0.05, 1.1, -6.35), (0.02, 0.5, 0.5), rx=33)      # 붉은 별 자리
    m.box("Map_Red", (-0.05, 1.1, -6.35), (0.02, 0.5, 0.5), rx=33)
    m.box(G, (0, 0.2, -6.4), (3.6, 0.07, 1.0))                         # 수평 꼬리날개
    m.box(G, (3.4, -0.25, 0.1), (6.4, 0.16, 2.6), rz=4, ry=-4)         # 오른쪽 날개
    m.box("Map_Red", (4.6, -0.1, 0.1), (0.9, 0.02, 0.9), rz=4, ry=41)
    m.box(G, (-1.3, -0.25, 0.1), (2.0, 0.16, 2.6))                     # 왼쪽 날개 밑동
    xform(m, s0, rx=17, ry=0, rz=-9, offset=(0, 1.15, 0))              # 코를 박고 기울어짐
    m.box(G, (-5.2, 0.12, 2.4), (4.6, 0.16, 2.3), ry=38, rz=3)         # 부러져 떨어진 왼쪽 날개
    m.box("Map_Charred", (0, 0.03, 3.4), (3.5, 0.05, 6.5))             # 그을린 흙 자국
    m.write("IL2Wreck")
    return m


def stook():
    """볏단 가리 (호밀 단을 세워 묶음)"""
    m = Mesh()
    m.lathe("Map_Hay", (0, 0, 0), [(0.0, 0.0), (0.7, 0.0), (0.52, 0.7), (0.2, 1.25), (0.27, 1.42), (0.0, 1.5)], n=8)
    m.cylinder("Map_Wood", (0, 1.12, 0), 0.26, 0.06, n=8)
    m.write("Stook")
    return m


def berm():
    """참호 흉벽: 흙 둑 + 뒤쪽 통나무 받침 (6m)"""
    m = Mesh()
    b = [(-3.0, 0, -1.3), (3.0, 0, -1.3), (3.0, 0, 1.3), (-3.0, 0, 1.3)]
    t = [(-2.7, 1.0, -0.7), (2.7, 1.0, -0.7), (2.7, 1.0, 0.1), (-2.7, 1.0, 0.1)]
    m.convex("Map_Dirt", b + t, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    for y in (0.15, 0.42, 0.69):
        m.cylinder("Map_Wood", (2.9, y, -1.25), 0.13, 5.8, n=6, rz=90)
    for x in (-2.2, 0, 2.2): m.box("Map_Wood", (x, 0.5, -1.42), (0.12, 1.0, 0.12))
    m.box("Map_Sand", (-1.0, 1.08, -0.3), (0.72, 0.2, 0.36), ry=5); m.box("Map_Sand", (1.2, 1.08, -0.3), (0.72, 0.2, 0.36), ry=-8)
    m.write("Berm")
    return m


def minen_sign():
    """지뢰 경고판 (Achtung Minen)"""
    m = Mesh()
    m.box("Map_Wood", (0, 0.75, 0), (0.08, 1.5, 0.08))
    m.box("Map_Frame", (0, 1.3, 0.05), (0.7, 0.42, 0.03))
    m.box("Map_Iron", (0, 1.38, 0.07), (0.5, 0.07, 0.01)); m.box("Map_Iron", (0, 1.24, 0.07), (0.38, 0.07, 0.01))
    m.box("Map_Red", (0, 1.3, 0.066), (0.7, 0.42, 0.005))
    m.box("Map_Frame", (0, 1.3, 0.069), (0.64, 0.36, 0.005))
    m.write("MinenSign")
    return m


def field_kitchen():
    """야전 취사차 (굴라시카노네): 솥·연통·수레 바퀴"""
    m = Mesh()
    B = "Map_Dunkelgelb"
    m.box(B, (0, 0.95, 0), (1.3, 0.75, 1.5))
    m.cylinder(B, (0, 1.32, 0.15), 0.45, 0.35, n=10)
    m.cylinder("Map_Iron", (0, 1.67, 0.15), 0.47, 0.05, n=10)
    m.cylinder("Map_Iron", (0.4, 1.3, -0.55), 0.07, 1.5, n=6)
    m.cylinder("Map_Iron", (0.4, 2.8, -0.55), 0.1, 0.08, n=6)
    m.box("Map_Iron", (0, 0.75, -0.76), (0.5, 0.35, 0.04))                         # 화덕 문
    for sx in (-1, 1):
        m.cylinder("Map_Wood", (sx * 0.78 + 0.04, 0.6, 0), 0.6, 0.08, n=12, rz=90)
        m.cylinder("Map_Iron", (sx * 0.78 + 0.06, 0.6, 0), 0.1, 0.12, n=6, rz=90)
    m.box(B, (0, 0.62, 1.6), (0.08, 0.08, 1.9), rx=10)
    m.write("FieldKitchen")
    return m


def tent():
    """지휘 천막: 천막, 지도 탁자, 상자 의자, 무전기"""
    m = Mesh()
    m.gable("Map_Canvas", (0, 0, 0), 3.4, 3.0, 2.0)
    m.box("Map_Glass", (1.71, 0.8, 0), (0.02, 1.5, 1.0))                            # 열린 입구
    for sx in (-1, 1): m.box("Map_Wood", (sx * 1.75, 1.0, 0), (0.07, 2.0, 0.07))
    m.box("Map_Plank", (3.2, 0.78, 0.2), (1.5, 0.06, 0.9))
    for (x, z) in ((2.55, -0.18), (3.85, -0.18), (2.55, 0.58), (3.85, 0.58)): m.box("Map_Wood", (x, 0.38, z), (0.07, 0.76, 0.07))
    m.box("Map_Frame", (3.15, 0.82, 0.2), (1.0, 0.01, 0.7), ry=6)                   # 지도
    m.box("Map_Drum", (3.75, 0.98, 0.45), (0.4, 0.34, 0.25))                        # 무전기
    m.cylinder("Map_Iron", (3.9, 1.15, 0.45), 0.01, 1.2, n=4)
    m.box("Map_Plank", (2.9, 0.22, 1.1), (0.5, 0.44, 0.4), ry=15); m.box("Map_Plank", (3.5, 0.22, -0.75), (0.5, 0.44, 0.4), ry=-20)
    m.write("Tent")
    return m


def preview(mesh, name, yaw=35, pitch=18, size=640):
    """간단한 미리보기 (평행 투영, 면 밝기 = 빛 방향과 법선)"""
    try:
        from PIL import Image, ImageDraw
    except ImportError:
        return
    pts = [p for _, t in mesh.tris for p in t]
    cx = [(min(p[i] for p in pts) + max(p[i] for p in pts)) / 2 for i in range(3)]
    ext = max(max(p[i] for p in pts) - min(p[i] for p in pts) for i in range(3))
    sc = size * 0.8 / ext
    light = norm((-0.4, 0.8, 0.5))
    def proj(p):
        q = rot(sub(p, cx), 0, yaw, 0)
        q = rot(q, -pitch, 0, 0)
        return (size / 2 + q[0] * sc, size / 2 - q[1] * sc, q[2])
    items = []
    for mat, (a, b, c) in mesh.tris:
        n = norm(cross(sub(b, a), sub(c, a)))
        nv = rot(rot(n, 0, yaw, 0), -pitch, 0, 0)
        if nv[2] < 0:   # 뒷면
            continue
        pa, pb, pc = proj(a), proj(b), proj(c)
        shade = 0.35 + 0.65 * max(0.0, dot(n, light))
        col = tuple(int(255 * min(1.0, ch * shade * 1.6)) for ch in COLORS.get(mat, (0.5, 0.5, 0.5)))
        items.append(((pa[2] + pb[2] + pc[2]) / 3, [pa[:2], pb[:2], pc[:2]], col))
    items.sort(key=lambda x: -x[0])
    img = Image.new("RGB", (size, size), (150, 165, 175))
    d = ImageDraw.Draw(img)
    for _, poly, col in items:
        d.polygon(poly, fill=col)
    img.save(os.path.join(os.path.dirname(__file__), f"preview_{name}.png"))


if __name__ == "__main__":
    c = church(); preview(c, "Church")
    w = windmill(); preview(w, "Windmill", yaw=-40)
    built = [(izba, 35), (barn, 35), (cart, 40), (telegraph_pole, 30), (wayside_cross, 25), (signpost, 30), (hedgehog, 30),
             (barbed_wire, 30), (sandbags, 20), (dugout, 25), (supplies, 30), (grave, 35), (brick_ruin, 30),
             (truck, 40), (kubelwagen, 40), (halftrack, 40), (pak40, 35), (flak88, 35), (rail, 30), (lambda: rail(True), 30),
             (boxcar, 40), (il2_wreck, 35), (stook, 30), (berm, 150), (minen_sign, 15), (field_kitchen, 215), (tent, 40)]
    tiles = []
    for fn, yaw in built:
        mm = fn(); nm = fn.__name__ if fn.__name__ != "<lambda>" else "rail_broken"
        preview(mm, nm, yaw=yaw, pitch=22, size=420); tiles.append(nm)
    # 타이틀 화면 배경용 사본 (런타임에 Resources.Load로 불러옴)
    import shutil
    title = os.path.join(os.path.dirname(__file__), "..", "Assets", "Resources", "Title", "Props")
    os.makedirs(title, exist_ok=True)
    for n in ("Church", "Windmill", "Izba", "Barn", "BrickRuin", "TelegraphPole", "Hedgehog", "BarbedWire", "WaysideCross",
              "Truck", "Kubelwagen", "Sandbags", "Pak40", "Flak88", "Supplies", "Tent", "Dugout", "Grave"):
        for ext in (".obj", ".mtl"):
            shutil.copyfile(os.path.join(OUT, n + ext), os.path.join(title, n + ext))
    try:   # 한 장으로 모아 보기
        from PIL import Image
        cols = 5; rows = (len(tiles) + cols - 1) // cols
        sheet = Image.new("RGB", (cols * 420, rows * 420), (150, 165, 175))
        for i, n in enumerate(tiles):
            sheet.paste(Image.open(os.path.join(os.path.dirname(__file__), f"preview_{n}.png")), ((i % cols) * 420, (i // cols) * 420))
            os.remove(os.path.join(os.path.dirname(__file__), f"preview_{n}.png"))
        sheet.save(os.path.join(os.path.dirname(__file__), "preview_props.png"))
    except ImportError:
        pass
