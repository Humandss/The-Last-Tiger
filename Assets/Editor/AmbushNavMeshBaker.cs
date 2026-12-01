#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Tools ▸ Map ▸ Plant Ambush Trees + Rebake NavMesh
/// 처음 T-34-76 종대를 숨기는 숲을 씬에 미리 심고, 길찾기 지도(네브 메쉬)를 다시 구움.
///
/// 왜 필요한가:
///  - 지금 네브 메쉬는 전차들이 씬에 서 있는 채로 구워져서, 전차가 서 있던 자리마다 길 한가운데에 큰 구멍이 나 있음
///    (전차 메시가 장애물로 구워짐). 적이 그 구멍들을 요리조리 피해 가느라 잘 못 움직임
///  - 게임 시작 때 심는 나무는 길찾기에 반영되지 않아, 적이 나무를 뚫고 지나감
///
/// 하는 일:
///  ① 종대 간격을 벌리고 숲을 씬에 심음 (게임 시작 때는 더 이상 심지 않음).
///     종대를 길 직선 위에 세우고, 숲길을 곧장 빠져나오도록 앞쪽에 순찰 지점을 깖
///  ② 전차(플레이어·적·잔해 전차 = ModuleManager가 달린 것)를 잠깐 꺼서 굽기에서 뺌
///  ③ 씬의 NavMeshSurface를 전부 다시 구워 원래 에셋 자리에 저장 (원본은 같은 폴더에 _backup으로 남김)
///  ④ 전차를 다시 켬
/// 끝나면 씬을 저장(Ctrl+S)할 것. 되돌리려면: 숲은 Remove Ambush Trees, 네브 메쉬는 _backup 파일.
/// </summary>
public static class AmbushNavMeshBaker
{
    [MenuItem("Tools/Map/Plant Ambush Trees + Rebake NavMesh")]
    public static void PlantAndBake()
    {
        if (Application.isPlaying) { EditorUtility.DisplayDialog("NavMesh", "게임 실행 중에는 할 수 없습니다. 실행을 멈추고 다시 하세요.", "확인"); return; }
        var surfaces = Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None);
        if (surfaces.Length == 0) { EditorUtility.DisplayDialog("NavMesh", "씬에 NavMeshSurface가 없습니다.", "확인"); return; }
        if (!EditorUtility.DisplayDialog("숲 심기 + 네브 메쉬 다시 굽기",
                "처음 종대의 간격을 벌리고 숲을 씬에 심은 뒤, 전차를 뺀 채로 네브 메쉬를 다시 굽습니다.\n지형이 크면 1분쯤 걸릴 수 있습니다. 원래 네브 메쉬는 _backup 파일로 남깁니다.", "진행", "취소")) return;

        // ① 숲
        var old = GameObject.Find(AmbushTreeCover.RootName);
        if (old != null) Object.DestroyImmediate(old);
        foreach (var ai in Object.FindObjectsByType<TankAIController>(FindObjectsSortMode.None))
            Undo.RecordObject(ai.transform, "Spread Column");
        LayStraightWaypoints();          // 먼저 종대를 길 직선 위에 세우고
        AmbushTreeCover.Build(true);     // 그 직선을 따라 간격을 벌리고 숲을 심음
        var forest = GameObject.Find(AmbushTreeCover.RootName);
        if (forest == null) Debug.LogWarning("[NavMeshBaker] 숲을 심지 못했습니다 (T-34-76 종대나 나무 프리팹 없음). 네브 메쉬만 다시 굽습니다.");

        // ② 전차를 굽기에서 뺌
        var hidden = new List<GameObject>();
        foreach (var mm in Object.FindObjectsByType<ModuleManager>(FindObjectsSortMode.None))
            if (mm.gameObject.activeSelf) { mm.gameObject.SetActive(false); hidden.Add(mm.gameObject); }

        // 지형에 원래 심겨 있던 나무들도 길찾기에 반영: 굽는 동안만 나무 자리마다 "갈 수 없는 곳" 표시를 둠
        var treeBlocks = new GameObject("TerrainTreeBlocks(temp)");
        int terrainTrees = 0, skippedLow = 0;
        foreach (var terrain in Terrain.activeTerrains)
        {
            var td = terrain.terrainData;
            if (td == null) continue;
            Vector3 size = td.size, origin = terrain.transform.position;
            // 지형의 "나무" 종류 가운데 풀·덤불은 빼고, 키 큰 진짜 나무만 (종류별 키 × 심을 때의 크기 배율)
            var protos = td.treePrototypes;
            var protoHeight = new float[protos.Length];
            for (int k = 0; k < protos.Length; k++) protoHeight[k] = AmbushTreeCover.PrefabHeight(protos[k].prefab);
            foreach (var inst in td.treeInstances)
            {
                if (inst.prototypeIndex < 0 || inst.prototypeIndex >= protoHeight.Length) continue;
                if (protoHeight[inst.prototypeIndex] * inst.heightScale < AmbushTreeCover.RealTreeHeight) { skippedLow++; continue; }
                var b = new GameObject("T");
                b.transform.SetParent(treeBlocks.transform, false);
                b.transform.position = origin + Vector3.Scale(inst.position, size);
                var vol = b.AddComponent<NavMeshModifierVolume>();
                vol.center = new Vector3(0f, 1f, 0f);            // 땅속 2m ~ 땅 위 4m (바닥이 지면에 딱 걸리면 효과가 없음)
                vol.size = new Vector3(1.6f, 6f, 1.6f);
                vol.area = 1;   // Not Walkable
                terrainTrees++;
            }
        }

        // 철로(자갈 둑·레일)는 길찾기 지도에서 뺌: 넣으면 둑 위 높이(약 0.35~0.6m)가 주변으로 번져 전차가 철길을 건널 때 붕 떠 보였음.
        // 건널목 판자·경사로는 남겨 둠 → 건널목에서는 경사로를 타고 부드럽게 넘어감. (굽는 동안만 붙였다 뗌)
        var railMods = new List<NavMeshModifier>();
        var railway = GameObject.Find("Railway");
        if (railway != null)
            foreach (Transform c in railway.transform)
                if (c.name.StartsWith("Rail") && c.GetComponent<NavMeshModifier>() == null)
                {
                    var mod = c.gameObject.AddComponent<NavMeshModifier>();
                    mod.ignoreFromBuild = true;
                    railMods.Add(mod);
                }

        int baked = 0;
        try
        {
            // ③ 굽기
            for (int i = 0; i < surfaces.Length; i++)
            {
                var surf = surfaces[i];
                // 정밀 높이: 적 전차는 길찾기 지도 높이를 그대로 따라가므로(물리 없이), 거친 다각형 높이 대신 실제 땅 높이를 쓰게
                if (!surf.buildHeightMesh) { Undo.RecordObject(surf, "Build Height Mesh"); surf.buildHeightMesh = true; }
                EditorUtility.DisplayProgressBar("네브 메쉬 굽는 중", surf.name, (float)i / surfaces.Length);
                string path = surf.navMeshData != null ? AssetDatabase.GetAssetPath(surf.navMeshData) : "";
                if (!string.IsNullOrEmpty(path))
                {
                    string backup = Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path) + "_backup" + Path.GetExtension(path)).Replace('\\', '/');
                    if (!File.Exists(backup)) AssetDatabase.CopyAsset(path, backup);      // 처음 한 번만 원본을 남김
                }
                else
                {
                    string dir = Path.ChangeExtension(surf.gameObject.scene.path, null);
                    if (!AssetDatabase.IsValidFolder(dir)) dir = "Assets";
                    path = AssetDatabase.GenerateUniqueAssetPath($"{dir}/NavMesh-{surf.name}.asset");
                }

                NavMeshData existing = surf.navMeshData != null && AssetDatabase.Contains(surf.navMeshData) ? surf.navMeshData : null;
                surf.BuildNavMesh();
                NavMeshData data = surf.navMeshData;
                if (data == null) { Debug.LogWarning($"[NavMeshBaker] {surf.name}: 굽기 실패"); continue; }
                if (existing != null && existing != data)
                {
                    // 원래 에셋에 내용만 덮어씀 → 에셋 ID가 그대로라, 씬을 저장하지 않아도 연결이 끊기지 않음
                    surf.RemoveData();
                    string keepName = existing.name;
                    EditorUtility.CopySerialized(data, existing);
                    existing.name = keepName;
                    surf.navMeshData = existing;
                    surf.AddData();
                    EditorUtility.SetDirty(existing);
                    Object.DestroyImmediate(data);
                }
                else if (existing == null)
                {
                    if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
                    AssetDatabase.CreateAsset(data, path);
                }
                EditorUtility.SetDirty(surf);
                baked++;
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            if (treeBlocks != null) Object.DestroyImmediate(treeBlocks);
            foreach (var mod in railMods) if (mod != null) Object.DestroyImmediate(mod);
            // ④ 전차 복구
            foreach (var go in hidden) if (go != null) go.SetActive(true);
        }
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkAllScenesDirty();
        Debug.Log($"[NavMeshBaker] 숲 {(forest != null ? forest.transform.childCount / 2 + "그루" : "없음")}, 네브 메쉬 {baked}개를 전차 {hidden.Count}대를 뺀 채로 다시 구웠습니다 (지형 나무 {terrainTrees}그루 반영, 풀·덤불 {skippedLow}개는 제외, 철로 {railMods.Count}구간은 제외·정밀 높이 켬). 씬을 꼭 저장하세요 (Ctrl+S).");
    }

    private const string RoadWaypointPrefix = "Waypoint_Road_";

    /// <summary>
    /// 처음 종대가 숲길을 따라 곧장 나오도록 순찰 지점을 길 한가운데 직선 위에 깖.
    ///  - 길 = 종대가 늘어선 직선 (맨 앞 전차를 지나고, 전차들이 보는 방향)
    ///  - 맨 앞 전차 앞으로 40m(숲 끝 바로 밖), 120m, 220m 지점에 순찰 지점 3개를 만들고, 종대 전차들의 순찰 목록 맨 앞에 넣음
    ///    (원래 있던 순찰 지점은 그 뒤에 그대로 이어짐)
    ///  - 종대 전차들을 그 직선 위에 올리고 길 방향을 똑바로 보게 함 → 옆으로 틀지 않고 그대로 직진
    /// 다시 실행하면 전에 만든 지점을 지우고 새로 깖. 돌려준 값 = 손본 전차 수
    /// </summary>
    private static int LayStraightWaypoints()
    {
        var column = new List<TankAIController>();
        foreach (var ai in Object.FindObjectsByType<TankAIController>(FindObjectsSortMode.None))
            if (ai.isActiveAndEnabled && ai.name.Contains("T-34-76")) column.Add(ai);
        if (column.Count == 0) return 0;

        // 길 방향 = 전차들이 보는 방향의 평균, 맨 앞 전차 = 그 방향으로 가장 앞선 전차
        Vector3 along = Vector3.zero;
        foreach (var ai in column) { Vector3 f = ai.transform.forward; f.y = 0f; along += f.normalized; }
        along.y = 0f;
        if (along.sqrMagnitude < 1e-4f) return 0;
        along.Normalize();
        column.Sort((a, b) => Vector3.Dot(b.transform.position, along).CompareTo(Vector3.Dot(a.transform.position, along)));
        Vector3 lead = column[0].transform.position;

        // 전에 만든 길 순찰 지점 지우기
        var olds = new List<GameObject>();
        foreach (var go in Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None))
            if (go.name.StartsWith(RoadWaypointPrefix)) olds.Add(go);

        // 새 지점: 직선 위, 지형 높이에 맞춤
        Transform parent = null;
        var road = new List<Transform>();
        float[] ahead = { 40f, 120f, 220f };
        for (int i = 0; i < ahead.Length; i++)
        {
            Vector3 pos = lead + along * ahead[i];
            var terrain = Terrain.activeTerrain;
            if (terrain != null) pos.y = terrain.SampleHeight(pos) + terrain.transform.position.y;
            var wp = new GameObject(RoadWaypointPrefix + (i + 1));
            Undo.RegisterCreatedObjectUndo(wp, "Road Waypoints");
            wp.transform.position = pos;
            road.Add(wp.transform);
        }

        int touched = 0;
        foreach (var ai in column)
        {
            // 직선 위로 올리고 길 방향을 보게
            Undo.RecordObject(ai.transform, "Straighten Column");
            Vector3 p = ai.transform.position;
            Vector3 onLine = lead + along * Vector3.Dot(p - lead, along);
            onLine.y = p.y;
            ai.transform.SetPositionAndRotation(onLine, Quaternion.LookRotation(along, Vector3.up));

            // 순찰 목록: [길 지점들] + [원래 지점들 (전에 넣은 길 지점은 뺌)]
            var so = new SerializedObject(ai);
            var prop = so.FindProperty("waypoints");
            if (prop == null || !prop.isArray) continue;
            var keep = new List<Object>();
            for (int i = 0; i < prop.arraySize; i++)
            {
                var o = prop.GetArrayElementAtIndex(i).objectReferenceValue as Transform;
                if (o == null || o.name.StartsWith(RoadWaypointPrefix)) continue;
                keep.Add(o);
                if (parent == null) parent = o.parent;
            }
            prop.arraySize = road.Count + keep.Count;
            for (int i = 0; i < road.Count; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = road[i];
            for (int i = 0; i < keep.Count; i++) prop.GetArrayElementAtIndex(road.Count + i).objectReferenceValue = keep[i];
            so.ApplyModifiedProperties();
            touched++;
        }
        if (parent != null) foreach (var wp in road) wp.SetParent(parent, true);   // 원래 순찰 지점들과 같은 곳에 정리
        foreach (var go in olds) if (go != null) Object.DestroyImmediate(go);
        Debug.Log($"[NavMeshBaker] 종대 {touched}대를 길 직선 위에 세우고, 앞쪽 40·120·220m에 순찰 지점을 깔았습니다.");
        return touched;
    }

    [MenuItem("Tools/Map/Lay Straight Road Waypoints (opening column)")]
    public static void LayWaypointsMenu()
    {
        if (Application.isPlaying) return;
        if (LayStraightWaypoints() > 0) EditorSceneManager.MarkAllScenesDirty();
    }

    [MenuItem("Tools/Map/Remove Ambush Trees")]
    public static void RemoveTrees()
    {
        var old = GameObject.Find(AmbushTreeCover.RootName);
        if (old == null) { Debug.Log("[NavMeshBaker] 씬에 심어 둔 숲이 없습니다."); return; }
        Undo.DestroyObjectImmediate(old);
        EditorSceneManager.MarkAllScenesDirty();
        Debug.Log("[NavMeshBaker] 숲을 지웠습니다. 게임 시작 때 다시 심습니다 (길찾기에는 반영되지 않음). 네브 메쉬를 되돌리려면 _backup 파일을 쓰세요.");
    }
}
#endif
