using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 베테랑 전차의 적재물 (당시 전차병들이 차체·포탑에 달고 다니던 것들). 전부 코드로 만든 작은 모델.
/// 얹어 둔 게 아니라 고정된 모습: 용접한 틀·받침쇠·고정판, 가죽 끈과 버클, 장갑판의 고리.
///  - 후면판 왼쪽: 제리캔 3개 거치대 (엔진 데크 위 라디에이터 그릴은 비워 둠)
///  - 후면판 오른쪽: 받침쇠에 묶은 나무 상자, 그 아래 걸어 둔 양동이
///  - 포탑 수납함 위: 끈으로 묶은 방수포.  포탑 수납함 양옆: 걸어 둔 철모
///  - 차체 앞 아래 장갑판: 예비 궤도 한 줄(14개, 마디가 맞물림) + 누름대 2줄
///  - 차체 옆면: 공구함(왼쪽), 위장망 말이(오른쪽), 뒤쪽에 포신 청소봉(원래 상판에 있던 것을 옮겨 고정쇠로 잡음)
/// 자리는 차체·포탑 메시에 광선을 쏴서 표면을 찾아 붙임. 이름은 "Marking_Stow_…" → 표시 지우기·다시 굽기와 함께 관리됨.
/// 색은 팔레트 텍스처(Resources/Tank/stowage_palette) 한 장 + 재질 하나. 충돌체 없음 (전투에 영향 없음).
/// TankNumberDecal.Build가 부름.
/// </summary>
public static class TankStowage
{
    private const int Paint = 0, Wood = 1, Canvas = 2, Steel = 3, Helmet = 4, Leather = 5, Rust = 6, Zinc = 7;

    public static Material NewMaterial()
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "TigerStowage" };
        var tex = Resources.Load<Texture2D>("Tank/stowage_palette");
        if (tex != null) m.SetTexture("_BaseMap", tex);
        m.SetFloat("_Smoothness", 0.12f);
        return m;
    }

    public static void Build(Transform tank, Material mat, MeshCollider turretCol, Material trackMat = null)
    {
        if (tank == null || mat == null) return;
        MeshFilter hull = null;
        foreach (var mf in tank.GetComponentsInChildren<MeshFilter>(false))
            // 오브젝트 이름 또는 메시 이름으로 찾음 (원본 프리팹은 루트가 곧 차체라 오브젝트 이름이 _Hull이 아님)
            if (mf.sharedMesh != null && mf.GetComponent<Renderer>() != null && (mf.name.EndsWith("_Hull") || mf.sharedMesh.name.EndsWith("_Hull"))) { hull = mf; break; }
        if (hull == null) { Debug.LogWarning("[TankStowage] 차체 메시(_Hull)를 찾지 못해 적재물을 붙이지 못했습니다: " + tank.name); return; }

        Vector3 up = tank.up, right = tank.right;
        // 진짜 앞쪽: 포신이 있는 쪽
        Bounds hb = hull.GetComponent<Renderer>().bounds;
        Vector3 front = FrontOf(tank, hb.center);
        // 차체 크기 (전차 축 기준)
        Bounds lb = hull.sharedMesh.bounds;
        float lo = float.MaxValue, hi = float.MinValue, yLo = float.MaxValue, yHi = float.MinValue;
        Vector3 c0 = hull.transform.TransformPoint(lb.center);
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            Vector3 w = hull.transform.TransformPoint(corner) - c0;
            float f = Vector3.Dot(w, front), y = Vector3.Dot(w, up);
            lo = Mathf.Min(lo, f); hi = Mathf.Max(hi, f); yLo = Mathf.Min(yLo, y); yHi = Mathf.Max(yHi, y);
        }
        // 차체 가운데 선 기준 점: 뒤끝에서 앞으로 fromRear, 옆으로 side, 높이 비율 h01
        Vector3 At(float fromRear, float side, float h01) => c0 + front * (lo + fromRear) + right * side + up * Mathf.Lerp(yLo, yHi, h01);

        GameObject hullProbe = Probe(hull, out Collider hullCol);
        GameObject turretProbe = null; Collider tCol = null; Transform turretT = null;
        if (turretCol != null && turretCol.GetComponent<MeshFilter>() != null)
        {
            turretT = turretCol.transform;
            turretProbe = Probe(turretCol.GetComponent<MeshFilter>(), out tCol);
        }
        try
        {
            // ---- 후면판 (뒤에서 앞으로 쏨). 가운데는 배기구라 양옆에 ----
            OnSide(hullCol, hull.transform, At(-3f, -1.12f, 0.62f), front, up, JerryRack(), mat, "JerryRack", 0f);
            OnSide(hullCol, hull.transform, At(-3f, 1.1f, 0.66f), front, up, CrateRear(), mat, "Crate", 0f);
            OnSide(hullCol, hull.transform, At(-3f, 1.12f, 0.42f), front, up, Bucket(), mat, "Bucket", 5f);

            // ---- 차체 앞 아래 장갑판: 예비 궤도 한 줄 (실제 티거처럼) + 누름대 ----
            if (trackMat != null)
            {
                var link = TankNumberDecal.LinkMesh();
                const int count = 14;
                float pitch = TankNumberDecal.LinkPitch;                              // 마디가 맞물린 한 줄
                // 판 높이를 못 맞히는 경우에 대비해 몇 가지 높이를 차례로 시도 (가운데 광선이 앞을 보는 판에 맞는 첫 높이)
                float useH = -1f; string why = "광선이 차체에 맞지 않음";
                foreach (float h01 in new[] { FrontTrackHeight, 0.27f, 0.34f, 0.23f, 0.38f })
                {
                    Vector3 from = c0 + front * (hi + 3f) + up * Mathf.Lerp(yLo, yHi, h01);
                    if (!hullCol.Raycast(new Ray(from, -front), out RaycastHit h, 14f)) continue;
                    if (Vector3.Dot(h.normal, front) < 0.3f) { why = $"맞은 면이 앞을 보지 않음 (법선·앞 = {Vector3.Dot(h.normal, front):F2})"; continue; }
                    useH = h01; break;
                }
                int placed = 0;
                if (useH >= 0f)
                    for (int i = 0; i < count; i++)
                    {
                        float x = (i - (count - 1) * 0.5f) * pitch;
                        Vector3 from = c0 + front * (hi + 3f) + right * x + up * Mathf.Lerp(yLo, yHi, useH);
                        if (!hullCol.Raycast(new Ray(from, -front), out RaycastHit h, 14f)) continue;
                        Vector3 n = h.normal;
                        if (Vector3.Dot(n, front) < 0.3f) continue;
                        Vector3 u = Vector3.ProjectOnPlane(up, n).normalized;
                        var rot = Quaternion.LookRotation(n, u);
                        Spawn(hull.transform, h.point + n * 0.003f, rot, link, trackMat, "FrontTrack");
                        placed++;
                        if (i == count / 2)                                            // 가운데쯤에서 누름대를 한 번 (줄 전체를 가로지름)
                            Spawn(hull.transform, h.point - right * (pitch * 0.5f), rot, TrackBars(count * pitch), mat, "FrontTrackBars");
                    }
                if (placed == 0) Debug.LogWarning($"[TankStowage] 차체 앞 예비 궤도를 붙이지 못했습니다: {why}. 차체 = {hull.name}, 앞 방향 = {front}");
                else Debug.Log($"[TankStowage] 차체 앞 예비 궤도 {placed}/{count}개를 붙였습니다 (높이 비율 {useH:F2}).");
            }
            else Debug.LogWarning("[TankStowage] 궤도 재질이 없어 차체 앞 예비 궤도를 건너뜁니다.");

            // ---- 차체 옆면 ----
            // (뒤쪽 0.65~1.76m는 옮겨 단 포신 청소봉 자리 → 공구함·위장망은 그 앞)
            OnSide(hullCol, hull.transform, At(2.15f, -6f, 0.70f), right, up, Toolbox(), mat, "Toolbox", 0f);
            OnSide(hullCol, hull.transform, At(2.42f, 6f, 0.70f), -right, up, SideRoll(), mat, "CamoNet", 0f);
            // 청소봉 고정쇠 (봉 바로 위 빈 장갑판에 붙어 아래로 감쌈)
            foreach (float d in new[] { 0.9f, 1.5f })
            {
                OnSide(hullCol, hull.transform, At(d, -6f, 0.862f), right, up, RodClamp(), mat, "RodClamp", 0f);
                OnSide(hullCol, hull.transform, At(d, 6f, 0.862f), -right, up, RodClamp(), mat, "RodClamp", 0f);
            }

            // ---- 포탑: 수납함 위 방수포, 수납함 양옆 철모 ----
            if (tCol != null)
            {
                Bounds tb = turretCol.GetComponent<Renderer>().bounds;
                float tHalf = Vector3.Dot(tb.extents, new Vector3(Mathf.Abs(front.x), Mathf.Abs(front.y), Mathf.Abs(front.z)));
                Vector3 rear = tb.center - front * (tHalf - 0.22f);
                OnTop(tCol, turretT, rear + up * 5f, up, front, Roll(0.95f, 0.12f, 3), mat, "Tarp", 0f);
                float hy = Mathf.Lerp(tb.min.y, tb.max.y, 0.40f) - tb.center.y;
                Vector3 hp = tb.center - front * (tHalf - 0.30f) + up * hy;
                OnSide(tCol, turretT, hp - right * 6f, right, up, HelmetMesh(), mat, "Helmet", -10f);
                OnSide(tCol, turretT, hp + right * 6f, -right, up, HelmetMesh(), mat, "Helmet", 8f);
            }
        }
        finally
        {
            if (hullProbe != null) Object.DestroyImmediate(hullProbe);
            if (turretProbe != null) Object.DestroyImmediate(turretProbe);
        }
    }

    /// <summary>전차의 진짜 앞 방향: 구동륜(Sprocket)이 있는 쪽 (티거는 앞바퀴 굴림). 없으면 포신이 있는 쪽 (포탑이 돌아가 있으면 틀릴 수 있음)</summary>
    public static Vector3 FrontOf(Transform tank, Vector3 hullCenter)
    {
        Vector3 f = tank.forward;
        foreach (var t in tank.GetComponentsInChildren<Transform>(true))
            if (t.name.Contains("Sprocket"))
            {
                float d = Vector3.Dot(t.position - hullCenter, f);
                if (Mathf.Abs(d) > 0.5f) return d < 0f ? -f : f;
            }
        Transform gun = BarrelKillRings.FindGun(tank);
        var gr = gun != null ? gun.GetComponent<Renderer>() : null;
        if (gr != null && Vector3.Dot(gr.bounds.center - hullCenter, f) < 0f) return -f;
        return f;
    }

    // ================= IS-2 (최종 보스) =================

    /// <summary>물리 엔진 없이 메시 삼각형에 직접 광선을 쏨 (프리팹 편집 화면에서는 물리 광선을 믿을 수 없어서)</summary>
    private class MeshCaster
    {
        private readonly Vector3[] _v; private readonly int[] _t;
        public MeshCaster(MeshFilter mf)
        {
            var m = mf.sharedMesh; _t = m.triangles;
            var lv = m.vertices; _v = new Vector3[lv.Length];
            var w = mf.transform.localToWorldMatrix;
            for (int i = 0; i < lv.Length; i++) _v[i] = w.MultiplyPoint3x4(lv[i]);
        }
        public bool Raycast(Vector3 o, Vector3 d, float max, out Vector3 point, out Vector3 normal)
        {
            float best = max; point = default; normal = default; bool hit = false;
            for (int i = 0; i < _t.Length; i += 3)
            {
                Vector3 a = _v[_t[i]], e1 = _v[_t[i + 1]] - a, e2 = _v[_t[i + 2]] - a;
                Vector3 n = Vector3.Cross(e1, e2);
                if (Vector3.Dot(n, d) >= 0f) continue;                    // 뒷면
                Vector3 p = Vector3.Cross(d, e2);
                float det = Vector3.Dot(e1, p);
                if (Mathf.Abs(det) < 1e-9f) continue;
                float inv = 1f / det;
                Vector3 s = o - a;
                float u = Vector3.Dot(s, p) * inv; if (u < 0f || u > 1f) continue;
                Vector3 q = Vector3.Cross(s, e1);
                float vv = Vector3.Dot(d, q) * inv; if (vv < 0f || u + vv > 1f) continue;
                float dist = Vector3.Dot(e2, q) * inv;
                if (dist <= 0f || dist >= best) continue;
                best = dist; point = o + d * dist; normal = n.normalized; hit = true;
            }
            return hit;
        }
    }

    /// <summary>
    /// 최종 보스 IS-2의 적재물 (1944년 소련 중전차의 흔한 모습):
    ///  - 왼쪽 뒤 펜더 상자 위: 진창 탈출용 통나무 (쇠 띠 2줄로 묶음)
    ///  - 오른쪽 뒤 펜더 상자 위: 방수포 말이 + 모포 말이
    ///  - 차체 앞 아래 장갑판: 예비 궤도 한 줄
    /// 프리팹 안에 미리 구워 둠 (Tools ▸ Tank ▸ Apply IS-2 Veteran Kit). 충돌체 없음.
    /// </summary>
    public static void BuildIS2(Transform tank, Material mat, Material trackMat)
    {
        if (tank == null || mat == null) return;
        MeshFilter hull = null, gun = null;
        foreach (var mf in tank.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            if (mf.name == "IS_2_Hull") hull = mf; else if (mf.name == "IS_2_Gun") gun = mf;
        }
        if (hull == null) { Debug.LogWarning("[TankStowage] IS_2_Hull을 찾지 못해 IS-2 적재물을 붙이지 못했습니다."); return; }

        Vector3 up = tank.up, right = tank.right, front = tank.forward;
        Bounds lb = hull.sharedMesh.bounds;
        Vector3 c0 = hull.transform.TransformPoint(lb.center);
        // 앞 = 포신이 있는 쪽 (IS-2는 뒷바퀴 굴림이라 구동륜으로 판단하면 안 됨)
        if (gun != null && Vector3.Dot(gun.transform.TransformPoint(gun.sharedMesh.bounds.center) - c0, front) < 0f) front = -front;
        float lo = float.MaxValue, hi = float.MinValue, yLo = float.MaxValue, yHi = float.MinValue;
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            Vector3 w = hull.transform.TransformPoint(corner) - c0;
            float f = Vector3.Dot(w, front), y = Vector3.Dot(w, up);
            lo = Mathf.Min(lo, f); hi = Mathf.Max(hi, f); yLo = Mathf.Min(yLo, y); yHi = Mathf.Max(yHi, y);
        }
        Vector3 At(float fromRear, float side, float h01) => c0 + front * (lo + fromRear) + right * side + up * Mathf.Lerp(yLo, yHi, h01);
        var hc = new MeshCaster(hull);

        void Top(Vector3 above, Mesh mesh, string name, float yaw)
        {
            if (!hc.Raycast(above + up * 4f, -up, 12f, out Vector3 p, out Vector3 nn)) return;
            Vector3 n = Vector3.Dot(nn, up) > 0.7f ? nn : up;
            Vector3 f = Vector3.ProjectOnPlane(front, n).normalized;
            Spawn(hull.transform, p, Quaternion.AngleAxis(yaw, n) * Quaternion.LookRotation(f, n), mesh, mat, name);
        }

        // 뒤 펜더 상자(차체 뒤끝에서 0.75~2.85m, 옆으로 ±1.36m) 위
        Top(At(1.82f, -1.36f, 1f), Log(2.0f, 0.09f), "Log", 0f);
        Top(At(2.30f, 1.36f, 1f), Roll(0.95f, 0.11f, 2), "Tarp", 90f);
        Top(At(1.25f, 1.36f, 1f), Roll(0.60f, 0.09f, 2), "Bedroll", 90f);

        // 차체 앞 아래 장갑판의 예비 궤도.
        // 판의 실제 범위를 먼저 잼: 가운데 선을 따라 높이를 훑어, 앞을 보는 같은 기울기의 면이 이어지는 가장 긴 구간을 찾음.
        // 판이 궤도 길이보다 높으면 세워서 한 줄, 낮으면 눕혀서 여러 단 (판 밖으로 삐져나와 뜨지 않게)
        if (trackMat != null)
        {
            var hits = new List<(Vector3 p, Vector3 n)>();
            var best = new List<(Vector3 p, Vector3 n)>();
            for (float h01 = 0.08f; h01 <= 0.62f; h01 += 0.01f)   // 위쪽 경사 장갑(글라시스)은 빼고 아래 판만
            {
                Vector3 from = c0 + front * (hi + 3f) + up * Mathf.Lerp(yLo, yHi, h01);
                bool ok = hc.Raycast(from, -front, 14f, out Vector3 p, out Vector3 n)
                          && Vector3.Dot(n, front) > 0.3f && Mathf.Abs(Vector3.Dot(n, up)) < 0.85f
                          && (hits.Count == 0 || Vector3.Dot(n, hits[0].n) > 0.985f);
                if (ok) { hits.Add((p, n)); continue; }
                if (hits.Count > best.Count) best = new List<(Vector3, Vector3)>(hits);
                hits.Clear();
                // 이 높이가 새 면의 시작일 수도 있음
                if (hc.Raycast(from, -front, 14f, out p, out n) && Vector3.Dot(n, front) > 0.3f && Mathf.Abs(Vector3.Dot(n, up)) < 0.85f) hits.Add((p, n));
            }
            if (hits.Count > best.Count) best = hits;

            int placed = 0;
            if (best.Count >= 8)
            {
                Vector3 n = best[0].n;
                Vector3 mid = (best[0].p + best[best.Count - 1].p) * 0.5f;
                float plateH = Vector3.Distance(best[0].p, best[best.Count - 1].p);
                Vector3 u = Vector3.ProjectOnPlane(up, n).normalized;
                Vector3 across = Vector3.Cross(u, n).normalized;          // 판 위의 가로 방향
                var link = TankNumberDecal.LinkMesh();
                float pitch = TankNumberDecal.LinkPitch, len = TankNumberDecal.LinkLength;
                var rot = Quaternion.LookRotation(n, u);
                if (plateH >= len + 0.06f)
                {
                    const int count = 6;                                   // 세워서 한 줄
                    for (int i = 0; i < count; i++, placed++)
                        Spawn(hull.transform, mid + across * ((i - (count - 1) * 0.5f) * pitch) + n * 0.003f, rot, link, trackMat, "FrontTrack");
                    Spawn(hull.transform, mid, rot, TrackBars(count * pitch), mat, "FrontTrackBars");
                }
                else
                {
                    // 눕혀서: 가로 2칸 × 세로 여러 단 (단 사이는 마디 간격 → 위아래로 맞물림)
                    int rows = Mathf.Clamp(Mathf.FloorToInt((plateH - 0.08f) / pitch), 1, 4);
                    var lay = rot * Quaternion.Euler(0f, 0f, 90f);
                    for (int r = 0; r < rows; r++)
                        for (int c = 0; c < 2; c++, placed++)
                            Spawn(hull.transform, mid + u * ((r - (rows - 1) * 0.5f) * pitch) + across * ((c - 0.5f) * (len + 0.03f)) + n * 0.003f, lay, link, trackMat, "FrontTrack");
                }
                Debug.Log($"[TankStowage] IS-2 차체 앞 예비 궤도 {placed}개 (장갑판 높이 {plateH:F2}m, {(plateH >= len + 0.06f ? "세움" : "눕힘")}).");
            }
            else Debug.LogWarning("[TankStowage] IS-2 차체 앞 예비 궤도를 붙일 면을 찾지 못했습니다.");
        }
    }

    /// <summary>진창 탈출용 통나무 (축 z = 전차 앞뒤, 바닥에 놓임). 쇠 띠 2줄 + 받침쇠</summary>
    private static Mesh Log(float length, float r)
    {
        var b = new B();
        float h = length * 0.5f;
        b.Lathe(new Vector3(0f, r * 0.95f, 0f), AxisZ, new[]
        {
            new Vector2(0f, -h), new Vector2(r * 0.92f, -h), new Vector2(r, -h + 0.03f), new Vector2(r * 0.95f, -h * 0.3f),
            new Vector2(r * 1.02f, h * 0.35f), new Vector2(r * 0.97f, h - 0.03f), new Vector2(r * 0.9f, h), new Vector2(0f, h),
        }, 10, Wood);
        foreach (float z in new[] { -h * 0.6f, h * 0.6f })
        {
            b.Lathe(new Vector3(0f, r * 0.95f, z), AxisZ, new[] { new Vector2(r * 1.04f, -0.018f), new Vector2(r * 1.06f, 0f), new Vector2(r * 1.04f, 0.018f) }, 10, Steel);
            foreach (float x in new[] { -1f, 1f })
            {
                b.Box(new Vector3(x * r * 1.08f, r * 0.5f, z), new Vector3(0.008f, r * 1.0f, 0.036f), Steel);
                b.Box(new Vector3(x * r * 1.25f, 0.008f, z), new Vector3(0.06f, 0.016f, 0.05f), Steel);
            }
        }
        return b.ToMesh("Log");
    }

    public const string HullMeshName = "Tiger300_Hull";
    /// <summary>앞 아래 장갑판 한가운데 높이 (차체 높이 대비)</summary>
    public const float FrontTrackHeight = 0.306f;

    /// <summary>
    /// 차체 메시 사본을 만들어, 상판 양옆에 놓인 포신 청소봉 묶음(3개씩 2묶음)을 옆면 뒤쪽으로 옮김.
    /// 봉은 "길이 방향으로 길고 아주 가는 덩어리"로 찾음. 길이 방향은 그대로라 평행 이동만 하면 됨:
    /// 뒤로 2.06m, 옆 장갑판 바깥으로, 상판 모서리 아래로 3단. 못 찾으면 null.
    /// front/up/right = 차체 메시 로컬 공간의 전차 앞·위·오른쪽 방향
    /// </summary>
    public static Mesh RodsToSide(Mesh src, Vector3 front, Vector3 up, Vector3 right)
    {
        if (src == null) return null;
        var verts = src.vertices;
        var tris = src.triangles;
        // 같은 자리의 정점은 하나로 보고 덩어리 나누기
        var idOf = new Dictionary<Vector3Int, int>();
        var par = new int[verts.Length];
        for (int i = 0; i < verts.Length; i++)
        {
            var key = Vector3Int.RoundToInt(verts[i] * 20000f / Mathf.Max(1e-6f, src.bounds.size.magnitude));
            if (!idOf.TryGetValue(key, out int id)) { id = i; idOf[key] = i; }
            par[i] = id;
        }
        int Find(int a) { while (par[a] != a) { par[a] = par[par[a]]; a = par[a]; } return a; }
        for (int i = 0; i < tris.Length; i += 3)
        {
            int a = Find(tris[i]), b = Find(tris[i + 1]), c = Find(tris[i + 2]);
            par[b] = a; par[c] = a;
        }
        var groups = new Dictionary<int, List<int>>();
        for (int i = 0; i < verts.Length; i++)
        {
            int r = Find(i);
            if (!groups.TryGetValue(r, out var l)) groups[r] = l = new List<int>();
            l.Add(i);
        }
        float hullLen;
        {
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var p in verts) { float f = Vector3.Dot(p, front); lo = Mathf.Min(lo, f); hi = Mathf.Max(hi, f); }
            hullLen = hi - lo;
        }
        // 봉: 길이 = 차체 길이의 10~25%, 굵기 = 길이의 1/15 이하
        var rods = new List<(List<int> idx, float r, float len)>();
        foreach (var g in groups.Values)
        {
            Vector3 mn = Vector3.one * float.MaxValue, mx = Vector3.one * float.MinValue;
            foreach (int i in g)
            {
                var q = new Vector3(Vector3.Dot(verts[i], right), Vector3.Dot(verts[i], up), Vector3.Dot(verts[i], front));
                mn = Vector3.Min(mn, q); mx = Vector3.Max(mx, q);
            }
            Vector3 d = mx - mn;
            if (d.z < hullLen * 0.10f || d.z > hullLen * 0.25f) continue;
            if (d.x > d.z / 15f || d.y > d.z / 15f) continue;
            rods.Add((g, (mn.x + mx.x) * 0.5f, d.z));
        }
        if (rods.Count == 0) return null;

        var dst = Object.Instantiate(src);
        dst.name = HullMeshName;
        foreach (float s in new[] { -1f, 1f })
        {
            var side = rods.FindAll(x => Mathf.Sign(x.r) == s);
            if (side.Count == 0) continue;
            side.Sort((a, b) => Mathf.Abs(a.r).CompareTo(Mathf.Abs(b.r)));
            float k = side[0].len / 1.11f;                               // 메시 단위 / m
            float outer = 0f;
            foreach (var rod in side) foreach (int i in rod.idx) outer = Mathf.Max(outer, Mathf.Abs(Vector3.Dot(verts[i], right)));
            for (int n = 0; n < side.Count; n++)
            {
                float dr = s * (outer + 0.032f * k - Mathf.Abs(side[n].r));
                float du = -(0.09f + n * 0.047f) * k;
                Vector3 move = right * dr + up * du - front * (2.06f * k);
                foreach (int i in side[n].idx) verts[i] += move;
            }
        }
        dst.vertices = verts;
        dst.RecalculateBounds();
        return dst;
    }

    /// <summary>실제 메시 모양 그대로인 임시 충돌체 (볼록 충돌체나 충돌체가 없는 차체에도 정확히 붙이려고)</summary>
    private static GameObject Probe(MeshFilter mf, out Collider col)
    {
        var go = new GameObject("_StowProbe") { hideFlags = HideFlags.HideAndDontSave };
        go.transform.SetPositionAndRotation(mf.transform.position, mf.transform.rotation);
        go.transform.localScale = mf.transform.lossyScale;
        var mc = go.AddComponent<MeshCollider>();
        mc.sharedMesh = mf.sharedMesh;
        Physics.SyncTransforms();
        col = mc;
        return go;
    }

    /// <summary>위에서 내려 쏴서 맞은 면 위에 올려 묶음 (모델 +y = 위, +z = 전차 앞)</summary>
    private static void OnTop(Collider col, Transform parent, Vector3 above, Vector3 up, Vector3 front, Mesh mesh, Material mat, string name, float yaw)
    {
        if (!col.Raycast(new Ray(above + up * 4f, -up), out RaycastHit h, 12f)) return;
        Vector3 n = Vector3.Dot(h.normal, up) > 0.7f ? h.normal : up;
        Vector3 f = Vector3.ProjectOnPlane(front, n).normalized;
        Spawn(parent, h.point, Quaternion.AngleAxis(yaw, n) * Quaternion.LookRotation(f, n), mesh, mat, name);
    }

    /// <summary>바깥에서 dir 방향으로 쏴서 맞은 면에 붙임 (모델 +z = 면 바깥, +y = 위)</summary>
    private static void OnSide(Collider col, Transform parent, Vector3 from, Vector3 dir, Vector3 up, Mesh mesh, Material mat, string name, float roll)
    {
        if (!col.Raycast(new Ray(from, dir), out RaycastHit h, 14f)) return;
        Vector3 n = h.normal;
        if (Mathf.Abs(Vector3.Dot(n, up)) > 0.8f) return;                 // 세로면이 아니면 걸 데가 없음
        Vector3 u = Vector3.ProjectOnPlane(up, n).normalized;
        Spawn(parent, h.point, Quaternion.AngleAxis(roll, n) * Quaternion.LookRotation(n, u), mesh, mat, name);
    }

    private static void Spawn(Transform parent, Vector3 pos, Quaternion rot, Mesh mesh, Material mat, string name)
    {
        var go = new GameObject(TankNumberDecal.Prefix + "Stow_" + name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetPositionAndRotation(pos, rot);
        go.transform.SetParent(parent, true);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        if (name == "FrontTrack") SpareTrackArmor.Register(go.transform, mesh);   // 예비 궤도 = 덧댄 장갑
    }

    // ================= 모델 =================

    private class B
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<int> t = new List<int>();

        private static Vector2 Cell(int cell, float u, float w) => new Vector2((cell + 0.1f + 0.8f * u) / 8f, 0.1f + 0.8f * w);

        public void Box(Vector3 c, Vector3 size, int cell, Quaternion? rot = null)
        {
            Quaternion r = rot ?? Quaternion.identity;
            Vector3 h = size * 0.5f;
            Vector3[] q =
            {
                new Vector3(-h.x,-h.y,-h.z), new Vector3(h.x,-h.y,-h.z), new Vector3(h.x,h.y,-h.z), new Vector3(-h.x,h.y,-h.z),
                new Vector3(-h.x,-h.y,h.z), new Vector3(h.x,-h.y,h.z), new Vector3(h.x,h.y,h.z), new Vector3(-h.x,h.y,h.z),
            };
            int[][] f = { new[]{0,3,2,1}, new[]{4,5,6,7}, new[]{0,1,5,4}, new[]{3,7,6,2}, new[]{0,4,7,3}, new[]{1,2,6,5} };
            Vector2[] cuv = { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            foreach (var face in f)
            {
                int o = v.Count;
                for (int k = 0; k < 4; k++) { v.Add(c + r * q[face[k]]); uv.Add(Cell(cell, cuv[k].x, cuv[k].y)); }
                t.AddRange(new[] { o, o + 1, o + 2, o, o + 2, o + 3 });
            }
        }

        /// <summary>회전체: profile = (반지름, 높이) 아래→위. rot로 축을 돌림 (기본 축 +y)</summary>
        public void Lathe(Vector3 c, Quaternion rot, Vector2[] profile, int seg, int cell)
        {
            int o = v.Count, n = profile.Length;
            for (int k = 0; k < n; k++)
                for (int j = 0; j <= seg; j++)
                {
                    float a = j * Mathf.PI * 2f / seg;
                    v.Add(c + rot * new Vector3(profile[k].x * Mathf.Cos(a), profile[k].y, profile[k].x * Mathf.Sin(a)));
                    uv.Add(Cell(cell, j / (float)seg, k / (float)(n - 1)));
                }
            for (int k = 0; k < n - 1; k++)
                for (int j = 0; j < seg; j++)
                {
                    int A = o + k * (seg + 1) + j, Bq = A + seg + 1, C = Bq + 1, D = A + 1;
                    t.AddRange(new[] { A, Bq, C, A, C, D });
                }
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }
    }

    private static readonly Quaternion AxisX = Quaternion.Euler(0f, 0f, -90f);   // 회전체 축 +y → +x
    private static readonly Quaternion AxisZ = Quaternion.Euler(90f, 0f, 0f);    // 회전체 축 +y → +z

    /// <summary>볼트 머리 (+z로 튀어나옴)</summary>
    private static void Bolt(B b, Vector3 at)
    {
        b.Lathe(at, AxisZ, new[] { new Vector2(0.013f, 0f), new Vector2(0.013f, 0.008f), new Vector2(0f, 0.008f) }, 6, Steel);
    }

    /// <summary>독일군 20리터 연료통 (Wehrmacht-Einheitskanister)을 세운 채로 b에 더함. 얇은 쪽 x, 높이 y(바닥 0), 폭 z</summary>
    private static void AddCan(B b, int variant, Vector3 at)
    {
        int start = b.v.Count;
        int body = variant == 1 ? Steel : Paint;                                  // 하나는 칠이 다른 통
        b.Box(new Vector3(0f, 0.2f, 0f), new Vector3(0.16f, 0.40f, 0.34f), body);
        b.Box(new Vector3(0f, 0.415f, -0.02f), new Vector3(0.14f, 0.03f, 0.26f), body);          // 어깨
        foreach (float x in new[] { -0.045f, 0f, 0.045f })                                         // 손잡이 3개
            b.Box(new Vector3(x, 0.455f, -0.04f), new Vector3(0.014f, 0.014f, 0.15f), Steel);
        b.Box(new Vector3(0f, 0.44f, -0.115f), new Vector3(0.11f, 0.04f, 0.014f), Steel);
        b.Box(new Vector3(0f, 0.44f, 0.035f), new Vector3(0.11f, 0.04f, 0.014f), Steel);
        b.Lathe(new Vector3(0f, 0.42f, 0.125f), Quaternion.Euler(25f, 0f, 0f), new[] { new Vector2(0.03f, 0f), new Vector2(0.03f, 0.05f), new Vector2(0f, 0.05f) }, 8, Steel);   // 주둥이
        b.Box(new Vector3(0.081f, 0.2f, 0f), new Vector3(0.004f, 0.3f, 0.02f), body);            // 옆면 눌린 줄
        b.Box(new Vector3(-0.081f, 0.2f, 0f), new Vector3(0.004f, 0.3f, 0.02f), body);
        for (int i = start; i < b.v.Count; i++) b.v[i] += at;
    }

    /// <summary>
    /// 후면판 제리캔 거치대 (+z = 바깥, 통 3개를 나란히 세움).
    /// 장갑판에 볼트로 붙인 등판 + 바닥 선반과 버팀대 + 앞 기둥·난간 + 위 누름쇠 + 통을 두른 가죽 끈
    /// </summary>
    private static Mesh JerryRack()
    {
        var b = new B();
        const float y0 = -0.24f, sp = 0.175f, hx = 0.275f, depth = 0.38f;
        for (int i = 0; i < 3; i++) AddCan(b, i, new Vector3((i - 1) * sp, y0 + 0.012f, 0.195f));
        b.Box(new Vector3(0f, 0f, 0.006f), new Vector3(hx * 2f + 0.06f, 0.52f, 0.012f), Steel);                 // 등판
        foreach (float x in new[] { -hx, hx })
            foreach (float y in new[] { -0.2f, 0.2f })
                Bolt(b, new Vector3(x * 1.05f, y, 0.012f));
        b.Box(new Vector3(0f, y0 + 0.006f, depth * 0.5f), new Vector3(hx * 2f, 0.012f, depth), Steel);          // 바닥 선반
        foreach (float x in new[] { -hx, hx })
        {
            b.Box(new Vector3(x, y0 - 0.1f, depth * 0.5f - 0.02f), new Vector3(0.02f, 0.012f, depth * 1.25f), Steel, Quaternion.Euler(-32f, 0f, 0f));   // 비스듬한 버팀대
            b.Box(new Vector3(x, 0f, depth), new Vector3(0.022f, 0.5f, 0.022f), Steel);                         // 앞 기둥
            b.Box(new Vector3(x, 0.245f, depth * 0.5f), new Vector3(0.022f, 0.012f, depth), Steel);             // 위 옆 가로대
            b.Box(new Vector3(x, y0 + 0.05f, depth * 0.5f), new Vector3(0.012f, 0.09f, depth), Steel);          // 아래 옆 난간
        }
        b.Box(new Vector3(0f, y0 + 0.05f, depth), new Vector3(hx * 2f, 0.09f, 0.012f), Steel);                  // 아래 앞 난간
        b.Box(new Vector3(0f, 0.245f, 0.16f), new Vector3(hx * 2f, 0.012f, 0.03f), Steel);                      // 위 누름쇠 (통 손잡이 위)
        // 통 전체를 두른 가죽 끈 + 버클
        b.Box(new Vector3(0f, 0f, depth + 0.012f), new Vector3(hx * 2f + 0.03f, 0.035f, 0.006f), Leather);
        foreach (float x in new[] { -hx - 0.014f, hx + 0.014f })
            b.Box(new Vector3(x, 0f, depth * 0.5f), new Vector3(0.006f, 0.035f, depth), Leather);
        b.Box(new Vector3(0.05f, 0f, depth + 0.018f), new Vector3(0.045f, 0.05f, 0.008f), Steel);
        return b.ToMesh("JerryRack");
    }

    /// <summary>후면판 받침쇠에 묶은 나무 탄약 상자 (+z = 바깥, 긴 쪽이 x)</summary>
    private static Mesh CrateRear()
    {
        var b = new B();
        b.Box(new Vector3(0f, 0.12f, 0.17f), new Vector3(0.56f, 0.24f, 0.30f), Wood);
        b.Box(new Vector3(0f, 0.245f, 0.17f), new Vector3(0.57f, 0.02f, 0.31f), Wood);                          // 뚜껑
        foreach (float x in new[] { -0.2f, 0.2f })
        {
            b.Box(new Vector3(x, 0.125f, 0.17f), new Vector3(0.03f, 0.262f, 0.312f), Steel);                    // 상자 쇠 띠
            // ㄴ자 받침쇠: 장갑판 세로판(볼트) + 선반 + 앞 턱 + 버팀대
            b.Box(new Vector3(x, -0.06f, 0.006f), new Vector3(0.05f, 0.3f, 0.012f), Steel);
            Bolt(b, new Vector3(x, -0.17f, 0.012f)); Bolt(b, new Vector3(x, -0.05f, 0.012f));
            b.Box(new Vector3(x, -0.006f, 0.17f), new Vector3(0.05f, 0.012f, 0.35f), Steel);
            b.Box(new Vector3(x, 0.02f, 0.34f), new Vector3(0.05f, 0.06f, 0.012f), Steel);
            b.Box(new Vector3(x, -0.1f, 0.15f), new Vector3(0.02f, 0.012f, 0.36f), Steel, Quaternion.Euler(-33f, 0f, 0f));
        }
        foreach (float x in new[] { -0.29f, 0.29f })
            b.Box(new Vector3(x, 0.15f, 0.17f), new Vector3(0.02f, 0.02f, 0.12f), Leather);                     // 손잡이
        // 고정 끈 2줄: 장갑판 고리 → 상자 위 → 앞으로 내려와 받침쇠에. 버클
        foreach (float x in new[] { -0.08f, 0.08f })
        {
            b.Box(new Vector3(x, 0.3f, 0.008f), new Vector3(0.05f, 0.04f, 0.016f), Steel);
            b.Box(new Vector3(x, 0.279f, 0.012f), new Vector3(0.032f, 0.05f, 0.006f), Leather);
            b.Box(new Vector3(x, 0.259f, 0.17f), new Vector3(0.032f, 0.006f, 0.33f), Leather);
            b.Box(new Vector3(x, 0.125f, 0.329f), new Vector3(0.032f, 0.27f, 0.006f), Leather);
            b.Box(new Vector3(x, 0.15f, 0.335f), new Vector3(0.044f, 0.035f, 0.008f), Steel);
        }
        return b.ToMesh("CrateRear");
    }

    /// <summary>말아 묶은 방수포 (축 x, 바닥에 놓임). 끈이 양옆으로 내려가 바닥 고리에 묶임</summary>
    private static Mesh Roll(float length, float r, int straps)
    {
        var b = new B();
        float h = length * 0.5f;
        b.Lathe(new Vector3(0f, r * 0.92f, 0f), AxisX, new[]
        {
            new Vector2(0f, -h), new Vector2(r * 0.75f, -h), new Vector2(r, -h + 0.03f),
            new Vector2(r * 1.04f, 0f), new Vector2(r, h - 0.03f), new Vector2(r * 0.75f, h), new Vector2(0f, h),
        }, 12, Canvas);
        for (int i = 0; i < straps; i++)
        {
            float x = Mathf.Lerp(-h * 0.6f, h * 0.6f, straps == 1 ? 0.5f : i / (float)(straps - 1));
            b.Lathe(new Vector3(x, r * 0.92f, 0f), AxisX, new[] { new Vector2(r * 1.05f, -0.014f), new Vector2(r * 1.07f, 0f), new Vector2(r * 1.05f, 0.014f) }, 12, Leather);
            foreach (float z in new[] { -1f, 1f })
            {
                b.Box(new Vector3(x, r * 0.5f, z * r * 1.1f), new Vector3(0.028f, r * 1.0f, 0.006f), Leather, Quaternion.Euler(z * -8f, 0f, 0f));
                b.Box(new Vector3(x, 0.01f, z * r * 1.2f), new Vector3(0.045f, 0.02f, 0.04f), Steel);          // 바닥 고리
            }
            b.Box(new Vector3(x, r * 1.6f, r * 0.82f), new Vector3(0.04f, 0.03f, 0.008f), Steel, Quaternion.Euler(-40f, 0f, 0f));   // 버클
        }
        return b.ToMesh("Roll");
    }

    /// <summary>옆면에 묶은 위장망·천막 말이 (축 x = 차체 길이 방향, +z = 바깥). ㄴ자 받침쇠 + 위아래 고리에 묶은 끈</summary>
    private static Mesh SideRoll()
    {
        var b = new B();
        const float h = 0.58f, r = 0.10f;
        b.Lathe(new Vector3(0f, 0f, r * 0.95f), AxisX, new[]
        {
            new Vector2(0f, -h), new Vector2(r * 0.7f, -h), new Vector2(r, -h + 0.04f), new Vector2(r * 1.08f, -0.15f),
            new Vector2(r * 0.98f, 0.1f), new Vector2(r * 1.05f, h - 0.04f), new Vector2(r * 0.7f, h), new Vector2(0f, h),
        }, 12, Canvas);
        foreach (float x in new[] { -0.4f, 0f, 0.4f })
        {
            b.Lathe(new Vector3(x, 0f, r * 0.95f), AxisX, new[] { new Vector2(r * 1.09f, -0.015f), new Vector2(r * 1.11f, 0f), new Vector2(r * 1.09f, 0.015f) }, 12, Leather);
            foreach (float y in new[] { -1f, 1f })
            {
                b.Box(new Vector3(x, y * r * 1.1f, r * 0.45f), new Vector3(0.03f, 0.006f, r * 0.95f), Leather);
                b.Box(new Vector3(x, y * r * 1.22f, 0.008f), new Vector3(0.05f, 0.04f, 0.016f), Steel);         // 장갑판 고리
            }
            b.Box(new Vector3(x, r * 0.5f, r * 2.03f), new Vector3(0.04f, 0.03f, 0.008f), Steel);              // 버클
        }
        foreach (float x in new[] { -0.22f, 0.22f })                                                             // 받침쇠
        {
            b.Box(new Vector3(x, -r * 1.06f, r * 1.0f), new Vector3(0.04f, 0.012f, r * 2.1f), Steel);
            b.Box(new Vector3(x, -r * 0.8f, r * 2.08f), new Vector3(0.04f, r * 0.55f, 0.012f), Steel);
            b.Box(new Vector3(x, -r * 1.45f, 0.006f), new Vector3(0.04f, r * 0.8f, 0.012f), Steel);
        }
        return b.ToMesh("SideRoll");
    }

    /// <summary>앞 궤도 줄을 누르는 가로 누름대 2줄 + 양끝 받침 (+z = 바깥, x = 가로)</summary>
    private static Mesh TrackBars(float width)
    {
        var b = new B();
        float hw = width * 0.5f + 0.03f;
        foreach (float y in new[] { -0.165f, 0.165f })
        {
            b.Box(new Vector3(0f, y, 0.092f), new Vector3(hw * 2f, 0.03f, 0.012f), Steel);
            foreach (float x in new[] { -hw, hw })
            {
                b.Box(new Vector3(x, y, 0.049f), new Vector3(0.012f, 0.03f, 0.098f), Steel);
                b.Box(new Vector3(x + Mathf.Sign(x) * 0.02f, y, 0.005f), new Vector3(0.05f, 0.045f, 0.01f), Steel);
                Bolt(b, new Vector3(x + Mathf.Sign(x) * 0.03f, y, 0.01f));
            }
        }
        return b.ToMesh("TrackBars");
    }

    /// <summary>청소봉 3개를 잡는 고정쇠 (+z = 바깥). 붙는 자리(y=0)는 봉 바로 위, 띠가 아래로 내려가 봉을 감쌈</summary>
    private static Mesh RodClamp()
    {
        var b = new B();
        b.Box(new Vector3(0f, 0.005f, 0.005f), new Vector3(0.04f, 0.04f, 0.01f), Steel);          // 장갑판 받침
        Bolt(b, new Vector3(0f, 0.008f, 0.01f));
        b.Box(new Vector3(0f, -0.02f, 0.03f), new Vector3(0.035f, 0.008f, 0.06f), Steel);         // 위 턱
        b.Box(new Vector3(0f, -0.105f, 0.06f), new Vector3(0.035f, 0.178f, 0.008f), Steel);       // 바깥 띠
        b.Box(new Vector3(0f, -0.19f, 0.03f), new Vector3(0.035f, 0.008f, 0.06f), Steel);         // 아래 턱
        b.Box(new Vector3(0f, -0.21f, 0.005f), new Vector3(0.04f, 0.04f, 0.01f), Steel);
        Bolt(b, new Vector3(0f, -0.213f, 0.01f));
        return b.ToMesh("RodClamp");
    }

    /// <summary>후면에 건 아연 양동이 (+z = 바깥). 손잡이와 장갑판 고리</summary>
    private static Mesh Bucket()
    {
        var b = new B();
        var c = new Vector3(0f, -0.3f, 0.15f);
        b.Lathe(c, Quaternion.identity, new[]
        {
            new Vector2(0f, 0f), new Vector2(0.095f, 0f), new Vector2(0.128f, 0.25f), new Vector2(0.132f, 0.255f),   // 바깥
            new Vector2(0.12f, 0.25f), new Vector2(0.09f, 0.012f), new Vector2(0f, 0.012f),                          // 안쪽
        }, 14, Zinc);
        b.Box(c + new Vector3(-0.128f, 0.3f, 0f), new Vector3(0.008f, 0.1f, 0.008f), Steel, Quaternion.Euler(0f, 0f, -30f));
        b.Box(c + new Vector3(0.128f, 0.3f, 0f), new Vector3(0.008f, 0.1f, 0.008f), Steel, Quaternion.Euler(0f, 0f, 30f));
        b.Box(c + new Vector3(0f, 0.345f, 0f), new Vector3(0.21f, 0.008f, 0.008f), Steel);
        b.Box(new Vector3(0f, 0.045f, 0.075f), new Vector3(0.012f, 0.012f, 0.15f), Steel);       // 고리 (판 → 손잡이)
        b.Box(new Vector3(0f, 0.045f, 0.006f), new Vector3(0.05f, 0.05f, 0.012f), Steel);        // 고리 받침
        return b.ToMesh("Bucket");
    }

    /// <summary>옆면 공구함 (+z = 바깥): 몸통, 뚜껑 턱, 걸쇠, 받침쇠, 장갑판 고정판과 볼트</summary>
    private static Mesh Toolbox()
    {
        var b = new B();
        b.Box(new Vector3(0f, 0f, 0.1f), new Vector3(0.62f, 0.26f, 0.2f), Paint);
        b.Box(new Vector3(0f, 0.075f, 0.105f), new Vector3(0.635f, 0.02f, 0.215f), Paint);        // 뚜껑 턱
        foreach (float x in new[] { -0.2f, 0.2f })
        {
            b.Box(new Vector3(x, 0.05f, 0.205f), new Vector3(0.035f, 0.07f, 0.012f), Steel);       // 걸쇠
            b.Box(new Vector3(x, -0.14f, 0.09f), new Vector3(0.04f, 0.02f, 0.2f), Steel);          // 받침쇠
            b.Box(new Vector3(x, 0f, 0.006f), new Vector3(0.05f, 0.40f, 0.012f), Steel);           // 고정판
            Bolt(b, new Vector3(x, -0.175f, 0.012f)); Bolt(b, new Vector3(x, 0.175f, 0.012f));
        }
        b.Box(new Vector3(0f, -0.02f, 0.203f), new Vector3(0.12f, 0.015f, 0.012f), Steel);        // 손잡이
        return b.ToMesh("Toolbox");
    }

    /// <summary>포탑에 걸어 둔 철모 (M35/40 대충: 둥근 머리 + 챙). +z = 바깥. 턱끈으로 걸이 고리에 걸림</summary>
    private static Mesh HelmetMesh()
    {
        var b = new B();
        b.Lathe(new Vector3(0f, 0f, 0.004f), AxisZ, new[]
        {
            new Vector2(0.142f, 0f), new Vector2(0.128f, 0.012f), new Vector2(0.123f, 0.06f),
            new Vector2(0.1f, 0.105f), new Vector2(0.055f, 0.132f), new Vector2(0f, 0.138f),
        }, 14, Helmet);
        b.Box(new Vector3(0f, 0.13f, 0.01f), new Vector3(0.018f, 0.06f, 0.008f), Leather);        // 턱끈
        b.Box(new Vector3(0f, 0.165f, 0.014f), new Vector3(0.022f, 0.022f, 0.028f), Steel);        // 걸이 고리
        b.Box(new Vector3(0f, 0.172f, 0.03f), new Vector3(0.022f, 0.035f, 0.008f), Steel);
        return b.ToMesh("Helmet");
    }
}
