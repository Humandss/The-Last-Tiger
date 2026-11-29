using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 처음 등장하는 T-34-76 종대를 숲 속에 숨겨 둠: 종대가 서 있는 길 양옆에 나무를 심어서
/// (우리 쪽은 빽빽하게, 반대쪽은 듬성듬성) 처음엔 안 보이다가, 길을 따라 움직이면서 숲 가장자리 밖으로 나오게.
/// 길(종대 진행 방향 ±6m)은 비워 두어 전차가 나무에 걸리지 않음. 나무는 지형의 나무 종류(Terrain 나무 프로토타입)를 그대로 씀.
/// MissionManager가 게임 시작 때 한 번 부름.
/// </summary>
public static class AmbushTreeCover
{
    public static void Build()
    {
        var player = GameObject.FindWithTag("Player");
        var column = new List<TankAIController>();
        foreach (var ai in Object.FindObjectsByType<TankAIController>(FindObjectsSortMode.None))
            if (ai.isActiveAndEnabled && ai.name.Contains("T-34-76")) column.Add(ai);
        if (player == null || column.Count == 0) return;

        var terrain = Terrain.activeTerrain;
        var prefabs = new List<GameObject>();
        if (terrain != null && terrain.terrainData != null)
            foreach (var tp in terrain.terrainData.treePrototypes) if (tp.prefab != null) prefabs.Add(tp.prefab);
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
        Vector3 across = Vector3.Cross(Vector3.up, along);
        float playerSide = Mathf.Sign(Vector3.Dot(player.transform.position - center, across));

        float minA = float.MaxValue, maxA = float.MinValue;
        foreach (var t in column)
        {
            float a = Vector3.Dot(t.transform.position - center, along);
            minA = Mathf.Min(minA, a); maxA = Mathf.Max(maxA, a);
        }
        minA -= 30f; maxA += 22f;   // 맨 뒤 전차 뒤로 30m, 맨 앞 전차 앞으로 22m까지 숲

        var root = new GameObject("AmbushTreeCover").transform;
        var rng = new System.Random(1944);
        float R(float lo, float hi) => lo + (float)rng.NextDouble() * (hi - lo);
        int count = 0;

        // 우리 쪽: 4줄로 빽빽하게 (길에서 6~24m) → 시야를 가림
        for (int row = 0; row < 4; row++)
            for (float a = minA; a <= maxA; a += R(3.0f, 4.2f))
                count += Plant(root, prefabs, terrain, center + along * a + across * playerSide * (6.5f + row * 4.5f + R(-1.2f, 1.2f)), rng) ? 1 : 0;
        // 반대쪽: 2줄 듬성듬성 (숲 속 길처럼 보이게)
        for (int row = 0; row < 2; row++)
            for (float a = minA; a <= maxA; a += R(4.5f, 7f))
                count += Plant(root, prefabs, terrain, center + along * a - across * playerSide * (7f + row * 6f + R(-1.5f, 1.5f)), rng) ? 1 : 0;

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
        return true;
    }

    private static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }
}
