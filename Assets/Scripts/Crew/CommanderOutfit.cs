using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 티거 300호 전차장 차림. 병사 모델(Wehrmacht_C)에 입힘:
///  - 재킷 → 낡은 검은 가죽 재킷, 바지 → 검은 전차병 바지, 회색 장갑 → 검은 가죽 장갑
///    (Resources/Commander/cmd_jacket·cmd_trousers·cmd_skin.png)
///  - 약모를 숨기고 정모(크러셔 캡)+고글, 무전 헤드셋(머리띠·이어컵), 후두 마이크, 기사철십자훈장, 선을 붙임
///    (Resources/Commander/cmd_gear.txt — 둘 다 Tools/make_commander_gear.py가 만듦)
/// 병사를 Instantiate한 직후(뼈가 원래 T자세일 때), 재질을 URP로 바꾼 뒤에 부름.
/// 장구는 머리뼈(Bone.025)·목뼈(그 부모)에 붙어서 자세를 따라 움직이고, 1인칭에서 머리뼈를 줄이면 모자·헤드셋도 같이 숨음.
/// </summary>
public static class CommanderOutfit
{
    private const string HeadBone = "Bone.025", HeadBoneAlt = "Bone.024";

    // 병사 FBX에서 잰 약모의 범위 (cm). 실제 모델의 약모와 맞춰 FBX 좌표 → 모델 좌표 변환을 구함
    private static readonly Vector3 HatMinFbx = new Vector3(-8.914f, 166.4f, -9.136f);
    private static readonly Vector3 HatMaxFbx = new Vector3(6.953f, 177.391f, 14.262f);

    private class Part { public bool head; public int mat; public Vector3[] v; public int[] t; public float cy; }

    // 승무원(포수·장전수)은 정모·고글·훈장 없이: 이 재질의 장구는 빼고, 고글 테(goggleFrame)는 머리 위쪽(고글)만 뺌
    private static readonly string[] CrewSkipMats = { "cap", "visor", "piping", "lens", "ribbonRed", "ribbonWhite", "ironBlack", "silver" };
    private static string[] _matNames;
    private static Material _crewCapMat;

    private static bool _loaded;
    private static List<Part> _parts;
    private static Material[] _gearMats;
    private static Texture2D _jacket, _trousers, _skin;
    private static readonly Dictionary<Material, Material> _swapped = new Dictionary<Material, Material>();

    /// <param name="crew">true = 승무원 차림 (약모를 검게 남기고 헤드셋·후두 마이크만, 가죽 대신 검은 전차복 느낌)</param>
    public static void Apply(GameObject soldier, bool castShadows = true, bool crew = false)
    {
        if (soldier == null) return;
        Load();
        Transform root = soldier.transform;

        SkinnedMeshRenderer hat = null, skin = null;
        foreach (var r in soldier.GetComponentsInChildren<Renderer>(true))
        {
            if (r.name == "Hat")
            {
                hat = r as SkinnedMeshRenderer;
                if (!crew) { r.enabled = false; continue; }
                // 승무원: 검은 약모 (전차병 Feldmütze)
                var hm = r.sharedMaterials;
                for (int i = 0; i < hm.Length; i++)
                    if (hm[i] != null)
                    {
                        if (_crewCapMat == null) { _crewCapMat = new Material(hm[i]) { name = "CrewCap" }; if (_crewCapMat.HasProperty("_BaseColor")) _crewCapMat.SetColor("_BaseColor", new Color(0.2f, 0.2f, 0.22f)); }
                        hm[i] = _crewCapMat;
                    }
                r.sharedMaterials = hm;
                continue;
            }
            if (r.name == "Jacket") Retexture(r, _jacket, crew ? 0.12f : 0.42f);
            else if (r.name == "Throusers") Retexture(r, _trousers, 0.12f);
            else if (r is SkinnedMeshRenderer s && r.name.StartsWith("Wehrmacht_soilder")) { skin = s; Retexture(r, _skin, -1f); }
        }

        if (_parts == null || hat == null || hat.sharedMesh == null) { Debug.LogWarning("[CommanderOutfit] 장구 데이터나 약모를 찾지 못해 모자·헤드셋을 붙이지 않았습니다."); return; }
        Transform head = FindDeep(root, HeadBone) ?? FindDeep(root, HeadBoneAlt);
        if (head == null) { Debug.LogWarning("[CommanderOutfit] 머리뼈를 찾지 못했습니다."); return; }
        Transform neck = head.parent != null ? head.parent : head;

        // FBX 좌표(cm) → 모델 루트 좌표: 지금(T자세)의 약모 범위를 FBX에서 잰 범위에 맞춤
        Bounds hatB = LocalBounds(root, hat, head);
        float k = hatB.size.y / (HatMaxFbx.y - HatMinFbx.y);
        if (k < 0.001f || k > 0.1f) { Debug.LogWarning($"[CommanderOutfit] 약모 크기가 이상합니다 (배율 {k}). 장구를 붙이지 않았습니다."); return; }
        // 유니티는 FBX를 들일 때 x를 뒤집음. 약모는 FBX에서 중심이 1cm 왼쪽(-x) → 몸 중심과 비교해 확인
        float sx = -1f;
        if (skin != null && skin.sharedMesh != null)
        {
            float d = hatB.center.x - LocalBounds(root, skin, head).center.x;
            if (Mathf.Abs(d) > 0.3f * k) sx = d > 0f ? -1f : 1f;
        }
        Vector3 scale = new Vector3(sx * k, k, k);
        Vector3 fbxCenter = (HatMinFbx + HatMaxFbx) * 0.5f;
        Vector3 offset = hatB.center - Vector3.Scale(scale, fbxCenter);
        Vector3 headLocal = root.InverseTransformPoint(head.position);
        Debug.Log($"[CommanderOutfit] 약모 범위 {hatB.min}~{hatB.max}, 머리뼈 {headLocal}, 배율 {k:0.0000}, 좌우 {sx}");
        bool mirrored = sx < 0f;

        Build(root, head, true, scale, offset, mirrored, castShadows, "CommanderGear_Head", crew);
        Build(root, neck, false, scale, offset, mirrored, castShadows, "CommanderGear_Neck", crew);
    }

    // ── 재질 ─────────────────────────────────────────
    private static void Retexture(Renderer r, Texture2D tex, float smoothness)
    {
        if (tex == null) return;
        var mats = r.sharedMaterials;
        for (int i = 0; i < mats.Length; i++)
        {
            if (mats[i] == null) continue;
            if (!_swapped.TryGetValue(mats[i], out var m) || m == null)
            {
                m = new Material(mats[i]) { name = mats[i].name + "_Commander", mainTexture = tex };
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
                if (smoothness >= 0f && m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
                _swapped[mats[i]] = m;
            }
            mats[i] = m;
        }
        r.sharedMaterials = mats;
    }

    private static Material GearMat(Shader lit, string name)
    {
        Color c; float smooth, metal = 0f;
        switch (name)
        {
            case "cap":         c = new Color(0.085f, 0.085f, 0.09f); smooth = 0.12f; break;   // 검은 천
            case "visor":       c = new Color(0.025f, 0.025f, 0.025f); smooth = 0.75f; break;  // 광택 가죽 챙
            case "piping":      c = new Color(0.72f, 0.72f, 0.68f); smooth = 0.5f; metal = 0.6f; break;
            case "goggleFrame": c = new Color(0.07f, 0.06f, 0.05f); smooth = 0.3f; break;
            case "lens":        c = new Color(0.36f, 0.44f, 0.48f); smooth = 0.95f; metal = 0.4f; break;
            case "bakelite":    c = new Color(0.04f, 0.04f, 0.04f); smooth = 0.6f; break;
            case "steel":       c = new Color(0.22f, 0.22f, 0.23f); smooth = 0.55f; metal = 0.8f; break;
            case "ribbonRed":   c = new Color(0.55f, 0.06f, 0.06f); smooth = 0.3f; break;
            case "ribbonWhite": c = new Color(0.85f, 0.85f, 0.83f); smooth = 0.3f; break;
            case "ironBlack":   c = new Color(0.05f, 0.05f, 0.05f); smooth = 0.45f; metal = 0.5f; break;
            case "silver":      c = new Color(0.78f, 0.78f, 0.76f); smooth = 0.7f; metal = 0.9f; break;
            default:            c = new Color(0.12f, 0.10f, 0.085f); smooth = 0.15f; break;    // 선(천 피복)
        }
        var m = new Material(lit) { name = "CommanderGear_" + name, color = c };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
        return m;
    }

    // ── 장구 메시 ─────────────────────────────────────
    private static bool SkipForCrew(Part p)
    {
        if (_matNames == null || p.mat < 0 || p.mat >= _matNames.Length) return false;
        string n = _matNames[p.mat];
        if (System.Array.IndexOf(CrewSkipMats, n) >= 0) return true;
        return n == "goggleFrame" && p.cy > 165f;   // 모자 위 고글 (귀 고무·목끈은 남김)
    }

    private static void Build(Transform root, Transform bone, bool headGroup, Vector3 scale, Vector3 offset, bool mirrored, bool castShadows, string name, bool crew = false)
    {
        // 재질별로 모아 면마다 꼭짓점을 따로 둠 (각진 저폴리 음영, 병사 모델과 같은 느낌)
        var verts = new List<Vector3>();
        var subs = new List<int>[_gearMats.Length];
        foreach (var p in _parts)
        {
            if (p.head != headGroup) continue;
            if (crew && SkipForCrew(p)) continue;
            var list = subs[p.mat] ?? (subs[p.mat] = new List<int>());
            for (int i = 0; i < p.t.Length; i += 3)
            {
                int a = p.t[i], b = mirrored ? p.t[i + 2] : p.t[i + 1], c = mirrored ? p.t[i + 1] : p.t[i + 2];
                foreach (int vi in new[] { a, b, c })
                {
                    Vector3 local = offset + Vector3.Scale(scale, p.v[vi]);
                    list.Add(verts.Count);
                    verts.Add(bone.InverseTransformPoint(root.TransformPoint(local)));
                }
            }
        }
        if (verts.Count == 0) return;

        var mesh = new Mesh { name = name };
        if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(verts);
        var used = new List<Material>();
        int sub = 0;
        mesh.subMeshCount = 0;
        var tris = new List<List<int>>();
        for (int m = 0; m < subs.Length; m++)
            if (subs[m] != null) { tris.Add(subs[m]); used.Add(_gearMats[m]); }
        mesh.subMeshCount = tris.Count;
        foreach (var t in tris) mesh.SetTriangles(t, sub++);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        var go = new GameObject(name);
        go.transform.SetParent(bone, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = used.ToArray();
        mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        go.AddComponent<OwnedMesh>().mesh = mesh;
    }

    /// <summary>오브젝트가 사라질 때 만든 메시도 지움</summary>
    private class OwnedMesh : MonoBehaviour
    {
        public Mesh mesh;
        private void OnDestroy() { if (mesh != null) Destroy(mesh); }
    }

    /// <summary>
    /// 스킨 메시의 범위를 모델 루트 좌표로. 스킨 메시의 정점은 렌더러 오브젝트 기준이 아니라 뼈의 바인드 포즈 기준이므로
    /// 머리뼈(바인드 포즈 그대로인 지금 자세) × 그 뼈의 바인드 포즈 행렬로 옮김. 머리뼈가 이 렌더러의 뼈 목록에 없으면 렌더러 자리로 (예비)
    /// </summary>
    private static Bounds LocalBounds(Transform root, SkinnedMeshRenderer r, Transform head)
    {
        Bounds mb = r.sharedMesh.bounds;
        Matrix4x4 toWorld = r.transform.localToWorldMatrix;
        var bones = r.bones;
        var bind = r.sharedMesh.bindposes;
        int bi = bones != null ? System.Array.IndexOf(bones, head) : -1;
        if (bi < 0 && bones != null) for (int j = 0; j < bones.Length && bi < 0; j++) if (bones[j] != null && j < bind.Length) bi = j;
        if (bi >= 0 && bi < bind.Length && bones[bi] != null) toWorld = bones[bi].localToWorldMatrix * bind[bi];
        else Debug.LogWarning("[CommanderOutfit] " + r.name + " 바인드 포즈를 못 찾아 렌더러 위치로 잽니다.");
        var b = new Bounds();
        for (int i = 0; i < 8; i++)
        {
            Vector3 c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            Vector3 p = root.InverseTransformPoint(toWorld.MultiplyPoint3x4(c));
            if (i == 0) b = new Bounds(p, Vector3.zero); else b.Encapsulate(p);
        }
        return b;
    }

    private static Transform FindDeep(Transform t, string n)
    {
        if (t.name == n) return t;
        foreach (Transform c in t) { var f = FindDeep(c, n); if (f != null) return f; }
        return null;
    }

    // ── 불러오기 ─────────────────────────────────────
    private static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        _jacket = Resources.Load<Texture2D>("Commander/cmd_jacket");
        _trousers = Resources.Load<Texture2D>("Commander/cmd_trousers");
        _skin = Resources.Load<Texture2D>("Commander/cmd_skin");
        var txt = Resources.Load<TextAsset>("Commander/cmd_gear");
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        if (txt == null || lit == null) return;

        var parts = new List<Part>();
        string[] lines = txt.text.Split('\n');
        string[] matNames = null;
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.StartsWith("mats ")) { matNames = line.Substring(5).Split(' '); continue; }
            if (!line.StartsWith("p ")) continue;
            string[] h = line.Split(' ');
            int nv = int.Parse(h[3]), nt = int.Parse(h[4]);
            string[] vs = lines[i + 1].Trim().Split(' ');
            string[] ts = lines[i + 2].Trim().Split(' ');
            var p = new Part { head = h[1] == "head", mat = int.Parse(h[2]), v = new Vector3[nv], t = new int[nt * 3] };
            for (int j = 0; j < nv; j++)
                p.v[j] = new Vector3(F(vs[j * 3]), F(vs[j * 3 + 1]), F(vs[j * 3 + 2]));
            for (int j = 0; j < nt * 3; j++) p.t[j] = int.Parse(ts[j]);
            float cy = 0f; foreach (var vv in p.v) cy += vv.y; p.cy = nv > 0 ? cy / nv : 0f;
            parts.Add(p);
            i += 2;
        }
        if (matNames == null || parts.Count == 0) return;
        _matNames = matNames;
        _gearMats = new Material[matNames.Length];
        for (int m = 0; m < matNames.Length; m++) _gearMats[m] = GearMat(lit, matNames[m]);
        _parts = parts;
    }

    private static float F(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { _loaded = false; _parts = null; _gearMats = null; _matNames = null; _crewCapMat = null; _swapped.Clear(); }
}
