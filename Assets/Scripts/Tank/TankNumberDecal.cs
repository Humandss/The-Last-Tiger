using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 505중전차대대 1944년 표시 방식 (Tiger1.info 등): 포탑 옆면에는 부대 문장 '돌격하는 기사', 전술 번호 "300"은 포방패의 굵은 포신 덮개 양옆에 크게.
///  - 표면 자리·방향은 포탑·포신 메시 콜라이더에 바깥에서 광선을 쏴서 찾고, 그림(Resources/Tank/knight_505, tiger_number_300)을
///    곡면을 따라 휘는 격자 메시로 붙임 (둥근 포신에서도 뜨지 않게)
///  - 기사는 늘 전차 앞쪽으로 달리게 (왼쪽 면은 좌우를 뒤집음). 번호는 양쪽 다 바로 읽히게
///  - 포탑·포신 자식("Marking_…")이라 함께 돌고 주퇴함. 알파 컷 재질이라 다른 물체 뒤에서는 제대로 가려짐
///  - 에디터 메뉴 Tools ▸ Tank ▸ Apply Tiger Markings로 씬에 미리 칠해 둘 수 있음 (그러면 게임에서 다시 칠하지 않음)
/// GameFlowBootstrap이 플레이어 전차에 붙임.
/// </summary>
public class TankNumberDecal : MonoBehaviour
{
    public const string Number = "300";
    public const string Prefix = "Marking_";

    // 기본 크기·위치 (에디터 메뉴도 이 값으로 칠함)
    public const float KnightHeight = 0.34f, KnightForward = 0.22f, KnightHeightAt = 0.6f;   // 실제 300호 사진처럼 포탑 옆면 앞쪽에 작게
    public const float NumberHeight = 0.20f, NumberAlongGun = 0.42f;
    public const float NumberBehindGunRoot = 0.375f;   // 포방패의 굵은 포신 덮개(지름 33cm, 길이 65cm) 한가운데 = 포신 뿌리에서 뒤로
    // 포탑 옆면 예비 궤도 (후기형 티거처럼 기사 문장 뒤쪽에 세로로 걸어 둠)
    // 포탑 수납함 뒷면 정중앙의 번호 (가운데 홈 폭 28cm 안에 들어가게: 높이 18cm → 가로 26cm)
    public const float RearNumberHeight = 0.18f, RearNumberHeightAt = 0.466f;
    public const int ExtraLeftLinks = 2;
    public const int SpareLinks = 3;   // 뒤쪽 둥근 해치(탄피 배출·탈출구)를 가리지 않게 3개만, 앞쪽으로
    public const float LinkLength = 0.66f, LinkPitch = 0.13f, LinkFrom = -0.05f, LinkHeightAt = 0.40f;

    private readonly List<Material> _mats = new List<Material>();

    public static void Attach(GameObject tank)
    {
        if (tank == null || tank.GetComponent<TankNumberDecal>() != null) return;
        tank.AddComponent<TankNumberDecal>();
    }

    private void Start()
    {
        // 미리 칠해 둔 표시가 있으면 그대로
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t.name.StartsWith(Prefix)) return;
        var k = Resources.Load<Texture2D>("Tank/knight_505");
        var n = Resources.Load<Texture2D>("Tank/tiger_number_" + Number);
        Material km = k != null ? NewDecalMaterial(k, "Knight505") : null;
        Material nm = n != null ? NewDecalMaterial(n, "TankNumber_" + Number) : null;
        Material sm = NewTrackSteel();
        if (km != null) _mats.Add(km);
        if (nm != null) _mats.Add(nm);
        Material st = TankStowage.NewMaterial();
        _mats.Add(sm); _mats.Add(st);
        Build(transform, km, nm, sm, st);
    }

    public static Material NewDecalMaterial(Texture2D tex, string name)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
        m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", new Color(0.92f, 0.92f, 0.9f));   // 살짝 바랜 페인트
        m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.5f); m.EnableKeyword("_ALPHATEST_ON");
        m.SetFloat("_Smoothness", 0.1f);
        m.renderQueue = 2450;
        return m;
    }

    /// <summary>예비 궤도용 녹슨 주강 (Resources/Tank/track_steel 질감)</summary>
    public static Material NewTrackSteel()
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "SpareTrack" };
        var tex = Resources.Load<Texture2D>("Tank/track_steel");
        if (tex != null) { m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", Color.white); }
        else m.SetColor("_BaseColor", new Color(0.2f, 0.19f, 0.18f));
        m.SetFloat("_Metallic", 0.7f);
        m.SetFloat("_Smoothness", 0.3f);
        return m;
    }

    /// <summary>있던 표시를 지우고 기사 문장·포신 번호·예비 궤도를 새로 붙임. 에디터에서도 씀</summary>
    public static void Build(Transform tank, Material knightMat, Material numberMat, Material trackMat = null, Material stowMat = null)
    {
        var old = new List<GameObject>();
        foreach (var t in tank.GetComponentsInChildren<Transform>(true))
            if (t.name.StartsWith(Prefix)) old.Add(t.gameObject);
        foreach (var o in old) BarrelKillRings.Kill(o);

        Vector3 fwd = tank.forward, right = tank.right, up = tank.up;

        // 포탑 옆면: 돌격하는 기사
        MeshCollider turretCol = null; float best = 0f;
        foreach (var mc in tank.GetComponentsInChildren<MeshCollider>())
        {
            if (mc.name.IndexOf("Turret", System.StringComparison.OrdinalIgnoreCase) < 0 || mc.GetComponent<MeshRenderer>() == null) continue;
            float v = mc.bounds.size.x * mc.bounds.size.z;
            if (v > best) { best = v; turretCol = mc; }
        }
        // 충돌체가 없는 전차(타이틀용 원본 프리팹)면 포탑 메시에 잠깐 충돌체를 붙여서 씀
        bool tempTurretCol = false;
        if (turretCol == null)
            foreach (var mf in tank.GetComponentsInChildren<MeshFilter>(false))
                if (mf.name.EndsWith("_Turret") && mf.sharedMesh != null && mf.GetComponent<MeshRenderer>() != null)
                {
                    turretCol = mf.gameObject.AddComponent<MeshCollider>();
                    turretCol.sharedMesh = mf.sharedMesh;
                    tempTurretCol = true;
                    Physics.SyncTransforms();
                    break;
                }
        var kTex = knightMat != null ? knightMat.GetTexture("_BaseMap") : null;
        if (kTex != null && turretCol != null)
        {
            Bounds b = turretCol.GetComponent<Renderer>().bounds;
            float y = Mathf.Lerp(b.min.y, b.max.y, KnightHeightAt);
            float halfLen = Vector3.Dot(b.extents, new Vector3(Mathf.Abs(fwd.x), Mathf.Abs(fwd.y), Mathf.Abs(fwd.z)));
            float w = KnightHeight * kTex.width / Mathf.Max(1f, kTex.height);
            foreach (float s in new[] { 1f, -1f })
            {
                Vector3 aim = new Vector3(b.center.x, y, b.center.z) + fwd * (halfLen * KnightForward);
                Paint(turretCol, turretCol.transform, up, aim + right * s * 6f, -right * s, w, KnightHeight, knightMat, s < 0f, Prefix + "Knight505");
            }
        }
        if (trackMat != null && turretCol != null)
        {
            Bounds b = turretCol.GetComponent<Renderer>().bounds;
            float halfLen = Vector3.Dot(b.extents, new Vector3(Mathf.Abs(fwd.x), Mathf.Abs(fwd.y), Mathf.Abs(fwd.z)));
            float y = Mathf.Lerp(b.min.y, b.max.y, LinkHeightAt);   // 포탑 옆벽 한가운데 (큐폴라 제외)
            var mesh = LinkMesh();
            foreach (float s in new[] { 1f, -1f })
                for (int i = 0; i < SpareLinks + (s < 0f ? ExtraLeftLinks : 0); i++)   // 왼쪽 면은 뒤에 둥근 해치가 없어 2개 더
                {
                    float along = halfLen * LinkFrom - i * LinkPitch;   // 마디 간격 그대로 → 핀 마디가 맞물린 한 줄
                    Vector3 aim = new Vector3(b.center.x, y, b.center.z) + fwd * along;
                    if (!turretCol.Raycast(new Ray(aim + right * s * 6f, -right * s), out RaycastHit h, 12f)) continue;
                    var go = new GameObject(Prefix + "SpareTrack", typeof(MeshFilter), typeof(MeshRenderer));
                    Vector3 n = h.normal;
                    Vector3 upAlong = Vector3.ProjectOnPlane(up, n).normalized;
                    go.transform.SetPositionAndRotation(h.point + n * 0.004f, Quaternion.LookRotation(n, upAlong));
                    go.transform.SetParent(turretCol.transform, true);
                    go.GetComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.GetComponent<MeshRenderer>();
                    mr.sharedMaterial = trackMat;
                    SpareTrackArmor.Register(go.transform, mesh);   // 포탑 옆 예비 궤도 = 덧댄 장갑
                }
        }

        // 포신 뿌리: 전술 번호
        Transform gun = BarrelKillRings.FindGun(tank);
        var gunCol = gun != null ? gun.GetComponent<Collider>() : null;
        var nTex = numberMat != null ? numberMat.GetTexture("_BaseMap") : null;
        // 번호는 포방패에 붙은 굵은 포신 덮개에 크게. 포방패 메시를 못 찾으면 예전처럼 포신 뿌리에 작게
        MeshFilter mantlet = null;
        foreach (var mf in tank.GetComponentsInChildren<MeshFilter>(false))
            if (mf.name.EndsWith("_Mantlet") && mf.sharedMesh != null) { mantlet = mf; break; }
        if (nTex != null && gun != null && mantlet != null)
        {
            var probe = new GameObject("_DecalProbe") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                probe.transform.SetPositionAndRotation(mantlet.transform.position, mantlet.transform.rotation);
                probe.transform.localScale = mantlet.transform.lossyScale;
                var pc = probe.AddComponent<MeshCollider>();
                pc.sharedMesh = mantlet.sharedMesh;
                Physics.SyncTransforms();
                Vector3 c = gun.TransformPoint(new Vector3(0f, 0f, -NumberBehindGunRoot));
                Vector3 side = Vector3.ProjectOnPlane(right, gun.forward).normalized;
                float w = NumberHeight * nTex.width / Mathf.Max(1f, nTex.height);
                foreach (float s in new[] { 1f, -1f })
                    PaintOn(pc, mantlet.transform, up, c + side * s * 2f, -side * s, w, NumberHeight, numberMat, false, Prefix + "Number" + Number);
            }
            finally { Object.DestroyImmediate(probe); }
        }
        else if (nTex != null && gunCol != null)
        {
            const float smallH = 0.11f;
            Vector3 c = gun.TransformPoint(new Vector3(0f, 0f, NumberAlongGun));
            Vector3 side = Vector3.ProjectOnPlane(right, gun.forward).normalized;
            float w = smallH * nTex.width / Mathf.Max(1f, nTex.height);
            foreach (float s in new[] { 1f, -1f })
                Paint(gunCol, gun, up, c + side * s * 2f, -side * s, w, smallH, numberMat, false, Prefix + "Number" + Number);
        }

        // 포탑 뒤(수납함 뒷면) 정중앙에도 번호: 가운데 홈(폭 28cm)의 평평한 면 안에 "300"이 통째로 들어가는 크기
        if (nTex != null && turretCol != null)
        {
            Bounds b = turretCol.GetComponent<Renderer>().bounds;
            float w = RearNumberHeight * nTex.width / Mathf.Max(1f, nTex.height);
            Vector3 aim = new Vector3(b.center.x, Mathf.Lerp(b.min.y, b.max.y, RearNumberHeightAt), b.center.z);
            Paint(turretCol, turretCol.transform, up, aim - fwd * 6f, fwd, w, RearNumberHeight, numberMat, false, Prefix + "Number" + Number + "_Rear");
        }

        // 적재물 (제리캔·상자·양동이·방수포·공구함·철모)
        if (stowMat != null) TankStowage.Build(tank, stowMat, turretCol, trackMat);
        if (tempTurretCol) BarrelKillRings.Kill(turretCol);
    }

    /// <summary>
    /// from에서 dir 방향으로 쏴서 맞은 표면에, 바깥을 보게 그림을 붙임. mirror = 좌우 뒤집기.
    /// 평평한 판이 아니라 격자 메시의 점마다 표면에 다시 쏴서 붙임 → 둥근 포신·포탑 곡면에 딱 붙음 (가장자리가 뜨지 않게)
    /// </summary>
    private static void Paint(Collider col, Transform parent, Vector3 up, Vector3 from, Vector3 dir, float width, float height, Material mat, bool mirror, string name, float u0 = 0f, float u1 = 1f)
    {
        // 볼록(Convex) 메시 콜라이더는 실제 표면이 아니라 감싼 껍데기라 그림이 뜸 → 같은 메시로 오목 콜라이더를 잠깐 만들어 거기에 쏨
        GameObject probe = null;
        if (col is MeshCollider mc0 && mc0.convex && mc0.sharedMesh != null)
        {
            probe = new GameObject("_DecalProbe") { hideFlags = HideFlags.HideAndDontSave };
            probe.transform.SetPositionAndRotation(col.transform.position, col.transform.rotation);
            probe.transform.localScale = col.transform.lossyScale;
            var pc = probe.AddComponent<MeshCollider>();
            pc.sharedMesh = mc0.sharedMesh;
            Physics.SyncTransforms();
            col = pc;
        }
        try { PaintOn(col, parent, up, from, dir, width, height, mat, mirror, name, u0, u1); }
        finally { if (probe != null) Object.DestroyImmediate(probe); }
    }

    private static void PaintOn(Collider col, Transform parent, Vector3 up, Vector3 from, Vector3 dir, float width, float height, Material mat, bool mirror, string name, float u0 = 0f, float u1 = 1f)
    {
        if (!col.Raycast(new Ray(from, dir), out RaycastHit h, 12f)) return;
        Vector3 n = h.normal;
        Vector3 v = Vector3.ProjectOnPlane(up, n).normalized;          // 그림 위쪽
        Vector3 u = Vector3.Cross(n, v).normalized;                     // 그림 오른쪽 (바깥에서 볼 때)
        if (mirror) u = -u;

        const int NX = 16, NY = 8;
        const float Lift = 0.0025f;                                     // 표면에서 2.5mm (깜빡임 방지)
        var verts = new Vector3[(NX + 1) * (NY + 1)];
        var uvs = new Vector2[verts.Length];
        for (int y = 0; y <= NY; y++)
            for (int x = 0; x <= NX; x++)
            {
                float fx = x / (float)NX, fy = y / (float)NY;
                Vector3 p = h.point + u * ((fx - 0.5f) * width) + v * ((fy - 0.5f) * height);
                Vector3 onSurf = p + n * Lift;
                // 바깥에서 표면 쪽으로 쏴서 맨 바깥 표면을 찾되, 그림 판에서 너무 튀어나온 것(고리·공구함 등)은 무시
                if (col.Raycast(new Ray(p + n * 0.25f, -n), out RaycastHit hh, 0.5f)
                    && Vector3.Dot(hh.point - p, n) < 0.04f && Vector3.Dot(hh.normal, n) > 0.3f)
                    onSurf = hh.point + n * Lift;
                int k = y * (NX + 1) + x;
                verts[k] = parent.InverseTransformPoint(onSurf);
                uvs[k] = new Vector2(Mathf.Lerp(u0, u1, fx), fy);   // u0~u1 = 그림의 일부만 (숫자 한 자씩)
            }
        var tris = new int[NX * NY * 6];
        int t = 0;
        for (int y = 0; y < NY; y++)
            for (int x = 0; x < NX; x++)
            {
                int a = y * (NX + 1) + x, b = a + 1, c = a + NX + 1, d = c + 1;
                tris[t++] = a; tris[t++] = c; tris[t++] = b;
                tris[t++] = b; tris[t++] = c; tris[t++] = d;
            }
        var mesh = new Mesh { name = name };
        mesh.vertices = verts; mesh.uv = uvs; mesh.triangles = tris;
        mesh.RecalculateNormals(); mesh.RecalculateBounds();
        // 앞면이 바깥(n)을 보게: 아니면 삼각형 순서를 뒤집음
        Vector3 meshN = parent.TransformDirection(mesh.normals[verts.Length / 2]);
        if (Vector3.Dot(meshN, n) < 0f)
        {
            for (int k = 0; k < tris.Length; k += 3) { int tmp = tris[k + 1]; tris[k + 1] = tris[k + 2]; tris[k + 2] = tmp; }
            mesh.triangles = tris;
            mesh.RecalculateNormals();
        }

        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    /// <summary>
    /// 티거 궤도 한 짝 (Kgs 63/725/130: 폭 725mm를 세로로, 마디 130mm). 로컬 +z = 바깥(장갑에서 멀어지는 쪽), +y = 위, x = 이어지는 방향.
    /// 바퀴 쪽 면이 밖을 보게 걸린 모습:
    ///  - 양쪽 가장자리의 핀 마디 (둥근 관을 10칸으로 나눠 왼쪽은 짝수 칸, 오른쪽은 홀수 칸 → 옆 궤도와 맞물려 한 줄의 관이 됨)
    ///  - 마디에서 몸통으로 이어지는 팔, 가운데 몸통 (구동륜 이빨 구멍 2개는 뚫려 있어 뒤 장갑이 보임)
    ///  - 가운데 유도 돌기 2개 (위로 갈수록 좁아지는 이빨)
    /// 간격을 LinkPitch로 두면 서로 이어진 궤도 줄이 됨.
    /// </summary>
    public static Mesh LinkMesh()
    {
        var v = new List<Vector3>(); var t = new List<int>();
        float L = LinkLength, P = LinkPitch;

        // 윗면이 줄어드는 상자 (top = 윗면 크기 비율). z 방향으로 세움
        void Block(Vector3 c, Vector3 sz, float topX = 1f, float topY = 1f)
        {
            Vector3 h = sz * 0.5f;
            Vector3[] q =
            {
                new Vector3(-h.x,-h.y,-h.z), new Vector3(h.x,-h.y,-h.z), new Vector3(h.x,h.y,-h.z), new Vector3(-h.x,h.y,-h.z),
                new Vector3(-h.x*topX,-h.y*topY,h.z), new Vector3(h.x*topX,-h.y*topY,h.z), new Vector3(h.x*topX,h.y*topY,h.z), new Vector3(-h.x*topX,h.y*topY,h.z),
            };
            int[][] f = { new[]{0,3,2,1}, new[]{4,5,6,7}, new[]{0,1,5,4}, new[]{3,7,6,2}, new[]{0,4,7,3}, new[]{1,2,6,5} };
            foreach (var face in f)
            {
                int o = v.Count;
                foreach (int k in face) v.Add(c + q[k]);
                t.AddRange(new[] { o, o + 1, o + 2, o, o + 2, o + 3 });
            }
        }
        // y축 방향 둥근 관 한 토막 (양끝 막음)
        void Tube(float x, float z, float y0, float y1, float r)
        {
            const int seg = 8;
            int o = v.Count;
            for (int k = 0; k < 2; k++)
                for (int a = 0; a <= seg; a++)
                {
                    float ang = a * Mathf.PI * 2f / seg;
                    v.Add(new Vector3(x + r * Mathf.Cos(ang), k == 0 ? y0 : y1, z + r * Mathf.Sin(ang)));
                }
            for (int a = 0; a < seg; a++)
            {
                int A = o + a, B = o + seg + 1 + a;
                t.AddRange(new[] { A, B, B + 1, A, B + 1, A + 1 });
            }
            foreach (int k in new[] { 0, 1 })
            {
                int c = v.Count; v.Add(new Vector3(x, k == 0 ? y0 : y1, z));
                int ring = v.Count;
                for (int a = 0; a <= seg; a++)
                {
                    float ang = a * Mathf.PI * 2f / seg;
                    v.Add(new Vector3(x + r * Mathf.Cos(ang), k == 0 ? y0 : y1, z + r * Mathf.Sin(ang)));
                }
                for (int a = 0; a < seg; a++)
                    if (k == 0) t.AddRange(new[] { c, ring + a, ring + a + 1 }); else t.AddRange(new[] { c, ring + a + 1, ring + a });
            }
        }

        // 두께는 인게임 궤도(약 8.6cm)와 같게
        const float tubeR = 0.038f, tubeZ = 0.042f, bodyHalf = 0.04f, bodyT = 0.078f;
        const int cells = 10;
        float cell = L / cells;
        for (int i = 0; i < cells; i++)
        {
            float y0 = -L * 0.5f + i * cell + 0.003f, y1 = y0 + cell - 0.006f;
            float side = (i % 2 == 0) ? -1f : 1f;
            Tube(side * P * 0.5f, tubeZ, y0, y1, tubeR);                                                   // 핀 마디
            float armW = P * 0.5f - bodyHalf + 0.004f;
            Block(new Vector3(side * (bodyHalf + armW * 0.5f - 0.002f), (y0 + y1) * 0.5f, 0.04f), new Vector3(armW, y1 - y0, 0.066f));   // 팔
        }
        // 몸통: 구동륜 이빨 구멍 2곳(±0.36L)을 비우고 세 토막으로
        float hole = L * 0.05f, holeAt = L * 0.36f;
        Block(new Vector3(0f, 0f, bodyT * 0.5f + 0.004f), new Vector3(bodyHalf * 2f, (holeAt - hole) * 2f, bodyT));
        foreach (float sgn in new[] { -1f, 1f })
        {
            float a = holeAt + hole, b = L * 0.5f;
            Block(new Vector3(0f, sgn * (a + b) * 0.5f, bodyT * 0.5f + 0.004f), new Vector3(bodyHalf * 2f, b - a, bodyT));
            // 구멍 양옆 테두리 (얇게 남은 살)
            foreach (float sx in new[] { -1f, 1f })
                Block(new Vector3(sx * (bodyHalf - 0.008f), sgn * holeAt, bodyT * 0.5f + 0.004f), new Vector3(0.016f, hole * 2f, bodyT));
            // 유도 돌기 (이빨): 넓은 밑동 → 좁은 끝
            Block(new Vector3(0f, sgn * L * 0.12f, bodyT + 0.004f + 0.045f), new Vector3(0.062f, L * 0.11f, 0.09f), 0.38f, 0.5f);
            // 바퀴가 구르는 면의 살짝 솟은 턱
            Block(new Vector3(0f, sgn * L * 0.25f, bodyT + 0.007f), new Vector3(bodyHalf * 1.7f, L * 0.1f, 0.006f), 0.9f, 0.95f);
        }
        Block(new Vector3(0f, 0f, bodyT + 0.007f), new Vector3(bodyHalf * 1.2f, L * 0.1f, 0.006f), 0.85f, 0.9f);   // 돌기 사이 보강살

        var uv = new List<Vector2>(v.Count);
        foreach (var p in v) uv.Add(new Vector2(p.x / 0.2f + 0.5f + p.z * 1.7f, p.y / L + 0.5f));
        var m = new Mesh { name = "TigerTrackLink" };
        m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
        m.RecalculateNormals(); m.RecalculateBounds();
        return m;
    }

    private void OnDestroy()
    {
        foreach (var m in _mats) if (m != null) Destroy(m);
    }
}
