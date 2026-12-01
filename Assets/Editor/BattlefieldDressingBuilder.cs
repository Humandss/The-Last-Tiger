#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Tools ▸ Map ▸ Build Battlefield Dressing
/// 평지 위주인 전장(SampleScene)에 "장소"를 만들어 줌. 씬에 실제 오브젝트로 놓이므로 저장 후 에디터에서 옮기거나 지울 수 있음.
///  ① 마을: 길 양옆 14채. 멀쩡한 통나무집(박공지붕·하얀 창틀), 반쯤 탄 집, 굴뚝만 남은 집터가 섞임. 마당 울타리·장작·창고·텃밭·나무, 두레박 우물, 건초더미, 흙길
///     → 전투 부채꼴 바깥 왼쪽(서쪽 약 750m)에 놓여 사선을 가리지 않음. 굴뚝·페치카는 길찾기에서 피해 가게(NavMeshObstacle)
///  ③ 우리 방어선: 대전차 장애물 2줄·철조망·모래주머니 진지·엄폐호·보급품·표지판·무덤 / ④ 전신주 줄 / ⑤ 4군 퇴각로의 버려진 독일군 차량 / ⑥ 폭파된 철길과 화차 / ⑦ 추락한 Il-2·볏단 / ⑧ 지평선 연기·먼 포성 (모델은 Tools/make_village_models.py)
///  ② 전장의 흔적: 우리 방어선 앞(북쪽 150~500m)에 앞서 격파된 소련군 차량·대전차포·T-34 잔해와 포탄 구덩이
/// 다시 누르면 이전 것을 지우고 새로 만듦(같은 배치). 재질은 Assets/Map/Materials에 URP Lit로 만들어 둠.
/// </summary>
public static partial class BattlefieldDressingBuilder
{
    private const string RootName = "BattlefieldDressing";
    private const string MatDir = "Assets/Map/Materials";

    // 배치 기준 (월드 좌표, x·z). 플레이어 (0,0), 증원 출현 (474,1168), 첫 T-34-76 종대 (-370~-316, 520)
    // 마을은 첫 T-34-76 종대가 등진 숲(z≈520) 뒤, 철길(z=935) 앞 빈터에 둠 — 적 전차보다 멀리 있어 사선을 가리지 않음.
    // 예전: (268,660) = 플레이어↔증원 출현 직선 위라 집들이 사선을 가렸음 → (-640,400) 서쪽 바깥으로 뺐다가, 숲 뒤로 다시 옮김
    private static readonly Vector2 VillageCenter = new Vector2(-260f, 730f);
    private const float VillageStreetYaw = 90f;   // 마을 길 = 동서 방향 (철길·종대 길과 나란히, 숲과 철길 사이 빈터에 맞춤)

    [MenuItem("Tools/Map/Build Battlefield Dressing")]
    public static void Build()
    {
        if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("Map", "Play 모드를 끝낸 뒤 실행해 주세요.", "확인"); return; }
        Remove(false);
        var root = new GameObject(RootName).transform;
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Build Battlefield Dressing");
        var rng = new System.Random(1944);

        var mats = new Mats();
        BuildVillage(root, mats, rng);
        BuildBattlefield(root, mats, rng);
        BuildDefenseLine(root, mats, rng);
        BuildTelegraphLines(root, mats);
        BuildRetreatColumn(root, mats, rng);
        BuildRailway(root, mats, rng);
        BuildFields(root, mats, rng);
        BuildAtmosphere(root, mats);
        // 2부 (BattlefieldDressingBuilder.Nature.cs): 자연·시골 길·전장 흔적·하늘
        BuildNature(root, mats, rng);
        BuildRural(root, mats, rng);
        BuildBattleScars(root, mats, rng);
        BuildSky(root, mats);

        EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
        Selection.activeGameObject = root.gameObject;
        Debug.Log("[BattlefieldDressing] 불탄 마을·전장의 흔적을 배치했습니다. 씬을 저장하세요 (Ctrl+S).");
    }

    [MenuItem("Tools/Map/Remove Battlefield Dressing")]
    public static void RemoveMenu() => Remove(true);

    private static void Remove(bool log)
    {
        var old = GameObject.Find(RootName);
        if (old != null) { Undo.DestroyObjectImmediate(old); if (log) Debug.Log("[BattlefieldDressing] 지웠습니다."); }
    }

    // ── ① 마을 ───────────────────────────────────────────
    // 길 하나를 따라 양옆으로 집(이즈바)들이 늘어선 벨라루스 시골 마을. 전투로 일부는 멀쩡, 일부는 반쯤 타고, 일부는 굴뚝만 남음.
    // 집마다 마당 울타리·장작더미·창고·텃밭·나무, 마을 가운데 두레박 우물, 바깥쪽 건초더미.
    private static void BuildVillage(Transform root, Mats m, System.Random rng)
    {
        var village = Child(root, "Village");
        Vector3 c = Ground(new Vector3(VillageCenter.x, 0f, VillageCenter.y));
        Quaternion street = Quaternion.Euler(0f, VillageStreetYaw, 0f);
        Vector3 along = street * Vector3.forward, side = street * Vector3.right;

        // 흙길 + 바퀴 자국
        const float roadLen = 360f;
        Box(village, "Road", m.Road, c - village.position + Vector3.up * 0.03f, new Vector3(6.5f, 0.05f, roadLen), street, collider: false);
        foreach (float o in new[] { -1.1f, 1.1f })
            Box(village, "Rut", m.Soil, c + side * o + Vector3.up * 0.06f, new Vector3(0.5f, 0.02f, roadLen - 10f), street, collider: false);

        int n = 0;
        var smokeSpots = new List<Vector3>();
        foreach (float s in new[] { -1f, 1f })
        {
            const int count = 7;
            float start = -(count - 1) * 12.5f + (s > 0 ? 9f : 0f);
            for (int i = 0; i < count; i++)
            {
                float a = start + i * 25f + R(rng, -3f, 3f);
                Vector3 front = c + along * a + side * s * 7.5f;              // 마당 앞 울타리 줄
                Quaternion face = Quaternion.LookRotation(-side * s) * Quaternion.Euler(0f, R(rng, -4f, 4f), 0f);   // 집 앞이 길을 봄
                Vector3 housePos = Ground(front + side * s * R(rng, 6.5f, 8f));
                double roll = rng.NextDouble();
                int state = roll < 0.38 ? 0 : roll < 0.68 ? 1 : 2;            // 0 멀쩡 / 1 반쯤 탐 / 2 굴뚝만
                n++;
                if (state == 2) BuildHouseRuin(village, m, rng, housePos, face.eulerAngles.y, n);
                else if (state == 0) PlaceModel(village, m, "Izba", housePos, face, R(rng, 0.95f, 1.08f));
                else BuildIzba(village, m, rng, housePos, face, n, true);
                if (state != 0 && rng.NextDouble() < 0.5) smokeSpots.Add(housePos + Vector3.up * 0.5f);

                // 마당: 앞 울타리(대문 자리 비움), 장작더미, 창고, 텃밭, 나무
                var yard = Child(village, "Yard_" + n);
                yard.SetPositionAndRotation(Ground(front), face);
                BuildPicketFence(yard, m, rng, new Vector3(-11f, 0f, 0f), new Vector3(-1.6f, 0f, 0f), state == 2);
                BuildPicketFence(yard, m, rng, new Vector3(1.6f, 0f, 0f), new Vector3(11f, 0f, 0f), state == 2);
                if (rng.NextDouble() < 0.8) BuildWoodpile(yard, m, rng, new Vector3(R(rng, 5f, 8f) * (rng.Next(2) == 0 ? -1 : 1), 0f, -R(rng, 3f, 6f)), state == 2);
                if (rng.NextDouble() < 0.6) BuildShed(yard, m, rng, new Vector3(R(rng, -7f, 7f), 0f, -R(rng, 17f, 20f)), state != 0);
                Box(yard, "Garden", m.Soil, new Vector3(R(rng, -3f, 3f), 0.03f, -R(rng, 24f, 28f)), new Vector3(R(rng, 9f, 13f), 0.05f, R(rng, 7f, 10f)), Quaternion.identity, collider: false);
                int trees = rng.Next(0, 3);
                for (int k = 0; k < trees; k++) Tree(yard, rng, new Vector3(R(rng, -10f, 10f), 0f, -R(rng, 11f, 22f)));
            }
        }

        // 랜드마크: 마을 남서쪽 끝 목조 성당(앞이 마을 길 쪽), 북동쪽 바깥 언덕의 풍차 (Assets/Map/Models, Tools/make_village_models.py)
        PlaceModel(village, m, "Church", c - along * 108f - side * 14f, Quaternion.LookRotation(along));
        PlaceModel(village, m, "Windmill", c + along * 150f + side * 52f, Quaternion.Euler(0f, VillageStreetYaw + 200f, 0f));

        // 헛간, 무너진 벽돌 창고, 길가 십자가, 버려진 수레
        PlaceModel(village, m, "Barn", c + along * 48f + side * 44f, Quaternion.LookRotation(-side) * Quaternion.Euler(0f, 6f, 0f));
        PlaceModel(village, m, "Barn", c - along * 60f - side * 46f, Quaternion.LookRotation(side) * Quaternion.Euler(0f, -9f, 0f), 0.85f);
        PlaceModel(village, m, "BrickRuin", c + along * 108f - side * 30f, Quaternion.LookRotation(along) * Quaternion.Euler(0f, 90f, 0f));
        PlaceModel(village, m, "WaysideCross", c - along * 140f + side * 7f, Quaternion.LookRotation(-along), 1f, collider: false, obstacle: false);
        PlaceModel(village, m, "Cart", c + along * 20f + side * 4.2f, Quaternion.LookRotation(along) * Quaternion.Euler(0f, 14f, 0f), 1f, obstacle: false);
        PlaceModel(village, m, "Cart", c - along * 45f - side * 5f, Quaternion.LookRotation(-along) * Quaternion.Euler(0f, -30f, 24f), 1f, obstacle: false);   // 한쪽 바퀴가 빠져 기운 수레
        PlaceModel(village, m, "Cart", c + along * 70f - side * 18f, Quaternion.LookRotation(side), 1f, obstacle: false);
        PlaceModel(village, m, "Supplies", c + along * 30f - side * 6f, Quaternion.LookRotation(along), 1f);

        // 마을 가운데 두레박 우물, 마을 바깥 건초더미
        BuildWell(village, m, c + side * 9.5f + along * 6f, street);
        for (int k = 0; k < 7; k++)
        {
            float s = rng.Next(2) == 0 ? -1f : 1f;
            Vector3 p = c + along * R(rng, -150f, 150f) + side * s * R(rng, 45f, 75f);
            BuildHaystack(village, m, rng, Ground(p));
        }

        // 아직 연기가 피어오르는 집 몇 곳
        var smoke = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/Fire/Smoke2.prefab");
        if (smoke != null)
            for (int k = 0; k < smokeSpots.Count && k < 4; k++)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(smoke, village);
                go.transform.position = smokeSpots[k];
                go.name = "Smolder_" + k;
            }
    }

    /// <summary>모델(OBJ)을 놓고 재질을 같은 이름의 Map_* 재질로 바꿈. 포탄이 맞게 메시 콜라이더, 전차는 피해 가게 길찾기 장애물</summary>
    private static GameObject PlaceModel(Transform parent, Mats m, string name, Vector3 pos, Quaternion rot, float scale = 1f, bool collider = true, bool obstacle = true)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Map/Models/{name}.obj");
        if (prefab == null) { Debug.LogWarning($"[BattlefieldDressing] 모델 없음: Assets/Map/Models/{name}.obj (Tools/make_village_models.py 실행)"); return null; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.name = name;
        go.transform.SetPositionAndRotation(Ground(pos), rot);
        go.transform.localScale = Vector3.one * scale;
        foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
                if (mats[i] != null) mats[i] = m.ByName(mats[i].name);
            r.sharedMaterials = mats;
            var mf = r.GetComponent<MeshFilter>();
            if (collider && mf != null && r.GetComponent<MeshCollider>() == null) r.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            r.gameObject.isStatic = true;
        }
        if (collider) Prop(go, name);
        if (obstacle)
        {
            var b = Bounds(go);
            Obstacle(go, go.transform.InverseTransformVector(b.size), go.transform.InverseTransformPoint(b.center));
        }
        return go;
    }

    /// <summary>통나무집(이즈바): 모서리가 튀어나온 통나무 벽, 박공지붕, 하얀 창틀, 굴뚝. burnt면 벽이 군데군데 타서 낮고 지붕은 내려앉음</summary>
    private static void BuildIzba(Transform parent, Mats m, System.Random rng, Vector3 pos, Quaternion rot, int idx, bool burnt)
    {
        var h = Child(parent, (burnt ? "IzbaBurnt_" : "Izba_") + idx);
        h.SetPositionAndRotation(pos, rot);
        float w = R(rng, 7f, 8.5f), d = R(rng, 5.8f, 6.8f);
        const float log = 0.27f; const int rows = 9;
        float wallH = rows * log;
        Material wall = burnt ? m.Charred : m.Wood;

        // 벽: 앞뒤(x 방향)·양옆(z 방향) 통나무를 반 칸씩 엇갈려 쌓음
        for (int e = 0; e < 4; e++)
        {
            bool xDir = e % 2 == 0;
            float sign = e < 2 ? 1f : -1f;
            int myRows = burnt ? rng.Next(1, 7) : rows;
            for (int r = 0; r < myRows; r++)
            {
                if (burnt && rng.NextDouble() < 0.2) continue;
                float y = log * 0.5f + r * log + (xDir ? 0f : log * 0.5f);
                Vector3 p = xDir ? new Vector3(0f, y, sign * d * 0.5f) : new Vector3(sign * w * 0.5f, y, 0f);
                float len = (xDir ? w : d) + 0.55f;
                if (burnt) len *= R(rng, 0.5f, 1f);
                Cyl(h, "Log", (burnt && rng.NextDouble() < 0.3) ? m.Wood : wall, p, log * 1.05f, len, Quaternion.Euler(0f, xDir ? 0f : 90f, 90f));
            }
        }

        float pitch = 36f, overhang = 0.6f;
        float half = d * 0.5f + overhang;
        float ridge = half * Mathf.Tan(pitch * Mathf.Deg2Rad);
        Vector3 chim = new Vector3(R(rng, -1.2f, 1.2f), 0f, -0.6f);

        if (!burnt)
        {
            // 박공지붕 (판자) + 박공 벽(마름모를 반쯤 벽 속에 묻음)
            float slope = half / Mathf.Cos(pitch * Mathf.Deg2Rad);
            foreach (float s in new[] { 1f, -1f })
                Box(h, "Roof", m.Roof, new Vector3(0f, wallH + ridge * 0.5f, s * half * 0.5f), new Vector3(w + 1.1f, 0.1f, slope), Quaternion.Euler(s * pitch, 0f, 0f));
            foreach (float s in new[] { 1f, -1f })
            {
                var g = Child(h, "Gable");
                g.localPosition = new Vector3(s * w * 0.5f, wallH, 0f);
                g.localScale = new Vector3(0.18f, ridge / 0.7071f, (d * 0.5f) / 0.7071f);
                Box(g, "GableBoards", m.Plank, Vector3.zero, Vector3.one, Quaternion.Euler(45f, 0f, 0f), collider: false);
            }
            // 창문 (앞 3개, 옆 1개씩) — 어두운 유리 + 하얀 창틀
            for (int k = -1; k <= 1; k++) Window(h, m, new Vector3(k * w * 0.3f, 1.45f, d * 0.5f + 0.16f), Quaternion.identity);
            Window(h, m, new Vector3(w * 0.5f + 0.16f, 1.45f, 0f), Quaternion.Euler(0f, 90f, 0f));
            Window(h, m, new Vector3(-w * 0.5f - 0.16f, 1.45f, 0f), Quaternion.Euler(0f, -90f, 0f));
            // 굴뚝
            Box(h, "Chimney", m.Brick, chim + Vector3.up * (wallH + ridge * 0.5f + 0.4f), new Vector3(0.6f, ridge + 1.6f, 0.6f), Quaternion.identity);
        }
        else
        {
            // 내려앉은 지붕 조각 + 그대로 선 페치카·굴뚝
            Box(h, "FallenRoof", m.Charred, new Vector3(R(rng, -1f, 1f), 0.9f, R(rng, -0.8f, 0.8f)), new Vector3(w * R(rng, 0.6f, 0.9f), 0.1f, d * 0.7f), Quaternion.Euler(R(rng, 15f, 28f), R(rng, -15f, 15f), R(rng, -8f, 8f)), collider: false);
            float chimH = wallH + ridge + 0.6f;
            Box(h, "Stove", m.Brick, chim + Vector3.up * 0.85f, new Vector3(1.8f, 1.7f, 2f), Quaternion.identity);
            Box(h, "Chimney", m.Brick, chim + new Vector3(0.35f, 1.7f + (chimH - 1.7f) * 0.5f, -0.4f), new Vector3(0.62f, chimH - 1.7f, 0.62f), Quaternion.identity);
            Cyl(h, "Ash", m.Ash, new Vector3(0f, 0.02f, 0f), Mathf.Max(w, d) * 0.85f, 0.04f, Quaternion.identity);
        }

        // 포탄이 맞고, 전차는 피해 가게 (집 전체 크기)
        float tall = burnt ? wallH + ridge : wallH + ridge;
        var col = h.gameObject.AddComponent<BoxCollider>();
        col.size = burnt ? new Vector3(2f, tall, 2.2f) : new Vector3(w + 0.6f, tall, d + 0.6f);
        col.center = burnt ? chim + Vector3.up * tall * 0.5f : new Vector3(0f, tall * 0.5f, 0f);
        Obstacle(h.gameObject, burnt ? new Vector3(w * 0.7f, tall, d * 0.7f) : new Vector3(w + 1f, tall, d + 1f), new Vector3(0f, tall * 0.5f, 0f));
        Prop(h.gameObject, null, burnt ? 0.35f : 0.1f);   // 탄 집은 벽돌 난로, 멀쩡한 집은 속 빈 통나무집
    }

    private static void Window(Transform h, Mats m, Vector3 p, Quaternion r)
    {
        Box(h, "WindowFrame", m.Frame, p, new Vector3(1.05f, 1.25f, 0.06f), r, collider: false);
        Box(h, "WindowGlass", m.Glass, p + r * new Vector3(0f, 0f, 0.035f), new Vector3(0.8f, 1.0f, 0.04f), r, collider: false);
        Box(h, "WindowBar", m.Frame, p + r * new Vector3(0f, 0f, 0.06f), new Vector3(0.06f, 1.0f, 0.02f), r, collider: false);
    }

    /// <summary>판자 울타리: 기둥 + 가로대 2줄 + 세로 널. broken이면 듬성듬성 쓰러짐</summary>
    private static void BuildPicketFence(Transform parent, Mats m, System.Random rng, Vector3 from, Vector3 to, bool broken)
    {
        var f = Child(parent, "Fence");
        Vector3 dir = to - from; float len = dir.magnitude; dir /= len;
        Quaternion r = Quaternion.LookRotation(Vector3.Cross(dir, Vector3.up));
        for (float t = 0f; t <= len; t += 2.4f)
        {
            if (broken && rng.NextDouble() < 0.35) continue;
            Box(f, "Post", m.Plank, from + dir * t + Vector3.up * 0.7f, new Vector3(0.12f, 1.4f, 0.12f), Quaternion.Euler(broken ? R(rng, -25f, 25f) : 0f, 0f, 0f), collider: false);
        }
        for (float t = 0.2f; t < len; t += 0.42f)
        {
            if (broken && rng.NextDouble() < 0.55) continue;
            float lean = broken && rng.NextDouble() < 0.3 ? R(rng, 20f, 80f) : R(rng, -3f, 3f);
            Box(f, "Slat", m.Plank, from + dir * t + Vector3.up * 0.6f, new Vector3(0.1f, R(rng, 1.05f, 1.25f), 0.03f), r * Quaternion.Euler(lean, 0f, 0f), collider: false);
        }
        if (!broken)
            foreach (float y in new[] { 0.35f, 0.95f })
                Box(f, "Rail", m.Plank, from + dir * len * 0.5f + Vector3.up * y, new Vector3(0.05f, 0.08f, len), Quaternion.LookRotation(dir), collider: false);
    }

    private static void BuildWoodpile(Transform parent, Mats m, System.Random rng, Vector3 p, bool burnt)
    {
        var w = Child(parent, "Woodpile");
        w.localPosition = p;
        w.localRotation = Quaternion.Euler(0f, R(rng, -20f, 20f), 0f);
        for (int row = 0; row < 3; row++)
            for (int i = 0; i < 7 - row; i++)
                Cyl(w, "Billet", burnt ? m.Charred : m.Wood, new Vector3((i - (6 - row) * 0.5f) * 0.24f, 0.12f + row * 0.21f, 0f), 0.22f, 1.1f, Quaternion.Euler(90f, 0f, 0f));
    }

    private static void BuildShed(Transform parent, Mats m, System.Random rng, Vector3 p, bool burnt)
    {
        var s = Child(parent, "Shed");
        s.localPosition = p;
        s.localRotation = Quaternion.Euler(0f, R(rng, -10f, 10f), 0f);
        float w = R(rng, 3.5f, 5f), d = R(rng, 2.8f, 3.6f), hgt = burnt ? R(rng, 0.6f, 1.4f) : 2.1f;
        Box(s, "Walls", burnt ? m.Charred : m.Plank, new Vector3(0f, hgt * 0.5f, 0f), new Vector3(w, hgt, d), Quaternion.identity);
        if (!burnt) Box(s, "Roof", m.Roof, new Vector3(0f, hgt + 0.3f, 0f), new Vector3(w + 0.6f, 0.08f, d + 0.6f), Quaternion.Euler(12f, 0f, 0f), collider: false);
        Obstacle(s.gameObject, new Vector3(w, hgt + 0.5f, d), new Vector3(0f, hgt * 0.5f, 0f));
        Prop(s.gameObject, null, 0.08f);   // 판자 창고
    }

    private static void BuildHaystack(Transform parent, Mats m, System.Random rng, Vector3 p)
    {
        var hs = Child(parent, "Haystack");
        hs.position = p;
        float r = R(rng, 2.2f, 3f), hgt = R(rng, 3f, 4f);
        var hay = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        hay.name = "Hay";
        Object.DestroyImmediate(hay.GetComponent<Collider>());
        hay.transform.SetParent(hs, false);
        hay.transform.localPosition = new Vector3(0f, hgt * 0.42f, 0f);
        hay.transform.localScale = new Vector3(r, hgt, r);
        hay.GetComponent<MeshRenderer>().sharedMaterial = m.Hay;
        Box(hs, "Pole", m.Plank, new Vector3(0f, hgt * 0.75f, 0f), new Vector3(0.08f, hgt * 0.7f, 0.08f), Quaternion.identity, collider: false);
    }

    /// <summary>두레박 우물(журавль): 통나무 우물 틀 + 기둥 + 길게 기운 장대</summary>
    private static void BuildWell(Transform parent, Mats m, Vector3 p, Quaternion rot)
    {
        var w = Child(parent, "Well");
        w.SetPositionAndRotation(Ground(p), rot);
        for (int r = 0; r < 4; r++)
            foreach (float s in new[] { -1f, 1f })
            {
                Cyl(w, "Log", m.Wood, new Vector3(0f, 0.13f + r * 0.25f, s * 0.6f), 0.25f, 1.6f, Quaternion.Euler(0f, 0f, 90f));
                Cyl(w, "Log", m.Wood, new Vector3(s * 0.6f, 0.25f + r * 0.25f, 0f), 0.25f, 1.6f, Quaternion.Euler(0f, 90f, 90f));
            }
        Box(w, "Post", m.Plank, new Vector3(2.6f, 1.9f, 0f), new Vector3(0.22f, 3.8f, 0.22f), Quaternion.identity);
        Box(w, "Sweep", m.Plank, new Vector3(2.0f, 3.5f, 0f), new Vector3(0.1f, 0.1f, 7.5f), Quaternion.Euler(-24f, 90f, 0f), collider: false);
        Box(w, "Chain", m.Soot, new Vector3(0.2f, 2.2f, 0f), new Vector3(0.03f, 2.2f, 0.03f), Quaternion.identity, collider: false);
    }

    /// <summary>지형에 쓰인 나무 중 하나를 마당에 심음</summary>
    private static void Tree(Transform parent, System.Random rng, Vector3 local)
    {
        var t = Terrain.activeTerrain;
        if (t == null || t.terrainData == null || t.terrainData.treePrototypes.Length == 0) return;
        var protos = t.terrainData.treePrototypes;
        var prefab = protos[rng.Next(protos.Length)].prefab;
        if (prefab == null) return;
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.transform.localPosition = local;
        go.transform.position = Ground(go.transform.position);
        go.transform.rotation = Quaternion.Euler(0f, R(rng, 0f, 360f), 0f);
        go.transform.localScale = prefab.transform.localScale * R(rng, 0.7f, 1.05f);
    }

    /// <summary>타 버린 통나무집 한 채: 벽돌 페치카+굴뚝, 그을린 통나무 벽 밑동, 무너진 통나무 더미</summary>
    private static void BuildHouseRuin(Transform parent, Mats m, System.Random rng, Vector3 pos, float yaw, int idx)
    {
        var h = Child(parent, "HouseRuin_" + idx);
        h.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        float w = R(rng, 6f, 8f), d = R(rng, 5f, 7f);   // 집 크기

        // 페치카(러시아식 큰 벽돌 난로) + 굴뚝: 집 가운데 조금 뒤
        Vector3 stove = new Vector3(R(rng, -0.8f, 0.8f), 0f, -d * 0.15f);
        float stoveH = R(rng, 1.4f, 1.9f), chimH = R(rng, 3.2f, 4.6f);
        var st = Box(h, "Stove", m.Brick, stove + Vector3.up * stoveH * 0.5f, new Vector3(1.8f, stoveH, 2.0f), Quaternion.identity);
        var ch = Box(h, "Chimney", m.Brick, stove + new Vector3(0.35f, stoveH + chimH * 0.5f, -0.4f), new Vector3(0.62f, chimH, 0.62f),
                     Quaternion.Euler(R(rng, -2.5f, 2.5f), 0f, R(rng, -2.5f, 2.5f)));
        Box(h, "ChimneyCap", m.Brick, ch.localPosition + Vector3.up * chimH * 0.5f, new Vector3(0.78f, 0.12f, 0.78f), ch.localRotation);
        Box(h, "StoveSoot", m.Soot, stove + new Vector3(0f, stoveH * 0.45f, 1.01f), new Vector3(0.9f, 0.6f, 0.02f), Quaternion.identity, collider: false);
        Obstacle(st.gameObject, new Vector3(2.2f, 4f, 2.4f));
        Prop(h.gameObject, null, 0.6f);   // 벽돌 페치카·굴뚝

        // 그을린 통나무 벽 밑동 (네 변, 군데군데 끊김)
        for (int e = 0; e < 4; e++)
        {
            bool longSide = e % 2 == 0;
            float len = longSide ? w : d;
            Vector3 mid = e switch { 0 => new Vector3(0, 0, d / 2), 1 => new Vector3(w / 2, 0, 0), 2 => new Vector3(0, 0, -d / 2), _ => new Vector3(-w / 2, 0, 0) };
            Quaternion rot = Quaternion.Euler(0f, longSide ? 0f : 90f, 90f);   // 실린더를 눕힘 (긴 변 = x 방향)
            int rows = rng.Next(1, 4);
            for (int r = 0; r < rows; r++)
            {
                if (rng.NextDouble() < 0.25) continue;   // 끊긴 자리
                float l = len * R(rng, 0.45f, 1f);
                Vector3 off = (longSide ? Vector3.right : Vector3.forward) * R(rng, -(len - l) / 2f, (len - l) / 2f);
                Cyl(h, "Log", m.Charred, mid + off + Vector3.up * (0.14f + r * 0.27f), 0.28f, l, rot);
            }
        }
        // 무너진 통나무 더미
        int pile = rng.Next(4, 9);
        for (int k = 0; k < pile; k++)
        {
            Vector3 p = new Vector3(R(rng, -w * 0.45f, w * 0.45f), R(rng, 0.12f, 0.45f), R(rng, -d * 0.45f, d * 0.45f));
            Cyl(h, "FallenLog", rng.NextDouble() < 0.7 ? m.Charred : m.Wood, p, R(rng, 0.2f, 0.3f), R(rng, 2f, 5f),
                Quaternion.Euler(R(rng, -12f, 12f), R(rng, 0f, 180f), 90f));
        }
        // 잿더미 (낮고 검은 원판)
        Cyl(h, "Ash", m.Ash, new Vector3(0f, 0.02f, 0f), Mathf.Max(w, d) * 0.9f, 0.04f, Quaternion.identity, collider: false);
    }

    // ── ③ 우리 방어선 (플레이어 주변, 정면 = 북쪽) ─────────
    // 전차 장애물 2줄(가운데 통로 비움) → 그 앞 철조망, 뒤쪽에 모래주머니 진지·엄폐호·보급품·표지판·전사자 무덤
    private static void BuildDefenseLine(Transform root, Mats m, System.Random rng)
    {
        var line = Child(root, "DefenseLine");
        // 대전차 장애물: z=125·133 두 줄, 엇갈리게. 가운데(|x|<16) 통로와 군데군데 빈 곳
        for (int row = 0; row < 2; row++)
            for (float x = -168f + row * 4.5f; x <= 168f; x += 9f)
            {
                if (Mathf.Abs(x) < 16f || rng.NextDouble() < 0.12) continue;
                PlaceModel(line, m, "Hedgehog", new Vector3(x + R(rng, -1.2f, 1.2f), 0f, 125f + row * 8f + R(rng, -1f, 1f)),
                           Quaternion.Euler(0f, R(rng, 0f, 120f), 0f), R(rng, 0.9f, 1.1f));
            }
        // 철조망: z=146, 8m 구간씩 (전차는 그냥 밟고 지나감 → 충돌·장애물 없음)
        for (float x = -172f; x <= 172f; x += 8.4f)
        {
            if (Mathf.Abs(x) < 14f || rng.NextDouble() < 0.1) continue;
            PlaceModel(line, m, "BarbedWire", new Vector3(x, 0f, 146f + R(rng, -0.8f, 0.8f)), Quaternion.Euler(0f, R(rng, -5f, 5f), 0f), 1f, collider: false, obstacle: false);
        }
        // 모래주머니 진지 (북쪽을 향함)
        foreach (var p in new[] { new Vector3(-38f, 0f, 62f), new Vector3(42f, 0f, 58f), new Vector3(-92f, 0f, 78f), new Vector3(96f, 0f, 74f), new Vector3(-150f, 0f, 92f), new Vector3(152f, 0f, 88f) })
            PlaceModel(line, m, "Sandbags", p, Quaternion.Euler(0f, R(rng, -12f, 12f), 0f), 1f);
        // 엄폐호 (입구가 남쪽), 보급품 더미
        PlaceModel(line, m, "Dugout", new Vector3(-30f, 0f, -34f), Quaternion.Euler(0f, 180f + 8f, 0f));
        PlaceModel(line, m, "Dugout", new Vector3(58f, 0f, -22f), Quaternion.Euler(0f, 180f - 15f, 0f));
        PlaceModel(line, m, "Supplies", new Vector3(18f, 0f, -20f), Quaternion.Euler(0f, 25f, 0f));
        PlaceModel(line, m, "Supplies", new Vector3(-16f, 0f, -26f), Quaternion.Euler(0f, 200f, 0f));
        PlaceModel(line, m, "Supplies", new Vector3(50f, 0f, -34f), Quaternion.Euler(0f, 110f, 0f));
        // 진지 안의 Pak 40, 88mm Flak, 참호 흉벽 줄(z≈100, 가운데 통로), 지뢰 표지, 취사차와 지휘 천막
        PlaceModel(line, m, "Pak40", new Vector3(-38f, 0f, 62.6f), Quaternion.Euler(0f, -6f, 0f));
        PlaceModel(line, m, "Pak40", new Vector3(96f, 0f, 74.6f), Quaternion.Euler(0f, 8f, 0f));
        PlaceModel(line, m, "Flak88", new Vector3(72f, 0f, 16f), Quaternion.Euler(0f, -8f, 0f));
        PlaceModel(line, m, "Supplies", new Vector3(78f, 0f, 9f), Quaternion.Euler(0f, 60f, 0f));
        int bi = 0;
        for (float x = -150f; x <= 150f; x += 6.4f, bi++)
        {
            if (Mathf.Abs(x) < 18f || rng.NextDouble() < 0.15) continue;
            PlaceModel(line, m, "Berm", new Vector3(x, 0f, 100f + (bi % 2 == 0 ? 0.8f : -0.8f)), Quaternion.Euler(0f, bi % 2 == 0 ? 12f : -12f, 0f));
        }
        for (float x = -160f; x <= 160f; x += 40f)
            PlaceModel(line, m, "MinenSign", new Vector3(x + 3f, 0f, 150f), Quaternion.Euler(0f, 180f + R(rng, -10f, 10f), R(rng, -6f, 6f)), 1f, collider: false, obstacle: false);
        PlaceModel(line, m, "FieldKitchen", new Vector3(-46f, 0f, -44f), Quaternion.Euler(0f, 30f, 0f));
        PlaceModel(line, m, "Tent", new Vector3(-16f, 0f, -52f), Quaternion.Euler(0f, 100f, 0f));

        // 표지판, 전사자 무덤
        PlaceModel(line, m, "SignPost", new Vector3(9f, 0f, 24f), Quaternion.Euler(0f, 10f, 0f), 1f, collider: false, obstacle: false);
        for (int i = 0; i < 6; i++)
            PlaceModel(line, m, "Grave", new Vector3(34f + (i % 3) * 2.6f, 0f, -52f - (i / 3) * 4.2f), Quaternion.Euler(0f, 180f + R(rng, -6f, 6f), 0f), 1f, collider: false, obstacle: false);
    }

    // ── ④ 전신주 줄 (평지에 깊이감) ───────────────────────
    private static void BuildTelegraphLines(Transform root, Mats m)
    {
        var poles = Child(root, "TelegraphLines");
        // 방어선에서 마을로 가는 길을 따라
        Vector3 a = new Vector3(14f, 0f, 170f), b = new Vector3(VillageCenter.x + 200f, 0f, VillageCenter.y);   // 마을 동쪽 끝 (숲을 피해 감)
        Vector3 dir = (b - a).normalized; float len = Vector3.Distance(a, b);
        Quaternion face = Quaternion.LookRotation(Vector3.Cross(Vector3.up, dir));
        for (float t = 0f; t <= len; t += 46f)
            PlaceModel(poles, m, "TelegraphPole", a + dir * t, face * Quaternion.Euler(0f, 0f, (t % 92f < 1f) ? 0f : 1.5f), 1f, collider: false, obstacle: false);
        // 처음 T-34-76이 달리는 길(z=520) 북쪽을 따라
        for (float x = -280f; x <= 560f; x += 50f)
            PlaceModel(poles, m, "TelegraphPole", new Vector3(x, 0f, 532f), Quaternion.Euler(0f, 90f, x % 100f == 0f ? -2f : 1f), 1f, collider: false, obstacle: false);
    }

    // ── ⑤ 4군 퇴각로: 지상공격기에 당해 버려진 독일군 차량 행렬 (플레이어 뒤, 남서쪽으로) ──
    private static void BuildRetreatColumn(Transform root, Mats m, System.Random rng)
    {
        var col = Child(root, "RetreatColumn");
        Vector3 a = new Vector3(-34f, 0f, -85f);
        Vector3 dir = new Vector3(-0.5f, 0f, -0.87f).normalized, side = Vector3.Cross(Vector3.up, dir);
        Quaternion heading = Quaternion.LookRotation(dir);
        // (모델, 거리, 옆으로, 방향 틀어짐, 기울기, 불탐, 불/연기: 0 없음 1 연기 2 불+연기)
        var items = new (string name, float d, float off, float yaw, float tilt, bool burnt, int fx)[]
        {
            ("Truck", 0f, 0.5f, 6f, 0f, true, 2), ("Kubelwagen", 14f, 5.5f, 55f, 12f, false, 0), ("Truck", 27f, -0.8f, -4f, 0f, false, 0),
            ("Cart", 40f, 1.5f, 20f, 0f, false, 0), ("Halftrack", 53f, -1.2f, -12f, 0f, true, 1), ("Truck", 68f, 3.8f, 38f, -9f, true, 0),
            ("Kubelwagen", 82f, -0.5f, 3f, 0f, false, 0), ("Cart", 94f, -4.5f, -70f, 26f, false, 0), ("FieldKitchen", 104f, 1f, 10f, 0f, false, 0),
            ("Truck", 118f, -0.4f, -3f, 0f, true, 1),
        };
        foreach (var it in items)
        {
            Vector3 p = a + dir * it.d + side * it.off;
            var go = PlaceModel(col, m, it.name, p, heading * Quaternion.Euler(0f, it.yaw, it.tilt));
            if (go == null) continue;
            if (it.burnt) Burn(go, m);
            if (it.fx >= 1) Fx(col, "Assets/Prefab/Fire/Smoke2.prefab", Ground(p) + Vector3.up * 1.6f, 1.4f);
            if (it.fx >= 2) Fx(col, "Assets/Prefab/Fire/Fire2.prefab", Ground(p) + Vector3.up * 1.2f, 1.2f);
            if (rng.NextDouble() < 0.7) Crater(col, m, rng, Ground(p + side * R(rng, -12f, 12f) + dir * R(rng, -6f, 6f)));
        }
        // 버려진 짐
        PlaceModel(col, m, "Supplies", a + dir * 34f + side * 6f, heading * Quaternion.Euler(0f, 70f, 0f), 1f, obstacle: false);
        PlaceModel(col, m, "Supplies", a + dir * 88f - side * 7f, heading * Quaternion.Euler(0f, -40f, 0f), 1f, obstacle: false);
    }

    // ── ⑥ 철길: 파르티잔 '철도 전쟁'으로 군데군데 폭파된 선로, 멈춰 선 화차 (북쪽 z=935, 동서로) ──
    private static void BuildRailway(Transform root, Mats m, System.Random rng)
    {
        var rail = Child(root, "Railway");
        const float z = 935f;
        Quaternion eastWest = Quaternion.Euler(0f, 90f, 0f);
        for (float x = -450f; x <= 950f; x += 20f)
        {
            bool broken = Mathf.Abs(x + 90f) < 1f || Mathf.Abs(x - 610f) < 1f;
            PlaceModel(rail, m, broken ? "RailBroken" : "Rail", new Vector3(x, 0f, z), eastWest, 1f, collider: false, obstacle: false);
        }
        // 건널목 (증원 부대가 넘어오는 자리) — 침목 사이를 판자로 메움
        Vector3 cross = Ground(new Vector3(378f, 0f, z));
        Box(rail, "Crossing", m.Plank, cross + Vector3.up * 0.58f, new Vector3(9f, 0.1f, 4.6f), Quaternion.identity, collider: false);
        foreach (float s in new[] { -1f, 1f })
            Box(rail, "CrossingRamp", m.Road, cross + new Vector3(0f, 0.3f, s * 4.2f), new Vector3(9f, 0.08f, 4.2f), Quaternion.Euler(s * 8f, 0f, 0f), collider: false);
        // 멈춰 선 화차 3량 + 폭파 지점에서 탈선해 불타는 화차
        for (int i = 0; i < 3; i++)
        {
            var w = PlaceModel(rail, m, "Boxcar", new Vector3(196f + i * 8.9f, 0f, z), eastWest);
            if (w != null) w.transform.position += Vector3.up * 0.6f;
        }
        Vector3 wreck = new Vector3(-74f, 0f, z + 3.5f);
        var d = PlaceModel(rail, m, "Boxcar", wreck, eastWest * Quaternion.Euler(0f, 14f, 32f));
        if (d != null) { d.transform.position += Vector3.up * 0.9f; Burn(d, m); }
        Fx(rail, "Assets/Prefab/Fire/Fire2.prefab", Ground(wreck) + Vector3.up * 1.4f, 1.5f);
        Fx(rail, "Assets/Prefab/Fire/Smoke2.prefab", Ground(wreck) + Vector3.up * 2.2f, 2.2f);
    }

    // ── ⑦ 들판: 추락한 Il-2, 볏단 가리 ────────────────────
    private static void BuildFields(Transform root, Mats m, System.Random rng)
    {
        var f = Child(root, "Fields");
        Vector3 crash = new Vector3(-255f, 0f, 175f);
        PlaceModel(f, m, "IL2Wreck", crash, Quaternion.Euler(0f, 128f, 0f));
        Fx(f, "Assets/Prefab/Fire/Smoke2.prefab", Ground(crash) + Vector3.up * 1.5f, 1.8f);
        for (int k = 0; k < 4; k++) Crater(f, m, rng, Ground(crash + new Vector3(R(rng, -25f, 25f), 0f, R(rng, -25f, 25f))));
        // 볏단 가리: 동쪽 밭에 줄지어
        for (float x = 300f; x <= 440f; x += 20f)
            for (float zz = 160f; zz <= 330f; zz += 17f)
            {
                if (rng.NextDouble() < 0.12) continue;
                PlaceModel(f, m, "Stook", new Vector3(x + R(rng, -2f, 2f), 0f, zz + R(rng, -2f, 2f)), Quaternion.Euler(0f, R(rng, 0f, 360f), 0f), R(rng, 0.9f, 1.15f), collider: false, obstacle: false);
            }
    }

    // ── ⑧ 분위기: 지평선의 연기 기둥, 불타는 폐허, 먼 포성 ──
    private static void BuildAtmosphere(Transform root, Mats m)
    {
        var fx = Child(root, "Atmosphere");
        // 전선 쪽(북쪽) 지평선에 큰 연기 기둥
        foreach (var p in new[] { new Vector3(-900f, 0f, 1700f), new Vector3(150f, 0f, 2100f), new Vector3(1050f, 0f, 1850f), new Vector3(-350f, 0f, 2400f), new Vector3(1500f, 0f, 1300f), new Vector3(-1500f, 0f, 1100f) })
            Fx(fx, "Assets/Prefab/Fire/Smoke2.prefab", Ground(p) + Vector3.up * 4f, 9f);
        // 마을 벽돌 폐허에서 피어오르는 연기
        var ruin = GameObject.Find("BrickRuin");
        if (ruin != null) Fx(fx, "Assets/Prefab/Fire/Smoke2.prefab", ruin.transform.position + Vector3.up * 1.5f, 2f);
        // 먼 포성
        var amb = new GameObject("AmbientWar");
        amb.transform.SetParent(fx, false);
        amb.AddComponent<AmbientWar>();
    }

    // 모델별 (관통 비용 배율, 쇠인지). 콜라이더가 속이 찬 덩어리라 집은 통째로 6m 통나무로 계산되므로 비율로 보정
    private static readonly Dictionary<string, (float mul, bool metal)> PropTable = new Dictionary<string, (float, bool)>
    {
        { "Izba", (0.10f, false) }, { "Barn", (0.08f, false) }, { "Church", (0.12f, false) }, { "Windmill", (0.10f, false) },
        { "BrickRuin", (0.30f, false) }, { "Cart", (0.20f, false) }, { "Supplies", (0.30f, false) }, { "Sandbags", (0.60f, false) },
        { "Dugout", (1.20f, false) }, { "Berm", (1.00f, false) }, { "Tent", (0.02f, false) },
        { "Hedgehog", (1.50f, true) }, { "Truck", (0.15f, true) }, { "Kubelwagen", (0.12f, true) }, { "Halftrack", (0.30f, true) },
        { "Pak40", (0.50f, true) }, { "Flak88", (0.50f, true) }, { "Boxcar", (0.10f, false) }, { "IL2Wreck", (0.10f, true) },
        { "FieldKitchen", (0.40f, true) },
    };

    private static void Prop(GameObject go, string model, float mul = 1f, bool metal = false)
    {
        if (model != null && PropTable.TryGetValue(model, out var v)) { mul = v.mul; metal = v.metal; }
        var p = go.GetComponent<PenetrableProp>();
        if (p == null) p = go.AddComponent<PenetrableProp>();
        p.costMultiplier = mul; p.metal = metal;
    }

    /// <summary>이펙트 프리팹을 놓고 크기를 키움 (파티클이 부모 크기를 따르게)</summary>
    private static void Fx(Transform parent, string prefabPath, Vector3 pos, float scale)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null) return;
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.transform.position = pos;
        go.transform.localScale = Vector3.one * scale;
        foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
        {
            var main = ps.main;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        }
    }

    /// <summary>불탄 차량: 타이어·쇠는 그을음색, 나머지는 탄 쇠색으로</summary>
    private static void Burn(GameObject go, Mats m)
    {
        foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                string n = mats[i] != null ? mats[i].name : "";
                mats[i] = (n == "Map_Tire" || n == "Map_Glass" || n == "Map_Canvas") ? m.Soot : (n == "Map_Iron" ? m.Charred : m.Rust);
            }
            r.sharedMaterials = mats;
        }
    }

    // ── ② 전장의 흔적 ─────────────────────────────────────
    private static void BuildBattlefield(Transform root, Mats m, System.Random rng)
    {
        var field = Child(root, "BattlefieldRemnants");
        string R1 = "Assets/WW2 Russian Armed Forces/Prefabs/";
        // (프리팹, x, z, 방향, 기울기) — 앞서 우리 방어선에 막힌 소련군 정찰대의 흔적
        var list = new (string path, float x, float z, float yaw, float tilt)[]
        {
            ("Assets/Prefab/tank/T-34-76 Wrecked ber.prefab", -140f, 330f, 155f, 0f),
            ("Assets/Prefab/tank/T-34-76 Wrecked ber.prefab",  190f, 410f, 200f, 0f),
            (R1 + "Vehicles/ZiS_5/ZiS_5_Green.prefab",           70f, 270f, 120f, 4f),
            (R1 + "Vehicles/ZiS_5/ZiS_5_Green.prefab",          -55f, 460f, 75f, -6f),
            (R1 + "Vehicles/M3A1_Scout_Car/M3A1_Scout_Car_Green.prefab", 120f, 190f, 210f, 9f),
            (R1 + "Cannons/76mm_ZiS_3/76mm_ZiS_3_Green.prefab", -210f, 240f, 170f, 14f),
            (R1 + "Cannons/45mm_M_42/45mm_M_42_Green.prefab",   -175f, 255f, 140f, -18f),
            (R1 + "Vehicles/Universal_Carrier/Universal_Carrier_Green.prefab", 260f, 300f, 230f, 0f),
        };
        foreach (var e in list)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(e.path);
            if (prefab == null) { Debug.LogWarning("[BattlefieldDressing] 프리팹 없음: " + e.path); continue; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, field);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = "Wreck_" + prefab.name;
            go.transform.SetPositionAndRotation(Ground(new Vector3(e.x, 0f, e.z)), Quaternion.Euler(0f, e.yaw, e.tilt));
            // 움직이는 스크립트·물리는 빼고, 재질은 URP로 + 그을린 색
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(mb);
            foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(rb);
            if (!e.path.Contains("Wrecked")) { Char(go, m); Prop(go, null, 0.4f, true); }
            var b = Bounds(go);
            if (b.size.sqrMagnitude > 0.1f) Obstacle(go, go.transform.InverseTransformVector(b.size), go.transform.InverseTransformPoint(b.center));
            // 포탄 구덩이 몇 개
            for (int k = 0; k < 2; k++) Crater(field, m, rng, Ground(new Vector3(e.x + R(rng, -14f, 14f), 0f, e.z + R(rng, -14f, 14f))));
        }
        // 방어선 앞 들판 곳곳의 포탄 구덩이
        for (int k = 0; k < 26; k++)
            Crater(field, m, rng, Ground(new Vector3(R(rng, -320f, 340f), 0f, R(rng, 120f, 520f))));
        // 불타는 잔해 연기 하나
        var smoke = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/Fire/Smoke2.prefab");
        if (smoke != null)
        {
            var s = (GameObject)PrefabUtility.InstantiatePrefab(smoke, field);
            s.transform.position = Ground(new Vector3(190f, 0f, 410f)) + Vector3.up * 1.5f;
            s.name = "WreckSmoke";
        }
    }

    private static void Crater(Transform parent, Mats m, System.Random rng, Vector3 p)
    {
        float r = R(rng, 2.2f, 4.5f);
        var c = Child(parent, "Crater");
        c.position = p;
        Cyl(c, "Pit", m.Crater, new Vector3(0f, 0.01f, 0f), r * 2f, 0.03f, Quaternion.identity, collider: false);
        // 둘레에 튄 흙 덩이
        int lumps = rng.Next(5, 9);
        for (int i = 0; i < lumps; i++)
        {
            float a = (float)(i / (double)lumps * Mathf.PI * 2) + R(rng, -0.3f, 0.3f);
            Vector3 q = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r * R(rng, 0.95f, 1.2f);
            var lump = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(lump.GetComponent<Collider>());
            lump.name = "Dirt";
            lump.transform.SetParent(c, false);
            lump.transform.localPosition = q;
            lump.transform.localScale = new Vector3(R(rng, 0.9f, 1.8f), R(rng, 0.25f, 0.5f), R(rng, 0.9f, 1.8f));
            lump.GetComponent<MeshRenderer>().sharedMaterial = m.Dirt;
        }
    }

    // ── 재질 ─────────────────────────────────────────────
    private class Mats
    {
        public Material Brick, Soot, Charred, Wood, Ash, Crater, Dirt, Roof, Plank, Frame, Glass, Hay, Soil, Road, Dome, Iron, Sail, Rust, Sand, Drum, Birch, Helmet, Plaster, Dunkelgelb, Tire, Canvas, Ballast, Wagon, VVS, Red;
        public Material Leaf, LeafDark, Reed, Cattail, FlowerY, FlowerW, FlowerV, Rye, SkyBlue, Water, Mud;   // 자연 (make_nature_models.py)
        public readonly Dictionary<Material, Material> Burnt = new Dictionary<Material, Material>();
        public Mats()
        {
            Brick   = Mat("Map_Brick",   new Color(0.42f, 0.22f, 0.17f), 0.1f);
            Soot    = Mat("Map_Soot",    new Color(0.05f, 0.05f, 0.05f), 0.05f);
            Charred = Mat("Map_Charred", new Color(0.09f, 0.08f, 0.07f), 0.15f);
            Wood    = Mat("Map_Wood",    new Color(0.33f, 0.26f, 0.18f), 0.1f);
            Ash     = Mat("Map_Ash",     new Color(0.16f, 0.15f, 0.14f), 0.0f);
            Crater  = Mat("Map_Crater",  new Color(0.12f, 0.10f, 0.08f), 0.0f);
            Dirt    = Mat("Map_Dirt",    new Color(0.24f, 0.19f, 0.13f), 0.0f);
            Roof    = Mat("Map_Roof",    new Color(0.30f, 0.28f, 0.24f), 0.05f);
            Plank   = Mat("Map_Plank",   new Color(0.40f, 0.34f, 0.26f), 0.05f);
            Frame   = Mat("Map_Frame",   new Color(0.78f, 0.76f, 0.68f), 0.1f);
            Glass   = Mat("Map_Glass",   new Color(0.06f, 0.07f, 0.08f), 0.7f);
            Hay     = Mat("Map_Hay",     new Color(0.58f, 0.49f, 0.27f), 0.0f);
            Soil    = Mat("Map_Soil",    new Color(0.14f, 0.11f, 0.08f), 0.0f);
            Road    = Mat("Map_Road",    new Color(0.29f, 0.24f, 0.18f), 0.0f);
            Dome    = Mat("Map_Dome",    new Color(0.28f, 0.34f, 0.30f), 0.35f);
            Iron    = Mat("Map_Iron",    new Color(0.10f, 0.10f, 0.10f), 0.3f);
            Sail    = Mat("Map_Sail",    new Color(0.58f, 0.54f, 0.46f), 0.0f);
            Rust    = Mat("Map_Rust",    new Color(0.25f, 0.14f, 0.09f), 0.15f);
            Sand    = Mat("Map_Sand",    new Color(0.44f, 0.39f, 0.28f), 0.0f);
            Drum    = Mat("Map_Drum",    new Color(0.19f, 0.22f, 0.17f), 0.25f);
            Birch   = Mat("Map_Birch",   new Color(0.80f, 0.78f, 0.72f), 0.05f);
            Helmet  = Mat("Map_Helmet",  new Color(0.21f, 0.24f, 0.21f), 0.3f);
            Plaster = Mat("Map_Plaster", new Color(0.60f, 0.56f, 0.48f), 0.0f);
            Dunkelgelb = Mat("Map_Dunkelgelb", new Color(0.47f, 0.42f, 0.28f), 0.15f);   // 1944년 독일군 차량 기본색
            Tire    = Mat("Map_Tire",    new Color(0.06f, 0.06f, 0.06f), 0.1f);
            Canvas  = Mat("Map_Canvas",  new Color(0.33f, 0.33f, 0.25f), 0.0f);
            Ballast = Mat("Map_Ballast", new Color(0.31f, 0.29f, 0.27f), 0.0f);
            Wagon   = Mat("Map_Wagon",   new Color(0.34f, 0.19f, 0.15f), 0.05f);
            VVS     = Mat("Map_VVS",     new Color(0.22f, 0.28f, 0.19f), 0.2f);
            Red     = Mat("Map_Red",     new Color(0.55f, 0.07f, 0.05f), 0.1f);
            Leaf     = Mat("Map_Leaf",     new Color(0.31f, 0.43f, 0.19f), 0.05f);   // 한여름 자작나무 잎
            LeafDark = Mat("Map_LeafDark", new Color(0.22f, 0.33f, 0.15f), 0.05f);
            Reed     = Mat("Map_Reed",     new Color(0.45f, 0.48f, 0.26f), 0.05f);
            Cattail  = Mat("Map_Cattail",  new Color(0.28f, 0.19f, 0.11f), 0.05f);
            FlowerY  = Mat("Map_FlowerY",  new Color(0.85f, 0.71f, 0.16f), 0.1f);
            FlowerW  = Mat("Map_FlowerW",  new Color(0.88f, 0.87f, 0.82f), 0.1f);
            FlowerV  = Mat("Map_FlowerV",  new Color(0.46f, 0.34f, 0.62f), 0.1f);
            Rye      = Mat("Map_Rye",      new Color(0.64f, 0.55f, 0.30f), 0.0f);    // 7월 익어 가는 호밀
            SkyBlue  = Mat("Map_SkyBlue",  new Color(0.55f, 0.62f, 0.66f), 0.2f);    // 소련기 아랫면
            Water    = Mat("Map_Water",    new Color(0.10f, 0.13f, 0.12f), 0.93f);   // 고인 물·개울 (하늘이 비치게 매끈)
            Mud      = Mat("Map_Mud",      new Color(0.17f, 0.14f, 0.10f), 0.35f);   // 젖은 흙
        }

        /// <summary>모델에서 온 재질 이름 → 같은 이름의 Map_* 재질 (없으면 나무)</summary>
        public Material ByName(string n)
        {
            n = n.Replace(" (Instance)", "");
            foreach (var f in typeof(Mats).GetFields())
                if (f.FieldType == typeof(Material) && f.GetValue(this) is Material mm && mm.name == n) return mm;
            return Wood;
        }
    }

    private static Material Mat(string name, Color c, float smooth)
    {
        Directory.CreateDirectory(MatDir);
        string path = $"{MatDir}/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetColor("_BaseColor", c);
        mat.SetFloat("_Smoothness", smooth);
        mat.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    /// <summary>에셋 팩 재질(빌트인 Standard)을 URP로, 그을린 색으로 바꾼 사본을 씀</summary>
    private static void Char(GameObject go, Mats m)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                var src = mats[i];
                if (src == null) continue;
                if (!m.Burnt.TryGetValue(src, out var burnt))
                {
                    string path = $"{MatDir}/Burnt_{src.name}.mat";
                    burnt = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (burnt == null)
                    {
                        burnt = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                        AssetDatabase.CreateAsset(burnt, path);
                    }
                    if (src.HasProperty("_MainTex") && src.mainTexture != null) burnt.SetTexture("_BaseMap", src.mainTexture);
                    else if (src.HasProperty("_BaseMap") && src.GetTexture("_BaseMap") != null) burnt.SetTexture("_BaseMap", src.GetTexture("_BaseMap"));
                    if (src.HasProperty("_BumpMap") && src.GetTexture("_BumpMap") != null) { burnt.SetTexture("_BumpMap", src.GetTexture("_BumpMap")); burnt.EnableKeyword("_NORMALMAP"); }
                    burnt.SetColor("_BaseColor", new Color(0.30f, 0.27f, 0.24f));   // 그을림
                    burnt.SetFloat("_Smoothness", 0.08f);
                    burnt.SetFloat("_Metallic", 0f);
                    EditorUtility.SetDirty(burnt);
                    m.Burnt[src] = burnt;
                }
                mats[i] = burnt;
            }
            r.sharedMaterials = mats;
        }
    }

    // ── 도형 ─────────────────────────────────────────────
    private static Transform Child(Transform parent, string name)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        return t;
    }

    private static Transform Box(Transform parent, string name, Material mat, Vector3 localPos, Vector3 size, Quaternion localRot, bool collider = true)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = localRot;
        go.transform.localScale = size;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        go.isStatic = true;
        return go.transform;
    }

    /// <summary>실린더: diameter = 지름, length = 길이(실린더 축 방향)</summary>
    private static Transform Cyl(Transform parent, string name, Material mat, Vector3 localPos, float diameter, float length, Quaternion localRot, bool collider = false)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = localRot;
        go.transform.localScale = new Vector3(diameter, length * 0.5f, diameter);
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        go.isStatic = true;
        return go.transform;
    }

    /// <summary>AI 전차가 피해 가도록 길찾기 장애물(이동 중 메시를 깎음)</summary>
    private static void Obstacle(GameObject go, Vector3 size, Vector3? center = null)
    {
        var o = go.GetComponent<NavMeshObstacle>();   // 잔해 프리팹에 이미 있으면 그걸 씀
        if (o != null) { o.carving = true; o.carveOnlyStationary = true; return; }
        o = go.AddComponent<NavMeshObstacle>();
        o.shape = NavMeshObstacleShape.Box;
        o.size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
        o.center = center ?? Vector3.zero;
        o.carving = true;
        o.carveOnlyStationary = true;
    }

    private static Bounds Bounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    private static Vector3 Ground(Vector3 p)
    {
        var t = Terrain.activeTerrain;
        if (t != null) p.y = t.SampleHeight(p) + t.transform.position.y;
        return p;
    }

    private static float R(System.Random rng, float a, float b) => a + (float)rng.NextDouble() * (b - a);
}
#endif
