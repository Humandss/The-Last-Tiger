using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 1인칭 전차장 몸: 큐폴라에 선 전차장 모델(타이틀과 같은 약모 병사)을 카메라(눈) 위치에 맞춰 세운다.
///  - 머리는 숨김 (카메라가 곧 눈). 몸은 시선 방향으로 돌고, 다리는 포탑 안에 가려진다.
///  - 평소: 양팔을 해치 테두리에 걸침 → 아래를 내려다보면 내 팔·가슴이 보임
///  - 우클릭 확대: 양손을 쌍안경 잡는 위치(눈앞)로 올림 (카메라 가까운 면 안쪽이라 확대 화면은 가리지 않음)
/// 모델은 Resources/Title/CommanderFP (약모 병사 Wehrmacht_C 프리팹 사본)을 쓴다. GameFlowBootstrap이 게임 씬에서 자동으로 만든다.
/// </summary>
[DefaultExecutionOrder(10000)]   // 카메라·흔들림이 다 움직인 뒤 맞춘다
public class FirstPersonCommanderBody : MonoBehaviour
{
    [Header("배치")]
    [SerializeField] private float eyeBehindCamera = 0.10f;   // 눈(숨긴 머리)을 카메라보다 살짝 뒤로 → 목 단면이 안 보이게
    [SerializeField] private float tint = 0.85f;

    [Header("팔 — 해치 테두리")]
    [SerializeField] private float rimForward = 0.36f;
    [SerializeField] private float rimSide = 0.27f;
    [SerializeField] private float rimDown = 0.22f;

    [Header("팔 — 쌍안경")]
    [SerializeField] private float binoForward = 0.16f;
    [SerializeField] private float binoSide = 0.07f;
    [SerializeField] private float raiseTime = 0.55f;    // 쌍안경을 가슴에서 눈까지 들어 올리는 시간
    [SerializeField] private float lowerTime = 0.4f;

    /// <summary>쌍안경이 눈에 닿았음 (CameraController가 이때 확대 화면을 켬). 1인칭 몸이 없거나 숨었으면 늘 참</summary>
    public static bool BinocularsAtEyes => _inst == null || !_inst._built || _inst._hiddenNow || _inst._raise >= 0.92f;
    private static FirstPersonCommanderBody _inst;
    private bool _hiddenNow;
    private Transform _bino;

    private static readonly string[] WeaponMeshes =
        { "Flammenwerfer", "K98", "Luger_P08", "MG42", "MP40", "Panzerfaust_launcher", "PanzerSchreck", "STG44" };

    private class ArmRig
    {
        public Transform upper, fore, hand;
        public Quaternion upperRest, foreRest;
        public float side;
    }

    private CameraController _cc;
    private GunnerController _gunner;
    private Transform _root, _chest;
    private ArmRig _armL, _armR;
    private Vector3 _eyeLocal;
    private Vector3 _lastFwd = Vector3.forward;
    private float _raise;
    private bool _built, _failed;
    private readonly System.Collections.Generic.List<Material> _mats = new System.Collections.Generic.List<Material>();

    /// <summary>컷씬 동안 1인칭 몸을 숨김 (시작 컷씬에서 3인칭 전차장이 대신 보임)</summary>
    public static bool HiddenByCutscene;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { HiddenByCutscene = false; _inst = null; }

    private void Awake() { _inst = this; }

    private void LateUpdate()
    {
        if (_failed) return;
        if (!_built) { TryBuild(); if (!_built) return; }
        bool hidden = HiddenByCutscene || CommanderHatch.Inside01 > 0.6f;   // 해치 안으로 들어가면 몸은 안 보임 (관측창 화면)
        if (_root != null && _root.gameObject.activeSelf == hidden) _root.gameObject.SetActive(!hidden);
        _hiddenNow = hidden;
        if (hidden) { _raise = _cc != null && _cc.IsZooming ? 1f : 0f; return; }
        if (_root == null || _cc == null || _cc.Cam == null) return;

        Transform cam = _cc.Cam.transform;
        Transform turret = _gunner != null ? _gunner.TurretTransform : null;
        Vector3 up = turret != null ? turret.up : Vector3.up;

        Vector3 fwd = Vector3.ProjectOnPlane(cam.forward, up);
        if (fwd.sqrMagnitude < 1e-4f) fwd = _lastFwd; else fwd.Normalize();
        _lastFwd = fwd;

        // 몸 방향·위치: 숨긴 머리의 눈 위치가 카메라 바로 뒤에 오게
        _root.rotation = Quaternion.LookRotation(fwd, up);
        Vector3 eyeWant = cam.position - fwd * eyeBehindCamera;
        _root.position += eyeWant - _root.TransformPoint(_eyeLocal);

        // 쌍안경 들기·내리기: 0~0.35 두 손이 테두리에서 가슴의 쌍안경으로, 0.35~1 쌍안경을 눈까지 들어 올림
        // 내릴 때는 거꾸로 (확대 화면은 우클릭하자마자 꺼지고, 쌍안경이 내려가는 게 보임)
        bool want = _cc.IsZooming;
        _raise = Mathf.MoveTowards(_raise, want ? 1f : 0f, Time.deltaTime / Mathf.Max(0.05f, want ? raiseTime : lowerTime));
        float grab = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_raise / 0.35f));
        float lift = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((_raise - 0.35f) / 0.65f));

        Vector3 right = Vector3.Cross(up, fwd);
        Vector3 eye = _root.TransformPoint(_eyeLocal);
        Vector3 camFwd = cam.forward;

        // 쌍안경 자리: 가슴에 끈으로 걸려 앞쪽 아래를 향함 ↔ 눈앞 (시선 방향)
        Vector3 chestPos = _chest.position + fwd * 0.17f - up * 0.10f;
        Quaternion chestRot = Quaternion.LookRotation(Vector3.Slerp(fwd, -up, 0.65f), fwd);
        Vector3 eyePos = eye + camFwd * binoForward - up * 0.01f;
        Quaternion eyeRot = Quaternion.LookRotation(camFwd, up);
        // 들어 올리는 길: 몸 앞으로 살짝 내밀었다가 눈으로
        Vector3 binoPos = Vector3.Lerp(chestPos, eyePos, lift) + fwd * (Mathf.Sin(lift * Mathf.PI) * 0.06f);
        Quaternion binoRot = Quaternion.Slerp(chestRot, eyeRot, Mathf.SmoothStep(0f, 1f, lift));
        if (_bino != null)
        {
            _bino.SetPositionAndRotation(binoPos, binoRot);
            bool showBino = _raise < 0.95f;   // 눈에 닿으면 숨김 (그다음은 쌍안경 확대 화면)
            if (_bino.gameObject.activeSelf != showBino) _bino.gameObject.SetActive(showBino);
        }

        foreach (var arm in new[] { _armL, _armR })
        {
            if (arm == null) continue;
            Vector3 rim  = _chest.position + fwd * rimForward + right * arm.side * rimSide - up * rimDown;
            Vector3 grip = binoPos + binoRot * new Vector3(arm.side * binoSide, -0.015f, -0.02f);   // 쌍안경 양옆을 쥠
            Vector3 poleDown  = -up * 1.0f + right * arm.side * 0.45f + fwd * 0.1f;   // 테두리에 걸칠 때: 팔꿈치 아래·바깥
            Vector3 poleRaise = right * arm.side * 1.0f - up * 0.4f;                  // 쌍안경 들 때: 팔꿈치 옆
            Vector3 pole = Vector3.Lerp(Vector3.Lerp(poleDown, poleRaise, 0.4f * grab), poleRaise, lift);
            PoseArm(arm, Vector3.Lerp(rim, grip, grab), pole);
        }
    }

    /// <summary>쌍안경 (6x30 군용 쌍안경 느낌: 두 통 + 가운데 다리 + 고무 눈받이 + 대물렌즈 테 + 초점 바퀴)</summary>
    private Transform BuildBinoculars()
    {
        var root = new GameObject("FP_Binoculars").transform;
        root.SetParent(_root, false);
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        Material body = null, rubber = null, glass = null;
        if (lit != null)
        {
            body = new Material(lit); body.SetColor("_BaseColor", new Color(0.09f, 0.09f, 0.08f)); body.SetFloat("_Smoothness", 0.35f); _mats.Add(body);
            rubber = new Material(lit); rubber.SetColor("_BaseColor", new Color(0.03f, 0.03f, 0.03f)); rubber.SetFloat("_Smoothness", 0.1f); _mats.Add(rubber);
            glass = new Material(lit); glass.SetColor("_BaseColor", new Color(0.12f, 0.16f, 0.2f)); glass.SetFloat("_Smoothness", 0.95f); glass.SetFloat("_Metallic", 0.5f); _mats.Add(glass);
        }
        void Part(PrimitiveType t, Vector3 pos, Vector3 euler, Vector3 scale, Material m)
        {
            var p = GameObject.CreatePrimitive(t);
            Destroy(p.GetComponent<Collider>());
            p.transform.SetParent(root, false);
            p.transform.localPosition = pos;
            p.transform.localRotation = Quaternion.Euler(euler);
            p.transform.localScale = scale;
            var r = p.GetComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            if (m != null) r.sharedMaterial = m;
        }
        foreach (float x in new[] { -0.034f, 0.034f })
        {
            Part(PrimitiveType.Cylinder, new Vector3(x, 0f, 0.01f), new Vector3(90f, 0f, 0f), new Vector3(0.042f, 0.055f, 0.042f), body);
            Part(PrimitiveType.Cylinder, new Vector3(x, 0f, 0.07f), new Vector3(90f, 0f, 0f), new Vector3(0.048f, 0.008f, 0.048f), body);
            Part(PrimitiveType.Cylinder, new Vector3(x, 0f, 0.079f), new Vector3(90f, 0f, 0f), new Vector3(0.036f, 0.002f, 0.036f), glass);
            Part(PrimitiveType.Cylinder, new Vector3(x, 0f, -0.055f), new Vector3(90f, 0f, 0f), new Vector3(0.034f, 0.012f, 0.034f), rubber);
            Part(PrimitiveType.Cube, new Vector3(x * 1.25f, -0.004f, -0.025f), Vector3.zero, new Vector3(0.012f, 0.03f, 0.04f), body);
        }
        Part(PrimitiveType.Cube, new Vector3(0f, 0.008f, -0.01f), Vector3.zero, new Vector3(0.03f, 0.016f, 0.05f), body);
        Part(PrimitiveType.Cylinder, new Vector3(0f, 0.018f, -0.03f), new Vector3(90f, 0f, 0f), new Vector3(0.018f, 0.008f, 0.018f), rubber);
        return root;
    }

    // ── 만들기 ──────────────────────────────────────────
    private void TryBuild()
    {
        _cc = CameraController.cameraInstance != null ? CameraController.cameraInstance : FindAnyObjectByType<CameraController>();
        if (_cc == null || _cc.Cam == null) return;
        _gunner = FindAnyObjectByType<GunnerController>();

        // 병사 모델만 가볍게 불러옴 (타이틀 무대 설정을 불러오면 나무·잔해까지 메모리에 올라옴)
        GameObject prefab = Resources.Load<GameObject>("Title/CommanderFP");
        if (prefab == null)
        {
            var cfg = Resources.Load<TitleStageConfig>("Title/TitleStage");
            prefab = cfg != null ? cfg.commanderPrefab : null;
        }
        if (prefab == null)
        {
            Debug.LogWarning("[FirstPersonCommanderBody] 전차장 모델(Resources/Title/CommanderFP)이 없어 1인칭 몸을 만들지 않습니다.");
            _failed = true;
            return;
        }

        var go = Instantiate(prefab);
        go.name = "FirstPersonCommander";
        _root = go.transform;
        _root.SetParent(transform, true);

        foreach (var an in go.GetComponentsInChildren<Animator>(true)) an.enabled = false;
        foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);              // 조준 레이·포탄과 안 부딪히게
        foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true)) Destroy(rb);

        var lit = Shader.Find("Universal Render Pipeline/Lit");
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            if (System.Array.IndexOf(WeaponMeshes, r.name) >= 0 || r.name == "Hat" || r.name == "Helmet") { r.enabled = false; continue; }
            if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
            r.shadowCastingMode = ShadowCastingMode.Off;   // 머리 없는 그림자가 안 생기게
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
                if (mats[i] != null && lit != null && !mats[i].shader.name.StartsWith("Universal Render Pipeline"))
                    mats[i] = ToUrp(mats[i], lit);
            r.sharedMaterials = mats;
        }
        CommanderOutfit.Apply(go, castShadows: false);   // 가죽 재킷·장갑, 후두 마이크·훈장 (모자·헤드셋은 머리와 함께 숨음)

        _chest = FindExact(_root, "Bone.002");
        Transform head = FindExact(_root, "Bone.025") ?? FindExact(_root, "Bone.024");
        if (_chest == null || head == null)
        {
            Debug.LogWarning("[FirstPersonCommanderBody] 병사 모델 뼈(Bone.002 / Bone.025)를 찾지 못했습니다.");
            Destroy(go); _failed = true; return;
        }

        _root.rotation = Quaternion.identity;
        _eyeLocal = _root.InverseTransformPoint(head.position + _root.up * 0.07f + _root.forward * 0.09f);
        head.localScale = Vector3.one * 0.001f;   // 머리 숨김 (카메라가 눈)

        var a = MakeArm("Bone.004", "Bone.006", "Bone.008");
        var b = MakeArm("Bone.005", "Bone.007", "Bone.009");
        if (a != null && b != null) { if (a.side > 0f) { _armR = a; _armL = b; } else { _armR = b; _armL = a; } }

        _bino = BuildBinoculars();
        _built = true;
    }

    private ArmRig MakeArm(string upper, string fore, string hand)
    {
        var arm = new ArmRig { upper = FindExact(_root, upper), fore = FindExact(_root, fore), hand = FindExact(_root, hand) };
        if (arm.upper == null || arm.fore == null || arm.hand == null) return null;
        arm.upperRest = arm.upper.localRotation;
        arm.foreRest = arm.fore.localRotation;
        arm.side = Mathf.Sign(Vector3.Dot(arm.upper.position - _chest.position, _root.right));
        return arm;
    }

    /// <summary>두 뼈 IK: 원래 자세에서 시작해 손목이 target에 오도록 위팔·아래팔 회전 (TitleStage3D와 같은 방식)</summary>
    private static void PoseArm(ArmRig arm, Vector3 target, Vector3 poleDir)
    {
        arm.upper.localRotation = arm.upperRest;
        arm.fore.localRotation = arm.foreRest;

        Vector3 S = arm.upper.position, E = arm.fore.position, W = arm.hand.position;
        float L1 = (E - S).magnitude, L2 = (W - E).magnitude;
        Vector3 toT = target - S;
        float d = Mathf.Clamp(toT.magnitude, 0.05f, L1 + L2 - 0.001f);
        Vector3 dir = toT.normalized;
        float a = (L1 * L1 + d * d - L2 * L2) / (2f * d);
        float h = Mathf.Sqrt(Mathf.Max(0f, L1 * L1 - a * a));
        Vector3 pole = Vector3.ProjectOnPlane(poleDir, dir).normalized;
        Vector3 elbow = S + dir * a + pole * h;

        arm.upper.rotation = Quaternion.FromToRotation(E - S, elbow - S) * arm.upper.rotation;
        E = arm.fore.position; W = arm.hand.position;
        Vector3 T = S + dir * d;
        arm.fore.rotation = Quaternion.FromToRotation(W - E, T - E) * arm.fore.rotation;
    }

    private Material ToUrp(Material src, Shader lit)
    {
        var m = new Material(lit) { name = src.name + "_FP" };
        if (src.HasProperty("_MainTex") && src.mainTexture != null) m.SetTexture("_BaseMap", src.mainTexture);
        if (src.HasProperty("_BumpMap") && src.GetTexture("_BumpMap") != null)
        {
            m.SetTexture("_BumpMap", src.GetTexture("_BumpMap"));
            m.EnableKeyword("_NORMALMAP");
        }
        Color c = src.HasProperty("_Color") ? src.color : Color.white;
        m.SetColor("_BaseColor", c * tint);
        m.SetFloat("_Smoothness", 0.15f);
        m.SetFloat("_Metallic", 0f);
        _mats.Add(m);
        return m;
    }

    private static Transform FindExact(Transform root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }

    private void OnDestroy()
    {
        foreach (var m in _mats) if (m != null) Destroy(m);
    }
}
