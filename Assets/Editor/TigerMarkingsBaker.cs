#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools ▸ Tank ▸ Apply Tiger Markings
/// 지금 열린 씬의 플레이어 티거(Player 태그)에 505대대 표시를 미리 칠해 둠 → 게임을 실행하지 않아도 에디터에서 바로 보임.
///  - 포탑 옆면 '돌격하는 기사', 포신 뿌리 "300", 포신 격파 링(시작 전과 112), 포탑 옆 예비 궤도
///  - 차체 상판의 포신 청소봉을 옆면 뒤쪽으로 옮긴 차체 메시(Tiger300_Hull.asset)로 바꿈
///  - 타이틀 화면용: 같은 걸 전부 입힌 프리팹(Tiger300_Title.prefab)을 구워 타이틀 설정이 쓰게 함
///  - 적재물: 후면판 제리캔 거치대·나무 상자·양동이, 포탑 방수포·철모, 옆면 공구함·위장망 (TankStowage)
///  - 도색: 열린 씬에서 원본 티거 재질(Panzer_VI_E)을 쓰는 모든 렌더러를 Tiger300 재질로 바꿈
///    (다크옐로 + 3색 위장 + 치메리트 + 흙·먼지·벗겨짐. 텍스처는 Tools/bake_tiger_paint.py로 만듦)
///  - 재질은 Assets/Prefab/tank/Markings에 에셋으로 만들어 씬에 저장됨
/// 게임에서는: 칠해 둔 기사·번호는 그대로 쓰고, 격파 링만 전투 중 늘어날 때 다시 그림.
/// Remove Tiger Markings로 지울 수 있음. 저장(Ctrl+S) 필요.
/// </summary>
public static class TigerMarkingsBaker
{
    private const string Dir = "Assets/Prefab/tank/Markings";
    private const string SrcMat = "Assets/WW2 Armed Forces Demo/Materials/Tanks/Panzer_VI_E.mat";

    [MenuItem("Tools/Tank/Apply Tiger Markings")]
    public static void Apply()
    {
        var tank = FindPlayer();
        if (tank == null) { EditorUtility.DisplayDialog("Tiger Markings", "열린 씬에서 Player 태그 전차를 찾지 못했습니다.", "확인"); return; }
        Undo.RegisterFullObjectHierarchyUndo(tank.gameObject, "Apply Tiger Markings");
        Physics.SyncTransforms();

        var knight = DecalMat("Knight505", Resources.Load<Texture2D>("Tank/knight_505"));
        var number = DecalMat("TankNumber_" + TankNumberDecal.Number, Resources.Load<Texture2D>("Tank/tiger_number_" + TankNumberDecal.Number));
        int rods = MoveRods();
        Physics.SyncTransforms();
        TankNumberDecal.Build(tank, knight, number, SteelMat(), StowMat());
        if (rods == 0) Debug.LogWarning("[TigerMarkings] 차체 상판의 포신 청소봉을 찾지 못해 옮기지 못했습니다.");
        int painted = Repaint();

        var gun = BarrelKillRings.FindGun(tank);
        if (gun != null) BarrelKillRings.Build(gun, BarrelKillRings.DefaultPriorKills, BarrelKillRings.DefaultStartAt, WhiteMat());

        bool title = BakeTitlePrefab();
        EditorSceneManager.MarkSceneDirty(tank.gameObject.scene);
        Debug.Log(title ? "[TigerMarkings] 타이틀 화면용 티거 프리팹도 새로 구웠습니다 (Tiger300_Title.prefab)." : "[TigerMarkings] 타이틀 화면용 프리팹은 굽지 못했습니다 (TitleStage 설정이나 원본 프리팹 없음).");
        Debug.Log($"[TigerMarkings] 기사 문장·포신 번호·격파 링·예비 궤도를 붙이고 위장 도색 {painted}곳을 바꿨습니다. 씬을 저장하세요 (Ctrl+S).");
    }

    [MenuItem("Tools/Tank/Remove Tiger Markings")]
    public static void Remove()
    {
        var tank = FindPlayer();
        if (tank == null) return;
        Undo.RegisterFullObjectHierarchyUndo(tank.gameObject, "Remove Tiger Markings");
        foreach (var t in tank.GetComponentsInChildren<Transform>(true))
            if (t != null && (t.name.StartsWith(TankNumberDecal.Prefix) || t.name == BarrelKillRings.HolderName))
                Object.DestroyImmediate(t.gameObject);
        // 차체 메시도 원래대로 (청소봉이 다시 상판으로)
        var orig = OriginalHull();
        if (orig != null)
            foreach (var mf in tank.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh != null && mf.sharedMesh.name == TankStowage.HullMeshName) mf.sharedMesh = orig;
        EditorSceneManager.MarkSceneDirty(tank.gameObject.scene);
    }

    [MenuItem("Tools/Tank/Apply Tiger Paint Only (this scene)")]
    public static void ApplyPaintOnly()
    {
        int n = Repaint() + MoveRods();
        if (n > 0) EditorSceneManager.MarkAllScenesDirty();
        Debug.Log($"[TigerMarkings] 위장 도색 {n}곳을 바꿨습니다. 씬을 저장하세요 (Ctrl+S).");
    }

    // ================= IS-2 (최종 보스) =================
    private const string Is2Prefab = "Assets/Prefab/tank/IS-2 New.prefab";
    private const string Is2SrcMat = "Assets/Prefab/tank/URP Materials/IS_2_Green_URP.mat";

    /// <summary>
    /// Tools ▸ Tank ▸ Apply IS-2 Veteran Kit
    /// 최종 보스 IS-2 프리팹을 베테랑 전차로: 바랜 녹색 도색(구호·번호·격파 별·도탄 자국 포함, Tools/bake_is2_paint.py로 구움)
    /// + 통나무·방수포·모포·차체 앞 예비 궤도. 프리팹 안에 직접 저장하므로 게임에서 스폰될 때 그대로 나옴.
    /// Remove IS-2 Veteran Kit으로 되돌릴 수 있음.
    /// </summary>
    [MenuItem("Tools/Tank/Apply IS-2 Veteran Kit")]
    public static void ApplyIS2()
    {
        var srcMat = AssetDatabase.LoadAssetAtPath<Material>(Is2SrcMat);
        string albedo = $"{Dir}/IS2_Veteran_Albedo.png";
        if (srcMat == null || !File.Exists(albedo) || !File.Exists(Is2Prefab))
        { EditorUtility.DisplayDialog("IS-2 Veteran Kit", "IS-2 프리팹·재질 또는 구운 텍스처(IS2_Veteran_Albedo.png)를 찾지 못했습니다.", "확인"); return; }
        Directory.CreateDirectory(Dir);
        AssetDatabase.ImportAsset(albedo);
        string matPath = $"{Dir}/IS2_Veteran.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null) { mat = new Material(srcMat) { name = "IS2_Veteran" }; AssetDatabase.CreateAsset(mat, matPath); }
        else mat.CopyPropertiesFromMaterial(srcMat);
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(albedo);
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
        if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
        EditorUtility.SetDirty(mat);
        var stow = StowMat(); var steel = SteelMat();
        AssetDatabase.SaveAssets();

        var root = PrefabUtility.LoadPrefabContents(Is2Prefab);
        try
        {
            StripMarkings(root);
            int painted = 0;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials; bool hit = false;
                for (int i = 0; i < mats.Length; i++) if (mats[i] == srcMat) { mats[i] = mat; hit = true; }
                if (hit) { r.sharedMaterials = mats; painted++; }
            }
            TankStowage.BuildIS2(root.transform, stow, steel);

            // 코드로 만든 메시는 에셋으로 저장해야 프리팹에 남음
            string meshPath = $"{Dir}/IS2_VeteranMeshes.asset";
            AssetDatabase.DeleteAsset(meshPath);
            var seen = new System.Collections.Generic.HashSet<Mesh>(); bool first = true; int added = 0;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.name.StartsWith(TankNumberDecal.Prefix)) continue;
                added++;
                var m = mf.sharedMesh;
                if (m == null || AssetDatabase.Contains(m) || !seen.Add(m)) continue;
                if (first) { AssetDatabase.CreateAsset(m, meshPath); first = false; }
                else AssetDatabase.AddObjectToAsset(m, meshPath);
            }
            AssetDatabase.SaveAssets();
            PrefabUtility.SaveAsPrefabAsset(root, Is2Prefab);
            Debug.Log($"[IS-2 Veteran] 도색 {painted}곳, 적재물 {added}개를 IS-2 프리팹에 구웠습니다.");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    [MenuItem("Tools/Tank/Remove IS-2 Veteran Kit")]
    public static void RemoveIS2()
    {
        var srcMat = AssetDatabase.LoadAssetAtPath<Material>(Is2SrcMat);
        var mat = AssetDatabase.LoadAssetAtPath<Material>($"{Dir}/IS2_Veteran.mat");
        if (!File.Exists(Is2Prefab)) return;
        var root = PrefabUtility.LoadPrefabContents(Is2Prefab);
        try
        {
            StripMarkings(root);
            if (srcMat != null && mat != null)
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials; bool hit = false;
                    for (int i = 0; i < mats.Length; i++) if (mats[i] == mat) { mats[i] = srcMat; hit = true; }
                    if (hit) r.sharedMaterials = mats;
                }
            PrefabUtility.SaveAsPrefabAsset(root, Is2Prefab);
            Debug.Log("[IS-2 Veteran] IS-2 프리팹을 원래대로 되돌렸습니다.");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void StripMarkings(GameObject root)
    {
        var old = new System.Collections.Generic.List<GameObject>();
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t != null && t.name.StartsWith(TankNumberDecal.Prefix)) old.Add(t.gameObject);
        foreach (var o in old) if (o != null) Object.DestroyImmediate(o);
    }

    private const string SrcPrefab = "Assets/WW2 Armed Forces Demo/Prefabs/Panzer_VI_E.prefab";

    /// <summary>
    /// 타이틀 화면은 실행할 때 프리팹을 불러와 티거를 만들기 때문에 씬에 칠해 둘 수가 없음
    /// → 원본 프리팹에 도색·청소봉 이동·표시·예비 궤도·적재물·격파 링을 전부 입힌 사본(Tiger300_Title.prefab)을 만들고
    ///   타이틀 설정(Resources/Title/TitleStage)의 tankPrefab이 그걸 가리키게 함.
    /// 코드로 만든 메시는 Tiger300_TitleMeshes.asset에 담음.
    /// </summary>
    [MenuItem("Tools/Tank/Bake Title Tiger Prefab")]
    public static void BakeTitlePrefabMenu()
    {
        Debug.Log(BakeTitlePrefab() ? "[TigerMarkings] 타이틀 화면용 티거 프리팹을 구웠습니다." : "[TigerMarkings] 타이틀 화면용 프리팹을 굽지 못했습니다.");
    }

    private static bool BakeTitlePrefab()
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(SrcPrefab);
        var cfg = Resources.Load<TitleStageConfig>("Title/TitleStage");
        var srcMat = AssetDatabase.LoadAssetAtPath<Material>(SrcMat);
        if (src == null || cfg == null) return false;
        Directory.CreateDirectory(Dir);

        var inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
        try
        {
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            inst.transform.SetPositionAndRotation(new Vector3(0f, -3000f, 0f), Quaternion.identity);
            Physics.SyncTransforms();

            // 도색
            var paint = PaintMat(srcMat);
            if (paint != null)
                foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) if (mats[i] == srcMat) mats[i] = paint;
                    r.sharedMaterials = mats;
                }
            // 청소봉을 옆으로 옮긴 차체 메시 (씬의 티거와 같은 에셋)
            MoveRods();
            Physics.SyncTransforms();

            var knight = DecalMat("Knight505", Resources.Load<Texture2D>("Tank/knight_505"));
            var number = DecalMat("TankNumber_" + TankNumberDecal.Number, Resources.Load<Texture2D>("Tank/tiger_number_" + TankNumberDecal.Number));
            TankNumberDecal.Build(inst.transform, knight, number, SteelMat(), StowMat());
            var gun = BarrelKillRings.FindGun(inst.transform);
            if (gun != null) BarrelKillRings.Build(gun, BarrelKillRings.DefaultPriorKills, BarrelKillRings.DefaultStartAt, WhiteMat());

            // 코드로 만든 메시는 에셋으로 저장해야 프리팹에 남음
            string meshPath = $"{Dir}/Tiger300_TitleMeshes.asset";
            AssetDatabase.DeleteAsset(meshPath);
            var seen = new System.Collections.Generic.HashSet<Mesh>();
            bool first = true;
            foreach (var mf in inst.GetComponentsInChildren<MeshFilter>(true))
            {
                var m = mf.sharedMesh;
                if (m == null || AssetDatabase.Contains(m) || !seen.Add(m)) continue;
                if (first) { AssetDatabase.CreateAsset(m, meshPath); first = false; }
                else AssetDatabase.AddObjectToAsset(m, meshPath);
            }
            AssetDatabase.SaveAssets();

            inst.transform.position = Vector3.zero;
            var prefab = PrefabUtility.SaveAsPrefabAsset(inst, $"{Dir}/Tiger300_Title.prefab");
            if (prefab == null) return false;
            cfg.tankPrefab = prefab;
            EditorUtility.SetDirty(cfg);
            AssetDatabase.SaveAssets();
            return true;
        }
        finally { Object.DestroyImmediate(inst); }
    }

    private const string SrcFbx = "Assets/WW2 Armed Forces Demo/Models/Panzer_VI_E.fbx";

    private static Mesh OriginalHull()
    {
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(SrcFbx))
            if (o is Mesh m && m.name.EndsWith("_Hull")) return m;
        return null;
    }

    /// <summary>
    /// 차체 상판의 포신 청소봉을 옆면 뒤쪽으로 옮긴 차체 메시(Tiger300_Hull.asset)를 만들어, 열린 씬의 티거 차체에 끼움.
    /// 보이는 모양만 바뀜 (충돌체는 그대로). 돌려준 값 = 바꾼 차체 수
    /// </summary>
    private static int MoveRods()
    {
        var orig = OriginalHull();
        if (orig == null) return 0;
        string path = $"{Dir}/{TankStowage.HullMeshName}.asset";
        var baked = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        var hulls = new System.Collections.Generic.List<MeshFilter>();
        foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (mf.sharedMesh == orig || (baked != null && mf.sharedMesh == baked)) hulls.Add(mf);
        if (hulls.Count == 0) return 0;

        // 차체 로컬 공간에서 전차 앞·위·오른쪽 (포신이 있는 쪽이 앞)
        MeshFilter h0 = hulls[0];
        Transform root = h0.transform.parent != null ? h0.transform.parent : h0.transform;
        Transform gun = null;
        while (root != null && (gun = BarrelKillRings.FindGun(root)) == null) root = root.parent;
        if (root == null) root = h0.transform;
        Vector3 front = TankStowage.FrontOf(root, h0.GetComponent<Renderer>().bounds.center);
        Vector3 fl = h0.transform.InverseTransformDirection(front).normalized;
        Vector3 ul = h0.transform.InverseTransformDirection(root.up).normalized;
        Vector3 rl = h0.transform.InverseTransformDirection(root.right).normalized;

        var fresh = TankStowage.RodsToSide(orig, fl, ul, rl);
        if (fresh == null) return 0;
        Directory.CreateDirectory(Dir);
        if (baked == null) { AssetDatabase.CreateAsset(fresh, path); baked = fresh; }
        else
        {
            baked.Clear();
            EditorUtility.CopySerialized(fresh, baked);
            baked.name = TankStowage.HullMeshName;
            Object.DestroyImmediate(fresh);
            EditorUtility.SetDirty(baked);
        }
        foreach (var mf in hulls)
        {
            if (mf.sharedMesh == baked) continue;
            Undo.RecordObject(mf, "Tiger Hull Mesh");
            mf.sharedMesh = baked;
        }
        AssetDatabase.SaveAssets();
        return hulls.Count;
    }

    /// <summary>원본 티거 재질을 쓰는 렌더러를 전부 Tiger300 재질로 (타이틀 화면 티거 등도)</summary>
    private static int Repaint()
    {
        var src = AssetDatabase.LoadAssetAtPath<Material>(SrcMat);
        var paint = PaintMat(src);
        if (src == null || paint == null) return 0;
        int count = 0;
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var mats = r.sharedMaterials;
            bool hit = false;
            for (int i = 0; i < mats.Length; i++)
                if (mats[i] == src) { mats[i] = paint; hit = true; }
            if (!hit) continue;
            Undo.RecordObject(r, "Tiger Paint");
            r.sharedMaterials = mats;
            count++;
        }
        return count;
    }

    private static Material PaintMat(Material src)
    {
        string albedo = $"{Dir}/Tiger300_Albedo.png", normal = $"{Dir}/Tiger300_Normal.png";
        if (src == null || !File.Exists(albedo)) return null;
        AssetDatabase.ImportAsset(albedo); AssetDatabase.ImportAsset(normal);
        if (AssetImporter.GetAtPath(normal) is TextureImporter ni && ni.textureType != TextureImporterType.NormalMap)
        {
            ni.textureType = TextureImporterType.NormalMap; ni.sRGBTexture = false; ni.SaveAndReimport();
        }
        if (AssetImporter.GetAtPath(albedo) is TextureImporter ai && ai.maxTextureSize < 2048)
        {
            ai.maxTextureSize = 2048; ai.SaveAndReimport();
        }
        string path = $"{Dir}/Tiger300.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(src) { name = "Tiger300" }; AssetDatabase.CreateAsset(m, path); }
        else m.CopyPropertiesFromMaterial(src);
        var at = AssetDatabase.LoadAssetAtPath<Texture2D>(albedo);
        var nt = AssetDatabase.LoadAssetAtPath<Texture2D>(normal);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", at);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", at);
        if (nt != null && m.HasProperty("_BumpMap")) { m.SetTexture("_BumpMap", nt); m.EnableKeyword("_NORMALMAP"); }
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Material StowMat()
    {
        Directory.CreateDirectory(Dir);
        string path = $"{Dir}/TigerStowage.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        var fresh = TankStowage.NewMaterial();
        if (m == null) { AssetDatabase.CreateAsset(fresh, path); m = fresh; }
        else { m.CopyPropertiesFromMaterial(fresh); Object.DestroyImmediate(fresh); }
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Material SteelMat()
    {
        Directory.CreateDirectory(Dir);
        string path = $"{Dir}/SpareTrack.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        var fresh = TankNumberDecal.NewTrackSteel();
        if (m == null) { AssetDatabase.CreateAsset(fresh, path); m = fresh; }
        else { m.CopyPropertiesFromMaterial(fresh); Object.DestroyImmediate(fresh); }
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Transform FindPlayer()
    {
        var go = GameObject.FindWithTag("Player");
        return go != null ? go.transform : null;
    }

    private static Material DecalMat(string name, Texture2D tex)
    {
        if (tex == null) return null;
        Directory.CreateDirectory(Dir);
        string path = $"{Dir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        var fresh = TankNumberDecal.NewDecalMaterial(tex, name);
        if (m == null) { AssetDatabase.CreateAsset(fresh, path); m = fresh; }
        else { m.CopyPropertiesFromMaterial(fresh); m.shader = fresh.shader; m.renderQueue = fresh.renderQueue; Object.DestroyImmediate(fresh); }
        m.EnableKeyword("_ALPHATEST_ON");
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Material WhiteMat()
    {
        Directory.CreateDirectory(Dir);
        string path = $"{Dir}/KillRing_White.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = BarrelKillRings.NewWhite(); AssetDatabase.CreateAsset(m, path); }
        EditorUtility.SetDirty(m);
        return m;
    }
}
#endif
