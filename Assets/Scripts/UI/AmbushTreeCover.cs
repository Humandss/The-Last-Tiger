using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 처음 등장하는 T-34-76 종대가 숲을 등지고 숲 가장자리 앞에 서 있게 나무를 심음:
/// 종대 뒤(우리 반대쪽)는 빽빽하게 4줄, 우리 쪽은 맨 뒤 전차보다 뒤에만 듬성듬성 → 전차 앞(우리 쪽)이 트여 있어 처음부터 서로 쏠 수 있음.
/// (예전에는 우리 쪽을 빽빽하게 막아 숲 속에 숨겼는데, 나무에 가려 T-34가 거의 쏘지 못했음)
/// 길(종대 진행 방향 ±8.5m, RoadHalfWidth)은 비워 두어 전차가 나무에 걸리지 않음. 나무는 지형의 나무 종류(Terrain 나무 프로토타입)를 그대로 씀.
/// MissionManager가 게임 시작 때 한 번 부름.
/// </summary>
public static class AmbushTreeCover
{
    /// <summary>처음 종대의 전차 사이 최소 간격 (m, 전차 중심 사이). 씬에는 15~21m로 놓여 있어 거의 붙어서 나왔음</summary>
    public const float ColumnSpacing = 34f;
    /// <summary>종대가 지나가는 길에서 나무를 비워 두는 반폭 (m). 가장 가까운 나무도 길 가운데에서 이만큼은 떨어짐</summary>
    public const float RoadHalfWidth = 8.5f;

    /// <summary>
    /// 종대를 진행 방향 기준으로 앞에서부터 세우고, 앞 전차와의 간격이 spacing보다 좁은 전차를 그만큼 뒤로 물림.
    /// 맨 앞 전차는 그대로. 옮길 자리는 내비메시 위로 맞추고, 갈 수 없는 곳이면 그 전차는 그대로 둠. 하나라도 옮겼으면 true
    /// </summary>
    private static bool Spread(List<TankAIController> column, Vector3 along, float spacing, bool validate)
    {
        if (column.Count < 2) return false;
        column.Sort((a, b) => Vector3.Dot(b.transform.position, along).CompareTo(Vector3.Dot(a.transform.position, along)));
        bool moved = false;
        for (int i = 1; i < column.Count; i++)
        {
            Transform cur = column[i].transform;
            float gap = Vector3.Dot(column[i - 1].transform.position - cur.position, along);
            if (gap >= spacing) continue;
            Vector3 target = cur.position - along * (spacing - gap);
            if (!validate)
            {
                // 에디터에서 미리 배치: 길찾기 확인 없이 옮김 (네브 메쉬를 곧 다시 구움)
                cur.position = target;
                moved = true;
                continue;
            }
            if (!UnityEngine.AI.NavMesh.SamplePosition(target, out var hit, 12f, UnityEngine.AI.NavMesh.AllAreas))
            {
                Debug.LogWarning($"[AmbushTreeCover] {cur.name}을(를) 뒤로 물릴 자리가 내비메시 밖이라 그대로 둡니다.");
                continue;
            }
            target = hit.position;
            // 옮길 자리에서 앞 전차 자리까지 걸어갈 길이 온전히 이어져 있어야 함 (끊긴 조각에 놓이면 갇혀서 못 나옴)
            var path = new UnityEngine.AI.NavMeshPath();
            bool linked = UnityEngine.AI.NavMesh.SamplePosition(column[i - 1].transform.position, out var lead, 8f, UnityEngine.AI.NavMesh.AllAreas)
                          && UnityEngine.AI.NavMesh.CalculatePath(target, lead.position, UnityEngine.AI.NavMesh.AllAreas, path)
                          && path.status == UnityEngine.AI.NavMeshPathStatus.PathComplete;
            if (!linked)
            {
                Debug.LogWarning($"[AmbushTreeCover] {cur.name}을(를) 뒤로 물릴 자리에서 앞 전차까지 길이 이어지지 않아 그대로 둡니다.");
                continue;
            }
            var agent = cur.GetComponentInChildren<UnityEngine.AI.NavMeshAgent>();
            if (agent != null && agent.enabled && agent.isOnNavMesh) agent.Warp(target);
            cur.position = target;
            var rb = cur.GetComponent<Rigidbody>();
            if (rb != null) { rb.position = target; if (!rb.isKinematic) { rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero; } }
            moved = true;
        }
        if (moved) Physics.SyncTransforms();
        return moved;
    }

    public const string RootName = "AmbushTreeCover";

    /// <summary>이 높이(m) 이상이어야 길을 막는 "나무"로 침. 그보다 낮은 풀·덤불은 전차가 그냥 지나감</summary>
    public const float RealTreeHeight = 3f;

    /// <summary>프리팹의 키 (메시들의 위아래 범위, 프리팹 자체 크기 반영)</summary>
    public static float PrefabHeight(GameObject prefab)
    {
        if (prefab == null) return 0f;
        Transform root = prefab.transform;
        float lo = float.MaxValue, hi = float.MinValue;
        foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            Bounds b = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                float y = root.InverseTransformPoint(mf.transform.TransformPoint(c)).y * root.localScale.y;
                lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y);
            }
        }
        return hi > lo ? hi - lo : 0f;
    }

    public static bool IsRealTree(GameObject prefab) => PrefabHeight(prefab) >= RealTreeHeight;
    private static bool _editorBake;

    /// <summary>
    /// 게임 시작 때: 씬에 미리 심어 둔 숲(에디터 메뉴 Tools ▸ Map ▸ Plant Ambush Trees + Rebake NavMesh)이 있으면 아무것도 하지 않음.
    /// 없으면 예전처럼 그 자리에서 종대 간격을 벌리고 나무를 심음 (이 경우 나무는 길찾기에 반영되지 않음)
    /// </summary>
    public static void Build() => Build(false);

    /// <param name="editorBake">에디터에서 씬에 미리 심는 경우: 종대 간격은 길찾기 확인 없이 그대로 벌림 (이어서 네브 메쉬를 다시 구우므로)</param>
    public static void Build(bool editorBake)
    {
        if (!editorBake && GameObject.Find(RootName) != null) return;   // 미리 심어 둔 숲이 있음
        _editorBake = editorBake;
        var player = GameObject.FindWithTag("Player");
        var column = new List<TankAIController>();
        foreach (var ai in Object.FindObjectsByType<TankAIController>(FindObjectsSortMode.None))
            if (ai.isActiveAndEnabled && ai.name.Contains("T-34-76")) column.Add(ai);
        if (player == null || column.Count == 0) return;

        var terrain = Terrain.activeTerrain;
        var prefabs = new List<GameObject>();
        if (terrain != null && terrain.terrainData != null)
        {
            // 지형의 "나무" 종류에는 풀·덤불도 섞여 있음 → 키 큰 진짜 나무만 숲에 씀
            foreach (var tp in terrain.terrainData.treePrototypes) if (tp.prefab != null && IsRealTree(tp.prefab)) prefabs.Add(tp.prefab);
            if (prefabs.Count == 0)
                foreach (var tp in terrain.terrainData.treePrototypes) if (tp.prefab != null) prefabs.Add(tp.prefab);
        }
        if (prefabs.Count == 0)
        {
            var cfg = Resources.Load<TitleStageConfig>("Title/TitleStage");
            if (cfg != null && cfg.treePrefabs != null) foreach (var p in cfg.treePrefabs) if (p != null) prefabs.Add(p);
        }
        if (prefabs.Count == 0) { Debug.LogWarning("[AmbushTreeCover] 나무 프리팹이 없어 숲을 만들지 않습니다."); return; }

        // 종대 중심·진행 방향(첫 목적지 쪽)·우리 쪽 옆 방향
        Vector3 center = Vector3.zero;
        foreach (var t in column) center += t.transform.position;
        center /= column.Count;
        // 진행 방향: 종대가 늘어선 방향(가장 먼 두 대를 잇는 선)을 앞쪽(전차가 보는 쪽)으로 맞춤. 한 대뿐이면 전차 앞
        Vector3 along = Flat(column[0].transform.forward);
        float far = 0f;
        foreach (var a1 in column) foreach (var b1 in column)
        {
            Vector3 d = Flat(b1.transform.position - a1.transform.position);
            float m = Vector3.Distance(a1.transform.position, b1.transform.position);
            if (m > far && m > 3f) { far = m; along = Vector3.Dot(d, column[0].transform.forward) >= 0f ? d : -d; }
        }
        // 종대가 너무 붙어 있으면 뒤쪽 전차들을 뒤로 물려 간격을 벌림 (숲에서 한 대씩 차례로 나오게)
        if (Spread(column, along, ColumnSpacing, !editorBake))
        {
            center = Vector3.zero;
            foreach (var t in column) center += t.transform.position;
            center /= column.Count;
        }
        Vector3 across = Vector3.Cross(Vector3.up, along);
        float playerSide = Mathf.Sign(Vector3.Dot(player.transform.position - center, across));

        float minA = float.MaxValue, maxA = float.MinValue;
        foreach (var t in column)
        {
            float a = Vector3.Dot(t.transform.position - center, along);
            minA = Mathf.Min(minA, a); maxA = Mathf.Max(maxA, a);
        }
        minA -= 30f; maxA += 22f;   // 맨 뒤 전차 뒤로 30m, 맨 앞 전차 앞으로 22m까지 숲

        var root = new GameObject(RootName).transform;
        var rng = new System.Random(1944);
        float R(float lo, float hi) => lo + (float)rng.NextDouble() * (hi - lo);
        int count = 0;

        // 종대 뒤 (우리 반대쪽): 4줄로 빽빽하게 → 숲을 등지고 선 모습, 우리 쪽에서 보면 전차 뒤가 숲
        for (int row = 0; row < 4; row++)
            for (float a = minA; a <= maxA; a += R(3.0f, 4.2f))
                count += Plant(root, prefabs, terrain, center + along * a - across * playerSide * (RoadHalfWidth + 1.2f + row * 4.5f + R(-1.2f, 1.2f)), rng) ? 1 : 0;
        // 우리 쪽: 맨 뒤 전차보다 뒤에만 1줄 듬성듬성 (숲에서 나온 길처럼). 전차 앞은 비워 둠 → 나무에 가려 못 쏘는 일이 없게
        float tailA = minA + 30f - 8f;   // 맨 뒤 전차 자리 - 8m
        for (float a = minA; a <= tailA; a += R(4.5f, 7f))
            count += Plant(root, prefabs, terrain, center + along * a + across * playerSide * (RoadHalfWidth + 1.5f + R(-1.5f, 1.5f)), rng) ? 1 : 0;

        Debug.Log($"[AmbushTreeCover] T-34-76 {column.Count}대 주변에 나무 {count}그루");
    }

    private static bool Plant(Transform root, List<GameObject> prefabs, Terrain terrain, Vector3 pos, System.Random rng)
    {
        if (terrain != null) pos.y = terrain.SampleHeight(pos) + terrain.transform.position.y;
        else if (Physics.Raycast(pos + Vector3.up * 200f, Vector3.down, out RaycastHit h, 400f, ~0, QueryTriggerInteraction.Ignore)) pos.y = h.point.y;
        var prefab = prefabs[rng.Next(prefabs.Count)];
        var tree = Object.Instantiate(prefab, pos, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f), root);
        float s = 0.9f + (float)rng.NextDouble() * 0.45f;
        tree.transform.localScale = prefab.transform.localScale * s;
        // 길찾기용: 나무의 실제 메시(넓은 잎 포함)는 네브 메쉬 굽기에서 빼고, 줄기 자리만 "갈 수 없는 곳"으로 표시
        // → 다시 구우면 전차가 나무 줄기를 피해 감 (잎 위에 엉뚱한 길이 생기지 않음)
        var mod = tree.AddComponent<Unity.AI.Navigation.NavMeshModifier>();
        mod.ignoreFromBuild = true;
        var blockGo = new GameObject("TrunkBlock");
        blockGo.transform.SetParent(root, false);
        blockGo.transform.position = pos;
        var vol = blockGo.AddComponent<Unity.AI.Navigation.NavMeshModifierVolume>();
        // 상자는 땅속 2m부터 땅 위 4m까지: 바닥이 딱 지면 높이에 걸리면 굽기에서 땅 표면이 상자 "안"으로 잡히지 않아
        // 아무 효과가 없었음 (나무 밑이 그대로 갈 수 있는 곳으로 구워짐)
        vol.center = new Vector3(0f, 1f, 0f);
        vol.size = new Vector3(1.6f, 6f, 1.6f);
        vol.area = 1;                                  // Not Walkable

        // 줄기 충돌체: 나무 프리팹에 충돌체가 없으면 넣음 → 포탄이 줄기에 맞고(얇은 나무라 대부분 뚫고 지나감), 적의 시야도 가림.
        // (전차는 물리 충돌 없이 위치를 직접 옮기는 방식이라, 충돌체만으로는 전차를 막지 못함 → 아래 길찾기 장애물이 그 역할)
        if (tree.GetComponentInChildren<Collider>() == null)
        {
            var trunk = blockGo.AddComponent<CapsuleCollider>();
            trunk.direction = 1; trunk.radius = 0.28f * s; trunk.height = 6f * s; trunk.center = new Vector3(0f, 3f * s, 0f);
            var prop = blockGo.AddComponent<PenetrableProp>();
            prop.costMultiplier = 0.6f; prop.metal = false;
        }

        // 길찾기: 씬에 미리 심고 네브 메쉬를 다시 구운 경우에는 위의 "갈 수 없는 곳" 표시가 구워져 있음.
        // 게임 시작 때 심는 경우에는 구워진 게 없으므로, 나무마다 장애물을 달아 그 자리에서 네브 메쉬를 깎음 → 적이 나무를 피해 감
        if (!_editorBake)
        {
            var obs = blockGo.AddComponent<UnityEngine.AI.NavMeshObstacle>();
            obs.shape = UnityEngine.AI.NavMeshObstacleShape.Capsule;
            obs.radius = 0.4f; obs.height = 4f; obs.center = new Vector3(0f, 2f, 0f);
            obs.carving = true; obs.carveOnlyStationary = true;
        }
        return true;
    }

    private static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }
}
