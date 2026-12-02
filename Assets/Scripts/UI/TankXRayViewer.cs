using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// 전차 상태(Tab) 창 가운데의 3D 엑스레이 뷰어.
///  - 워썬더식: 외형은 원래 모습 그대로, 내부 부품·승무원은 외형 위에 겹쳐(투시) 얼음빛 반투명 + 하얀 테두리 빛(XRayRim 셰이더).
///    피해만 색으로: 정상 = 얼음빛 / 내구도 따라 노랑 → 주황 → 빨강 / 파괴·사망 = 검정.
///    외형 진하기는 오른쪽 위 버튼으로 (원래대로 → 연하게 → 아주 연하게 → 숨김)
///  - 부품은 모델(Resources/XRay: 승무원·탄약 선반·엔진·연료탱크·변속기·포미·포신·궤도, Tools/make_xray_modules.py)을
///    충돌체 자리·크기에 맞춰 배치하고 빛을 받게(입체감) 칠함. 모델이 없는 부품은 충돌체 모양 그대로
///  - 왼쪽 드래그 = 회전, 마우스 휠 = 확대·축소, 가만히 두면 천천히 돔
///  - 부품에 마우스를 올리면 이름·상태·내구도 표시 (해당 부품은 밝게)
/// 무대는 월드에서 멀리(아래 6km) 떨어진 곳에 복사본으로 세우고 전용 카메라로 RenderTexture에 찍음. 창을 열 때마다 새로 찍음(포탑 방향 반영).
/// </summary>
public class TankXRayViewer : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IScrollHandler, IPointerEnterHandler, IPointerExitHandler
{
    private static readonly Vector3 StageOrigin = new Vector3(0f, -6000f, 0f);
    private static readonly Color GhostColor   = new Color(0.55f, 0.75f, 1.00f, 0.10f);
    public static readonly Color IceColor      = new Color(0.62f, 0.82f, 1.00f, 0.30f);   // 정상: 얼음빛 반투명 (워썬더 엑스레이)
    public static readonly Color DeadColor     = new Color(0.03f, 0.03f, 0.03f, 0.82f);   // 파괴·사망 = 검정
    // 내구도에 따라: 노랑(조금 깎임) → 주황(절반) → 빨강(거의 바닥)
    public static readonly Color HurtYellow    = new Color(1.00f, 0.86f, 0.15f, 0.60f);
    public static readonly Color HurtOrange    = new Color(1.00f, 0.52f, 0.10f, 0.66f);
    public static readonly Color HurtRed       = new Color(0.95f, 0.14f, 0.10f, 0.72f);

    private ModuleManager _mgr;
    private Func<ModuleDamageController, string> _nameOf;
    private RawImage _view;
    private RectTransform _rect;
    private Text _hover, _hint;
    private Camera _cam;
    private RenderTexture _rt;
    private Transform _stage;
    private Material _ghostMat;
    private readonly Dictionary<Material, Material> _fadeMats = new Dictionary<Material, Material>();
    private static readonly float[] FadeLevels = { 1f, 0.35f, 0.12f, 0f };
    private static readonly string[] FadeNames = { "원래대로", "연하게", "아주 연하게", "숨김" };
    private readonly Dictionary<Renderer, (Material[] orig, Material[] fade)> _ghostMats = new Dictionary<Renderer, (Material[], Material[])>();
    private static int _fadeIdx;   // 창을 다시 열어도 마지막 선택 유지
    private Text _fadeLabel;
    private readonly List<Renderer> _ghosts = new List<Renderer>();
    private readonly List<Material> _mats = new List<Material>();
    private readonly List<Mesh> _baked = new List<Mesh>();

    private class Part { public ModuleDamageController mod; public Renderer rend; public Collider col; public Material mat; public bool crew; public Color shown; public bool init; public bool placed;
        // 승무원 자리: 판정 도형(slot)과 사람 모형(model)이 그 자리에서 가지는 위치·방향·크기 (무대 좌표)
        public Transform slot, model; public Vector3 sPos, sScale, mPos, mScale; public Quaternion sRot, mRot; }
    private readonly List<Part> _parts = new List<Part>();

    private Bounds _bounds;
    private float _yaw = 215f, _pitch = 22f, _zoom = 1f;
    private bool _dragging, _hovering, _touched;
    private Part _hot;
    private Vector2 _downPos;

    /// <summary>드래그 없이 클릭했을 때: (가리킨 부품 또는 null, 승무원인지, 화면 좌표)</summary>
    public event Action<ModuleDamageController, bool, Vector2> Clicked;
    /// <summary>3D 위에 띄울 이름표 글 (null·빈 글이면 숨김). 인자: 부품, 승무원인지</summary>
    public Func<ModuleDamageController, bool, string> LabelOf;
    /// <summary>강조해서 깜빡일 색 (작업 중인 승무원·수리 중인 부품 등). null이면 강조 없음</summary>
    public Func<ModuleDamageController, Color?> PulseOf;
    /// <summary>마우스를 올렸을 때 설명 아래에 덧붙일 안내 (예: "클릭: 수리"). null이면 없음</summary>
    public Func<ModuleDamageController, bool, string> HintOf;
    /// <summary>
    /// 승무원을 지금 어느 자리에 그릴지: 그 자리 주인(승무원 부품)을 돌려줌. null이면 제자리.
    /// 자리를 바꾸면 3D의 사람 모형이 그 자리로 걸어가듯 옮겨 감 (상태 색·이름표도 사람을 따라감)
    /// </summary>
    public Func<ModuleDamageController, ModuleDamageController> SeatOf;
    private readonly Dictionary<Part, Text> _labels = new Dictionary<Part, Text>();
    private Font _font;

    /// <summary>parent 안을 꽉 채우는 뷰어를 만듦. nameOf = 부품 한글 이름</summary>
    public static TankXRayViewer Create(RectTransform parent, ModuleManager mgr, Func<ModuleDamageController, string> nameOf, Font font)
    {
        var go = new GameObject("TankXRayViewer", typeof(RectTransform), typeof(RawImage));
        go.transform.SetParent(parent, false);
        var v = go.AddComponent<TankXRayViewer>();
        v._mgr = mgr; v._nameOf = nameOf; v._font = font;
        v._rect = (RectTransform)go.transform;
        v._rect.anchorMin = Vector2.zero; v._rect.anchorMax = Vector2.one; v._rect.offsetMin = v._rect.offsetMax = Vector2.zero;
        v._view = go.GetComponent<RawImage>();
        v._view.color = new Color(1f, 1f, 1f, 0f);   // 첫 장면이 찍히기 전엔 투명 (흰 사각형 깜빡임 방지)
        v._view.raycastTarget = true;

        v._hover = MakeText(go.transform, font, 18, TextAnchor.UpperLeft, new Vector2(14f, -12f), new Vector2(0f, 1f));
        v._hint  = MakeText(go.transform, font, 14, TextAnchor.LowerRight, new Vector2(-14f, 10f), new Vector2(1f, 0f));
        v._hint.text = "<color=#a8d4ff>■</color> 정상   <color=#ffdb26>■</color><color=#ff851a>■</color><color=#f2241a>■</color> 내구도 감소   <color=#111111>■</color> 파괴\n좌클릭 드래그: 회전   ·   휠: 확대/축소   ·   승무원·부품 클릭: 지시";
        v._hint.color = new Color(0.72f, 0.76f, 0.82f, 0.9f);

        // 왼쪽 아래: 외형 진하기 버튼 (위쪽은 승무원·부품 목록 자리)
        var btnGo = new GameObject("FadeButton", typeof(RectTransform), typeof(Image), typeof(Button));
        btnGo.transform.SetParent(go.transform, false);
        var br = (RectTransform)btnGo.transform;
        br.anchorMin = br.anchorMax = br.pivot = new Vector2(0f, 0f);
        br.anchoredPosition = new Vector2(14f, 12f);
        br.sizeDelta = new Vector2(150f, 30f);
        btnGo.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.08f);
        v._fadeLabel = MakeText(btnGo.transform, font, 15, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(0.5f, 0.5f));
        v._fadeLabel.rectTransform.sizeDelta = br.sizeDelta;
        btnGo.GetComponent<Button>().onClick.AddListener(v.CycleFade);
        v.UpdateFadeLabel();
        return v;
    }

    private static Text MakeText(Transform parent, Font font, int size, TextAnchor anchor, Vector2 pos, Vector2 corner)
    {
        var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = r.anchorMax = r.pivot = corner;
        r.anchoredPosition = pos;
        r.sizeDelta = new Vector2(600f, 60f);
        var t = go.GetComponent<Text>();
        t.font = font; t.fontSize = size; t.alignment = anchor; t.supportRichText = true;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false; t.color = Color.white;
        var o = go.AddComponent<Outline>(); o.effectColor = new Color(0f, 0f, 0f, 0.8f); o.effectDistance = new Vector2(1f, -1f);
        return t;
    }

    private void CycleFade()
    {
        _fadeIdx = (_fadeIdx + 1) % FadeLevels.Length;
        UpdateFadeLabel();
        ApplyFade();
    }

    private void UpdateFadeLabel()
    {
        if (_fadeLabel != null) _fadeLabel.text = "외형: " + FadeNames[_fadeIdx];
    }

    private void ApplyFade()
    {
        float a = FadeLevels[_fadeIdx];
        foreach (var g in _ghosts) if (g != null) g.enabled = a > 0f;
        foreach (var kv in _ghostMats)
            if (kv.Key != null) kv.Key.sharedMaterials = a >= 0.99f ? kv.Value.orig : kv.Value.fade;
        foreach (var m in _fadeMats.Values)
        {
            if (m == null) continue;
            Color c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.color;
            c.a = a;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c); else m.color = c;
        }
    }

    /// <summary>원래 재질(텍스처 그대로)을 반투명으로 만든 사본. URP Lit 투명 설정</summary>
    private Material FadeOf(Material src)
    {
        if (src == null) return _ghostMat;
        if (_fadeMats.TryGetValue(src, out var m)) return m;
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null) return _ghostMat;
        m = new Material(lit) { name = src.name + "_XRayFade" };
        Texture tex = src.HasProperty("_BaseMap") ? src.GetTexture("_BaseMap") : (src.HasProperty("_MainTex") ? src.GetTexture("_MainTex") : null);
        if (tex != null) m.SetTexture("_BaseMap", tex);
        Color c = src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : (src.HasProperty("_Color") ? src.GetColor("_Color") : Color.white);
        c = Color.Lerp(c, new Color(0.75f, 0.85f, 1f), 0.25f);   // 살짝 푸르게 → 엑스레이 느낌
        c.a = FadeLevels[_fadeIdx];
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Smoothness", 0.15f); m.SetFloat("_Metallic", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = 3000;
        _fadeMats[src] = m;
        return m;
    }

    // ── 열기·닫기 ─────────────────────────────────────────
    /// <summary>창이 열릴 때 부름: 지금 전차 모습으로 무대를 새로 세우고 카메라 켬</summary>
    public void Open()
    {
        BuildStage();
        _touched = false;
        if (_cam != null) _cam.enabled = true;
    }

    /// <summary>창이 닫힐 때 부름: 카메라 끔, 무대 치움</summary>
    public void Close()
    {
        if (_cam != null) _cam.enabled = false;
        ClearStage();
    }

    private void EnsureCamera()
    {
        if (_cam != null) return;
        var cg = new GameObject("TankXRayCamera");
        cg.transform.SetParent(transform, false);
        _cam = cg.AddComponent<Camera>();
        _cam.clearFlags = CameraClearFlags.SolidColor;
        _cam.backgroundColor = new Color(0.03f, 0.05f, 0.08f, 1f);
        _cam.fieldOfView = 30f;
        _cam.nearClipPlane = 0.05f;
        _cam.farClipPlane = 120f;
        _cam.depth = -60f;
        var data = _cam.GetUniversalAdditionalCameraData();
        if (data != null) { data.renderPostProcessing = false; data.renderShadows = false; }
        _cam.enabled = false;
        _ghostMat = new Material(Shader.Find("UI/Default")) { color = GhostColor, renderQueue = 3000 };
    }

    private void EnsureTexture()
    {
        Vector2 size = _rect.rect.size;
        float scale = Mathf.Max(1f, Screen.height / 1080f);
        int w = Mathf.Clamp(Mathf.RoundToInt(size.x * scale), 64, 2048), h = Mathf.Clamp(Mathf.RoundToInt(size.y * scale), 64, 2048);
        if (_rt != null && _rt.width == w && _rt.height == h) return;
        if (_rt != null) { _cam.targetTexture = null; _rt.Release(); Destroy(_rt); }
        _rt = new RenderTexture(w, h, 16) { name = "TankXRayRT", antiAliasing = 4 };
        _cam.targetTexture = _rt;
        _view.texture = _rt;
        _view.color = Color.white;
    }

    // ── 무대 ────────────────────────────────────────────
    private void BuildStage()
    {
        ClearStage();
        EnsureCamera();
        if (_mgr == null) return;
        Transform tank = _mgr.transform;
        Matrix4x4 w2l = tank.worldToLocalMatrix;

        _stage = new GameObject("TankXRayStage").transform;
        _stage.SetParent(transform, false);
        _stage.position = StageOrigin;
        _stage.rotation = Quaternion.identity;

        int moduleLayer = LayerMask.NameToLayer("Module");
        bool any = false;
        void Grow(Renderer r) { if (!any) { _bounds = r.bounds; any = true; } else _bounds.Encapsulate(r.bounds); }

        // 겉모습 (부품 레이어·파티클·꺼진 것 제외)
        foreach (var mr in tank.GetComponentsInChildren<MeshRenderer>())
        {
            if (!mr.enabled || !mr.gameObject.activeInHierarchy || mr.gameObject.layer == moduleLayer || mr.gameObject.layer == TigerInteriorView.Layer) continue;   // 해치 안 내부 모형은 제외
            var mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            Grow(Ghost(mf.sharedMesh, w2l * mr.transform.localToWorldMatrix, mr.sharedMaterials));
        }
        foreach (var sr in tank.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!sr.enabled || !sr.gameObject.activeInHierarchy || sr.gameObject.layer == moduleLayer || sr.gameObject.layer == TigerInteriorView.Layer || sr.sharedMesh == null) continue;
            var baked = new Mesh(); sr.BakeMesh(baked, true); _baked.Add(baked);
            Grow(Ghost(baked, w2l * Matrix4x4.TRS(sr.transform.position, sr.transform.rotation, Vector3.one), sr.sharedMaterials));
        }

        // 부품·승무원
        var ui = Shader.Find("UI/Default");
        GameObject breechModel = null, barrelModel = null;
        Transform engineSlot = null, transSlot = null;
        float caliber = CaliberOf(tank);
        var trackSpans = TrackSpans(tank, w2l);
        var trackBoxes = TrackBoxes(tank, w2l);
        foreach (var m in tank.GetComponentsInChildren<ModuleDamageController>(false))
        {
            var col = m.GetComponent<Collider>();
            PrimitiveType shape; Matrix4x4 local;
            if (!ShapeOf(m, col, w2l, out shape, out local)) continue;
            var go = GameObject.CreatePrimitive(shape);
            go.name = "Part_" + m.name;
            go.transform.SetParent(_stage, false);
            Place(go.transform, local);
            var c = go.GetComponent<Collider>();
            if (c != null) c.isTrigger = true;   // 마우스 위치 판정용 (Collider.Raycast)
            bool crew = IsCrew(m);
            if (!crew && (ModelFor(m, false)?.StartsWith("Track") ?? false)) FitTrackSlot(go.transform, trackSpans, trackBoxes);
            if (!crew && ModelFor(m, false) == "Engine") engineSlot = go.transform;
            if (!crew && ModelFor(m, false) == "Transmission") transSlot = go.transform;
            var rend = go.GetComponent<Renderer>();
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Material mat;
            string modelName = ModelFor(m, crew);
            var model = modelName == "AmmoRack" && shape == PrimitiveType.Cube
                ? BuildAmmo(_stage, go.transform, caliber)
                : PlaceModel(_stage, modelName, go.transform, shape, crew);
            if (modelName == "Breech") breechModel = model;
            if (modelName == "Barrel") barrelModel = model;
            if (model != null)
            {
                // 모델이 보이고, 원래 도형은 마우스 판정용으로만 (안 보이게)
                rend.enabled = false;
                mat = NewTintMaterial();
                _mats.Add(mat);
                foreach (var r in model.GetComponentsInChildren<Renderer>())
                {
                    var arr = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
                    for (int i = 0; i < arr.Length; i++) arr[i] = mat;
                    r.sharedMaterials = arr;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    Grow(r);
                }
            }
            else
            {
                mat = NewTintMaterial();
                _mats.Add(mat);
                rend.sharedMaterial = mat;
                Grow(rend);
            }
            var part = new Part { mod = m, rend = rend, col = c, mat = mat, crew = crew, slot = go.transform, model = model != null ? model.transform : null };
            part.sPos = go.transform.localPosition; part.sRot = go.transform.localRotation; part.sScale = go.transform.localScale;
            if (part.model != null) { part.mPos = part.model.localPosition; part.mRot = part.model.localRotation; part.mScale = part.model.localScale; }
            _parts.Add(part);
        }
        FitGun(tank, w2l, breechModel, barrelModel);
        AddDriveLine(_stage, engineSlot, transSlot, trackSpans, _mats);
        if (!any) _bounds = new Bounds(StageOrigin, Vector3.one * 4f);
        var ringMat = NewTintMaterial(); _mats.Add(ringMat);
        AddTurretRing(_stage, tank, w2l, ringMat);
        ApplyFade();
    }

    /// <summary>전차 주포 구경(mm): 철갑탄 데이터 → 장전된 탄 → 이름으로 짐작 (티거 88 / T-34 76.2·85 / IS-2 122)</summary>
    public static float CaliberOf(Transform tank)
    {
        var fc = tank.GetComponentInChildren<FireController>(true);
        if (fc != null && fc.APShellPrefab != null && fc.APShellPrefab.Shell != null && fc.APShellPrefab.Shell.caliber > 1f) return fc.APShellPrefab.Shell.caliber;
        var ld = tank.GetComponentInChildren<ITankLoader>(true);
        var sd = ld != null ? ld.GetLoadedShell() : null;
        if (sd != null && sd.caliber > 1f) return sd.caliber;
        string n = tank.name;
        if (n.Contains("IS-2") || n.Contains("IS_2")) return 122f;
        if (n.Contains("85")) return 85f;
        if (n.Contains("T-34") || n.Contains("T_34")) return 76.2f;
        return 88f;
    }

    /// <summary>
    /// 탄약고: 선반 틀은 부품 상자에 맞추고, 그 안을 실제 크기 포탄으로 채움.
    /// 탄피 지름 = 구경 × 1.3, 길이 = 구경 × 10.5 (88mm면 약 0.92m). 상자의 가장 긴 쪽으로 눕히고, 길이가 안 들어가면 세움.
    /// </summary>
    public static GameObject BuildAmmo(Transform stage, Transform slot, float caliberMm)
    {
        var framePf = Resources.Load<GameObject>("XRay/AmmoFrame");
        var roundPf = Resources.Load<GameObject>("XRay/Round");
        if (roundPf == null) return PlaceModel(stage, "AmmoRack", slot, PrimitiveType.Cube, false);

        var root = new GameObject("Model_Ammo").transform;
        root.SetParent(stage, false);
        root.localPosition = slot.localPosition;
        root.localRotation = slot.localRotation;
        Vector3 box = slot.localScale;

        if (framePf != null)
        {
            var f = Instantiate(framePf, root);
            f.transform.localPosition = Vector3.zero; f.transform.localRotation = Quaternion.identity; f.transform.localScale = box;
        }

        float cal = caliberMm / 1000f;
        float dia = cal * 1.3f, len = cal * 10.5f;
        // IS-2의 122mm는 분리 장전: 탄두(BR-471, 지름 = 구경, 길이 약 0.49m)와 장약 탄피(지름 약 1.27×구경, 길이 0.785m)를 따로 실음
        //  → 한 칸씩 번갈아 탄두·장약을 채움. 길이는 긴 장약 기준
        bool separate = caliberMm >= 110f;
        var projPf = separate ? Resources.Load<GameObject>("XRay/Projectile122") : null;
        var chargePf = separate ? Resources.Load<GameObject>("XRay/Charge122") : null;
        if (projPf == null || chargePf == null) separate = false;
        float pDia = cal, pLen = cal * 4.0f, cDia = cal * 1.27f, cLen = cal * 6.45f;
        if (separate) { dia = cDia; len = cLen; }
        // 눕히는 방향: x·z 중 긴 쪽. 그 길이가 모자라고 높이가 충분하면 세움
        int axis = box.z >= box.x ? 2 : 0;
        if (Mathf.Max(box.x, box.z) < len * 0.8f && box.y >= len * 0.8f) axis = 1;
        float along = axis == 0 ? box.x : axis == 1 ? box.y : box.z;
        len = Mathf.Min(len, along * 0.96f);
        Vector2 cross = axis == 0 ? new Vector2(box.z, box.y) : axis == 1 ? new Vector2(box.x, box.z) : new Vector2(box.x, box.y);
        float pitch = dia * 1.08f;
        int cols = Mathf.Clamp(Mathf.FloorToInt(cross.x / pitch), 1, 12), rows = Mathf.Clamp(Mathf.FloorToInt(cross.y / pitch), 1, 8);
        Quaternion rot = axis == 0 ? Quaternion.Euler(0f, 90f, 0f) : axis == 1 ? Quaternion.Euler(-90f, 0f, 0f) : Quaternion.identity;
        for (int a = 0; a < cols; a++)
            for (int b = 0; b < rows; b++)
            {
                float u = (a - (cols - 1) * 0.5f) * pitch, v = (b - (rows - 1) * 0.5f) * pitch;
                Vector3 p = axis == 0 ? new Vector3(0f, v, u) : axis == 1 ? new Vector3(u, 0f, v) : new Vector3(u, v, 0f);
                bool proj = separate && a % 2 == 0;
                var r = Instantiate(!separate ? roundPf : proj ? projPf : chargePf, root);
                r.transform.localPosition = p;
                r.transform.localRotation = rot;
                float k = len / (separate ? cLen : len);   // 선반 길이에 맞춰 줄였으면 같은 비율로
                r.transform.localScale = !separate ? new Vector3(dia, dia, len)
                                       : proj ? new Vector3(pDia, pDia, pLen * k) : new Vector3(cDia, cDia, cLen * k);
            }
        foreach (var c in root.GetComponentsInChildren<Collider>()) Destroy(c);
        return root.gameObject;
    }

    /// <summary>
    /// 포미·포신을 진짜 포의 중심선(전차 모델의 포 → 포구)에 맞춰 한 덩어리로:
    ///  - 포미를 포 중심선 위로 옮기고 (앞뒤 위치는 그대로), 방향도 포신과 같게
    ///  - 포신은 포미 고리 앞면에서 시작해 포방패를 지나 포구 끝까지 (주퇴기 두 개 사이를 지나감)
    /// 부품 판정 상자는 포방패 부근만 감싸고 포미 상자와 높이도 달라서, 상자대로 놓으면 서로 떨어져 보였음.
    /// </summary>
    /// <summary>
    /// 지금 이 순간의 진짜 포 중심선(전차 좌표): 포구(이름에 Muzzle, 기관총 제외)와 그 부모(포 메시)를 잇는 선.
    /// axisO = 포 메시의 원점, axisD = 포구 쪽 방향, muzzleAt = 원점에서 포구(제퇴기 끝)까지 거리. 포구를 못 찾으면 false.
    /// 피격 분석 창은 포탄이 맞은 순간에 이 값을 찍어 둠 → 겉모습을 찍은 시점과 포신 모형의 방향이 어긋나지 않게
    /// (나중에 전차가 격파돼 포신이 처져도, 맞은 순간의 모습 그대로)
    /// </summary>
    public static bool GunAxis(Transform tank, Matrix4x4 w2l, out Vector3 axisO, out Vector3 axisD, out float muzzleAt)
    {
        axisO = Vector3.zero; axisD = Vector3.forward; muzzleAt = 0f;
        if (tank == null) return false;
        Transform muzzle = null;
        foreach (var t in tank.GetComponentsInChildren<Transform>())
            if (t.name.IndexOf("Muzzle", StringComparison.OrdinalIgnoreCase) >= 0 && !t.name.Contains("MG") && !t.name.Contains("Socket")) { muzzle = t; break; }
        if (muzzle == null || muzzle.parent == null) return false;
        axisO = w2l.MultiplyPoint3x4(muzzle.parent.position);
        Vector3 tip = w2l.MultiplyPoint3x4(muzzle.position);
        axisD = (tip - axisO).normalized;
        muzzleAt = Vector3.Dot(tip - axisO, axisD);
        var mr = muzzle.GetComponent<MeshRenderer>();          // 제퇴기 메시가 있으면 그 끝까지
        if (mr != null)
        {
            Bounds b = mr.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                muzzleAt = Mathf.Max(muzzleAt, Vector3.Dot(w2l.MultiplyPoint3x4(c) - axisO, axisD));
            }
        }
        return true;
    }

    /// <summary>지금 전차의 포 방향에 맞춤 (탭 화면: 창을 여는 순간의 모습)</summary>
    public static void FitGun(Transform tank, Matrix4x4 w2l, GameObject breech, GameObject barrel)
    {
        bool has = GunAxis(tank, w2l, out Vector3 o, out Vector3 d, out float at);
        FitGun(has, o, d, at, breech, barrel);
    }

    /// <summary>미리 찍어 둔 포 중심선에 포미·포신 모형을 맞춤. hasAxis가 false면 포신 부품 자리에서 어림</summary>
    public static void FitGun(bool hasAxis, Vector3 axisO, Vector3 axisD, float muzzleAt, GameObject breech, GameObject barrel)
    {
        if (barrel == null && breech == null) return;
        if (!hasAxis)
        {
            if (barrel == null) return;
            axisD = (barrel.transform.localRotation * Vector3.forward).normalized;
            axisO = barrel.transform.localPosition;
            muzzleAt = barrel.transform.localScale.z * 0.5f + 3.5f;
        }

        // 포미: 중심선 위로, 같은 방향
        float ringFront;
        if (breech != null)
        {
            Transform br = breech.transform;
            float along = Vector3.Dot(br.localPosition - axisO, axisD);
            br.localPosition = axisO + axisD * along;
            br.localRotation = Quaternion.LookRotation(axisD, Vector3.up);
            ringFront = along + br.localScale.z * 0.09f;   // 모델에서 포미 고리 앞면 = 길이의 +9% 지점 (make_xray_modules.py breech)
        }
        else ringFront = 0f;

        if (barrel == null) return;
        float len = Mathf.Clamp(muzzleAt - ringFront, 1.5f, 9f);
        float thick = breech != null ? Mathf.Clamp(Mathf.Min(breech.transform.localScale.x, breech.transform.localScale.y) * 0.40f, 0.14f, 0.32f) : 0.22f;
        Transform bt = barrel.transform;
        bt.localPosition = axisO + axisD * (ringFront + len * 0.5f);
        bt.localRotation = Quaternion.LookRotation(axisD, Vector3.up);
        bt.localScale = new Vector3(thick, thick, len);
    }

    /// <summary>
    /// 장식: 포탑 링 (포탑 메시 바닥에 얇은 고리). 이름에 "Turret"이 든 가장 큰 메시를 포탑으로 봄. 늘 얼음빛.
    /// </summary>
    public static GameObject AddTurretRing(Transform stage, Transform tank, Matrix4x4 w2l, Material mat)
    {
        MeshRenderer turret = null; float best = 0f;
        foreach (var mr in tank.GetComponentsInChildren<MeshRenderer>())
        {
            if (!mr.enabled || mr.gameObject.layer == TigerInteriorView.Layer || mr.name.IndexOf("Turret", StringComparison.OrdinalIgnoreCase) < 0) continue;
            float v = mr.bounds.size.x * mr.bounds.size.z;
            if (v > best) { best = v; turret = mr; }
        }
        var prefab = Resources.Load<GameObject>("XRay/TurretRing");
        if (turret == null || prefab == null) return null;
        Bounds b = turret.bounds;
        Vector3 bottom = w2l.MultiplyPoint3x4(new Vector3(b.center.x, b.min.y, b.center.z));
        float d = Mathf.Min(b.size.x, b.size.z) * 0.78f;
        var go = Instantiate(prefab, stage);
        go.name = "Model_TurretRing";
        foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
        go.transform.localPosition = bottom + Vector3.up * 0.05f;
        go.transform.localRotation = Quaternion.Euler(0f, w2l.rotation.eulerAngles.y + turret.transform.eulerAngles.y, 0f);
        go.transform.localScale = new Vector3(d, d * 0.12f, d);
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            var arr = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
            for (int i = 0; i < arr.Length; i++) arr[i] = mat;
            r.sharedMaterials = arr;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        return go;
    }

    /// <summary>
    /// 실제 궤도 메시들의 폭: 전차 좌표에서 각 궤도가 차지하는 x 범위 (min, max).
    /// 이름에 "_Track_"이 든 보이는 메시만 (부품 레이어·걸어 둔 예비 궤도 제외). 탭 화면과 적 전차 엑스레이가 같이 씀
    /// </summary>
    public static List<Vector2> TrackSpans(Transform tank, Matrix4x4 w2l)
    {
        var spans = new List<Vector2>();
        if (tank == null) return spans;
        int moduleLayer = LayerMask.NameToLayer("Module");
        foreach (var mf in tank.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null || mf.gameObject.layer == moduleLayer || !mf.gameObject.activeInHierarchy || !mf.name.Contains("_Track_")) continue;
            var mr = mf.GetComponent<MeshRenderer>();
            if (mr == null || !mr.enabled || mr.gameObject.layer == TigerInteriorView.Layer) continue;
            Bounds mb = mf.sharedMesh.bounds; Matrix4x4 tm = w2l * mf.transform.localToWorldMatrix;
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                float x = tm.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))).x;
                lo = Mathf.Min(lo, x); hi = Mathf.Max(hi, x);
            }
            if (hi - lo > 0.2f && hi - lo < 1.5f) spans.Add(new Vector2(lo, hi));
        }
        return spans;
    }

    /// <summary>
    /// 실제 궤도 메시들이 차지하는 상자 (전차 좌표), 한쪽에 하나씩. 궤도가 여러 조각이면 같은 쪽끼리 합침
    /// </summary>
    public static List<Bounds> TrackBoxes(Transform tank, Matrix4x4 w2l)
    {
        var boxes = new List<Bounds>();
        if (tank == null) return boxes;
        int moduleLayer = LayerMask.NameToLayer("Module");
        foreach (var mf in tank.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null || mf.gameObject.layer == moduleLayer || !mf.gameObject.activeInHierarchy || !mf.name.Contains("_Track_")) continue;
            var mr = mf.GetComponent<MeshRenderer>();
            if (mr == null || !mr.enabled || mr.gameObject.layer == TigerInteriorView.Layer) continue;
            Bounds mb = mf.sharedMesh.bounds; Matrix4x4 tm = w2l * mf.transform.localToWorldMatrix;
            var b = new Bounds(tm.MultiplyPoint3x4(mb.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
                b.Encapsulate(tm.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
            if (b.size.x < 0.2f || b.size.x > 1.5f) continue;
            int same = boxes.FindIndex(o => Mathf.Sign(o.center.x) == Mathf.Sign(b.center.x));
            if (same >= 0) { var o = boxes[same]; o.Encapsulate(b); boxes[same] = o; } else boxes.Add(b);
        }
        return boxes;
    }

    /// <summary>
    /// 궤도 부품 자리를 같은 쪽 실제 궤도 전체(폭·높이·길이)에 맞춤 → 엑스레이 바퀴·궤도 모형이 실제 하부와 겹쳐 보임.
    /// 실제 궤도 메시를 못 찾으면 폭만 맞춤 (예전 방식). 모델을 놓기 전에 부를 것
    /// </summary>
    public static void FitTrackSlot(Transform slot, List<Vector2> spans, List<Bounds> boxes)
    {
        if (slot != null && boxes != null && boxes.Count > 0)
        {
            Vector3 p = slot.localPosition; Bounds best = boxes[0];
            foreach (var b in boxes) if (Mathf.Abs(b.center.x - p.x) < Mathf.Abs(best.center.x - p.x)) best = b;
            if (Mathf.Abs(best.center.x - p.x) < 0.8f && best.size.z > 1.5f && best.size.y > 0.3f)
            {
                slot.localPosition = best.center;
                slot.localRotation = Quaternion.identity;   // 모형의 +z = 전차 앞 (기동륜·유동륜 방향이 맞게)
                slot.localScale = best.size;
                return;
            }
        }
        FitTrackSlot(slot, spans);
    }

    /// <summary>궤도 부품의 자리(충돌 상자)를 같은 쪽 실제 궤도의 폭과 옆 위치에 맞춤. 모델을 놓기 전에 부를 것</summary>
    public static void FitTrackSlot(Transform slot, List<Vector2> spans)
    {
        if (slot == null || spans == null || spans.Count == 0) return;
        Vector3 lp = slot.localPosition; Vector2 best = spans[0];
        foreach (var sp in spans) if (Mathf.Abs((sp.x + sp.y) * 0.5f - lp.x) < Mathf.Abs((best.x + best.y) * 0.5f - lp.x)) best = sp;
        if (Mathf.Abs((best.x + best.y) * 0.5f - lp.x) > 0.8f) return;     // 반대쪽 궤도밖에 없으면 건드리지 않음
        Vector3 ls = slot.localScale;
        slot.localPosition = new Vector3((best.x + best.y) * 0.5f, lp.y, lp.z);
        slot.localScale = new Vector3(best.y - best.x, ls.y, ls.z);
    }

    /// <summary>
    /// 동력 계통을 이어 보여 줌 (부품이 아니라 보여 주기만 하는 모형, 얼음빛):
    ///  - 엔진 ↔ 변속기 구동축: 둘이 떨어져 있을 때만 (티거는 엔진이 뒤·변속기가 앞이라 축이 전투실 바닥을 지나감.
    ///    T-34·IS-2처럼 둘이 붙어 있으면 생략)
    ///  - 변속기 → 양쪽 궤도 가로축: 변속기 모형의 축 끝이 궤도에 닿지 않아 떠 보이지 않게
    /// mats = 만든 재질을 담아 둘 곳 (부른 쪽이 나중에 Destroy)
    /// </summary>
    public static void AddDriveLine(Transform stage, Transform engine, Transform trans, List<Vector2> trackSpans, List<Material> mats)
    {
        if (stage == null || trans == null) return;
        var mat = NewTintMaterial(); mats?.Add(mat);
        void Cyl(Vector3 c, Vector3 axis, float r, float l)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "DriveLine";
            var col = go.GetComponent<Collider>(); if (col != null) { col.enabled = false; Destroy(col); }
            go.transform.SetParent(stage, false);
            go.transform.localPosition = c;
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, axis);
            go.transform.localScale = new Vector3(r * 2f, l * 0.5f, r * 2f);
            var r0 = go.GetComponent<Renderer>();
            r0.sharedMaterial = mat; r0.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        if (engine != null)
        {
            // 두 부품의 가운데보다 조금 낮은 높이에서, 서로 마주 보는 면까지
            Vector3 a = trans.localPosition, b = engine.localPosition;
            float y = Mathf.Min(a.y - trans.localScale.y * 0.18f, b.y - engine.localScale.y * 0.18f);
            a.y = b.y = y;
            Vector3 dir = b - a; float len = dir.magnitude;
            if (len > 0.3f)
            {
                dir /= len;
                float trimA = Mathf.Abs(Vector3.Dot(trans.localRotation * Vector3.Scale(trans.localScale, new Vector3(0f, 0f, 1f)), dir)) * 0.42f;
                float trimB = Mathf.Abs(Vector3.Dot(engine.localRotation * Vector3.Scale(engine.localScale, new Vector3(0f, 0f, 1f)), dir)) * 0.42f;
                a += dir * trimA; b -= dir * trimB;
                len = Vector3.Dot(b - a, dir);
                if (len > 0.25f)
                {
                    Cyl((a + b) * 0.5f, dir, 0.055f, len);                 // 축
                    Cyl(a + dir * 0.07f, dir, 0.10f, 0.14f);               // 변속기 쪽 이음
                    Cyl(b - dir * 0.07f, dir, 0.10f, 0.14f);               // 엔진 쪽 이음
                    Cyl((a + b) * 0.5f, dir, 0.085f, 0.10f);               // 가운데 받침 베어링
                }
            }
        }

        if (trackSpans != null)
        {
            Vector3 c = trans.localPosition;
            foreach (var sp in trackSpans)
            {
                float tx = (sp.x + sp.y) * 0.5f, len = Mathf.Abs(tx - c.x);
                if (len > 0.2f) Cyl(new Vector3((tx + c.x) * 0.5f, c.y, c.z), Vector3.right, 0.05f, len);
            }
        }
    }

    /// <summary>
    /// 전차마다 다른 하부 구조 모델: 티거 = 겹친 보기륜 8개(Track), T-34-76·85 = 큰 크리스티 보기륜 5개(Track_T34),
    /// IS-2 = 작은 보기륜 6개 + 상부 롤러 3개(Track_IS2). 구경으로 전차를 가림
    /// </summary>
    public static string TrackModelFor(ModuleDamageController m)
    {
        var rb = m.GetComponentInParent<Rigidbody>();
        Transform tank = rb != null ? rb.transform : m.transform.root;
        float cal = CaliberOf(tank);
        if (cal >= 100f) return "Track_IS2";
        if (cal < 87f) return "Track_T34";
        return "Track";
    }

    /// <summary>부품 종류 → 모델 이름 (없으면 null = 충돌체 도형 그대로)</summary>
    public static string ModelFor(ModuleDamageController m, bool crew)
    {
        if (crew) return "Crew";
        string n = m.name;
        if (n.Contains("Track") || m.Type == ModuleType.Track) return TrackModelFor(m);   // (프리팹에 종류가 Gun으로 잘못 들어간 궤도도 있어 이름으로 먼저)
        if (n.Contains("Breech") || m.Type == ModuleType.Breech) return "Breech";
        if (n.Contains("Fuel") || m.Type == ModuleType.FuelTank) return "FuelTank";
        if (n.Contains("Ammo") || m.Type == ModuleType.Ammo) return "AmmoRack";
        if (m.Type == ModuleType.Engine) return "Engine";
        if (m.Type == ModuleType.Transmission) return "Transmission";
        if (m.Type == ModuleType.MachineGun) return "MachineGun";
        if (m.Type == ModuleType.Gun && !n.Contains("Track")) return "Barrel";
        return null;
    }

    /// <summary>
    /// 모델을 부품 자리에 맞춤. 승무원은 키에 맞춰 같은 비율로(찌그러지지 않게), 나머지는 충돌 상자를 꽉 채우게.
    /// 모델의 길이 방향은 z — 상자가 옆(x)으로 더 길면 90° 돌려서 맞춤 (예: 가로로 놓인 탄약 선반)
    /// </summary>
    public static GameObject PlaceModel(Transform stage, string name, Transform slot, PrimitiveType shape, bool crew)
    {
        if (name == null) return null;
        var prefab = Resources.Load<GameObject>("XRay/" + name);
        if (prefab == null && name.StartsWith("Track")) prefab = Resources.Load<GameObject>("XRay/Track");
        if (prefab == null) return null;
        var go = Instantiate(prefab, stage);
        go.name = "Model_" + name;
        foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
        Vector3 size = slot.localScale;
        if (shape == PrimitiveType.Capsule) size.y *= 2f;   // 캡슐 메시는 높이 2
        go.transform.localPosition = slot.localPosition;
        if (crew)
        {
            // 의자에 앉은 모습: 키 = 캡슐 높이의 0.95, 발이 캡슐 바닥에 닿게, 전차 앞을 봄
            float h = size.y * 0.95f;
            go.transform.localRotation = Quaternion.Euler(0f, slot.localRotation.eulerAngles.y, 0f);
            go.transform.localScale = Vector3.one * h;
            go.transform.localPosition = slot.localPosition + Vector3.down * (size.y * 0.5f - h * 0.5f);
        }
        else if ((name == "AmmoRack" || name == "FuelTank") && size.x > size.z * 1.2f)   // 변속기(옆으로 긴 모델)·포미·포신은 방향 고정
        {
            go.transform.localRotation = slot.localRotation * Quaternion.Euler(0f, 90f, 0f);
            go.transform.localScale = new Vector3(size.z, size.y, size.x);
        }
        else
        {
            go.transform.localRotation = slot.localRotation;
            go.transform.localScale = size;
        }
        return go;
    }

    private static Shader _rimShader;

    /// <summary>
    /// 내부 부품용 재질: 얼음빛 반투명 + 하얀 테두리 빛, 외형에 가려지지 않고 항상 위에 그림 (Resources/XRay/XRayRim.shader).
    /// 셰이더가 없으면 UI 셰이더로 대신 (항상 위에 그리기만). 호출한 쪽이 다 쓰면 Destroy할 것
    /// </summary>
    public static Material NewTintMaterial()
    {
        if (_rimShader == null) _rimShader = Resources.Load<Shader>("XRay/XRayRim");
        Material m;
        if (_rimShader != null) m = new Material(_rimShader);
        else
        {
            m = new Material(Shader.Find("UI/Default"));
            m.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
            m.renderQueue = 3020;
        }
        SetXRayColor(m, IceColor);
        return m;
    }

    /// <summary>부품 색 + 테두리 빛 색 (정상 = 얼음빛·흰 테두리, 피해 = 그 색, 파괴 = 검정·회색 테두리)</summary>
    public static void SetXRayColor(Material m, Color c)
    {
        if (m == null) return;
        m.color = c;
        if (m.HasProperty("_RimColor"))
        {
            float lum = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
            Color rim = lum < 0.08f ? new Color(0.38f, 0.38f, 0.38f, 1f) : Color.Lerp(new Color(c.r, c.g, c.b, 1f), Color.white, 0.55f);
            m.SetColor("_RimColor", rim);
        }
    }

    private Renderer Ghost(Mesh mesh, Matrix4x4 local, Material[] src)
    {
        var go = new GameObject("Ghost", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(_stage, false);
        Place(go.transform, local);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.GetComponent<MeshRenderer>();
        var mats = new Material[Mathf.Max(1, mesh.subMeshCount)];
        var orig = new Material[mats.Length];
        for (int i = 0; i < mats.Length; i++)
        {
            var s = src != null && src.Length > 0 ? src[Mathf.Min(i, src.Length - 1)] : null;
            orig[i] = s != null ? s : _ghostMat;
            mats[i] = FadeOf(s);
        }
        _ghostMats[mr] = (orig, mats);
        mr.sharedMaterials = mats;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        _ghosts.Add(mr);
        return mr;
    }

    private static bool ShapeOf(ModuleDamageController m, Collider col, Matrix4x4 w2l, out PrimitiveType shape, out Matrix4x4 local)
    {
        Matrix4x4 l2w = m.transform.localToWorldMatrix;
        shape = PrimitiveType.Cube; local = Matrix4x4.identity;
        switch (col)
        {
            case BoxCollider b:
                local = w2l * l2w * Matrix4x4.TRS(b.center, Quaternion.identity, b.size); return true;
            case CapsuleCollider c:
            {
                Quaternion axis = c.direction == 0 ? Quaternion.Euler(0f, 0f, 90f) : c.direction == 2 ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;
                float h = Mathf.Max(c.height, c.radius * 2f);
                shape = PrimitiveType.Capsule;
                local = w2l * l2w * Matrix4x4.TRS(c.center, axis, new Vector3(c.radius * 2f, h * 0.5f, c.radius * 2f)); return true;
            }
            case SphereCollider s:
                shape = PrimitiveType.Sphere;
                local = w2l * l2w * Matrix4x4.TRS(s.center, Quaternion.identity, Vector3.one * s.radius * 2f); return true;
        }
        return false;
    }

    private static void Place(Transform t, Matrix4x4 m)
    {
        t.localPosition = m.GetColumn(3);
        t.localRotation = m.rotation;
        t.localScale = m.lossyScale;
    }

    public static bool IsCrew(ModuleDamageController m)
    {
        string n = m.name;
        if (n.Contains("Track") || n.Contains("Breech") || n.Contains("Fuel") || (n.Contains("Gun") && !n.Contains("Gunner"))
            || n.Contains("Engine") || n.Contains("Ammo") || n.Contains("Transmission")) return false;
        return m.Type == ModuleType.Gunner || m.Type == ModuleType.Driver || m.Type == ModuleType.Loader
            || m.Type == ModuleType.Commander || m.Type == ModuleType.MachineGunner;
    }

    private void ClearStage()
    {
        if (_stage != null) Destroy(_stage.gameObject);
        _stage = null;
        _parts.Clear();
        _ghosts.Clear();
        _ghostMats.Clear();
        _hot = null;
        foreach (var l in _labels.Values) if (l != null) Destroy(l.gameObject);
        _labels.Clear();
        foreach (var m in _mats) if (m != null) Destroy(m);
        _mats.Clear();
        foreach (var b in _baked) if (b != null) Destroy(b);
        _baked.Clear();
    }

    // ── 매 프레임 ────────────────────────────────────────
    private void LateUpdate()
    {
        if (_cam == null || !_cam.enabled || _stage == null) return;
        EnsureTexture();

        // 가만히 두면 천천히 돎
        if (!_touched && !_dragging) _yaw += Time.unscaledDeltaTime * 9f;

        float R = Mathf.Max(1.5f, _bounds.extents.magnitude);
        Vector3 center = _bounds.center;
        Quaternion rot = Quaternion.Euler(_pitch, _yaw, 0f);
        _cam.aspect = _rect.rect.width / Mathf.Max(1f, _rect.rect.height);
        float dist = R / Mathf.Sin(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 0.95f * _zoom;
        _cam.transform.position = center - rot * Vector3.forward * dist;
        _cam.transform.rotation = rot;

        // 마우스가 가리키는 부품
        _hot = _hovering && !_dragging ? Pick() : null;

        foreach (var p in _parts)
        {
            if (p.mod == null) continue;
            if (p.crew && p.slot != null)
            {
                // 자리 이동: 맡은 자리의 위치뿐 아니라 방향·크기(앉은 높이, 바라보는 쪽)까지 그 자리 것으로 부드럽게 바뀜
                // → 조종수 자리로 간 사람은 조종수처럼 낮게 앞을 보고 앉고, 포탑 자리로 간 사람은 그 자리 자세가 됨.
                // 창을 막 열었을 땐 바로 그 자리에
                Part seat = p;
                var at = SeatOf != null ? SeatOf(p.mod) : null;
                if (at != null) foreach (var q in _parts) if (q.mod == at && q.slot != null) { seat = q; break; }
                float k = p.placed ? 1f - Mathf.Exp(-Time.unscaledDeltaTime * 3.5f) : 1f;
                p.slot.localPosition = Vector3.Lerp(p.slot.localPosition, seat.sPos, k);
                p.slot.localRotation = Quaternion.Slerp(p.slot.localRotation, seat.sRot, k);
                p.slot.localScale = Vector3.Lerp(p.slot.localScale, seat.sScale, k);
                if (p.model != null && seat.model != null)
                {
                    p.model.localPosition = Vector3.Lerp(p.model.localPosition, seat.mPos, k);
                    p.model.localRotation = Quaternion.Slerp(p.model.localRotation, seat.mRot, k);
                    p.model.localScale = Vector3.Lerp(p.model.localScale, seat.mScale, k);
                }
                p.placed = true;
            }
            Color target = HealthColor(p);
            // 색은 바로 바뀌지 않고 부드럽게 번져 감 (맞을 때 노랑→주황→빨강→검정으로 물듦)
            if (!p.init) { p.shown = target; p.init = true; }
            else p.shown = Color.Lerp(p.shown, target, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 5f));
            Color c = p.shown;
            Color? pulse = PulseOf != null ? PulseOf(p.mod) : null;
            if (pulse.HasValue) { c = Color.Lerp(c, pulse.Value, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f)); c.a = Mathf.Max(c.a, 0.55f); }
            if (p == _hot) { c = Color.Lerp(c, Color.white, 0.45f + 0.15f * Mathf.Sin(Time.unscaledTime * 8f)); c.a = Mathf.Max(c.a, 0.6f); }
            SetXRayColor(p.mat, c);
            UpdateLabel(p);
        }

        if (_hot != null && _hot.mod != null)
        {
            var m = _hot.mod;
            string state = m.State == ModuleState.Destroyed ? (_hot.crew ? "<color=#9a9a9a>사망</color>" : "<color=#9a9a9a>파괴</color>")
                         : m.State == ModuleState.Damaged ? (_hot.crew ? "<color=#ffc94a>부상</color>" : "<color=#ffc94a>손상</color>")
                         : "<color=#a8d4ff>정상</color>";
            string extra = HintOf != null ? HintOf(m, _hot.crew) : null;
            _hover.text = $"<b>{(_nameOf != null ? _nameOf(m) : m.name)}</b>   {state}\n<size=15>내구도 {Mathf.RoundToInt(m.Hp01 * 100f)}%</size>"
                        + (string.IsNullOrEmpty(extra) ? "" : $"\n<size=15><color=#8fe0c8>{extra}</color></size>");
            // 설명은 마우스 커서 옆을 따라다님
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_rect, Input.mousePosition, null, out Vector2 lp))
            {
                Rect r = _rect.rect;
                _hover.rectTransform.anchoredPosition = new Vector2(Mathf.Min(lp.x - r.xMin + 22f, r.width - 260f), lp.y - r.yMax - 16f);
            }
        }
        else _hover.text = "";
    }

    /// <summary>부품 위에 이름표를 띄움 (화면 좌표로 옮겨 붙임). 글이 없거나 카메라 뒤면 숨김</summary>
    private void UpdateLabel(Part p)
    {
        string text = LabelOf != null && p.rend != null ? LabelOf(p.mod, p.crew) : null;
        _labels.TryGetValue(p, out Text label);
        if (string.IsNullOrEmpty(text)) { if (label != null && label.gameObject.activeSelf) label.gameObject.SetActive(false); return; }
        Bounds b = p.rend.bounds;
        Vector3 vp = _cam.WorldToViewportPoint(b.center + Vector3.up * (b.extents.y + 0.06f));
        if (vp.z <= 0f) { if (label != null) label.gameObject.SetActive(false); return; }
        if (label == null)
        {
            label = MakeText(transform, _font, p.crew ? 17 : 15, TextAnchor.LowerCenter, Vector2.zero, new Vector2(0.5f, 0.5f));
            label.rectTransform.pivot = new Vector2(0.5f, 0f);
            label.rectTransform.sizeDelta = new Vector2(320f, 24f);
            _labels[p] = label;
        }
        if (!label.gameObject.activeSelf) label.gameObject.SetActive(true);
        Rect r = _rect.rect;
        label.rectTransform.anchoredPosition = new Vector2((vp.x - 0.5f) * r.width, (vp.y - 0.5f) * r.height + 4f);
        label.text = text;
        label.color = p == _hot ? Color.white : new Color(0.92f, 0.95f, 1f, 0.92f);
    }

    private static Color HealthColor(Part p) => StateColor(p.mod.State, p.mod.Hp01);

    /// <summary>파괴 = 검정 / 내구도 100% = 얼음빛 / 그 아래는 노랑 → 주황 → 빨강 (엑스레이 창도 같이 씀)</summary>
    public static Color StateColor(ModuleState state, float hp01)
    {
        if (state == ModuleState.Destroyed) return DeadColor;
        if (hp01 >= 0.999f && state == ModuleState.Healthy) return IceColor;
        return hp01 > 0.5f ? Color.Lerp(HurtOrange, HurtYellow, (hp01 - 0.5f) / 0.5f)
                           : Color.Lerp(HurtRed, HurtOrange, hp01 / 0.5f);
    }

    private Part Pick()
    {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_rect, Input.mousePosition, null, out Vector2 lp)) return null;
        Rect r = _rect.rect;
        var vp = new Vector2((lp.x - r.xMin) / r.width, (lp.y - r.yMin) / r.height);
        if (vp.x < 0f || vp.x > 1f || vp.y < 0f || vp.y > 1f) return null;
        Ray ray = _cam.ViewportPointToRay(vp);
        Part best = null; float bestD = float.MaxValue;
        foreach (var p in _parts)
        {
            if (p.col == null) continue;
            if (p.col.Raycast(ray, out RaycastHit h, 200f) && h.distance < bestD) { bestD = h.distance; best = p; }
        }
        return best;
    }

    // ── 입력 ────────────────────────────────────────────
    public void OnPointerDown(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) { _dragging = true; _touched = true; _downPos = e.position; } }
    public void OnPointerUp(PointerEventData e)
    {
        if (e.button != PointerEventData.InputButton.Left) return;
        _dragging = false;
        // 거의 움직이지 않고 뗐으면 클릭: 가리킨 승무원·부품에 지시
        if ((e.position - _downPos).sqrMagnitude < 36f && _cam != null && _cam.enabled && _stage != null)
        {
            Part p = Pick();
            Clicked?.Invoke(p != null ? p.mod : null, p != null && p.crew, e.position);
        }
    }
    public void OnDrag(PointerEventData e)
    {
        if (e.button != PointerEventData.InputButton.Left) return;
        _yaw += e.delta.x * 0.35f;
        _pitch = Mathf.Clamp(_pitch - e.delta.y * 0.25f, -10f, 80f);
    }
    public void OnScroll(PointerEventData e)
    {
        _touched = true;
        _zoom = Mathf.Clamp(_zoom * (1f - e.scrollDelta.y * 0.1f), 0.35f, 1.8f);
    }
    public void OnPointerEnter(PointerEventData e) => _hovering = true;
    public void OnPointerExit(PointerEventData e) { _hovering = false; }

    private void OnDisable()
    {
        _dragging = false;
        if (_cam != null) _cam.enabled = false;
    }

    private void OnDestroy()
    {
        ClearStage();
        if (_rt != null) { _rt.Release(); Destroy(_rt); }
        if (_ghostMat != null) Destroy(_ghostMat);
        foreach (var m in _fadeMats.Values) if (m != null) Destroy(m);
        _fadeMats.Clear();
    }
}
