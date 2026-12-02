using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// 워썬더식 "피격 분석" 엑스레이 창 (화면 왼쪽 위 — 예전 적 모듈 피해 로그 자리).
///
/// 플레이어 포탄이 적 전차 장갑에 맞으면 (관통 / 비관통 / 도탄):
/// 비관통·도탄은 포탄이 장갑에서 멈추거나 튕겨 나가는 모습과 장갑 수치만 짧게 보여주고, 결과는 밝은 판 위 검은 글씨.
/// 관통이면:
///  1) 그 순간의 전차 모습·부품(모듈) 위치·상태를 복사해 두고 (스냅샷)
///  2) 약 1.2초 동안 포탄 내부 경로, 신관 폭발 파편, 부품 상태 변화, 격파 여부를 기록한 뒤
///  3) 멀리 떨어진 별도 무대에 반투명 전차 + 색깔 부품 상자를 세우고, 전용 카메라로 찍어 작은 창에 재생한다.
///
/// 부품은 Tab 창과 같은 모델(Resources/XRay — 승무원·탄약 선반·엔진 등, TankXRayViewer.PlaceModel)로 보여줌.
/// 기록 지점: BallisticManager(관통·탄 이동·신관 폭발), ShellExplosion(파편 레이), ModuleDamageController(상태 이벤트).
/// 게임은 멈추지 않는다. 일시정지 메뉴가 열려 있으면 재생도 멈춘다.
/// </summary>
public class XRayHitCam : MonoBehaviour
{
    /// <summary>끄면 기록·표시 모두 안 함</summary>
    public static bool Enabled = true;

    // ── 설정 ─────────────────────────────────────────────
    private const float RecordSeconds = 1.2f;     // 관통 후 피해 기록 시간 (게임 시간)
    private static readonly Vector3 StageOrigin = new Vector3(0f, -5000f, 0f);
    private static readonly Vector2 WindowSize = new Vector2(560f, 400f);   // 오른쪽 끝(x≈584)이 위쪽 가운데 방위창(760폭, x 580~1340)에 닿지 않게
    private static readonly Vector2 WindowPos  = new Vector2(24f, -66f);    // 왼쪽 위 기준, 방위창 높이(50)보다 아래
    private const int RtWidth = 1024, RtHeight = 662;

    private static readonly Color GhostColor   = new Color(0.55f, 0.75f, 1.00f, 0.13f);
    private static readonly Color HealthyColor = new Color(0.30f, 0.85f, 0.40f, 0.55f);
    private static readonly Color DamagedColor = new Color(1.00f, 0.78f, 0.15f, 0.80f);
    private static readonly Color DeadColor    = new Color(1.00f, 0.22f, 0.18f, 0.90f);
    private static readonly Color TracerColor  = new Color(1.00f, 0.62f, 0.15f, 1.00f);
    private static readonly Color FragHitColor = new Color(1.00f, 0.55f, 0.20f, 0.85f);
    private static readonly Color FragColor    = new Color(1.00f, 0.75f, 0.45f, 0.30f);

    private static XRayHitCam _inst;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { _inst = null; _rec = null; _fragActive = false; }

    // ════════════════════════════════════════════════════
    //  기록
    // ════════════════════════════════════════════════════
    private class ModEvent { public int idx; public float t; public ModuleState from, to; }
    private struct Frag { public Vector3 a, b; public bool hit; }
    private struct MeshSnap { public Mesh mesh; public Matrix4x4 m; public bool owned; public Material[] mats; }
    private struct ModShape { public PrimitiveType shape; public Matrix4x4 m; public bool valid; }

    public enum Outcome { Penetration, NoPenetration, Ricochet }

    private class Record
    {
        public Outcome outcome;
        public Vector3 normalL, outDirL;
        public float ricochetDeg;
        public int shellId;
        public ModuleManager mgr;
        public Transform tank;
        public string tankName, ammoName, zone;
        public Vector3 hitL, dirL;
        public float baseMm, effMm, penMm, angle;
        public readonly List<Vector3> pathL = new List<Vector3>();
        public bool hasBurst; public Vector3 burstL;
        public readonly List<Frag> frags = new List<Frag>();
        public readonly List<ModuleDamageController> mods = new List<ModuleDamageController>();
        public readonly List<ModuleState> initState = new List<ModuleState>();
        public readonly List<ModEvent> events = new List<ModEvent>();
        public bool destroyed;
        public float caliber = 88f;
        // 맞은 순간의 포 중심선 (전차 좌표). 겉모습 스냅샷과 같은 시점
        public bool gunAxis; public Vector3 gunO, gunD; public float gunAt;
        public float t0;
        public readonly List<MeshSnap> meshes = new List<MeshSnap>();
        public readonly List<ModShape> shapes = new List<ModShape>();
        public readonly List<string> models = new List<string>();     // 부품별 모델 이름 (없으면 null)
        public readonly List<bool> crew = new List<bool>();
        public System.Action unsubscribe;
    }

    private static Record _rec;           // 기록 중
    private static bool _fragActive;

    /// <summary>파편 레이 기록이 필요한지 (ShellExplosion이 매 레이마다 확인)</summary>
    public static bool FragmentsWanted => _fragActive;

    /// <summary>BallisticManager: 장갑 관통 판정 직후</summary>
    public static void NotifyArmorPenetration(int shellId, bool isPlayerShell, ArmorManager zone,
        Vector3 point, Vector3 dir, float angleDeg, float baseMm, float effMm, float penMm, ShellData shell)
    {
        if (!Enabled || !isPlayerShell || zone == null || _rec != null) return;
        var mgr = zone.GetComponentInParent<ModuleManager>();
        if (mgr == null || mgr.GetComponentInChildren<TankAIController>() == null) return;   // 적 전차만

        if (_inst == null) _inst = new GameObject("XRayHitCam").AddComponent<XRayHitCam>();
        _inst.BeginRecord(shellId, mgr, zone.zoneName, point, dir, angleDeg, baseMm, effMm, penMm,
                          shell != null ? shell.shellName : "", Outcome.Penetration, Vector3.zero, 0f);
    }

    /// <summary>BallisticManager: 장갑에 맞았지만 뚫지 못함</summary>
    public static void NotifyArmorNoPenetration(int shellId, bool isPlayerShell, ArmorManager zone, Vector3 point, Vector3 dir, Vector3 normal,
        float angleDeg, float baseMm, float effMm, float penMm, ShellData shell)
        => NotifyBlocked(Outcome.NoPenetration, shellId, isPlayerShell, zone, point, dir, normal, angleDeg, baseMm, effMm, penMm, 0f, shell);

    /// <summary>BallisticManager: 입사각이 한계각보다 커서 튕겨 나감</summary>
    public static void NotifyArmorRicochet(int shellId, bool isPlayerShell, ArmorManager zone, Vector3 point, Vector3 dir, Vector3 normal,
        Vector3 outDir, float angleDeg, float baseMm, float ricochetDeg, ShellData shell)
    {
        NotifyBlocked(Outcome.Ricochet, shellId, isPlayerShell, zone, point, dir, normal, angleDeg, baseMm, 0f, 0f, ricochetDeg, shell);
        if (_rec != null && _rec.shellId == shellId && _rec.tank != null && outDir.sqrMagnitude > 1e-6f)
            _rec.outDirL = _rec.tank.InverseTransformDirection(outDir).normalized;
    }

    private static void NotifyBlocked(Outcome o, int shellId, bool isPlayerShell, ArmorManager zone, Vector3 point, Vector3 dir, Vector3 normal,
        float angleDeg, float baseMm, float effMm, float penMm, float ricDeg, ShellData shell)
    {
        if (!Enabled || !isPlayerShell || zone == null || _rec != null) return;
        var mgr = zone.GetComponentInParent<ModuleManager>();
        if (mgr == null || mgr.GetComponentInChildren<TankAIController>() == null) return;   // 적 전차만
        if (_inst == null) _inst = new GameObject("XRayHitCam").AddComponent<XRayHitCam>();
        if (!_inst.CanShowBlocked()) return;   // 관통 분석이 아직 결과를 보여주기 전이면 끊지 않음
        _inst.BeginRecord(shellId, mgr, zone.zoneName, point, dir, angleDeg, baseMm, effMm, penMm,
                          shell != null ? shell.shellName : "", o, normal, ricDeg);
    }

    /// <summary>BallisticManager: 매 물리 스텝 탄 위치 (관통 후 내부 경로)</summary>
    public static void NotifyShellStep(int shellId, Vector3 pos)
    {
        if (_rec == null || _rec.shellId != shellId || _rec.tank == null || _rec.pathL.Count >= 48) return;
        Vector3 l = _rec.tank.InverseTransformPoint(pos);
        float maxSq = _rec.outcome == Outcome.Ricochet ? 225f : 64f;   // 관통: 반대편으로 8m / 도탄: 튕겨 나간 뒤 15m까지
        if ((l - _rec.hitL).sqrMagnitude > maxSq) return;
        _rec.pathL.Add(l);
    }

    /// <summary>BallisticManager: 신관 폭발 직전 / 직후</summary>
    public static void NotifyBurstBegin(int shellId, Vector3 origin)
    {
        if (_rec == null || _rec.shellId != shellId || _rec.tank == null) return;
        _rec.hasBurst = true;
        _rec.burstL = _rec.tank.InverseTransformPoint(origin);
        _fragActive = true;
    }
    public static void NotifyBurstEnd() => _fragActive = false;

    /// <summary>ShellExplosion: 파편 레이 하나 (장갑·부품에 맞은 것만)</summary>
    public static void NotifyFragmentRay(Vector3 start, Vector3 end, bool hitTarget)
    {
        if (!_fragActive || _rec == null || _rec.tank == null || _rec.frags.Count >= 220) return;
        _rec.frags.Add(new Frag { a = _rec.tank.InverseTransformPoint(start), b = _rec.tank.InverseTransformPoint(end), hit = hitTarget });
    }

    private void BeginRecord(int shellId, ModuleManager mgr, string zone, Vector3 point, Vector3 dir,
                             float angle, float baseMm, float effMm, float penMm, string ammo,
                             Outcome outcome, Vector3 normal, float ricDeg)
    {
        var r = new Record
        {
            outcome = outcome, ricochetDeg = ricDeg,
            shellId = shellId, mgr = mgr, tank = mgr.transform,
            tankName = TankNames.Display(mgr.transform), ammoName = ammo, zone = zone,
            angle = angle, baseMm = baseMm, effMm = effMm, penMm = penMm, t0 = Time.time,
        };
        Transform tank = r.tank;
        Matrix4x4 w2l = tank.worldToLocalMatrix;
        r.hitL = tank.InverseTransformPoint(point);
        r.dirL = tank.InverseTransformDirection(dir).normalized;
        r.normalL = normal.sqrMagnitude > 1e-6f ? tank.InverseTransformDirection(normal).normalized : -r.dirL;
        r.caliber = TankXRayViewer.CaliberOf(tank);
        r.gunAxis = TankXRayViewer.GunAxis(tank, w2l, out r.gunO, out r.gunD, out r.gunAt);
        r.pathL.Add(r.hitL);

        // 전차 겉모습 스냅샷 (부품 레이어·파티클·꺼진 렌더러 제외)
        int moduleLayer = LayerMask.NameToLayer("Module");
        foreach (var mr in tank.GetComponentsInChildren<MeshRenderer>())
        {
            if (!mr.enabled || !mr.gameObject.activeInHierarchy || mr.gameObject.layer == moduleLayer) continue;
            var mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            r.meshes.Add(new MeshSnap { mesh = mf.sharedMesh, m = w2l * mr.transform.localToWorldMatrix, mats = mr.sharedMaterials });
        }
        foreach (var sr in tank.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!sr.enabled || !sr.gameObject.activeInHierarchy || sr.gameObject.layer == moduleLayer || sr.sharedMesh == null) continue;
            var baked = new Mesh();
            sr.BakeMesh(baked, true);
            r.meshes.Add(new MeshSnap { mesh = baked, owned = true, mats = sr.sharedMaterials,
                m = w2l * Matrix4x4.TRS(sr.transform.position, sr.transform.rotation, Vector3.one) });
        }

        // 비관통·도탄: 부품 모양·상태만 찍고 재생 (피해 기록 없음). 도탄은 튕겨 나가는 실제 궤적을 잠깐 기록한 뒤
        if (outcome != Outcome.Penetration)
        {
            foreach (var m in tank.GetComponentsInChildren<ModuleDamageController>(false))
            {
                r.mods.Add(m); r.initState.Add(m.State); r.shapes.Add(ShapeOf(m, w2l));
                bool cw = TankXRayViewer.IsCrew(m); r.crew.Add(cw); r.models.Add(TankXRayViewer.ModelFor(m, cw));
            }
            if (outcome == Outcome.Ricochet) { _rec = r; StartCoroutine(FinishBlocked(r)); }
            else Show(r);
            return;
        }

        // 부품: 충돌체 모양 그대로 상자/캡슐로, 현재 상태 기록, 상태 변화 구독
        var subs = new List<System.Action>();
        foreach (var m in tank.GetComponentsInChildren<ModuleDamageController>(false))
        {
            int idx = r.mods.Count;
            r.mods.Add(m);
            r.initState.Add(m.State);
            r.shapes.Add(ShapeOf(m, w2l));
            bool isCrew = TankXRayViewer.IsCrew(m); r.crew.Add(isCrew); r.models.Add(TankXRayViewer.ModelFor(m, isCrew));

            System.Action<ModuleDamageController, ModuleState, ModuleState> h = (who, prev, next) =>
                r.events.Add(new ModEvent { idx = idx, t = Time.time - r.t0, from = prev, to = next });
            m.OnStateChanged += h;
            subs.Add(() => { if (m != null) m.OnStateChanged -= h; });
        }
        System.Action onDead = () => r.destroyed = true;
        mgr.OnTankDestroyed += onDead;
        subs.Add(() => { if (mgr != null) mgr.OnTankDestroyed -= onDead; });
        r.unsubscribe = () => { foreach (var u in subs) u(); };

        _rec = r;
        StartCoroutine(FinishRecord(r));
    }

    private static ModShape ShapeOf(ModuleDamageController m, Matrix4x4 w2l)
    {
        var col = m.GetComponent<Collider>();
        Matrix4x4 l2w = m.transform.localToWorldMatrix;
        switch (col)
        {
            case BoxCollider b:
                return new ModShape { valid = true, shape = PrimitiveType.Cube,
                    m = w2l * l2w * Matrix4x4.TRS(b.center, Quaternion.identity, b.size) };
            case CapsuleCollider c:
            {
                Quaternion axis = c.direction == 0 ? Quaternion.Euler(0f, 0f, 90f)
                                : c.direction == 2 ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;
                float h = Mathf.Max(c.height, c.radius * 2f);
                return new ModShape { valid = true, shape = PrimitiveType.Capsule,
                    m = w2l * l2w * Matrix4x4.TRS(c.center, axis, new Vector3(c.radius * 2f, h * 0.5f, c.radius * 2f)) };
            }
            case SphereCollider s:
                return new ModShape { valid = true, shape = PrimitiveType.Sphere,
                    m = w2l * l2w * Matrix4x4.TRS(s.center, Quaternion.identity, Vector3.one * s.radius * 2f) };
        }
        return new ModShape { valid = false };
    }

    private IEnumerator FinishBlocked(Record r)
    {
        yield return new WaitForSeconds(0.25f);
        if (_rec == r) _rec = null;
        Show(r);
    }

    private IEnumerator FinishRecord(Record r)
    {
        yield return new WaitForSeconds(RecordSeconds);
        r.unsubscribe?.Invoke();
        _fragActive = false;
        if (_rec == r) _rec = null;
        Show(r);
    }

    // ════════════════════════════════════════════════════
    //  재생
    // ════════════════════════════════════════════════════
    private CanvasGroup _cg;
    private RawImage _view;
    private Text _header, _ammo, _info1, _info2, _result;
    private readonly List<Text> _eventLines = new List<Text>();
    private Camera _cam;
    private RenderTexture _rt;
    private Transform _stage;
    private Coroutine _play;
    private Record _shown;
    private Material _ghostMat, _lineMat;
    private Image _resultPlate;
    private bool _playingPen;
    private float _penResultReal;   // 재생 중인 관통 분석이 결과를 보여주는 실제 시각

    private bool CanShowBlocked() => !(_play != null && _playingPen && Time.unscaledTime < _penResultReal);
    private readonly List<Material> _tempMats = new List<Material>();

    private void Show(Record r)
    {
        if (_play != null) { StopCoroutine(_play); _play = null; }
        ClearStage();
        _shown = r;
        EnsureUi();
        _play = StartCoroutine(Play(r));
    }

    private void EnsureUi()
    {
        if (_cg != null) return;
        var ui = Shader.Find("UI/Default");
        _ghostMat = new Material(ui) { color = GhostColor, renderQueue = 3000 };
        _lineMat  = new Material(ui) { color = Color.white, renderQueue = 3200 };
        _lineMat.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);   // 외형이 불투명해져도 탄 궤적·파편이 보이게

        _rt = new RenderTexture(RtWidth, RtHeight, 16) { name = "XRayHitCamRT", antiAliasing = 4 };
        var camGo = new GameObject("XRayCamera");
        camGo.transform.SetParent(transform, false);
        _cam = camGo.AddComponent<Camera>();
        _cam.clearFlags = CameraClearFlags.SolidColor;
        _cam.backgroundColor = new Color(0.03f, 0.05f, 0.08f, 1f);
        _cam.fieldOfView = 34f;
        _cam.nearClipPlane = 0.05f;
        _cam.farClipPlane = 80f;
        _cam.targetTexture = _rt;
        _cam.depth = -50f;
        var data = _cam.GetUniversalAdditionalCameraData();
        if (data != null) { data.renderPostProcessing = false; data.renderShadows = false; }
        _cam.enabled = false;

        _cg = RuntimeUIKit.CreateCanvas("XRayHitCamCanvas", 900, transform);
        _cg.blocksRaycasts = false; _cg.interactable = false; _cg.alpha = 0f;

        var win = new GameObject("Window", typeof(RectTransform)).GetComponent<RectTransform>();
        win.SetParent(_cg.transform, false);
        win.anchorMin = win.anchorMax = win.pivot = new Vector2(0f, 1f);
        win.sizeDelta = WindowSize;
        win.anchoredPosition = WindowPos;
        var bg = RuntimeUIKit.AddPanel(win, new Color(0.02f, 0.03f, 0.04f, 0.92f), raycast: false);
        _ = bg;
        RuntimeUIKit.AddBorder(win, WindowSize, new Color(0.55f, 0.70f, 0.85f, 0.55f), 2f);

        float hw = WindowSize.x * 0.5f, hh = WindowSize.y * 0.5f;
        _header = Txt(win, "피격 분석", 18, new Color(0.70f, 0.85f, 1f), new Vector2(-hw + 12f + 200f, hh - 18f), new Vector2(400f, 30f), TextAnchor.MiddleLeft, true);
        _ammo   = Txt(win, "", 15, RuntimeUIKit.Dim, new Vector2(hw - 12f - 150f, hh - 18f), new Vector2(300f, 30f), TextAnchor.MiddleRight);

        var viewGo = new GameObject("View", typeof(RectTransform), typeof(RawImage));
        viewGo.transform.SetParent(win, false);
        var vr = viewGo.GetComponent<RectTransform>();
        vr.anchorMin = vr.anchorMax = vr.pivot = new Vector2(0.5f, 0.5f);
        vr.sizeDelta = new Vector2(WindowSize.x - 16f, WindowSize.y - 48f);
        vr.anchoredPosition = new Vector2(0f, -16f);
        _view = viewGo.GetComponent<RawImage>();
        _view.texture = _rt;
        _view.raycastTarget = false;

        // 하단 정보 띠
        var strip = new GameObject("InfoStrip", typeof(RectTransform), typeof(Image));
        strip.transform.SetParent(win, false);
        var sr = strip.GetComponent<RectTransform>();
        sr.anchorMin = sr.anchorMax = sr.pivot = new Vector2(0.5f, 0.5f);
        sr.sizeDelta = new Vector2(WindowSize.x - 16f, 58f);
        sr.anchoredPosition = new Vector2(0f, -hh + 8f + 29f);
        strip.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.62f);
        strip.GetComponent<Image>().raycastTarget = false;

        float infoLeft = -hw + 18f;
        _info1 = Txt(win, "", 16, RuntimeUIKit.Body, new Vector2(infoLeft + 290f, -hh + 8f + 42f), new Vector2(580f, 24f), TextAnchor.MiddleLeft);
        _info2 = Txt(win, "", 16, RuntimeUIKit.Body, new Vector2(infoLeft + 290f, -hh + 8f + 17f), new Vector2(580f, 24f), TextAnchor.MiddleLeft);

        // 비관통·도탄 결과: 밝은 판 위 검은 글씨
        var plate = new GameObject("ResultPlate", typeof(RectTransform), typeof(Image));
        plate.transform.SetParent(win, false);
        var pr = plate.GetComponent<RectTransform>();
        pr.anchorMin = pr.anchorMax = pr.pivot = new Vector2(0.5f, 0.5f);
        pr.sizeDelta = new Vector2(200f, 40f);
        pr.anchoredPosition = new Vector2(0f, hh - 70f);
        _resultPlate = plate.GetComponent<Image>();
        _resultPlate.color = new Color(0.86f, 0.84f, 0.78f, 0.94f);
        _resultPlate.raycastTarget = false;
        _resultPlate.enabled = false;

        _result = Txt(win, "", 26, Color.white, new Vector2(0f, hh - 70f), new Vector2(WindowSize.x - 40f, 40f), TextAnchor.MiddleCenter, true);

        for (int i = 0; i < 7; i++)
            _eventLines.Add(Txt(win, "", 15, Color.white, new Vector2(hw - 18f - 120f, hh - 108f - i * 22f), new Vector2(240f, 22f), TextAnchor.MiddleRight));
    }

    private static Text Txt(Transform parent, string s, int size, Color c, Vector2 pos, Vector2 box, TextAnchor anchor, bool bold = false)
    {
        var t = RuntimeUIKit.AddText(parent, s, size, c, pos, box, anchor, bold);
        var o = t.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(0f, 0f, 0f, 0.85f);
        o.effectDistance = new Vector2(1.2f, -1.2f);
        return t;
    }

    // ── 무대 ────────────────────────────────────────────
    private class ModVis { public Renderer rend; public Material mat; public Color from, to; public float t0 = -1f; }

    private Bounds BuildStage(Record r, List<ModVis> modVis)
    {
        _stage = new GameObject("XRayStage").transform;
        _stage.SetParent(transform, false);
        _stage.position = StageOrigin;

        bool any = false;
        var bounds = new Bounds(StageOrigin, Vector3.one);
        foreach (var ms in r.meshes)
        {
            if (ms.mesh == null) continue;
            var go = new GameObject("Ghost", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(_stage, false);
            Place(go.transform, ms.m);
            go.GetComponent<MeshFilter>().sharedMesh = ms.mesh;
            var mr = go.GetComponent<MeshRenderer>();
            // 워썬더식: 외형은 원래 모습 그대로, 내부는 그 위에 겹쳐 그림
            var mats = new Material[Mathf.Max(1, ms.mesh.subMeshCount)];
            for (int i = 0; i < mats.Length; i++)
                mats[i] = ms.mats != null && ms.mats.Length > 0 && ms.mats[Mathf.Min(i, ms.mats.Length - 1)] != null
                        ? ms.mats[Mathf.Min(i, ms.mats.Length - 1)] : _ghostMat;
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            if (!any) { bounds = mr.bounds; any = true; } else bounds.Encapsulate(mr.bounds);
        }

        var ui = Shader.Find("UI/Default");
        GameObject breechModel = null, barrelModel = null;
        // 탭 화면과 같은 처리: 궤도 모형을 실제 궤도 폭에 맞추고, 동력 계통(구동축·가로축)을 이어 줌
        var trackSpans = r.tank != null ? TankXRayViewer.TrackSpans(r.tank, r.tank.worldToLocalMatrix) : null;
        var trackBoxes = r.tank != null ? TankXRayViewer.TrackBoxes(r.tank, r.tank.worldToLocalMatrix) : null;
        Transform engineSlot = null, transSlot = null;
        for (int i = 0; i < r.mods.Count; i++)
        {
            var sh = r.shapes[i];
            if (!sh.valid) { modVis.Add(null); continue; }
            var go = GameObject.CreatePrimitive(sh.shape);
            go.name = "Module_" + i;
            var col = go.GetComponent<Collider>();
            if (col != null) { col.enabled = false; Destroy(col); }
            go.transform.SetParent(_stage, false);
            Place(go.transform, sh.m);
            string modelName = i < r.models.Count ? r.models[i] : null;
            if (modelName != null && modelName.StartsWith("Track")) TankXRayViewer.FitTrackSlot(go.transform, trackSpans, trackBoxes);
            if (modelName == "Engine") engineSlot = go.transform;
            if (modelName == "Transmission") transSlot = go.transform;
            Color c = StateColor(r.initState[i]);
            var rend = go.GetComponent<Renderer>();
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Material mat;
            var model = i >= r.models.Count ? null
                      : r.models[i] == "AmmoRack" && sh.shape == PrimitiveType.Cube ? TankXRayViewer.BuildAmmo(_stage, go.transform, r.caliber)
                      : TankXRayViewer.PlaceModel(_stage, r.models[i], go.transform, sh.shape, r.crew[i]);
            if (i < r.models.Count && r.models[i] == "Breech") breechModel = model;
            if (i < r.models.Count && r.models[i] == "Barrel") barrelModel = model;
            if (model != null)
            {
                rend.enabled = false;   // 모델이 대신 보임
                mat = TankXRayViewer.NewTintMaterial();
                foreach (var mr2 in model.GetComponentsInChildren<Renderer>())
                {
                    var arr = new Material[Mathf.Max(1, mr2.sharedMaterials.Length)];
                    for (int k = 0; k < arr.Length; k++) arr[k] = mat;
                    mr2.sharedMaterials = arr;
                    mr2.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
            else
            {
                mat = TankXRayViewer.NewTintMaterial();
                rend.sharedMaterial = mat;
            }
            _tempMats.Add(mat);
            SetModColor(mat, c);
            modVis.Add(new ModVis { rend = rend, mat = mat, from = c, to = c });
        }
        TankXRayViewer.FitGun(r.gunAxis, r.gunO, r.gunD, r.gunAt, breechModel, barrelModel);   // 맞은 순간의 포 방향 (그 뒤에 격파돼 포신이 처져도 겉모습과 같은 모습)
        TankXRayViewer.AddDriveLine(_stage, engineSlot, transSlot, trackSpans, _tempMats);
        if (r.tank != null)
        {
            var ringMat = TankXRayViewer.NewTintMaterial();
            _tempMats.Add(ringMat);
            TankXRayViewer.AddTurretRing(_stage, r.tank, r.tank.worldToLocalMatrix, ringMat);
        }
        return bounds;
    }

    /// <summary>부품 색 (모델 재질은 살짝 자체발광 → 어두운 창에서도 색이 삶)</summary>
    private static void SetModColor(Material m, Color c) => TankXRayViewer.SetXRayColor(m, c);

    private static void Place(Transform t, Matrix4x4 m)
    {
        t.localPosition = m.GetColumn(3);
        t.localRotation = m.rotation;
        t.localScale    = m.lossyScale;
    }

    private LineRenderer NewLine(string name, Color c, float width)
    {
        var go = new GameObject(name, typeof(LineRenderer));
        go.transform.SetParent(_stage, false);
        var lr = go.GetComponent<LineRenderer>();
        lr.sharedMaterial = _lineMat;
        lr.useWorldSpace = true;
        lr.startColor = lr.endColor = c;
        lr.startWidth = lr.endWidth = width;
        lr.numCapVertices = 2;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.positionCount = 0;
        return lr;
    }

    private void ClearStage()
    {
        if (_stage != null) Destroy(_stage.gameObject);
        _stage = null;
        foreach (var m in _tempMats) if (m != null) Destroy(m);
        _tempMats.Clear();
        if (_shown != null)
        {
            foreach (var ms in _shown.meshes) if (ms.owned && ms.mesh != null) Destroy(ms.mesh);
            _shown = null;
        }
        if (_cam != null) _cam.enabled = false;
    }

    // ── 타임라인 ────────────────────────────────────────
    private IEnumerator Play(Record r)
    {
        var modVis = new List<ModVis>();
        Bounds b = BuildStage(r, modVis);
        Vector3 W(Vector3 local) => StageOrigin + local;

        float R = Mathf.Max(1.5f, b.extents.magnitude);
        Vector3 center = b.center;
        Vector3 hitW = W(r.hitL);
        Vector3 dir = r.dirL.sqrMagnitude > 1e-6f ? r.dirL : Vector3.forward;
        Vector3 flat = Vector3.ProjectOnPlane(-dir, Vector3.up);
        if (flat.sqrMagnitude < 1e-4f) flat = Vector3.back;
        flat.Normalize();
        Vector3 lookAt = Vector3.Lerp(center, hitW, 0.4f);

        // 선
        var tracer = NewLine("Tracer", TracerColor, 0.05f);
        var inner  = NewLine("Interior", TracerColor, 0.04f);
        var frags = new List<(LineRenderer lr, Vector3 a, Vector3 b)>();
        if (r.hasBurst)
        {
            int n = r.frags.Count, step = Mathf.Max(1, n / 70);
            for (int i = 0; i < n; i += step)
            {
                var f = r.frags[i];
                var lr = NewLine("Frag", f.hit ? FragHitColor : FragColor, f.hit ? 0.018f : 0.012f);
                frags.Add((lr, W(f.a), W(f.b)));
            }
        }
        var path = new List<Vector3>();
        if (r.outcome == Outcome.Penetration) foreach (var p in r.pathL) path.Add(W(p));
        if (r.hasBurst) path.Add(W(r.burstL));

        // 부품 상태 변화 → 표시 시각 (실제 순서 유지, 동시에 터진 건 조금씩 벌려서)
        r.events.Sort((x, y) => x.t.CompareTo(y.t));
        var showAt = new List<float>();
        float prev = 0f;
        foreach (var e in r.events)
        {
            float t = 1.75f + Mathf.Clamp(e.t, 0f, RecordSeconds) * 1.4f;
            t = Mathf.Max(t, prev + 0.14f);
            showAt.Add(t); prev = t;
        }
        bool pen = r.outcome == Outcome.Penetration;
        float resultAt = pen ? Mathf.Max(3.2f, prev + 0.45f) : 1.6f;
        float end = resultAt + (pen ? 2.2f : 1.8f);
        _playingPen = pen;
        _penResultReal = Time.unscaledTime + resultAt;

        // 도탄: 튕겨 나가는 방향 / 비관통: 맞은 자리에 튀는 불꽃
        Vector3 nrm = r.normalL.sqrMagnitude > 1e-6f ? r.normalL : -dir;
        Vector3 bounceDir = r.outDirL.sqrMagnitude > 1e-6f ? r.outDirL : Vector3.Reflect(dir, nrm).normalized;
        var bouncePath = new List<Vector3> { hitW };
        if (r.outcome == Outcome.Ricochet)
        {
            for (int i = 1; i < r.pathL.Count; i++) bouncePath.Add(W(r.pathL[i]));
            Vector3 last = bouncePath[bouncePath.Count - 1];
            Vector3 lastDir = bouncePath.Count >= 2 ? (last - bouncePath[bouncePath.Count - 2]).normalized : bounceDir;
            float len = 0f;
            for (int i = 1; i < bouncePath.Count; i++) len += Vector3.Distance(bouncePath[i - 1], bouncePath[i]);
            if (len < R * 1.6f) bouncePath.Add(last + lastDir * (R * 1.6f - len));
        }
        var bounce = r.outcome == Outcome.Ricochet ? NewLine("Bounce", new Color(1f, 0.75f, 0.35f, 0.9f), 0.04f) : null;
        var sparks = new List<(LineRenderer lr, Vector3 tip)>();
        if (r.outcome == Outcome.NoPenetration)
        {
            Vector3 t1 = Vector3.Cross(nrm, Mathf.Abs(Vector3.Dot(nrm, Vector3.up)) > 0.9f ? Vector3.right : Vector3.up).normalized;
            Vector3 t2 = Vector3.Cross(nrm, t1);
            for (int i = 0; i < 7; i++)
            {
                float a = i / 7f * Mathf.PI * 2f;
                Vector3 d2 = (t1 * Mathf.Cos(a) + t2 * Mathf.Sin(a)) * 0.8f + nrm * 0.6f;
                sparks.Add((NewLine("Spark", new Color(1f, 0.85f, 0.55f, 0.9f), 0.015f), hitW + d2.normalized * R * (0.07f + 0.03f * (i % 2))));
            }
        }
        if (_resultPlate != null) _resultPlate.enabled = false;

        // UI 초기화
        _header.text = $"피격 분석  ·  {r.tankName}";
        _ammo.text = r.ammoName;
        _info1.text = _info2.text = "";
        _result.text = "";
        foreach (var l in _eventLines) l.text = "";
        int nextLine = 0;
        _cam.enabled = true;

        float time = 0f, fade = 0f;
        int evi = 0;
        var lineOf = new System.Collections.Generic.Dictionary<int, Text>();
        bool infoShown = false, resultShown = false;
        while (time < end + 0.4f)
        {
            bool paused = PauseMenuUI.IsOpen || Time.timeScale <= 0f;
            float dt = paused ? 0f : Time.unscaledDeltaTime;
            time += dt;

            // 창 페이드
            fade = time < end ? Mathf.MoveTowards(fade, 1f, dt / 0.25f) : Mathf.MoveTowards(fade, 0f, dt / 0.4f);
            _cg.alpha = fade;

            // 카메라: 포탄이 날아온 쪽에서 비스듬히, 천천히 회전
            float yaw = 38f + Mathf.Lerp(-10f, 14f, time / end);
            Vector3 camDir = Quaternion.AngleAxis(yaw, Vector3.up) * flat;
            _cam.transform.position = lookAt + camDir * R * 2.25f + Vector3.up * R * 0.85f;
            _cam.transform.rotation = Quaternion.LookRotation(lookAt - _cam.transform.position, Vector3.up);

            // ① 포탄 궤적 (0~0.9초)
            float k1 = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(time / 0.9f));
            Vector3 from = hitW - dir * R * 1.4f;
            tracer.positionCount = 2;
            tracer.SetPosition(0, from);
            tracer.SetPosition(1, Vector3.Lerp(from, hitW, k1));

            // ② 장갑 정보 (0.9초)
            if (!infoShown && time >= 0.9f)
            {
                infoShown = true;
                _info1.text = $"{ZoneKo(r.zone)}   장갑 {r.baseMm:0}mm  ·  입사각 {r.angle:0}°";
                _info2.text = r.outcome == Outcome.Ricochet
                    ? $"입사각 {r.angle:0}°  >  도탄 한계각 {r.ricochetDeg:0}°   →   <color=#b8b4a8><b>도탄</b></color>"
                    : r.outcome == Outcome.NoPenetration
                    ? $"유효 장갑 {r.effMm:0}mm  /  관통력 {r.penMm:0}mm   →   <color=#b8b4a8><b>비관통</b></color>"
                    : $"유효 장갑 {r.effMm:0}mm  /  관통력 {r.penMm:0}mm   →   <color=#ffb040><b>관통</b></color>";
            }

            // 도탄: 맞은 뒤 튕겨 나감 (0.9~1.4초) / 비관통: 맞은 자리에서 불꽃 (0.9~1.2초, 잠시 뒤 사라짐)
            if (bounce != null)
                DrawPartial(bounce, bouncePath, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((time - 0.9f) / 0.55f)));   // 실제 도탄 궤적
            foreach (var sp in sparks)
            {
                float ks = Mathf.Clamp01((time - 0.9f) / 0.3f);
                bool on = ks > 0f && time < 2.4f;
                sp.lr.positionCount = on ? 2 : 0;
                if (on) { sp.lr.SetPosition(0, hitW); sp.lr.SetPosition(1, Vector3.Lerp(hitW, sp.tip, ks)); }
            }

            // ③ 내부 경로 (0.9~1.5초) → ④ 파편 (1.5~2.0초)
            float k2 = Mathf.Clamp01((time - 0.9f) / 0.6f);
            DrawPartial(inner, path, k2);
            float k3 = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((time - 1.5f) / 0.5f));
            foreach (var f in frags)
            {
                f.lr.positionCount = k3 > 0f ? 2 : 0;
                if (k3 > 0f) { f.lr.SetPosition(0, f.a); f.lr.SetPosition(1, Vector3.Lerp(f.a, f.b, k3)); }
            }

            // ⑤ 부품 상태 변화
            while (evi < r.events.Count && time >= showAt[evi])
            {
                var e = r.events[evi];
                var v = e.idx < modVis.Count ? modVis[e.idx] : null;
                if (v != null) { v.from = Color.white; v.to = StateColor(e.to); v.t0 = time; }
                if (e.to != ModuleState.Healthy && (lineOf.ContainsKey(e.idx) || nextLine < _eventLines.Count))
                {
                    // 같은 부품·승무원이 한 발에 부상 → 사망(손상 → 파괴)으로 이어지면 줄을 하나 더 쓰지 않고 그 줄을 고침
                    // (예전엔 "포수 — 부상", "포수 — 사망"이 같이 떠서 헷갈렸음)
                    if (!lineOf.TryGetValue(e.idx, out var line)) { line = _eventLines[nextLine++]; lineOf[e.idx] = line; }
                    line.text = $"{ModuleKo(r.mods[e.idx])}  —  {StateWord(r.mods[e.idx], e.to)}";
                    line.color = e.to == ModuleState.Destroyed ? new Color(1f, 0.45f, 0.40f) : new Color(1f, 0.85f, 0.35f);
                }
                evi++;
            }
            foreach (var v in modVis)
            {
                if (v == null || v.t0 < 0f) continue;
                SetModColor(v.mat, Color.Lerp(v.from, v.to, Mathf.Clamp01((time - v.t0) / 0.35f)));
            }

            // ⑥ 결과
            if (!resultShown && time >= resultAt)
            {
                resultShown = true;
                if (pen)
                {
                    bool kill;
                    _result.text = ResultText(r, out kill);
                    _result.color = kill ? new Color(1f, 0.38f, 0.32f) : new Color(1f, 0.80f, 0.35f);
                }
                else
                {
                    _result.text = r.outcome == Outcome.Ricochet ? "도탄" : "비관통";
                    _result.color = new Color(0.05f, 0.05f, 0.05f);
                    if (_resultPlate != null) _resultPlate.enabled = true;
                }
            }
            yield return null;
        }

        _cg.alpha = 0f;
        if (_resultPlate != null) _resultPlate.enabled = false;
        ClearStage();
        _play = null;
        _playingPen = false;
    }

    private static void DrawPartial(LineRenderer lr, List<Vector3> pts, float k)
    {
        if (pts.Count < 2 || k <= 0f) { lr.positionCount = 0; return; }
        float total = 0f;
        for (int i = 1; i < pts.Count; i++) total += Vector3.Distance(pts[i - 1], pts[i]);
        float want = total * k;
        var outPts = new List<Vector3> { pts[0] };
        for (int i = 1; i < pts.Count; i++)
        {
            float seg = Vector3.Distance(pts[i - 1], pts[i]);
            if (want <= seg) { outPts.Add(Vector3.Lerp(pts[i - 1], pts[i], seg > 1e-5f ? want / seg : 1f)); break; }
            want -= seg;
            outPts.Add(pts[i]);
        }
        lr.positionCount = outPts.Count;
        lr.SetPositions(outPts.ToArray());
    }

    // ── 문구 ────────────────────────────────────────────
    // Tab 창과 같은 색: 정상 = 얼음빛, 손상 = 주황, 파괴 = 검정
    private static Color StateColor(ModuleState s) => TankXRayViewer.StateColor(s, s == ModuleState.Damaged ? 0.5f : 1f);

    /// <summary>사람(승무원)인지. 프리팹에서 종류가 잘못 지정된 부품(예: T-34 Gun_Breech가 Loader)도 있어 이름으로 먼저 거른다</summary>
    private static bool IsCrew(ModuleDamageController m)
    {
        string n = m.name;
        if (n.Contains("Track") || n.Contains("Breech") || n.Contains("Fuel") || n.Contains("Gun") && !n.Contains("Gunner")
            || n.Contains("Engine") || n.Contains("Ammo") || n.Contains("Transmission")) return false;
        return m.Type == ModuleType.Gunner || m.Type == ModuleType.Driver || m.Type == ModuleType.Loader
            || m.Type == ModuleType.Commander || m.Type == ModuleType.MachineGunner;
    }

    private static string ModuleKo(ModuleDamageController m)
    {
        string n = m.name;
        if (n.Contains("Track"))  return n.Contains("Left") ? "좌측 궤도" : n.Contains("Right") ? "우측 궤도" : "궤도";
        if (n.Contains("Breech")) return "포 폐쇄기";
        if (n.Contains("Fuel"))   return n.Contains("Left") ? "좌측 연료탱크" : n.Contains("Right") ? "우측 연료탱크" : "연료탱크";
        switch (m.Type)
        {
            case ModuleType.Engine:        return "엔진";
            case ModuleType.Transmission:  return "변속기";
            case ModuleType.Track:         return "궤도";
            case ModuleType.Gun:           return "주포";
            case ModuleType.Breech:        return "포 폐쇄기";
            case ModuleType.Loader:        return "장전수";
            case ModuleType.Gunner:        return "포수";
            case ModuleType.Driver:        return "조종수";
            case ModuleType.Commander:     return "전차장";
            case ModuleType.MachineGunner: return "무전수";   // 전방 기관총 사수 겸임
            case ModuleType.Ammo:          return "탄약고";
            case ModuleType.FuelTank:      return "연료탱크";
            case ModuleType.MachineGun:    return n.Contains("Coax") ? "동축 기관총" : n.Contains("Hull") ? "차체 기관총" : n.Contains("Rear") ? "후방 기관총" : "기관총";
        }
        return n;
    }

    private static string StateWord(ModuleDamageController m, ModuleState s)
        => IsCrew(m) ? (s == ModuleState.Destroyed ? "사망" : "부상") : (s == ModuleState.Destroyed ? "파괴" : "손상");   // 사람: 부상·사망 / 부품: 손상·파괴

    private static string ResultText(Record r, out bool kill)
    {
        bool ammo = false, anyDead = false, anyHurt = false;
        foreach (var e in r.events)
        {
            if (e.to == ModuleState.Destroyed) { anyDead = true; if (r.mods[e.idx].Type == ModuleType.Ammo) ammo = true; }
            if (e.to == ModuleState.Damaged) anyHurt = true;
        }
        bool crewAlive = false, hasCrew = false;
        for (int i = 0; i < r.mods.Count; i++)
        {
            if (!IsCrew(r.mods[i])) continue;
            hasCrew = true;
            var final = r.initState[i];
            foreach (var e in r.events) if (e.idx == i) final = e.to;
            if (final != ModuleState.Destroyed) crewAlive = true;
        }

        kill = r.destroyed;
        if (r.destroyed)
            return ammo ? "격파  —  탄약고 유폭" : (hasCrew && !crewAlive) ? "격파  —  승무원 전멸" : "격파";
        if (anyDead) return "관통  —  부품 파괴";
        if (anyHurt) return "관통  —  피해 발생";
        return "관통  —  유효 피해 없음";
    }

    /// <summary>"Front_Upper_Hull" → "차체 전면 상부"</summary>
    private static string ZoneKo(string zone)
    {
        if (string.IsNullOrEmpty(zone)) return "장갑";
        switch (zone)
        {
            case "Front_Driver_Hatch":     return "차체 전면 · 조종수 해치";
            case "Front_Machine_Gun_Hole": return "차체 전면 · 기관총 마운트";
            case "Lower_Hull":             return "차체 하면";
            case "Upper_Hull":             return "차체 상면";
            case "Upper_Turret":           return "포탑 상면";
        }
        string part = zone.Contains("Turret") ? "포탑" : zone.Contains("Hull") ? "차체" : "";
        string face = zone.Contains("Front") ? "전면" : zone.Contains("Rear") ? "후면"
                    : zone.Contains("Left") ? "좌측면" : zone.Contains("Right") ? "우측면" : "";
        string level = zone.Contains("Upper") ? "상부" : zone.Contains("Middle") ? "중앙" : zone.Contains("Lower") ? "하부" : "";
        if (zone.Contains("Front") && zone.Contains("Left"))  level += "(좌)";
        if (zone.Contains("Front") && zone.Contains("Right")) level += "(우)";
        string s = $"{part} {face} {level}".Trim();
        while (s.Contains("  ")) s = s.Replace("  ", " ");
        return string.IsNullOrEmpty(s) ? zone : s;
    }

    private void OnDestroy()
    {
        if (_rec != null && _rec.unsubscribe != null) { _rec.unsubscribe(); _rec = null; }
        _fragActive = false;
        ClearStage();
        if (_rt != null) { _rt.Release(); Destroy(_rt); }
        if (_ghostMat != null) Destroy(_ghostMat);
        if (_lineMat != null) Destroy(_lineMat);
        if (_inst == this) _inst = null;
    }
}
