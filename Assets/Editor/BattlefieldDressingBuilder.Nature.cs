#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 전장 꾸미기 2부 (1944년 여름 벨라루스): 자연·시골 길·전장 흔적·하늘.
/// 원칙: 키 큰 것(나무·잔해·건초더미)은 사선을 가리지 않게 전투 부채꼴(플레이어에서 -40°~+27°, 1.7km 안)·첫 종대 길(z=520)·
///       증원이 오는 길목·마을·매복 숲 밖에만. 바닥에 붙은 것(포탄 구덩이·들꽃)만 부채꼴 안에도 둠.
/// 길찾기: 나무 무리는 메시를 굽기에서 빼고(NavMeshModifier) 줄기 자리만 "갈 수 없는 곳"(NavMeshModifierVolume),
///         갈대·꽃·호밀·물은 굽기에서 뺌 → 꾸민 뒤 Tools ▸ Map ▸ Plant Ambush Trees + Rebake NavMesh로 다시 구우면 반영.
/// 모델: Tools/make_nature_models.py
/// </summary>
public static partial class BattlefieldDressingBuilder
{
    // ── 놓아도 되는 자리 ─────────────────────────────────
    private static bool InFireFan(Vector3 p)
    {
        float d = new Vector2(p.x, p.z).magnitude;
        if (d < 60f || d > 1700f) return false;
        float bearing = Mathf.Atan2(p.x, p.z) * Mathf.Rad2Deg;
        return bearing > -40f && bearing < 27f;
    }

    private static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
        return (p - (a + ab * t)).magnitude;
    }

    /// <summary>키 큰 것을 놓을 수 있는 자리인지 (사선·적이 다니는 길·마을·매복 숲·우리 방어선을 피함)</summary>
    private static bool TallOk(Vector3 p)
    {
        if (InFireFan(p)) return false;
        Vector2 q = new Vector2(p.x, p.z);
        if (Mathf.Abs(p.z - 520f) < 22f && p.x > -470f && p.x < 1300f) return false;                       // 첫 종대 길
        if (DistToSegment(q, Vector2.zero, new Vector2(474f, 1168f)) < 70f) return false;                   // 증원·IS-2 길목
        if ((q - VillageCenter).magnitude < 240f) return false;                                              // 마을
        if (p.x > -470f && p.x < -230f && p.z > 460f && p.z < 580f) return false;                           // 매복 숲
        if (Mathf.Abs(p.x) < 190f && p.z > 100f && p.z < 150f) return false;                                // 대전차 장애물 줄
        if (DistToSegment(q, new Vector2(-34f, -85f), new Vector2(-34f, -85f) + new Vector2(-0.5f, -0.87f) * 300f) < 12f) return false;   // 퇴각로
        if (q.magnitude < 40f) return false;                                                                 // 플레이어 출발 자리
        return true;
    }

    private static Transform NavIgnoredGroup(Transform parent, string name)
    {
        var g = Child(parent, name);
        var mod = g.gameObject.AddComponent<NavMeshModifier>();
        mod.ignoreFromBuild = true;   // 아래 메시(잎·갈대 등)는 길찾기 굽기에서 뺌
        return g;
    }

    /// <summary>나무: 모델 + 줄기 충돌체(포탄·시야를 막음, 얇아서 대부분 뚫림) + 줄기 자리 "갈 수 없는 곳"</summary>
    private static void PlaceTree(Transform group, Mats m, System.Random rng, string model, Vector3 pos, float scale, float trunkR)
    {
        var go = PlaceModel(group, m, model, pos, Quaternion.Euler(0f, R(rng, 0f, 360f), R(rng, -3f, 3f)), scale, collider: false, obstacle: false);
        if (go == null) return;
        var cap = go.AddComponent<CapsuleCollider>();
        cap.direction = 1; cap.radius = trunkR / scale; cap.height = 8f; cap.center = new Vector3(0f, 4f, 0f);
        Prop(go, null, 0.5f, false);
        var vol = go.AddComponent<NavMeshModifierVolume>();
        vol.center = new Vector3(0f, 1f, 0f); vol.size = new Vector3(1.6f, 6f, 1.6f) / scale; vol.area = 1;
    }

    private static readonly string[] Birches = { "Birch1", "Birch2", "Birch3" };

    /// <summary>작은 것(들꽃·갈대)은 화면에서 이 비율보다 작아지면 그리지 않음 (삼각형이 많아 멀리서는 낭비)</summary>
    private static void CullWhenSmall(GameObject go, float screenHeight)
    {
        if (go == null) return;
        var lod = go.AddComponent<LODGroup>();
        lod.SetLODs(new[] { new LOD(screenHeight, go.GetComponentsInChildren<Renderer>()) });
        lod.RecalculateBounds();
    }

    private static int Grove(Transform group, Mats m, System.Random rng, Vector2 c, float radius, int count, float burntChance = 0f)
    {
        int placed = 0;
        for (int i = 0, tries = 0; i < count && tries < count * 4; tries++)
        {
            float a = R(rng, 0f, Mathf.PI * 2f), r = radius * Mathf.Sqrt((float)rng.NextDouble());
            var p = new Vector3(c.x + Mathf.Cos(a) * r, 0f, c.y + Mathf.Sin(a) * r);
            if (!TallOk(p)) continue;
            i++;
            bool burnt = rng.NextDouble() < burntChance;
            PlaceTree(group, m, rng, burnt ? (rng.NextDouble() < 0.5 ? "BurntTree1" : "BurntTree2") : Birches[rng.Next(Birches.Length)], p, R(rng, 0.85f, 1.2f), burnt ? 0.24f : 0.18f);
            placed++;
        }
        return placed;
    }

    // ── 자연: 자작나무 숲·늪·개울과 나무다리·들꽃 ─────────────────
    private static void BuildNature(Transform root, Mats m, System.Random rng)
    {
        var nat = Child(root, "Nature");
        var trees = NavIgnoredGroup(nat, "BirchGroves");
        int n = 0;
        // 뒤쪽(남쪽)·서쪽·동쪽 자작나무 숲 (x, z, 반지름, 그루)
        var groves = new (float x, float z, float r, int c)[]
        {
            (-250f, -430f, 32f, 24), (80f, -580f, 42f, 32), (400f, -620f, 36f, 26), (-560f, -300f, 30f, 20),
            (-950f, 160f, 46f, 28), (-1080f, 620f, 42f, 24), (-780f, -60f, 30f, 16), (-1300f, 300f, 40f, 22),
            (900f, -60f, 40f, 24), (1250f, 300f, 46f, 26), (1100f, -300f, 36f, 20),
        };
        foreach (var g in groves) n += Grove(trees, m, rng, new Vector2(g.x, g.z), g.r, g.c);
        // 지평선 숲 (적 출현 지점 너머, 북쪽 1.7~1.95km) → 하늘과 땅 사이가 비어 보이지 않게
        for (float x = -1600f; x <= 1900f; x += 95f)
            n += Grove(trees, m, rng, new Vector2(x + R(rng, -20f, 20f), R(rng, 1700f, 1950f)), 40f, 6);

        // 늪 (남동쪽): 고인 물웅덩이 + 갈대 + 말라 죽은 나무
        var marsh = NavIgnoredGroup(nat, "Marsh");
        Vector2 mc = new Vector2(330f, -400f);
        for (int i = 0; i < 12; i++)
        {
            var p = Ground(new Vector3(mc.x + R(rng, -70f, 70f), 0f, mc.y + R(rng, -55f, 55f)));
            Cyl(marsh, "Pool", m.Water, marsh.InverseTransformPoint(p) + Vector3.up * 0.04f, R(rng, 9f, 26f), 0.04f, Quaternion.Euler(0f, R(rng, 0f, 90f), 0f));
            Cyl(marsh, "PoolEdge", m.Mud, marsh.InverseTransformPoint(p) + Vector3.up * 0.02f, R(rng, 26f, 32f), 0.03f, Quaternion.identity);
        }
        for (int i = 0; i < 70; i++)
            CullWhenSmall(PlaceModel(marsh, m, "Reeds", new Vector3(mc.x + R(rng, -85f, 85f), 0f, mc.y + R(rng, -65f, 65f)), Quaternion.Euler(0f, R(rng, 0f, 360f), 0f), R(rng, 0.8f, 1.3f), collider: false, obstacle: false), 0.012f);
        Grove(trees, m, rng, mc, 75f, 10, burntChance: 0.6f);

        // 개울: 퇴각로를 가로질러 서북서 → 늪까지. 길과 만나는 곳에 나무다리
        var stream = NavIgnoredGroup(nat, "Stream");
        Vector3 s0 = new Vector3(-395f, 0f, -109f), s1 = new Vector3(250f, 0f, -450f);
        Vector3 sd = (s1 - s0).normalized, sside = Vector3.Cross(Vector3.up, sd);
        float sl = (s1 - s0).magnitude;
        Quaternion sRot = Quaternion.LookRotation(sd);
        for (float t = 0f; t < sl; t += 10f)
        {
            Vector3 c = s0 + sd * (t + 5f) + sside * (Mathf.Sin(t * 0.03f) * 4f);   // 살짝 굽이침
            Vector3 g = Ground(c);
            Box(stream, "Water", m.Water, stream.InverseTransformPoint(g) + Vector3.up * 0.03f, new Vector3(5f, 0.04f, 11f), sRot, collider: false);
            foreach (float s in new[] { -1f, 1f })
                Box(stream, "Bank", m.Mud, stream.InverseTransformPoint(Ground(c + sside * s * 3.3f)) + Vector3.up * 0.02f, new Vector3(1.8f, 0.03f, 11f), sRot, collider: false);
            if (rng.NextDouble() < 0.75)
                CullWhenSmall(PlaceModel(stream, m, "Reeds", c + sside * (rng.NextDouble() < 0.5 ? -1f : 1f) * R(rng, 3.4f, 5f) + sd * R(rng, -4f, 4f), Quaternion.Euler(0f, R(rng, 0f, 360f), 0f), R(rng, 0.8f, 1.2f), collider: false, obstacle: false), 0.012f);
        }
        Vector3 roadDir = new Vector3(-0.5f, 0f, -0.87f).normalized;
        PlaceModel(nat, m, "Bridge", new Vector3(-129f, 0f, -250f), Quaternion.LookRotation(roadDir), 1f, collider: true, obstacle: false);

        // 들꽃: 뒤쪽 풀밭·양옆·앞 들판(키가 작아 사선을 안 가림)
        var flowers = NavIgnoredGroup(nat, "Wildflowers");
        string[] fl = { "FlowerY", "FlowerW", "FlowerV", "FlowerY" };
        void Meadow(float x0, float x1, float z0, float z1, int count)
        {
            for (int i = 0; i < count; i++)
            {
                var p = new Vector3(R(rng, x0, x1), 0f, R(rng, z0, z1));
                if (DistToSegment(new Vector2(p.x, p.z), new Vector2(-34f, -85f), new Vector2(-184f, -346f)) < 6f) continue;
                CullWhenSmall(PlaceModel(flowers, m, fl[rng.Next(fl.Length)], p, Quaternion.Euler(0f, R(rng, 0f, 360f), 0f), R(rng, 0.8f, 1.4f), collider: false, obstacle: false), 0.02f);
            }
        }
        Meadow(-260f, 260f, -260f, -45f, 150);
        Meadow(-460f, -250f, -60f, 150f, 40);
        Meadow(250f, 450f, -60f, 100f, 40);
        Meadow(-250f, 350f, 160f, 480f, 60);
        Debug.Log($"[BattlefieldDressing] 자작나무 {n}그루, 늪·개울·나무다리, 들꽃");
    }

    // ── 시골 길·시설: 퇴각로 흙길, 호밀밭과 울타리, 건초더미, 길가 표지 ─────────
    private static void BuildRural(Transform root, Mats m, System.Random rng)
    {
        var rural = Child(root, "Countryside");
        // 퇴각로를 따라 다리 건너까지 이어지는 흙길 (바퀴 자국)
        var road = NavIgnoredGroup(rural, "RetreatRoad");
        Vector3 a = new Vector3(-34f, 0f, -85f), dir = new Vector3(-0.5f, 0f, -0.87f).normalized, side = Vector3.Cross(Vector3.up, dir);
        Quaternion rr = Quaternion.LookRotation(dir);
        for (float t = -20f; t < 300f; t += 12f)
        {
            if (Mathf.Abs(t - 189f) < 8f) continue;   // 다리 자리
            Vector3 c = a + dir * (t + 6f);
            Box(road, "Road", m.Road, road.InverseTransformPoint(Ground(c)) + Vector3.up * 0.03f, new Vector3(5.5f, 0.05f, 12.4f), rr, collider: false);
            foreach (float s in new[] { -1.2f, 1.2f })
                Box(road, "Rut", m.Soil, road.InverseTransformPoint(Ground(c + side * s)) + Vector3.up * 0.06f, new Vector3(0.45f, 0.02f, 12.4f), rr, collider: false);
        }
        PlaceModel(rural, m, "SignPost", a + dir * 205f + side * 4f, Quaternion.LookRotation(-dir), 1f, collider: false, obstacle: false);

        // 동쪽 호밀밭 (12m 칸) + 서·남쪽 가장자리 울타리
        var rye = NavIgnoredGroup(rural, "RyeField");
        int tiles = 0;
        for (float x = 520f; x < 760f; x += 12f)
            for (float z = -40f; z < 110f; z += 12f)
            {
                var p = new Vector3(x + 6f, 0f, z + 6f);
                if (!TallOk(p)) continue;
                PlaceModel(rye, m, "RyePatch", p, Quaternion.Euler(0f, (rng.Next(4)) * 90f, 0f), 1f, collider: false, obstacle: false);
                tiles++;
            }
        var fences = NavIgnoredGroup(rural, "Fences");
        for (float z = -44f; z < 112f; z += 4.05f)
            PlaceModel(fences, m, "Fence", new Vector3(515f, 0f, z + 2f), Quaternion.Euler(0f, 90f + R(rng, -3f, 3f), 0f), 1f, collider: false, obstacle: false);
        for (float x = 515f; x < 762f; x += 4.05f)
            if (rng.NextDouble() > 0.08)   // 군데군데 쓰러져 빠진 칸
                PlaceModel(fences, m, "Fence", new Vector3(x + 2f, 0f, -45f), Quaternion.Euler(0f, R(rng, -3f, 3f), 0f), 1f, collider: false, obstacle: false);

        // 건초더미 (볏단 가리 옆 들판)
        foreach (var p in new[] { new Vector3(470f, 0f, 150f), new Vector3(495f, 0f, 205f), new Vector3(468f, 0f, 252f), new Vector3(520f, 0f, 285f), new Vector3(548f, 0f, 190f), new Vector3(502f, 0f, 125f) })
        {
            if (!TallOk(p)) continue;
            var h = PlaceModel(rural, m, "Haystack", p, Quaternion.Euler(0f, R(rng, 0f, 360f), 0f), R(rng, 0.85f, 1.15f), collider: true, obstacle: true);
            if (h != null) Prop(h, null, 0.05f, false);
        }
        // 들판의 헛간
        PlaceModel(rural, m, "Barn", new Vector3(575f, 0f, -80f), Quaternion.Euler(0f, 12f, 0f), 0.9f);
        Debug.Log($"[BattlefieldDressing] 퇴각로 흙길, 호밀밭 {tiles}칸·울타리, 건초더미");
    }

    // ── 전장 흔적: 양옆 가장자리의 불타는 잔해, 불탄 나무 무리, 앞 들판의 포탄 구덩이 ─────
    private static void BuildBattleScars(Transform root, Mats m, System.Random rng)
    {
        var scars = Child(root, "BattleScars");
        var burnt = NavIgnoredGroup(scars, "BurntTrees");
        // 서쪽·동쪽 가장자리의 불탄 나무 무리 + 그루터기
        foreach (var (c, cnt) in new[] { (new Vector2(-440f, 170f), 8), (new Vector2(470f, 40f), 6), (new Vector2(-620f, -120f), 6), (new Vector2(780f, 330f), 6) })
        {
            Grove(burnt, m, rng, c, 26f, cnt, burntChance: 1f);
            for (int i = 0; i < 5; i++)
            {
                var p = new Vector3(c.x + R(rng, -26f, 26f), 0f, c.y + R(rng, -26f, 26f));
                if (TallOk(p)) PlaceModel(burnt, m, "Stump", p, Quaternion.Euler(0f, R(rng, 0f, 360f), 0f), R(rng, 0.8f, 1.3f), collider: false, obstacle: false);
            }
            for (int k = 0; k < 4; k++) Crater(scars, m, rng, Ground(new Vector3(c.x + R(rng, -30f, 30f), 0f, c.y + R(rng, -30f, 30f))));
        }
        // 불타는 잔해 (전투 부채꼴 밖): 앞서 당한 소련 전차·장갑차, 버려진 독일 대전차포·반궤도차
        string R1 = "Assets/WW2 Russian Armed Forces/Prefabs/";
        var wrecks = new (string path, float x, float z, float yaw, float tilt, int fx)[]
        {
            (R1 + "Tanks/T_34_76/T_34_76_Green.prefab", -470f, 140f, 40f, 0f, 2),
            (R1 + "Vehicles/BA_10/BA_10_Green.prefab",  -425f, 255f, 110f, 6f, 1),
            (R1 + "Vehicles/Komsomolets/Komsomolets_Green.prefab", -700f, -40f, 200f, -8f, 0),
            (R1 + "Cannons/57mm_ZiS_2/57mm_ZiS_2_Green.prefab", -560f, 60f, 150f, 12f, 0),
        };
        foreach (var e in wrecks)
        {
            var pos = new Vector3(e.x, 0f, e.z);
            if (!TallOk(pos)) continue;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(e.path);
            if (prefab == null) { Debug.LogWarning("[BattlefieldDressing] 프리팹 없음: " + e.path); continue; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scars);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = "Wreck_" + prefab.name;
            go.transform.SetPositionAndRotation(Ground(pos), Quaternion.Euler(0f, e.yaw, e.tilt));
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(mb);
            foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(rb);
            Char(go, m); Prop(go, null, 0.4f, true);
            var b = Bounds(go);
            if (b.size.sqrMagnitude > 0.1f) Obstacle(go, go.transform.InverseTransformVector(b.size), go.transform.InverseTransformPoint(b.center));
            if (e.fx >= 1) Fx(scars, "Assets/Prefab/Fire/Smoke2.prefab", Ground(pos) + Vector3.up * 2f, 2.2f);
            if (e.fx >= 2) Fx(scars, "Assets/Prefab/Fire/Fire2.prefab", Ground(pos) + Vector3.up * 1.2f, 1.4f);
            for (int k = 0; k < 2; k++) Crater(scars, m, rng, Ground(pos + new Vector3(R(rng, -16f, 16f), 0f, R(rng, -16f, 16f))));
        }
        foreach (var (name, x, z, yaw, fx) in new[] { ("Pak40", 500f, 40f, 200f, 0), ("Halftrack", 560f, 185f, 245f, 1) })
        {
            var pos = new Vector3(x, 0f, z);
            if (!TallOk(pos)) continue;
            var go = PlaceModel(scars, m, name, pos, Quaternion.Euler(0f, yaw, 0f));
            if (go != null) Char(go, m);
            if (fx >= 1) Fx(scars, "Assets/Prefab/Fire/Smoke2.prefab", Ground(pos) + Vector3.up * 1.6f, 1.8f);
        }
        // 앞 들판: 포탄 구덩이 더 (바닥에 붙어 사선을 안 가림)
        for (int k = 0; k < 30; k++)
        {
            var p = new Vector3(R(rng, -320f, 460f), 0f, R(rng, 160f, 640f));
            if (Mathf.Abs(p.z - 520f) < 14f) continue;
            Crater(scars, m, rng, Ground(p));
        }
    }

    // ── 하늘: Il-2 편대가 이따금 머리 위로, 지평선 연기 몇 개 더 ─────────
    private static void BuildSky(Transform root, Mats m)
    {
        var sky = Child(root, "Sky");
        var flight = new GameObject("Il2Flight").transform;
        flight.SetParent(sky, false);
        var planes = new List<Transform>();
        for (int i = 0; i < 3; i++)
        {
            var p = PlaceModel(flight, m, "IL2Fly", Vector3.zero, Quaternion.identity, 1f, collider: false, obstacle: false);
            if (p == null) continue;
            foreach (var t in p.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = false;   // 움직이므로 정적 아님
            foreach (var r in p.GetComponentsInChildren<MeshRenderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            p.SetActive(false);
            planes.Add(p.transform);
        }
        var fly = flight.gameObject.AddComponent<AircraftFlyover>();
        var so = new SerializedObject(fly);
        var arr = so.FindProperty("planes");
        arr.arraySize = planes.Count;
        for (int i = 0; i < planes.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = planes[i];
        so.ApplyModifiedPropertiesWithoutUndo();

        foreach (var p in new[] { new Vector3(-1250f, 0f, 1550f), new Vector3(700f, 0f, 2300f), new Vector3(1800f, 0f, 900f) })
            Fx(sky, "Assets/Prefab/Fire/Smoke2.prefab", Ground(p) + Vector3.up * 4f, 8f);
    }
}
#endif
