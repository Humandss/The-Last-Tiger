"""
아주 작은 바이너리 FBX 읽기 (7.x). 메시 정점·UV·폴리곤과 모델 이름·로컬 변환만 꺼냄.
텍스처를 3D 모양에 맞춰 굽는 도구(bake_tiger_paint.py)가 씀.
"""
import struct, zlib
import numpy as np


class Node:
    __slots__ = ("name", "props", "children")

    def __init__(self, name, props, children):
        self.name, self.props, self.children = name, props, children

    def find(self, name):
        for c in self.children:
            if c.name == name:
                return c
        return None

    def findall(self, name):
        return [c for c in self.children if c.name == name]


_ARR = {"f": ("<f", 4), "d": ("<d", 8), "l": ("<q", 8), "i": ("<i", 4), "b": ("<B", 1)}


def _prop(data, o):
    t = chr(data[o]); o += 1
    if t == "Y": return struct.unpack_from("<h", data, o)[0], o + 2
    if t == "C": return data[o] != 0, o + 1
    if t == "I": return struct.unpack_from("<i", data, o)[0], o + 4
    if t == "F": return struct.unpack_from("<f", data, o)[0], o + 4
    if t == "D": return struct.unpack_from("<d", data, o)[0], o + 8
    if t == "L": return struct.unpack_from("<q", data, o)[0], o + 8
    if t in "SR":
        n = struct.unpack_from("<I", data, o)[0]; o += 4
        v = bytes(data[o:o + n]); o += n
        return (v.decode("utf-8", "replace") if t == "S" else v), o
    if t in _ARR:
        n, enc, clen = struct.unpack_from("<III", data, o); o += 12
        raw = bytes(data[o:o + clen]); o += clen
        if enc == 1: raw = zlib.decompress(raw)
        fmt, _ = _ARR[t]
        return np.frombuffer(raw, dtype=np.dtype(fmt))[:n].copy(), o
    raise ValueError("unknown prop type %r" % t)


def _node(data, o, ver):
    if ver >= 7500:
        end, nprops, plen = struct.unpack_from("<QQQ", data, o); o += 24
    else:
        end, nprops, plen = struct.unpack_from("<III", data, o); o += 12
    nlen = data[o]; o += 1
    if end == 0:
        return None, o
    name = bytes(data[o:o + nlen]).decode("ascii", "replace"); o += nlen
    props = []
    for _ in range(nprops):
        v, o = _prop(data, o); props.append(v)
    children = []
    while o < end:
        c, o = _node(data, o, ver)
        if c is None:
            break
        children.append(c)
    return Node(name, props, children), end


def read(path):
    data = memoryview(open(path, "rb").read())
    ver = struct.unpack_from("<I", data, 23)[0]
    o, top = 27, []
    while o < len(data) - 200:
        n, o = _node(data, o, ver)
        if n is None:
            break
        top.append(n)
    return Node("root", [], top)


def _p70(node):
    out = {}
    p = node.find("Properties70")
    if p:
        for pp in p.findall("P"):
            out[pp.props[0]] = pp.props[4:]
    return out


def _euler(rx, ry, rz):
    """FBX 기본 회전 순서 XYZ (x 먼저) → 행렬"""
    rx, ry, rz = np.radians([rx, ry, rz])
    cx, sx, cy, sy, cz, sz = np.cos(rx), np.sin(rx), np.cos(ry), np.sin(ry), np.cos(rz), np.sin(rz)
    X = np.array([[1, 0, 0], [0, cx, -sx], [0, sx, cx]])
    Y = np.array([[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]])
    Z = np.array([[cz, -sz, 0], [sz, cz, 0], [0, 0, 1]])
    return Z @ Y @ X


def load_meshes(path):
    """[(model_name, positions(Nx3, 모델 공간→전차 루트 공간), uvs(Mx2), tris_pos(Tx3), tris_uv(Tx3), normals_per_tri)]"""
    root = read(path)
    objs = root.find("Objects")
    conns = root.find("Connections")
    geoms, models = {}, {}
    for n in objs.children:
        if n.name == "Geometry" and len(n.props) > 2 and n.props[2] == "Mesh":
            geoms[n.props[0]] = n
        elif n.name == "Model":
            models[n.props[0]] = n
    parent, geo_of = {}, {}
    for c in conns.findall("C"):
        if c.props[0] != "OO":
            continue
        child, par = c.props[1], c.props[2]
        if child in geoms and par in models:
            geo_of[par] = child
        elif child in models:
            parent[child] = par

    def local(mid):
        p = _p70(models[mid])
        t = np.array(p.get("Lcl Translation", (0, 0, 0)), float)
        r = p.get("Lcl Rotation", (0, 0, 0))
        pre = p.get("PreRotation", (0, 0, 0))
        s = np.array(p.get("Lcl Scaling", (1, 1, 1)), float)
        R = _euler(*pre) @ _euler(*r)
        M = np.eye(4); M[:3, :3] = R * s; M[:3, 3] = t
        return M

    def world(mid):
        M = local(mid)
        p = parent.get(mid)
        while p in models:
            M = local(p) @ M
            p = parent.get(p)
        return M

    out = []
    for mid, gid in geo_of.items():
        g = geoms[gid]
        name = models[mid].props[1].split("\x00")[0]
        verts = g.find("Vertices").props[0].reshape(-1, 3)
        idx = g.find("PolygonVertexIndex").props[0]
        uvl = g.find("LayerElementUV")
        uv = uvl.find("UV").props[0].reshape(-1, 2)
        uvi = uvl.find("UVIndex")
        mapping = uvl.find("MappingInformationType").props[0]
        uvi = uvi.props[0] if uvi is not None else None
        # 폴리곤을 부채꼴 삼각형으로
        tp, tu = [], []
        poly, pv = [], []
        for k, v in enumerate(idx):
            end = v < 0
            vi = ~v if end else v
            poly.append(vi)
            if mapping == "ByPolygonVertex":
                pv.append(uvi[k] if uvi is not None else k)
            else:
                pv.append(uvi[vi] if uvi is not None else vi)
            if end:
                for j in range(1, len(poly) - 1):
                    tp.append((poly[0], poly[j], poly[j + 1]))
                    tu.append((pv[0], pv[j], pv[j + 1]))
                poly, pv = [], []
        M = world(mid)
        pos = (np.c_[verts, np.ones(len(verts))] @ M.T)[:, :3]
        out.append((name, pos, uv, np.array(tp, int), np.array(tu, int)))
    return out
