"""
전차 상태(Tab) 3D 엑스레이용 내부 모듈 로우폴리 모델 → Assets/Resources/XRay/*.obj
 - Crew        : 앉은 승무원 (헤드셋 낀 약모, 상체·팔·접은 다리, 의자)  ※ 키 1로 정규화 (뷰어가 같은 비율로 키움)
 - AmmoRack    : 철갑·고폭탄이 가로로 누운 탄약 선반 (4×3)
 - Engine      : 마이바흐 V12 (크랭크케이스, 실린더 두 줄·헤드 커버, 흡기 다기관, 플라이휠, 냉각팬)
 - FuelTank    : 모서리 깎은 연료탱크, 주입구, 고정 띠
 - Transmission: 변속기 상자 + 좌우 조향 드럼·구동축
 - Breech      : 포미(포 폐쇄기) — 포미 고리, 쐐기 폐쇄기, 주퇴기 두 개, 방호틀
 - Barrel      : 포신
 ※ Crew 외에는 [-0.5, 0.5] 상자로 맞춤 (뷰어가 부품 충돌 상자 크기로 늘림). 길이 방향 = z.
실행: python Tools/make_xray_modules.py   (미리보기 Tools/preview_xray.png)
"""
import math, os, sys
sys.path.insert(0, os.path.dirname(__file__))
import make_village_models as V
from make_village_models import Mesh, rot, add

V.OUT = os.path.join(os.path.dirname(__file__), "..", "Assets", "Resources", "XRay")
V.COLORS.update({"Map_Brass": (0.72, 0.56, 0.25), "Map_Steel": (0.45, 0.47, 0.50), "Map_Skin": (0.78, 0.62, 0.50),
                 "Map_Uniform": (0.20, 0.20, 0.21), "Map_Shell": (0.30, 0.32, 0.30)})


def normalize(m, uniform_height=False):
    pts = [p for _, t in m.tris for p in t]
    lo = [min(p[i] for p in pts) for i in range(3)]
    hi = [max(p[i] for p in pts) for i in range(3)]
    c = [(lo[i] + hi[i]) / 2 for i in range(3)]
    size = [max(1e-6, hi[i] - lo[i]) for i in range(3)]
    if uniform_height:
        s = 1.0 / size[1]
        f = lambda p: ((p[0] - c[0]) * s, (p[1] - c[1]) * s, (p[2] - c[2]) * s)
    else:
        f = lambda p: tuple((p[i] - c[i]) / size[i] for i in range(3))
    m.tris = [(mat, tuple(f(p) for p in tri)) for mat, tri in m.tris]


def limb(m, mat, a, b, r0, r1, n=10):
    """둥근 팔다리: a→b 원뿔대 + 양 끝 관절 공"""
    import make_village_models as M
    d = M.sub(b, a); L = math.sqrt(M.dot(d, d))
    if L < 1e-6:
        return
    # 위(0,1,0) 축 원기둥을 d 방향으로 돌리는 회전 (x축 → z축 순)
    dx, dy, dz = (d[0] / L, d[1] / L, d[2] / L)
    rx = math.degrees(math.atan2(math.sqrt(dx * dx + dz * dz), dy))     # y축에서 기울인 각
    ry = math.degrees(math.atan2(dx, dz))
    start = len(m.tris)
    m.lathe(mat, (0, 0, 0), [(0.0, -r0 * 0.6), (r0 * 0.8, -r0 * 0.4), (r0, 0.0), (r1, L), (r1 * 0.8, L + r1 * 0.4), (0.0, L + r1 * 0.6)], n=n)
    for k in range(start, len(m.tris)):
        mm, tri = m.tris[k]
        m.tris[k] = (mm, tuple(add(rot(p, rx, ry, 0), a) for p in tri))


def crew():
    """앉은 승무원 (워썬더 엑스레이 같은 매끈한 사람 모양): 둥근 머리·몸통, 무릎에 손 올린 자세, 헤드셋"""
    m = Mesh()
    U, S = "Map_Uniform", "Map_Skin"
    m.box("Map_Steel", (0, 0.44, -0.06), (0.44, 0.05, 0.42))                        # 의자
    m.box("Map_Steel", (0, 0.74, -0.29), (0.4, 0.55, 0.04), rx=-8)                  # 등받이
    m.lathe(U, (0, 0.47, -0.05), [(0.0, 0.0), (0.17, 0.02), (0.19, 0.12), (0.17, 0.3), (0.2, 0.45), (0.17, 0.53), (0.08, 0.57), (0.0, 0.58)], n=12)  # 몸통
    m.cylinder(S, (0, 1.03, -0.04), 0.055, 0.07, n=8)                                # 목
    m.lathe(S, (0, 1.08, -0.03), [(0.0, 0.0), (0.075, 0.015), (0.105, 0.09), (0.1, 0.18), (0.07, 0.25), (0.0, 0.27)], n=12)   # 머리
    m.lathe(U, (0, 1.24, -0.04), [(0.0, -0.005), (0.125, -0.005), (0.115, 0.04), (0.075, 0.085), (0.0, 0.095)], n=12)          # 약모
    for sx in (-1, 1):
        m.cylinder("Map_Iron", (sx * 0.112, 1.17, -0.03), 0.042, 0.035, n=8, rz=90)  # 헤드셋
        sh, el, wr = (sx * 0.2, 0.98, -0.05), (sx * 0.24, 0.74, 0.03), (sx * 0.17, 0.6, 0.25)
        limb(m, U, sh, el, 0.055, 0.05)                                              # 위팔
        limb(m, U, el, wr, 0.05, 0.04)                                               # 아래팔 → 무릎 위
        m.lathe(S, add(wr, (0, -0.03, 0.03)), [(0.0, 0.0), (0.04, 0.01), (0.045, 0.05), (0.0, 0.07)], n=8)   # 손
        hip, kn, an = (sx * 0.1, 0.52, 0.0), (sx * 0.12, 0.55, 0.38), (sx * 0.12, 0.13, 0.46)
        limb(m, U, hip, kn, 0.085, 0.065)                                            # 허벅지
        limb(m, U, kn, an, 0.06, 0.045)                                              # 정강이
        m.box("Map_Iron", (sx * 0.12, 0.05, 0.53), (0.1, 0.08, 0.24))               # 군화
    normalize(m, uniform_height=True)
    m.write("Crew")
    return m


def turret_ring():
    """포탑 링: 바깥 고리 + 안쪽 톱니 (지름 1로 정규화, 높이 얇게)"""
    m = Mesh()
    n = 40
    for k in range(n):
        a0, a1 = 2 * math.pi * k / n, 2 * math.pi * (k + 1) / n
        am = (a0 + a1) / 2
        c = (math.cos(am) * 0.5, 0, math.sin(am) * 0.5)
        m.box("Map_Steel", c, (0.075, 0.06, 2 * math.pi * 0.5 / n * 1.05), ry=-math.degrees(am))
        if k % 2 == 0:
            ci = (math.cos(am) * 0.44, 0, math.sin(am) * 0.44)
            m.box("Map_Iron", ci, (0.04, 0.04, 0.03), ry=-math.degrees(am))
    pts = [p for _, t in m.tris for p in t]
    m.write("TurretRing")
    return m


def shell(m, c, L=0.9, r=0.045, along="z"):
    """누운 포탄 하나: 탄피(황동) + 탄두"""
    rx = 90 if along == "z" else 0
    rz = 90 if along == "x" else 0
    m.cylinder("Map_Brass", c, r, L * 0.62, n=8, rx=rx, rz=rz)
    tip = add(c, rot((0, L * 0.62, 0), rx, 0, rz))
    start = len(m.tris)
    m.lathe("Map_Shell", (0, 0, 0), [(r * 0.95, 0), (r * 0.9, L * 0.2), (r * 0.55, L * 0.32), (0, L * 0.38)], n=8)
    # 방금 만든 탄두만 제자리로 돌림
    for i in range(start, len(m.tris)):
        mat, tri = m.tris[i]
        m.tris[i] = (mat, tuple(add(rot(p, rx, 0, rz), tip) for p in tri))


def ammo_rack():
    m = Mesh()
    W, H, L = 0.6, 0.55, 1.0
    for x in (-W / 2, W / 2):
        for y in (-H / 2, H / 2):
            m.box("Map_Steel", (x, y, 0), (0.025, 0.025, L))
    for z in (-L * 0.42, 0, L * 0.42):
        m.box("Map_Steel", (0, -H / 2, z), (W, 0.02, 0.03)); m.box("Map_Steel", (0, H / 2, z), (W, 0.02, 0.03))
        m.box("Map_Steel", (-W / 2, 0, z), (0.02, H, 0.03)); m.box("Map_Steel", (W / 2, 0, z), (0.02, H, 0.03))
    for row in range(3):
        for col in range(4):
            shell(m, (-W / 2 + 0.08 + col * 0.145, -H / 2 + 0.1 + row * 0.17, -L / 2 + 0.05), L=0.92)
    m.write("AmmoRack")
    return m


def round_():
    """포탄 한 발 (황동 탄피 + 탄두). 정규화: 지름 1(탄피 기준), 길이 1(z). 뷰어가 실제 구경 크기로 키움"""
    m = Mesh()
    m.cylinder("Map_Brass", (0, 0, 0), 0.5, 0.6, n=12, rx=90)                         # 탄피
    m.cylinder("Map_Brass", (0, 0, 0), 0.54, 0.035, n=12, rx=90)                      # 탄피 바닥 테
    start = len(m.tris)
    m.lathe("Map_Shell", (0, 0, 0), [(0.385, 0.0), (0.385, 0.1), (0.36, 0.2), (0.27, 0.31), (0.12, 0.38), (0.0, 0.4)], n=12)   # 탄두 (지름 = 구경 = 탄피의 0.77)
    for k in range(start, len(m.tris)):
        mm, tri = m.tris[k]
        m.tris[k] = (mm, tuple(add(rot(p, 90, 0, 0), (0, 0, 0.6)) for p in tri))
    m.cylinder("Map_Iron", (0, 0, 0.6), 0.39, 0.05, n=12, rx=90)                      # 탄대(구리 띠 자리)
    normalize(m)
    m.write("Round")
    return m


def projectile_122():
    """IS-2 122mm 탄두 BR-471 (분리 장전: 탄두만). 실제 비율 지름 0.122 · 길이 0.49m → 정규화(지름 1, 길이 1, z)
    끝이 뾰족한 철갑탄두, 아래쪽 구리 탄대"""
    m = Mesh()
    prof = [(0.0, 0.0), (0.058, 0.0), (0.061, 0.01), (0.061, 0.25), (0.059, 0.3), (0.053, 0.35),
            (0.043, 0.4), (0.03, 0.44), (0.016, 0.47), (0.0, 0.49)]
    m.lathe("Map_Shell", (0, 0, 0), prof, n=14)
    for k in range(len(m.tris)):
        mm, tri = m.tris[k]
        m.tris[k] = (mm, tuple(rot(p, 90, 0, 0) for p in tri))
    m.cylinder("Map_Brass", (0, 0, 0.035), 0.0635, 0.028, n=14, rx=90)              # 구리 탄대
    normalize(m)
    m.write("Projectile122")
    return m


def charge_122():
    """IS-2 122mm 장약 (분리 장전: 황동 탄피 안의 장약, 122×785R). 지름 약 0.155 · 길이 0.785m → 정규화"""
    m = Mesh()
    m.cylinder("Map_Brass", (0, 0, 0), 0.0775, 0.785, n=14, rx=90)                 # 탄피
    m.cylinder("Map_Brass", (0, 0, 0), 0.084, 0.014, n=14, rx=90)                  # 바닥 테
    m.cylinder("Map_Iron", (0, 0, 0.772), 0.071, 0.016, n=14, rx=90)               # 입구 마개 (탄두 없이 막아 둠)
    m.cylinder("Map_Iron", (0, 0, -0.004), 0.02, 0.008, n=8, rx=90)                # 뇌관
    normalize(m)
    m.write("Charge122")
    return m


def machine_gun():
    """기관총 (동축·차체 MG34 / DT): 총몸 + 송탄 덮개 + 손잡이 + 구멍 뚫린 방열통 총열. 길이 방향 z(앞 = +z)
    실제 비율 길이 1.0 · 폭 0.13 · 높이 0.16 (뷰어가 부품 상자에 맞춤)"""
    m = Mesh()
    S, I = "Map_Steel", "Map_Iron"
    m.box(I, (0, 0.0, -0.22), (0.07, 0.1, 0.42))                                     # 총몸
    m.box(S, (0, 0.06, -0.18), (0.075, 0.03, 0.2))                                   # 송탄 덮개
    m.box(I, (-0.05, 0.035, -0.18), (0.04, 0.025, 0.05))                             # 송탄판
    m.box(I, (0, -0.07, -0.33), (0.03, 0.09, 0.035), rx=-15)                         # 손잡이
    m.cylinder(I, (0, 0.0, -0.44), 0.03, 0.03, n=10, rx=90)                          # 뒤 마개
    m.cylinder(S, (0, 0.0, -0.01), 0.028, 0.48, n=10, rx=90)                         # 방열통 (총열 덮개)
    for k in range(6):
        m.cylinder(I, (0, 0.0, 0.03 + k * 0.075), 0.031, 0.012, n=10, rx=90)         # 방열 구멍 띠
    m.cylinder(I, (0, 0.0, 0.47), 0.014, 0.05, n=8, rx=90)                           # 총구
    normalize(m)
    m.write("MachineGun")
    return m


def ammo_frame():
    """탄약 선반 틀만 (모서리 12개 + 받침 가로대). 정규화 상자에 맞춤 — 포탄은 뷰어가 실제 크기로 채움"""
    m = Mesh()
    W, H, L, t = 1.0, 1.0, 1.0, 0.035
    for x in (-W / 2, W / 2):
        for y in (-H / 2, H / 2):
            m.box("Map_Steel", (x, y, 0), (t, t, L))
    for x in (-W / 2, W / 2):
        for z in (-L / 2, L / 2):
            m.box("Map_Steel", (x, 0, z), (t, H, t))
    for y in (-H / 2, H / 2):
        for z in (-L / 2, L / 2):
            m.box("Map_Steel", (0, y, z), (W, t, t))
    for z in (-L * 0.25, L * 0.25):
        m.box("Map_Steel", (0, -H / 2, z), (W, t * 0.7, t * 0.7))
    normalize(m)
    m.write("AmmoFrame")
    return m


def engine():
    m = Mesh()
    S, I = "Map_Steel", "Map_Iron"
    m.box(S, (0, 0.18, 0), (0.55, 0.36, 1.25))                                       # 크랭크케이스
    m.box(I, (0, 0.02, 0), (0.45, 0.06, 1.15))                                        # 오일팬
    for sx in (-1, 1):
        m.box(S, (sx * 0.24, 0.52, 0), (0.24, 0.42, 1.12), rz=-sx * 30)              # 실린더 뱅크
        m.box(I, (sx * 0.36, 0.73, 0), (0.17, 0.08, 1.12), rz=-sx * 30)              # 헤드 커버
        for k in range(6):
            m.cylinder(I, (sx * 0.47, 0.56, -0.47 + k * 0.19), 0.03, 0.12, n=6, rz=sx * 70)   # 배기관
    m.box(S, (0, 0.7, 0), (0.18, 0.16, 1.05))                                         # 흡기 다기관
    for z in (-0.3, 0.3):
        m.cylinder(I, (0, 0.82, z), 0.09, 0.12, n=10)                                 # 기화기
    m.cylinder(I, (0, 0.3, -0.67), 0.27, 0.08, n=14, rx=90)                           # 플라이휠
    for sx in (-1, 1):
        m.cylinder(S, (sx * 0.22, 0.62, 0.7), 0.16, 0.06, n=12, rx=90)                # 냉각팬
    m.box(I, (0, 0.5, 0.66), (0.5, 0.06, 0.06))
    normalize(m)
    m.write("Engine")
    return m


def fuel_tank():
    """모서리를 깎은 연료탱크: 십자로 겹친 상자 두 개 + 주입구 + 고정 띠"""
    m = Mesh()
    m.box("Map_Steel", (0, 0, 0), (0.84, 1.0, 1.0))
    m.box("Map_Steel", (0, 0, 0), (1.0, 0.84, 0.98))
    m.cylinder("Map_Iron", (0.25, 0.48, 0.3), 0.07, 0.1, n=8)                        # 주입구
    for z in (-0.3, 0.3):
        m.box("Map_Iron", (0, 0, z), (1.03, 1.03, 0.05))                               # 고정 띠
    normalize(m)
    m.write("FuelTank")
    return m


def convex_hull_faces(pts):
    """작은 점 집합의 볼록 껍질 삼각형 (무차별 대입, 점 수십 개용)"""
    n = len(pts); faces = []
    from make_village_models import sub, cross, dot
    for i in range(n):
        for j in range(i + 1, n):
            for k in range(j + 1, n):
                nrm = cross(sub(pts[j], pts[i]), sub(pts[k], pts[i]))
                if dot(nrm, nrm) < 1e-10:
                    continue
                side = [dot(nrm, sub(pts[q], pts[i])) for q in range(n) if q not in (i, j, k)]
                if all(s <= 1e-7 for s in side) or all(s >= -1e-7 for s in side):
                    faces.append((i, j, k))
    return faces


def transmission():
    m = Mesh()
    S, I = "Map_Steel", "Map_Iron"
    m.box(S, (0, 0.05, 0), (0.6, 0.55, 0.7))                                           # 변속기 상자
    m.box(I, (0, 0.38, 0.05), (0.45, 0.12, 0.5))
    for sx in (-1, 1):
        m.cylinder(S, (sx * 0.3, 0.0, 0.05), 0.22, 0.32, n=12, rz=90 * sx)             # 조향 드럼
        m.cylinder(I, (sx * 0.73, 0.0, 0.05), 0.07, 0.62, n=8, rz=90 * sx)             # 구동축 (조향 드럼에서 최종 감속기까지 끊김 없이)
        m.cylinder(S, (sx * 1.06, 0.0, 0.05), 0.16, 0.12, n=12, rz=90 * sx)            # 최종 감속기
        m.cylinder(I, (sx * 0.98, 0.0, 0.05), 0.10, 0.05, n=10, rz=90 * sx)            # 축 이음 플랜지
    m.cylinder(I, (0, 0.05, -0.35), 0.08, 0.5, n=8, rx=-90)                             # 추진축 (엔진 쪽)
    normalize(m)
    m.write("Transmission")
    return m


def breech():
    m = Mesh()
    S, I = "Map_Steel", "Map_Iron"
    m.box(S, (0, 0, 0.1), (0.5, 0.5, 0.45))                                            # 포미 고리
    m.box(I, (0, 0, -0.14), (0.42, 0.36, 0.1))                                         # 쐐기 폐쇄기
    m.box(I, (0.27, 0.05, -0.14), (0.06, 0.08, 0.12))                                  # 손잡이
    for sy in (-1, 1):
        m.cylinder(S, (0, sy * 0.3, 0.3), 0.07, 0.75, n=10, rx=90)                     # 주퇴기·복좌기
    for sx in (-1, 1):
        m.box(I, (sx * 0.4, -0.05, -0.35), (0.04, 0.4, 0.7))                            # 방호틀
    m.box(I, (0, -0.25, -0.7), (0.84, 0.04, 0.04))
    m.box("Map_Brass", (0, -0.42, -0.5), (0.25, 0.05, 0.25))                           # 탄피 받이
    normalize(m)
    m.write("Breech")
    return m


def barrel():
    m = Mesh()
    m.cylinder("Map_Steel", (0, 0, -0.5), 0.09, 0.95, n=12, rx=90)
    m.cylinder("Map_Steel", (0, 0, 0.42), 0.13, 0.12, n=12, rx=90)                     # 제퇴기
    m.cylinder("Map_Steel", (0, 0, -0.5), 0.13, 0.12, n=12, rx=90)
    normalize(m)
    m.write("Barrel")
    return m


def track():
    """궤도 한쪽: 위·아래로 이어진 궤도판, 앞 기동륜(톱니), 뒤 유동륜, 겹친 보기륜 (티거식 교차 배치). 길이 방향 z"""
    m = Mesh()
    S, I = "Map_Steel", "Map_Iron"
    L, H, R = 4.6, 1.05, 0.42
    n = 34
    for k in range(n):                                                                  # 궤도판: 위 직선 + 아래 직선
        z = -L / 2 + (k + 0.5) * L / n
        m.box(I, (0, H / 2, z), (0.6, 0.05, L / n * 0.82))
        m.box(I, (0, -H / 2, z), (0.6, 0.05, L / n * 0.82))
        m.box(S, (0, H / 2 + 0.03, z), (0.5, 0.02, 0.03))                                # 판 위 돌기
    for sz in (-1, 1):                                                                   # 앞·뒤 둥근 끝 (궤도판이 감기는 부분)
        for k in range(7):
            a = math.pi / 2 - k * math.pi / 6
            y, zz = math.sin(a) * H / 2, sz * (L / 2 + math.cos(a) * H / 2 * 0.55)
            m.box(I, (0, y, zz), (0.6, 0.05, 0.16), rx=-sz * math.degrees(math.pi / 2 - a))
    # 바퀴는 모두 궤도판 폭(0.6) 안에: 모델의 폭 = 궤도판 폭 → 실제 궤도 폭에 그대로 맞춰짐
    m.cylinder(S, (0.0, 0.0, L / 2 - 0.05), R, 0.5, n=12, rz=90)                     # 기동륜 (앞)
    for k in range(10):
        a = k * 36
        m.box(I, add((0, 0, L / 2 - 0.05), rot((0, R + 0.03, 0), a, 0, 0)), (0.12, 0.08, 0.06), rx=a)   # 톱니
    m.cylinder(S, (0.0, 0.02, -L / 2 + 0.05), R * 0.92, 0.5, n=12, rz=90)            # 유동륜 (뒤)
    for k in range(8):                                                                   # 보기륜: 안·밖 줄이 엇갈림
        z = -L / 2 + 0.75 + k * (L - 1.5) / 7
        off = -0.14 if k % 2 == 0 else 0.14
        m.cylinder(S, (off, -H / 2 + 0.45, z), 0.4, 0.2, n=12, rz=90)
        m.cylinder(I, (off, -H / 2 + 0.45, z), 0.12, 0.24, n=8, rz=90)
    normalize(m)
    m.write("Track")
    return m


def _track_loop(m, L, H, n, sag=0.0):
    """궤도판 고리: 위·아래 직선(위는 sag만큼 처짐) + 앞뒤 감기는 부분"""
    I, S = "Map_Iron", "Map_Steel"
    for k in range(n):
        z = -L / 2 + (k + 0.5) * L / n
        u = (z / (L / 2))
        ytop = H / 2 - sag * (1 - abs(math.cos(u * math.pi * 2.5))) * (1 - u * u)
        m.box(I, (0, ytop, z), (0.6, 0.05, L / n * 0.82))
        m.box(I, (0, -H / 2, z), (0.6, 0.05, L / n * 0.82))
        m.box(S, (0, -H / 2 - 0.03, z), (0.5, 0.02, 0.03))                              # 바닥 쪽 돌기
    for sz in (-1, 1):
        for k in range(7):
            a = math.pi / 2 - k * math.pi / 6
            y, zz = math.sin(a) * H / 2, sz * (L / 2 + math.cos(a) * H / 2 * 0.55)
            m.box(I, (0, y, zz), (0.6, 0.05, 0.16), rx=-sz * math.degrees(math.pi / 2 - a))


def _sprocket(m, z, R, teeth):
    S, I = "Map_Steel", "Map_Iron"
    m.cylinder(S, (0.0, 0.0, z), R, 0.5, n=12, rz=90)
    for k in range(teeth):
        a = k * 360 / teeth
        m.box(I, add((0, 0, z), rot((0, R + 0.03, 0), a, 0, 0)), (0.12, 0.08, 0.06), rx=a)


def track_t34():
    """T-34 (76·85) 궤도 한쪽: 크리스티식 큰 보기륜 5개 (한 줄, 겹치지 않음), 위 궤도는 보기륜 위에 얹혀 처짐(상부 롤러 없음),
    기동륜은 뒤, 유동륜은 앞. 길이 방향 z (+z = 앞)"""
    m = Mesh()
    S, I = "Map_Steel", "Map_Iron"
    L, H = 4.6, 1.05
    _track_loop(m, L, H, 34, sag=0.06)
    _sprocket(m, -L / 2 + 0.05, 0.42, 6)                                                # 기동륜 (뒤, T-34는 롤러식이라 톱니 대신 굵은 롤러)
    m.cylinder(S, (0.0, 0.02, L / 2 - 0.05), 0.4, 0.5, n=12, rz=90)                  # 유동륜 (앞)
    for k in range(5):
        z = -L / 2 + 0.85 + k * (L - 1.6) / 4
        for sx in (-0.15, 0.15):                                                         # 큰 보기륜: 바퀴 두 장 사이로 궤도 가이드 이빨이 지나감
            m.cylinder(S, (sx, -H / 2 + 0.47, z), 0.46, 0.13, n=16, rz=90)
            m.cylinder(I, (sx * 1.25, -H / 2 + 0.47, z), 0.26, 0.04, n=10, rz=90)        # 바퀴 바깥 원판 (구멍 뚫린 바큇살 자리)
        m.cylinder(I, (0.0, -H / 2 + 0.47, z), 0.09, 0.46, n=8, rz=90)                  # 허브 축
    normalize(m)
    m.write("Track_T34")
    return m


def track_is2():
    """IS-2 궤도 한쪽: 작은 보기륜 6개 (한 줄), 상부 롤러 3개, 기동륜은 뒤, 유동륜은 앞. 길이 방향 z (+z = 앞)"""
    m = Mesh()
    S, I = "Map_Steel", "Map_Iron"
    L, H = 4.6, 1.0
    _track_loop(m, L, H, 36)
    _sprocket(m, -L / 2 + 0.05, 0.4, 14)                                                # 기동륜 (뒤)
    m.cylinder(S, (0.0, 0.02, L / 2 - 0.05), 0.36, 0.5, n=12, rz=90)                 # 유동륜 (앞)
    for k in range(6):
        z = -L / 2 + 0.75 + k * (L - 1.5) / 5
        for sx in (-0.15, 0.15):                                                         # 작은 보기륜 (두 장)
            m.cylinder(S, (sx, -H / 2 + 0.33, z), 0.3, 0.13, n=14, rz=90)
        m.cylinder(I, (0.0, -H / 2 + 0.33, z), 0.08, 0.46, n=8, rz=90)                  # 허브 축
    for k in range(3):
        z = -L / 2 + 1.0 + k * (L - 2.0) / 2
        m.cylinder(S, (0.0, H / 2 - 0.12, z), 0.1, 0.36, n=10, rz=90)                  # 상부 롤러
    normalize(m)
    m.write("Track_IS2")
    return m


if __name__ == "__main__":
    os.makedirs(V.OUT, exist_ok=True)
    made = [(crew, 30), (ammo_rack, 35), (round_, 40), (ammo_frame, 35), (engine, 35), (fuel_tank, 35), (transmission, 30), (breech, 40), (barrel, 40), (track, 70), (track_t34, 70), (track_is2, 70), (turret_ring, 30), (projectile_122, 40), (charge_122, 40), (machine_gun, 35)]
    from PIL import Image
    tiles = []
    for fn, yaw in made:
        mm = fn(); V.preview(mm, "x_" + fn.__name__, yaw=yaw, pitch=22, size=360); tiles.append("x_" + fn.__name__)
    sheet = Image.new("RGB", (4 * 360, 4 * 360), (150, 165, 175))
    base = os.path.dirname(__file__)
    for i, n in enumerate(tiles):
        p = os.path.join(base, f"preview_{n}.png")
        sheet.paste(Image.open(p), ((i % 4) * 360, (i // 4) * 360)); os.remove(p)
    sheet.save(os.path.join(base, "preview_xray.png"))
