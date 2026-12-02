using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 포탑 내부(TigerInteriorView)의 승무원: 포수와 장전수. 병사 모델(Resources/Title/CommanderFP)에
/// 승무원 차림(검은 전차복·약모·헤드셋·후두 마이크, CommanderOutfit crew 모드)을 입히고 뼈를 직접 움직여 자세를 잡음.
///  - 포수: 포 왼쪽 자리에 앉아 몸을 숙여 조준경에 눈을 댐. 오른손 고저 핸들, 왼손 선회 핸들, 발은 선회 발판
///  - 장전수: 포 오른쪽에 서 있음. 장전 중(LoaderController 진행도)에는
///      ① 몸을 돌려 숙이며 옆 탄약고의 탄을 집음 → ② 가슴께로 들어 올리며 포미 쪽으로 돌아섬
///      → ③ 탄을 포미에 밀어 넣음 → ④ 쐐기식 폐쇄기가 올라가 닫힘 (철컥), 손을 뗌
///  - 발사: 포미 고리·폐쇄기·포신 뿌리가 0.05초 만에 약 55cm 뒤로 밀렸다가(주퇴) 0.6초에 걸쳐 돌아옴(복좌).
///    돌아오는 끝에 폐쇄기가 저절로 아래로 열리며 빈 탄피가 튀어나와 방호틀 아래 탄피 자루로 떨어짐 (88mm 반자동 폐쇄기)
///  - 승무원이 전사하면 축 처진 자세
/// 모두 내부 레이어(30)라 해치 안에서만 보임.
/// </summary>
public class TigerInteriorCrew : MonoBehaviour
{
    private class Arm { public Transform up, lo, end; public Quaternion upRest, loRest; public float side; }

    private class Body
    {
        public Transform root, hips, spine, neck;
        public Quaternion spineRest, neckRest;
        public Arm armL, armR, legL, legR;
        public ModuleDamageController module;
        public ModuleType type;
        public float hipsH, headH;   // 서 있을 때 엉덩이·정수리 높이 (발바닥 기준, 모델에서 잼)
    }

    private Transform _turret, _gunPitch, _hullAnchor, _wedge, _recoil, _shell, _container, _case, _shellAP, _shellHE;
    private const float RecoilLength = 0.55f, RecoilIn = 0.07f, RecoilOut = 0.7f;   // 실제보다 아주 조금 느리게 (눈에 보이게)
    private float _fireTime = -10f;
    private bool _prevLoaded = true, _firePrimed;
    private Vector3 _caseVel;
    private float _caseT = -1f;
    private Vector3 _gunnerSeat, _elevWheel, _travWheel, _loaderStand;   // 포탑 좌표
    private float _floorY, _roofIn, _breechBack;   // _breechBack: 포미가 포이보다 뒤로 빠진 거리
    private readonly List<Vector3> _binPoints = new List<Vector3>();      // 차체 기준점 좌표 (탄약고 맨 윗줄 탄 가운데)
    private Body _gunner, _loader;
    private float _loaderFall;   // 장전수 쓰러짐 0~1 (죽으면 천천히 주저앉음, 수리로 살아나면 다시 일어남)
    private LoaderController _loaderCtl;
    private float _wedgeOpen = 1f, _breath;
    private readonly List<Material> _mats = new List<Material>();

    public void Init(Transform turret, Transform gunPitch, Transform hullAnchor, Transform wedge, Transform recoil, Transform container,
                     Vector3 gunnerSeat, Vector3 elevWheel, Vector3 travWheel, Vector3 loaderStand, float floorY, float roofIn, float breechBack, List<Vector3> binPoints, Material shellCase, Material shellHead, Material shellTip, Material apHead, Material apTip)
    {
        _turret = turret; _gunPitch = gunPitch; _hullAnchor = hullAnchor; _wedge = wedge; _recoil = recoil; _container = container;
        _gunnerSeat = gunnerSeat; _elevWheel = elevWheel; _travWheel = travWheel; _loaderStand = loaderStand; _floorY = floorY; _roofIn = roofIn; _breechBack = breechBack;
        _binPoints.AddRange(binPoints);
        _gunner = Spawn("InteriorGunner", ModuleType.Gunner);
        _loader = Spawn("InteriorLoader", ModuleType.Loader);
        _shellHE = BuildShell(shellCase, shellHead, shellTip);   // 고폭탄: 노란 탄두 + 쇠색 신관
        _shellAP = BuildShell(shellCase, apHead, apTip);         // 철갑탄: 검은 탄두 + 흰 끝
        _shell = _shellHE;
        _case = BuildCase(shellCase);
        foreach (var lc in FindObjectsByType<LoaderController>(FindObjectsSortMode.None)) if (!lc.IsAI) { _loaderCtl = lc; break; }
    }

    private void OnDestroy()
    {
        foreach (var m in _mats) if (m != null) Destroy(m);
    }

    // ── 승무원 만들기 ─────────────────────────────────
    private Body Spawn(string name, ModuleType type)
    {
        var prefab = Resources.Load<GameObject>("Title/CommanderFP");
        if (prefab == null) return null;
        var go = Instantiate(prefab);
        go.name = name;
        foreach (var an in go.GetComponentsInChildren<Animator>(true)) an.enabled = false;
        foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
        foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true)) Destroy(rb);
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        string[] weapons = { "Flammenwerfer", "K98", "Luger_P08", "MG42", "MP40", "Panzerfaust_launcher", "PanzerSchreck", "STG44", "Helmet" };
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            if (System.Array.IndexOf(weapons, r.name) >= 0) { r.enabled = false; continue; }
            if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
                if (mats[i] != null && lit != null && !mats[i].shader.name.StartsWith("Universal Render Pipeline"))
                {
                    var m = new Material(lit) { name = mats[i].name + "_Crew" };
                    if (mats[i].HasProperty("_MainTex") && mats[i].mainTexture != null) m.SetTexture("_BaseMap", mats[i].mainTexture);
                    m.SetColor("_BaseColor", (mats[i].HasProperty("_Color") ? mats[i].color : Color.white) * 0.9f);
                    m.SetFloat("_Smoothness", 0.15f);
                    _mats.Add(m);
                    mats[i] = m;
                }
            r.sharedMaterials = mats;
        }
        CommanderOutfit.Apply(go, castShadows: false, crew: true);   // 검은 전차복·약모·헤드셋·후두 마이크
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = TigerInteriorView.Layer;

        var root = go.transform;
        root.SetParent(_container, true);
        var b = new Body { type = type, root = root, hips = Find(root, "Bone"), spine = Find(root, "Bone.001"), neck = Find(root, "Bone.024") };
        if (b.hips == null || b.spine == null) { Destroy(go); return null; }
        b.spineRest = b.spine.localRotation;
        if (b.neck != null) b.neckRest = b.neck.localRotation;
        root.rotation = Quaternion.identity;
        Transform head = Find(root, "Bone.025") ?? b.neck;
        b.hipsH = Vector3.Dot(b.hips.position - root.position, root.up);
        b.headH = head != null ? Vector3.Dot(head.position - root.position, root.up) + 0.14f : b.hipsH * 1.9f;
        Transform chest = Find(root, "Bone.002") ?? b.spine;
        var a1 = MakeArm(root, chest, "Bone.004", "Bone.006", "Bone.008");
        var a2 = MakeArm(root, chest, "Bone.005", "Bone.007", "Bone.009");
        if (a1 != null && a2 != null) { if (a1.side > 0f) { b.armR = a1; b.armL = a2; } else { b.armR = a2; b.armL = a1; } }
        var l1 = MakeArm(root, b.hips, "Bone.016", "Bone.018", "Bone.020");
        var l2 = MakeArm(root, b.hips, "Bone.017", "Bone.019", "Bone.021");
        if (l1 != null && l2 != null) { if (l1.side > 0f) { b.legR = l1; b.legL = l2; } else { b.legR = l2; b.legL = l1; } }
        var player = GameObject.FindWithTag("Player");
        if (player != null)
            foreach (var m in player.GetComponentsInChildren<ModuleDamageController>(true))
                if (m.Type == type) { b.module = m; break; }
        return b;
    }

    private static Arm MakeArm(Transform root, Transform center, string up, string lo, string end)
    {
        var a = new Arm { up = Find(root, up), lo = Find(root, lo), end = Find(root, end) };
        if (a.up == null || a.lo == null || a.end == null) return null;
        a.upRest = a.up.localRotation; a.loRest = a.lo.localRotation;
        a.side = Mathf.Sign(Vector3.Dot(a.up.position - center.position, root.right));
        return a;
    }

    private static Transform Find(Transform root, string n)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == n) return t;
        return null;
    }

    /// <summary>들고 다니는 88mm 탄 (회녹색 강철 탄피 + 구리 탄대 + 탄두 + 신관), 길이 0.93m, +z = 탄두</summary>
    private Transform BuildShell(Material caseM, Material headM, Material tipM)
    {
        var go = new GameObject("LoaderShell");
        go.layer = TigerInteriorView.Layer;
        go.transform.SetParent(_container, false);
        void Part(Vector3 c, float r, float len, float r2, Material m)
        {
            var p = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(p.GetComponent<Collider>());
            p.layer = TigerInteriorView.Layer;
            p.transform.SetParent(go.transform, false);
            p.transform.localPosition = c;
            p.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            p.transform.localScale = new Vector3(r * 2f, len * 0.5f, r * 2f);
            var mr = p.GetComponent<MeshRenderer>();
            mr.sharedMaterial = m;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        Part(new Vector3(0f, 0f, -0.18f), 0.046f, 0.57f, 0.046f, caseM);
        Part(new Vector3(0f, 0f, -0.47f), 0.05f, 0.012f, 0.05f, caseM);
        Part(new Vector3(0f, 0f, 0.14f), 0.045f, 0.06f, 0.045f, headM);
        Part(new Vector3(0f, 0f, 0.27f), 0.04f, 0.2f, 0.04f, headM);
        Part(new Vector3(0f, 0f, 0.41f), 0.024f, 0.08f, 0.024f, tipM);
        go.SetActive(false);
        return go.transform;
    }

    /// <summary>빈 탄피 (탄두 없이 탄피만)</summary>
    private Transform BuildCase(Material caseM)
    {
        var go = new GameObject("SpentCase");
        go.layer = TigerInteriorView.Layer;
        go.transform.SetParent(_container, false);
        foreach (var (z, r, len) in new[] { (0f, 0.046f, 0.57f), (-0.29f, 0.05f, 0.012f), (0.31f, 0.04f, 0.05f) })
        {
            var p = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(p.GetComponent<Collider>());
            p.layer = TigerInteriorView.Layer;
            p.transform.SetParent(go.transform, false);
            p.transform.localPosition = new Vector3(0f, 0f, z);
            p.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            p.transform.localScale = new Vector3(r * 2f, len * 0.5f, r * 2f);
            var mr = p.GetComponent<MeshRenderer>();
            mr.sharedMaterial = caseM;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        go.SetActive(false);
        return go.transform;
    }

    // ── 화약 연기: 폐쇄기가 열리며 탄피가 튀어나올 때 포미에서 뿜어져 천장으로 퍼지고, 환풍기로 몇 초에 걸쳐 빠짐 ─────
    private ParticleSystem _smoke;

    private void PuffSmoke(Vector3 at, Vector3 dir)
    {
        if (_smoke == null) _smoke = BuildSmoke();
        if (_smoke == null) return;
        _smoke.transform.SetPositionAndRotation(at, Quaternion.LookRotation(dir));
        _smoke.Emit(26);
    }

    private ParticleSystem BuildSmoke()
    {
        var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null) return null;
        // 부드러운 둥근 연기 텍스처
        const int N = 64;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                a = a * a * (0.75f + 0.25f * Mathf.PerlinNoise(x * 0.15f, y * 0.15f));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        tex.Apply();
        var mat = new Material(sh) { name = "InteriorGunSmoke" };
        mat.SetTexture("_BaseMap", tex);
        mat.SetColor("_BaseColor", new Color(0.62f, 0.6f, 0.55f, 0.55f));
        mat.SetFloat("_Surface", 1f);                 // 반투명
        mat.SetFloat("_Blend", 0f);
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        _mats.Add(mat);

        var go = new GameObject("InteriorGunSmoke");
        go.layer = TigerInteriorView.Layer;
        go.transform.SetParent(_container, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 7f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = -0.012f;                // 더운 연기는 천장으로 올라감
        main.maxParticles = 120;
        var em = ps.emission; em.enabled = false;
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 35f; shape.radius = 0.06f;
        var vel = ps.limitVelocityOverLifetime; vel.enabled = true; vel.limit = 0.35f; vel.dampen = 0.15f;
        var size = ps.sizeOverLifetime; size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 3.2f));   // 퍼지며 커짐
        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(new Color(0.7f, 0.66f, 0.58f), 0f), new GradientColorKey(new Color(0.55f, 0.55f, 0.55f), 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.5f, 0.08f), new GradientAlphaKey(0.25f, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }

    // ── 발사: 주퇴·복좌, 폐쇄기 자동 열림, 탄피 배출 ─────────────
    private void UpdateRecoil()
    {
        float t = Time.time - _fireTime, back = 0f;
        if (t < RecoilIn) back = Mathf.Sin(t / RecoilIn * Mathf.PI * 0.5f);
        else if (t < RecoilIn + RecoilOut) { float u = (t - RecoilIn) / RecoilOut; back = (1f - u) * (1f - u); }   // 복좌: 처음엔 빠르게, 끝에서 부드럽게 멈춤
        if (_recoil != null) _recoil.localPosition = new Vector3(0f, 0f, -RecoilLength * back);

        // 복좌가 거의 끝날 때 폐쇄기가 열리며 탄피가 튀어나옴
        if (_caseT < 0f && t > RecoilIn + RecoilOut * 0.75f && t < RecoilIn + RecoilOut + 0.2f && _case != null && _gunPitch != null)
        {
            _caseT = 0f;
            _case.SetPositionAndRotation(_gunPitch.TransformPoint(new Vector3(0f, 0.02f, -0.1f - _breechBack)), Quaternion.LookRotation(_gunPitch.forward, _gunPitch.up));
            _caseVel = -_gunPitch.forward * 3.2f + _gunPitch.up * 0.4f;
            _case.gameObject.SetActive(true);
            PuffSmoke(_gunPitch.TransformPoint(new Vector3(0f, 0.02f, -0.3f - _breechBack)), -_gunPitch.forward);
        }
        if (_caseT >= 0f && _case != null)
        {
            _caseT += Time.deltaTime;
            _caseVel += Physics.gravity * Time.deltaTime;
            _case.position += _caseVel * Time.deltaTime;
            _case.rotation = Quaternion.AngleAxis(140f * Time.deltaTime, _gunPitch.right) * _case.rotation;   // 떨어지며 뒤로 기울어짐
            // 탄피 자루 깊이(방호틀 아래)까지 떨어지면 자루 속으로 사라짐
            float depth = Vector3.Dot(_case.position - _gunPitch.position, _gunPitch.up);
            if (depth < -0.42f || _caseT > 0.9f) { _case.gameObject.SetActive(false); _caseT = -1f; _fireTime = -10f; }
        }
    }

    // 발사 감지는 내부가 안 보일 때(해치 밖·큐폴라)도 늘 함.
    // 예전엔 내부가 보일 때만 감지해서, 처음 들어가거나 밖에서 쏜 뒤 들어가면 "장전돼 있었다가 비었다"로 읽혀
    // 들어가자마자 포미가 뒤로 밀리고 연기·탄피가 나왔음. 첫 프레임은 현재 상태만 기억함
    private void Update()
    {
        bool loaded = _loaderCtl == null || _loaderCtl.GetIsLoaded();
        bool loading = _loaderCtl != null && _loaderCtl.GetIsLoading();
        if (_firePrimed && _prevLoaded && !loaded && !loading)   // 장전돼 있다가 빈 약실 = 방금 쐈음
        {
            _fireTime = Time.time;
            TigerInteriorView.Jolt();   // 포탑 안 전체가 반동으로 덜컥
        }
        _prevLoaded = loaded;
        _firePrimed = true;
    }

    // ── 매 프레임 자세 ─────────────────────────────────
    private void LateUpdate()
    {
        if (_turret == null || _container == null || !_container.gameObject.activeInHierarchy) return;
        _breath += Time.deltaTime;
        UpdateRecoil();
        PoseGunner();
        PoseLoader();
    }

    private static bool Dead(Body b)
    {
        if (b.module == null && Time.frameCount % 30 == 0)   // 처음 만들 때 내 전차(Player 태그)를 못 찾았으면 다시 찾음
        {
            var player = GameObject.FindWithTag("Player");
            if (player != null)
                foreach (var m in player.GetComponentsInChildren<ModuleDamageController>(true))
                    if (m.Type == b.type) { b.module = m; break; }
        }
        return b.module != null && b.module.State == ModuleState.Destroyed;
    }

    private void Place(Body b, Vector3 hipsWorld, Quaternion facing)
    {
        b.root.rotation = facing;
        b.spine.localRotation = b.spineRest;
        if (b.neck != null) b.neck.localRotation = b.neckRest;
        b.root.position += hipsWorld - b.hips.position;
    }

    private void Lean(Body b, float deg, float neckDeg = 0f)
    {
        b.spine.Rotate(b.root.right, deg, Space.World);
        if (b.neck != null && neckDeg != 0f) b.neck.Rotate(b.root.right, neckDeg, Space.World);
    }

    private void PoseGunner()
    {
        var b = _gunner;
        if (b == null || _gunPitch == null) return;
        Vector3 up = _turret.up, fwd = _turret.forward, right = _turret.right;
        Vector3 seat = _turret.TransformPoint(_gunnerSeat);
        Place(b, seat + up * 0.1f, _turret.rotation);
        bool dead = Dead(b);
        // 조준경 접안부에 눈이 오도록 숙임 (포를 올리고 내리면 따라서 조금씩)
        Vector3 eyepiece = _gunPitch.TransformPoint(new Vector3(-0.28f, 0.07f, -0.5f - _breechBack));
        float lean = dead ? 48f : Mathf.Clamp(Vector3.Angle(up, Vector3.ProjectOnPlane(eyepiece - b.spine.position, right)) * 0.9f, 8f, 40f);
        Lean(b, lean + Mathf.Sin(_breath * 1.6f) * 0.6f, dead ? 35f : -lean * 0.45f);
        // 다리: 발은 바닥판 앞쪽 (선회 발판)
        Vector3 floor = _turret.TransformPoint(new Vector3(_gunnerSeat.x, _floorY, _gunnerSeat.z));
        foreach (var leg in new[] { b.legL, b.legR })
            if (leg != null) TwoBone(leg, floor + fwd * 0.42f + right * leg.side * 0.13f + up * 0.06f, fwd + up * 0.3f);
        if (dead)
        {
            foreach (var arm in new[] { b.armL, b.armR })
                if (arm != null) TwoBone(arm, seat + fwd * 0.25f + right * arm.side * 0.2f + up * 0.15f, -up + right * arm.side);
            return;
        }
        // 오른손 = 고저 핸들 손잡이, 왼손 = 선회 핸들
        Vector3 ew = _turret.TransformPoint(_elevWheel), tw = _turret.TransformPoint(_travWheel);
        if (b.armR != null) TwoBone(b.armR, ew + up * 0.12f + right * 0.03f, right * 0.6f - up * 0.6f);
        if (b.armL != null) TwoBone(b.armL, tw + up * 0.1f, -right * 0.6f - up * 0.6f);
    }

    private void PoseLoader()
    {
        var b = _loader;
        if (b == null || _gunPitch == null) return;
        Vector3 up = _turret.up;
        Vector3 stand = _turret.TransformPoint(_loaderStand);
        Vector3 breechRear = _gunPitch.TransformPoint(new Vector3(0f, 0f, -0.34f - _breechBack));   // 포신 축 높이 (약실 입구 가운데)
        Vector3 gunFwd = _gunPitch.forward;
        Vector3 toBreech = Vector3.ProjectOnPlane(breechRear - stand, up).normalized;
        if (toBreech.sqrMagnitude < 0.5f) toBreech = -_turret.right;

        bool loading = _loaderCtl != null && _loaderCtl.GetIsLoading();
        bool loaded = _loaderCtl == null || _loaderCtl.GetIsLoaded();
        float p = loading ? _loaderCtl.GetLoading01() : 0f;
        bool dead = Dead(b);

        // 폐쇄기: 쏜 뒤(빈 약실) 열림 → 탄을 다 밀어 넣는 순간 올라가 닫힘
        float sinceFire = Time.time - _fireTime;
        float wantOpen = loaded ? 0f : (loading && p > 0.86f ? 0f : (sinceFire < RecoilIn + RecoilOut * 0.75f ? 0f : 1f));   // 복좌가 끝날 즈음 저절로 열림
        _wedgeOpen = Mathf.MoveTowards(_wedgeOpen, wantOpen, Time.deltaTime * (wantOpen < _wedgeOpen ? 16f : 5f));   // 닫힐 땐 "철컥" 빠르게
        if (_wedge != null) _wedge.localPosition = new Vector3(0f, -0.3f * _wedgeOpen, 0f);   // 포미 고리(밀리는 덩어리) 기준. 약실 입구가 다 드러나게 30cm 내려감 (예전 13cm: 쐐기가 입구를 반쯤 가려 탄이 포미 위쪽에 꽂히는 것처럼 보였음)

        // 가장 가까운 탄약고의 탄 (차체에 고정 → 포탑을 돌리면 바뀜)
        Vector3 bin = stand + Vector3.ProjectOnPlane(_turret.right, up) * 0.5f - up * 0.4f;
        if (_hullAnchor != null && _binPoints.Count > 0)
        {
            float best = float.MaxValue;
            foreach (var lp in _binPoints)
            {
                Vector3 w = _hullAnchor.TransformPoint(lp);
                float d = (w - stand).sqrMagnitude;
                if (d < best) { best = d; bin = w; }
            }
        }
        Vector3 toBin = Vector3.ProjectOnPlane(bin - stand, up).normalized;

        // 단계: 0~0.3 숙여 집기, 0.3~0.6 들어 올려 돌아섬, 0.6~0.86 밀어 넣기, 0.86~1 폐쇄기 닫히고 손 뗌
        float pick = loading ? Smooth(p, 0.02f, 0.25f) : 0f;
        float lift = loading ? Smooth(p, 0.3f, 0.58f) : 0f;
        float ram = loading ? Smooth(p, 0.6f, 0.84f) : 0f;
        float release = loading ? Smooth(p, 0.86f, 0.98f) : 0f;
        float bend = pick * (1f - lift);
        Vector3 face = Vector3.Slerp(toBreech, toBin, bend).normalized;
        if (face.sqrMagnitude < 0.5f) face = toBreech;
        Quaternion facing = Quaternion.LookRotation(face, up);
        // 서 있는 엉덩이 높이: 머리가 천장(+여유 8cm)에 닿으면 그만큼 무릎을 굽힘. 숙일 때 더 낮아짐
        float room = (_roofIn - 0.08f) - _floorY;
        float stoop = Mathf.Max(0f, b.headH - room);
        float hipsH = b.hipsH - stoop - 0.25f * bend;
        // 죽으면: 무릎이 꺾이며 바닥에 털썩 주저앉고 상체·고개가 앞으로 푹 꺾임 (약 0.5초)
        _loaderFall = Mathf.MoveTowards(_loaderFall, dead ? 1f : 0f, Time.deltaTime * (dead ? 2.2f : 0.8f));
        float fall = _loaderFall * _loaderFall;   // 처음엔 천천히, 끝에 털썩
        Vector3 fwd0 = facing * Vector3.forward;
        Place(b, stand + up * Mathf.Lerp(hipsH, 0.2f, fall) - fwd0 * 0.12f * fall, facing);
        Vector3 fwd = fwd0, right = facing * Vector3.right;
        float aliveLean = 6f + 42f * bend + 12f * ram + Mathf.Sin(_breath * 1.3f) * 0.8f;
        Lean(b, Mathf.Lerp(aliveLean, 68f, fall), Mathf.Lerp(10f * bend, 42f, fall));

        foreach (var leg in new[] { b.legL, b.legR })
            if (leg != null)
            {
                Vector3 foot = stand + right * leg.side * 0.16f + fwd * (leg.side > 0 ? 0.08f : -0.05f) + up * 0.08f;
                Vector3 footDown = stand + right * leg.side * 0.22f + fwd * (leg.side > 0 ? 0.55f : 0.38f) + up * 0.06f;   // 바닥에 다리를 뻗음
                TwoBone(leg, Vector3.Lerp(foot, footDown, fall), fwd + up * Mathf.Lerp(0.2f, 1f, fall) + right * leg.side * 0.3f * fall);
            }

        // 탄 위치·방향
        Vector3 chest = b.spine.position + up * 0.25f + fwd * 0.35f;
        Quaternion shellAtBin = Quaternion.LookRotation(Vector3.ProjectOnPlane(_hullAnchor != null ? _hullAnchor.forward : fwd, up), up);
        Quaternion shellAligned = Quaternion.LookRotation(gunFwd, up);
        Vector3 behindBreech = breechRear - gunFwd * 0.5f;   // 탄 가운데가 여기면 탄두 끝이 약실 입구
        Vector3 inChamber = breechRear + gunFwd * 0.5f;
        Vector3 shellPos; Quaternion shellRot;
        if (ram > 0f) { shellPos = Vector3.Lerp(behindBreech, inChamber, ram); shellRot = shellAligned; }
        else
        {
            Vector3 carry = Vector3.Lerp(chest, behindBreech, Smooth(lift, 0.55f, 1f));
            shellPos = Vector3.Lerp(bin, carry, lift);
            shellRot = Quaternion.Slerp(shellAtBin, shellAligned, lift);
        }
        bool showShell = loading && !dead && pick > 0.95f && p < 0.875f;   // 다 밀어 넣으면 포미 속으로
        // 장전 중인 탄 종류에 맞는 탄을 듦 (철갑탄 = 검정, 고폭탄 = 노랑)
        var want = _loaderCtl != null && _loaderCtl.LoadingAmmoType == AmmoType.HE ? _shellHE : _shellAP;
        if (want != null && want != _shell) { if (_shell != null) _shell.gameObject.SetActive(false); _shell = want; }
        if (_shell.gameObject.activeSelf != showShell) _shell.gameObject.SetActive(showShell);
        if (showShell) _shell.SetPositionAndRotation(shellPos, shellRot);

        // 손:
        //  집기~들어 올리기: 두 손으로 탄 아래를 받침 (왼손 = 뒤쪽 탄피, 오른손 = 앞쪽 탄두 쪽)
        //  밀어 넣기: 오른손은 먼저 떼고, 왼손은 주먹을 쥐어 탄피 바닥으로 옮겨 끝까지 밀어 넣음
        //  폐쇄기가 닫히는 순간(진행 86%~): 손가락이 끼지 않게 왼손을 홱 빼냄
        Vector3 restL = b.spine.position + fwd * 0.22f - right * 0.2f - up * 0.05f;
        Vector3 restR = b.spine.position + fwd * 0.22f + right * 0.2f - up * 0.05f;
        if (fall > 0f)   // 팔은 축 늘어져 손등이 바닥에 닿음
        {
            restL = Vector3.Lerp(restL, stand + fwd * 0.15f - right * 0.32f + up * 0.07f, fall);
            restR = Vector3.Lerp(restR, stand + fwd * 0.3f + right * 0.26f + up * 0.07f, fall);
        }
        Vector3 shellFwd = shellRot * Vector3.forward, shellUp = shellRot * Vector3.up;
        Vector3 underRear = shellPos - shellFwd * 0.25f - shellUp * 0.06f;
        Vector3 underFront = shellPos + shellFwd * 0.15f - shellUp * 0.06f;
        Vector3 fist = shellPos - shellFwd * 0.52f;                       // 탄피 바닥 바로 뒤
        float onShell = loading && !dead ? pick : 0f;                     // 탄약고로 손을 뻗어 쥐는 정도
        float toFist = Smooth(ram, 0f, 0.25f);
        float rightOff = Smooth(ram, 0.05f, 0.35f);
        float jerk = loading ? Smooth(p, 0.86f, 0.92f) : 0f;              // 홱 빼냄 (빠르게)
        Vector3 pullBack = fist - gunFwd * 0.35f - up * 0.12f;
        Vector3 left = Vector3.Lerp(Vector3.Lerp(restL, Vector3.Lerp(underRear, fist, toFist), onShell), pullBack, jerk);
        left = Vector3.Lerp(left, restL, Smooth(p, 0.93f, 1f));           // 그다음 쉬는 자세로
        Vector3 rightH = Vector3.Lerp(restR, underFront, onShell * (1f - rightOff));
        if (b.armL != null) TwoBone(b.armL, left, -up + -right * 0.6f);
        if (b.armR != null) TwoBone(b.armR, rightH, -up + right * 0.6f);
    }

    private static float Smooth(float x, float a, float b) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((x - a) / Mathf.Max(1e-4f, b - a)));

    /// <summary>두 뼈 IK (원래 자세에서 다시 풂)</summary>
    private static void TwoBone(Arm arm, Vector3 target, Vector3 poleDir)
    {
        arm.up.localRotation = arm.upRest;
        arm.lo.localRotation = arm.loRest;
        Vector3 S = arm.up.position, E = arm.lo.position, W = arm.end.position;
        float L1 = (E - S).magnitude, L2 = (W - E).magnitude;
        Vector3 toT = target - S;
        float d = Mathf.Clamp(toT.magnitude, 0.05f, L1 + L2 - 0.001f);
        Vector3 dir = toT.normalized;
        float a = (L1 * L1 + d * d - L2 * L2) / (2f * d);
        float h = Mathf.Sqrt(Mathf.Max(0f, L1 * L1 - a * a));
        Vector3 pole = Vector3.ProjectOnPlane(poleDir, dir).normalized;
        Vector3 elbow = S + dir * a + pole * h;
        arm.up.rotation = Quaternion.FromToRotation(E - S, elbow - S) * arm.up.rotation;
        E = arm.lo.position; W = arm.end.position;
        arm.lo.rotation = Quaternion.FromToRotation(W - E, S + dir * d - E) * arm.lo.rotation;
    }
}
