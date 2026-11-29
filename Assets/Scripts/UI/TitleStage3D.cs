using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 타이틀 화면 뒤의 3D 배경 무대.
/// 씬과 멀리 떨어진 곳(StageOrigin)에 전차·지면·하늘·연기를 만들고, 전용 카메라가 RenderTexture로 렌더한다.
/// TitleScreenUI가 그 RenderTexture를 배경으로 깔고 로고·메뉴를 위에 얹는다.
///
/// 움직임은 은은하게만: 카메라 느린 왕복, 포탑 살짝 회전, 배기·연기, 구름 흐름.
/// 타이틀이 사라지면(Destroy) 바꿔 둔 RenderSettings / 조명을 원래대로 돌린다.
/// </summary>
public class TitleStage3D : MonoBehaviour
{
    private static readonly Vector3 StageOrigin = new Vector3(5000f, 0f, 5000f);

    private TitleStageConfig _cfg;
    private Camera        _cam;
    private RenderTexture _rt;
    private Transform     _tank;
    private Transform     _turret;
    private readonly List<Transform> _turretExtras = new List<Transform>();   // 포탑 자식이 아닌 포방패/포신
    private float         _turretAngle;
    private Transform     _commander;
    private Transform     _hatchHinge;          // 큐폴라 해치 뚜껑 경첩
    private bool          _departing;           // 출격 연출 중 (평소 움직임 정지)
    private static readonly Quaternion HatchOpen = Quaternion.Euler(-105f, 0f, 0f);
    private MaterialPropertyBlock _grassBlock;
    private readonly List<Material> _ownedMats = new List<Material>();
    private Quaternion    _commanderBaseRot;
    private Material      _skyMat;
    private Material      _hazeMat;
    private Texture2D     _hazeTex;
    private Material      _groundHazeMat;
    private Texture2D     _groundHazeTex;
    private Vector2       _skyOffset;
    private float         _t0;

    // RenderSettings / 조명 복원용
    private bool       _prevFog;
    private Color      _prevFogColor;
    private FogMode    _prevFogMode;
    private float      _prevFogStart, _prevFogEnd, _prevFogDensity;
    private AmbientMode _prevAmbientMode;
    private Color      _prevAmbient;
    private readonly List<Light> _disabledLights = new List<Light>();

    public RenderTexture Texture => _rt;

    public static TitleStageConfig LoadConfig()
    {
        var cfg = Resources.Load<TitleStageConfig>("Title/TitleStage");
        return (cfg != null && cfg.tankPrefab != null) ? cfg : null;
    }

    public void Init(TitleStageConfig cfg, int width, int height)
    {
        _cfg = cfg;
        _t0  = Time.unscaledTime;
        transform.position = StageOrigin;

        ApplyRenderSettings();
        BuildLight();
        BuildGround();
        BuildSky();
        BuildHaze();
        BuildTank();
        BuildCommander();
        BuildHatch();
        BuildVegetation();
        BuildWrecks();
        BuildVillage();
        BuildEffects();
        BuildCamera(width, height);
        UpdateCamera(0f);
    }

    private void OnDestroy()
    {
        RenderSettings.fog              = _prevFog;
        RenderSettings.fogColor         = _prevFogColor;
        RenderSettings.fogMode          = _prevFogMode;
        RenderSettings.fogStartDistance = _prevFogStart;
        RenderSettings.fogEndDistance   = _prevFogEnd;
        RenderSettings.fogDensity       = _prevFogDensity;
        RenderSettings.ambientMode      = _prevAmbientMode;
        RenderSettings.ambientLight     = _prevAmbient;
        foreach (var l in _disabledLights) if (l != null) l.enabled = true;

        if (_cam != null) _cam.targetTexture = null;
        if (_rt != null) { _rt.Release(); SafeDestroy(_rt); }
        if (_skyMat != null) SafeDestroy(_skyMat);
        if (_hazeMat != null) SafeDestroy(_hazeMat);
        foreach (var m in _ownedMats) SafeDestroy(m);
        if (_hazeTex != null) SafeDestroy(_hazeTex);
        if (_groundHazeMat != null) SafeDestroy(_groundHazeMat);
        if (_groundHazeTex != null) SafeDestroy(_groundHazeTex);
    }

    private void Update()
    {
        if (_cfg == null) return;
        float t = Time.unscaledTime - _t0;

        if (!_departing) UpdateCamera(t);

        // 포탑: 아주 천천히 좌우
        if (_turret != null && _cfg.turretSwayPeriod > 0f)
        {
            float target = Mathf.Sin(t * Mathf.PI * 2f / _cfg.turretSwayPeriod) * _cfg.turretSwayAngle;
            float delta  = target - _turretAngle;
            _turretAngle = target;
            Vector3 pivot = _turret.position, axis = _tank.up;
            _turret.RotateAround(pivot, axis, delta);
            foreach (var x in _turretExtras) x.RotateAround(pivot, axis, delta);
        }

        // 전차장: 쌍안경을 든 채 아주 천천히 좌우로 둘러봄
        if (_commander != null && _cfg.commanderScanPeriod > 0f && !_departing)
        {
            float a = Mathf.Sin(t * Mathf.PI * 2f / _cfg.commanderScanPeriod + 1.3f) * _cfg.commanderScanAngle;
            _commander.localRotation = _commanderBaseRot * Quaternion.Euler(0f, a, 0f);
        }

        // 구름 흐름
        if (_skyMat != null)
        {
            _skyOffset.x = (_skyOffset.x + _cfg.skyScrollSpeed * Time.unscaledDeltaTime) % 1f;
            _skyMat.mainTextureOffset = _skyOffset;
        }
    }

    /// <summary>에디터 스냅샷용: 파티클을 미리 진행시키고 한 프레임 렌더.</summary>
    public void RenderStill(float simulateSeconds)
    {
        foreach (var ps in GetComponentsInChildren<ParticleSystem>())
            ps.Simulate(simulateSeconds, true, true);
        _cam.Render();
    }

    // ── 구성 ─────────────────────────────────────────────
    private void ApplyRenderSettings()
    {
        _prevFog         = RenderSettings.fog;
        _prevFogColor    = RenderSettings.fogColor;
        _prevFogMode     = RenderSettings.fogMode;
        _prevFogStart    = RenderSettings.fogStartDistance;
        _prevFogEnd      = RenderSettings.fogEndDistance;
        _prevFogDensity  = RenderSettings.fogDensity;
        _prevAmbientMode = RenderSettings.ambientMode;
        _prevAmbient     = RenderSettings.ambientLight;

        RenderSettings.fog              = true;
        // 게임 씬과 같은 ExponentialSquared 방식 → 빌드의 안개 셰이더 스트리핑에 걸리지 않음
        RenderSettings.fogMode          = FogMode.ExponentialSquared;
        RenderSettings.fogColor         = _cfg.fogColor;
        RenderSettings.fogDensity       = _cfg.fogDensity;
        RenderSettings.ambientMode      = AmbientMode.Flat;
        RenderSettings.ambientLight     = _cfg.ambientColor;

        // 씬에 원래 있던 방향광이 전차를 비추면 분위기가 깨지므로 타이틀 동안 끈다 (브리핑 씬은 2D UI)
        foreach (var l in FindObjectsOfType<Light>())
        {
            if (l.type == LightType.Directional && l.enabled)
            {
                l.enabled = false;
                _disabledLights.Add(l);
            }
        }
    }

    private void BuildLight()
    {
        var go = new GameObject("TitleSun", typeof(Light));
        go.transform.SetParent(transform, false);
        go.transform.rotation = Quaternion.Euler(_cfg.sunEuler);
        var l = go.GetComponent<Light>();
        l.type      = LightType.Directional;
        l.color     = _cfg.sunColor;
        l.intensity = _cfg.sunIntensity;
        l.shadows   = LightShadows.Soft;
        RenderSettings.sun = l;
    }

    private void BuildGround()
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Plane);
        go.name = "TitleGround";
        SafeDestroy(go.GetComponent<Collider>());
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 0f, 150f);
        go.transform.localScale    = new Vector3(80f, 1f, 80f);
        var mr = go.GetComponent<MeshRenderer>();
        if (_cfg.groundMaterial != null) mr.sharedMaterial = _cfg.groundMaterial;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows    = false;   // 낮은 태양각에서 평평한 지면에 생기는 톱니 그림자(shadow acne) 방지

        // 먼 언덕: 납작한 구를 안개 속에 몇 개 놓아 지평선 직선을 깨뜨림
        var rng = new System.Random(502);
        for (int i = 0; i < 9; i++)
        {
            var hill = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            hill.name = "TitleHill";
            SafeDestroy(hill.GetComponent<Collider>());
            hill.transform.SetParent(transform, false);
            float x = -260f + i * 65f + (float)rng.NextDouble() * 30f;
            float z = 140f + (float)rng.NextDouble() * 120f;
            hill.transform.localPosition = new Vector3(x, -2f, z);
            hill.transform.localScale = new Vector3(70f + (float)rng.NextDouble() * 60f,
                                                    10f + (float)rng.NextDouble() * 12f,
                                                    40f);
            var hr = hill.GetComponent<MeshRenderer>();
            if (_cfg.groundMaterial != null) hr.sharedMaterial = _cfg.groundMaterial;
            hr.shadowCastingMode = ShadowCastingMode.Off;
            hr.receiveShadows    = false;
        }
    }

    private void BuildSky()
    {
        if (_cfg.skyMaterial == null) return;
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = "TitleSky";
        SafeDestroy(go.GetComponent<Collider>());
        go.transform.SetParent(transform, false);
        // 카메라(-Z 쪽)에서 +Z를 보므로 +Z 멀리에 세운다. 아래쪽(지평선 밝은 부분)이 지면 근처에 오게.
        go.transform.localPosition = new Vector3(0f, 34f, 150f);
        go.transform.localScale    = new Vector3(300f, 110f, 1f);
        var mr = go.GetComponent<MeshRenderer>();
        _skyMat = new Material(_cfg.skyMaterial);       // 오프셋을 바꾸므로 사본 사용
        _skyMat.mainTextureScale = new Vector2(1.1f, 1f);
        mr.sharedMaterial = _skyMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows    = false;
    }

    /// <summary>
    /// 지평선 안개띠: 세로 그라데이션 반투명 판을 언덕 앞에 세워 지면 끝·언덕을 하늘에 녹인다.
    /// (안개와 별개로 항상 동작)
    /// </summary>
    private void BuildHaze()
    {
        if (_cfg.skyMaterial == null || _cfg.hazeStrength <= 0f) return;

        const int H = 64;
        _hazeTex = new Texture2D(1, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < H; y++)
        {
            float v = y / (H - 1f);                       // 0 = 판 아래(-4m), 1 = 판 위(+40m)
            float a = v < 0.12f ? 1f : Mathf.Pow(1f - Mathf.InverseLerp(0.12f, 1f, v), 2.2f);
            _hazeTex.SetPixel(0, y, new Color(1f, 1f, 1f, a * _cfg.hazeStrength));
        }
        _hazeTex.Apply();

        // ① 지면에 눕힌 판: 멀어질수록 진해져 지면이 지평선 쪽에서 안개색으로 녹아듦
        _groundHazeTex = new Texture2D(1, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < H; y++)
        {
            float v = y / (H - 1f);                       // 0 = 가까운 쪽, 1 = 먼 쪽
            _groundHazeTex.SetPixel(0, y, new Color(1f, 1f, 1f, Mathf.Pow(v, 1.6f) * _cfg.hazeStrength));
        }
        _groundHazeTex.Apply();

        var flat = GameObject.CreatePrimitive(PrimitiveType.Quad);
        flat.name = "TitleGroundHaze";
        SafeDestroy(flat.GetComponent<Collider>());
        flat.transform.SetParent(transform, false);
        flat.transform.localPosition = new Vector3(0f, 0.05f, 175f);
        flat.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // 위를 향하게 눕힘, v=1 이 먼 쪽
        flat.transform.localScale    = new Vector3(700f, 250f, 1f);      // z 50 ~ 300
        _groundHazeMat = new Material(_cfg.skyMaterial.shader) { mainTexture = _groundHazeTex, color = _cfg.hazeColor };
        var fr = flat.GetComponent<MeshRenderer>();
        fr.sharedMaterial    = _groundHazeMat;
        fr.shadowCastingMode = ShadowCastingMode.Off;
        fr.receiveShadows    = false;

        // ② 세워 둔 판: 지평선 띠
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = "TitleHaze";
        SafeDestroy(go.GetComponent<Collider>());
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 18f, 120f);
        go.transform.localScale    = new Vector3(420f, 44f, 1f);
        _hazeMat = new Material(_cfg.skyMaterial.shader) { mainTexture = _hazeTex, color = _cfg.hazeColor };
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial    = _hazeMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows    = false;
    }

    private void BuildTank()
    {
        var go = Instantiate(_cfg.tankPrefab, transform);
        go.name = "TitleTiger";
        _tank = go.transform;
        _tank.localPosition = Vector3.zero;
        _tank.localRotation = Quaternion.Euler(0f, _cfg.tankYaw, 0f);

        // 물리/스크립트가 섞여 있어도 타이틀에서는 정지 상태로
        foreach (var rb in go.GetComponentsInChildren<Rigidbody>()) rb.isKinematic = true;
        foreach (var col in go.GetComponentsInChildren<Collider>()) col.enabled = false;

        _turret = FindChild(_tank, "Turret");
        if (_turret != null)
        {
            foreach (var part in new[] { "Mantlet", "Gun", "Muzzle" })
            {
                var p = FindChild(_tank, part, exact: false);
                if (p != null && !p.IsChildOf(_turret) && !IsUnderAny(p, _turretExtras)) _turretExtras.Add(p);
            }
        }
    }

    // ── 큐폴라 해치 ──────────────────────────────────────
    /// <summary>
    /// 해치 뚜껑(납작한 원판). Tiger 모델에 뚜껑이 따로 없어서 만든다.
    /// 평소엔 전차장 뒤로 열려 서 있고, 출격 연출에서 닫힌다.
    /// </summary>
    private void BuildHatch()
    {
        if (_tank == null || _commander == null) return;

        Transform parent = _turret != null ? _turret : _tank;
        var hinge = new GameObject("HatchHinge").transform;
        hinge.SetParent(parent, false);
        Vector3 hingeTank = new Vector3(_cfg.commanderHipLocal.x, 2.76f, _cfg.commanderHipLocal.z - 0.34f);   // 큐폴라 위에 붙게 (2.84 → 2.76)
        hinge.position = _tank.TransformPoint(hingeTank);
        hinge.rotation = _tank.rotation;
        hinge.localRotation = hinge.localRotation * HatchOpen;

        var lid = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        lid.name = "HatchLid";
        SafeDestroy(lid.GetComponent<Collider>());
        lid.transform.SetParent(hinge, false);
        lid.transform.localPosition = new Vector3(0f, 0f, 0.32f);
        lid.transform.localScale    = new Vector3(0.62f, 0.025f, 0.62f);
        var tankRenderer = (_turret != null ? _turret : _tank).GetComponentInChildren<MeshRenderer>();
        if (tankRenderer != null) lid.GetComponent<MeshRenderer>().sharedMaterial = tankRenderer.sharedMaterial;

        _hatchHinge = hinge;
        _hatchClosedLocal = hinge.localRotation * Quaternion.Inverse(HatchOpen);
        _hatchOpenLocal   = hinge.localRotation;
    }

    private Quaternion _hatchOpenLocal, _hatchClosedLocal;

    // ── 출격 연출 ────────────────────────────────────────
    /// <summary>
    /// "출격" 연출 (약 3초):
    ///  ① 쌍안경을 가슴께로 내리며 몸을 해치 뚜껑 쪽(뒤 오른쪽)으로 돌림 (팔만 뒤로 꺾지 않게)
    ///  ② 오른손을 앞으로 뻗어 뚜껑 가장자리를 잡음
    ///  ③ 뚜껑을 끌어당기며 해치 안으로 내려감 (손은 뚜껑 가장자리를 계속 붙잡음)  ④ 뚜껑이 닫히며 살짝 튕김
    /// 그동안 카메라는 큐폴라로 천천히 다가간다. 끝나면 TitleScreenUI가 화면을 검게 덮고 다음 씬으로.
    /// </summary>
    public System.Collections.IEnumerator PlayDepart(float duration = 3.2f)
    {
        if (_cam == null) yield break;
        _departing = true;

        Vector3 camStart  = _cam.transform.position;
        Vector3 lookStart = camStart + _cam.transform.forward * 20f;
        float   fovStart  = _cam.fieldOfView;

        Vector3 cupola = _tank != null
            ? _tank.TransformPoint(new Vector3(_cfg.commanderHipLocal.x, 2.95f, _cfg.commanderHipLocal.z))
            : transform.position + Vector3.up * 3f;
        Vector3 toCam = camStart - cupola; toCam.y = 0f; toCam.Normalize();
        Vector3 camEnd = cupola + toCam * 2.8f + Vector3.up * 1.1f;

        // 몸 돌리기: 엉덩이를 축으로 회전해, 해치 손잡이가 몸 앞 오른쪽(약 45°)에 오게
        Transform cmdParent = _commander != null ? _commander.parent : null;
        Quaternion cmdRot0  = _commander != null ? _commander.localRotation : Quaternion.identity;
        Vector3 hipsLocal0  = Vector3.zero;
        float turnDeg = 0f;
        if (_commander != null && _cmdHips != null && cmdParent != null)
        {
            hipsLocal0 = cmdParent.InverseTransformPoint(_cmdHips.position);
            if (_hatchHinge != null)
            {
                Vector3 toHatch = _hatchHinge.TransformPoint(new Vector3(0f, 0f, 0.55f)) - _cmdHips.position;
                toHatch.y = 0f;
                float a = Vector3.SignedAngle(Vector3.ProjectOnPlane(_commander.forward, Vector3.up), toHatch, Vector3.up);
                turnDeg = Mathf.DeltaAngle(0f, a - 45f);
            }
        }

        // 쌍안경은 머리 대신 왼손에 붙여 같이 내려가게
        if (_binoculars != null && _armL != null) _binoculars.SetParent(_armL.hand, true);

        bool rigOk = _commander != null && _armL != null && _armR != null && _cmdChest != null;
        Vector3 gripL0 = Vector3.zero, gripR0 = Vector3.zero;
        if (rigOk)
        {
            Vector3 bino = BinoPoint(_commander);
            gripL0 = _commander.InverseTransformPoint(GripPoint(_commander, bino, _armL.side));
            gripR0 = _commander.InverseTransformPoint(GripPoint(_commander, bino, _armR.side));
        }

        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / duration);

            // ── 카메라: 부드럽게 다가가며 큐폴라를 바라봄
            float c = Mathf.SmoothStep(0f, 1f, u);
            Vector3 pos  = Vector3.Lerp(camStart, camEnd, c);
            Vector3 look = Vector3.Lerp(lookStart, cupola, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u * 1.4f)));
            _cam.transform.position = pos;
            _cam.transform.rotation = Quaternion.LookRotation(look - pos, Vector3.up);
            _cam.fieldOfView = Mathf.Lerp(fovStart, fovStart * 0.75f, c);

            // ── 해치 뚜껑: 45%~85% 끌어당겨 닫힘, 85%~95% 살짝 튕김
            if (_hatchHinge != null)
            {
                float close  = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((u - 0.45f) / 0.40f));
                float settle = Mathf.Clamp01((u - 0.85f) / 0.10f);
                float bounce = settle > 0f && settle < 1f ? Mathf.Sin(settle * Mathf.PI) * 0.05f : 0f;
                _hatchHinge.localRotation = Quaternion.SlerpUnclamped(_hatchOpenLocal, _hatchClosedLocal, close - bounce);
            }

            // ── 전차장: 8%~40% 몸을 해치 쪽으로 돌림, 45%~88% 해치 안으로 (처음엔 천천히)
            if (_commander != null && _cmdHips != null && cmdParent != null)
            {
                float turnK = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((u - 0.08f) / 0.32f));
                _commander.localRotation = Quaternion.AngleAxis(turnDeg * turnK, Vector3.up) * cmdRot0;

                float d = Mathf.Clamp01((u - 0.45f) / 0.43f);
                Vector3 hipsWant = cmdParent.TransformPoint(hipsLocal0 - Vector3.up * (1.45f * d * d));   // 포탑 로컬 아래로 (해치 안으로)
                _commander.position += hipsWant - _cmdHips.position;                                      // 엉덩이를 축으로 회전·하강
                if (u > 0.9f && _commander.gameObject.activeSelf) _commander.gameObject.SetActive(false);
            }

            // ── 팔: 쌍안경 내리기 → 오른손으로 뚜껑 잡기 → 뚜껑 따라가기
            if (rigOk && _commander.gameObject.activeSelf)
            {
                Transform r = _commander;
                Vector3 chestL = _cmdChest.position + r.forward * 0.24f + r.right * _armL.side * 0.10f - r.up * 0.05f;
                Vector3 chestR = _cmdChest.position + r.forward * 0.24f + r.right * _armR.side * 0.12f - r.up * 0.02f;

                // 왼손: 0~20% 눈 → 가슴, 이후 해치 테두리 쪽으로 살짝 (몸을 지탱)
                float lowerK = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.20f));
                Vector3 rimL = r.TransformPoint(gripL0) - r.up * 0.45f + r.forward * 0.05f;
                Vector3 targetL = Vector3.Lerp(r.TransformPoint(gripL0), chestL, lowerK);
                targetL = Vector3.Lerp(targetL, rimL, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((u - 0.30f) / 0.25f)));
                PoseArm(_armL, targetL, DefaultPole(r, _armL.side));

                // 오른손: 0~20% 눈 → 가슴, 25~45% (몸을 돌린 뒤) 앞쪽의 뚜껑 가장자리로 뻗기, 이후 붙잡고 따라감
                Vector3 handle = _hatchHinge != null ? _hatchHinge.TransformPoint(new Vector3(0f, 0f, 0.55f)) : chestR + r.up * 0.6f;
                Vector3 targetR = Vector3.Lerp(r.TransformPoint(gripR0), chestR, lowerK);
                float reachK = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((u - 0.25f) / 0.20f));
                targetR = Vector3.Lerp(targetR, handle, reachK);
                Vector3 reachPole = r.right * _armR.side * 0.8f - r.up * 0.5f + r.forward * 0.2f;   // 앞으로 뻗을 때 팔꿈치는 바깥·아래
                PoseArm(_armR, targetR, Vector3.Lerp(DefaultPole(r, _armR.side), reachPole, reachK));
            }
            yield return null;
        }
        if (_commander != null) _commander.gameObject.SetActive(false);   // 완전히 내려감
        if (_hatchHinge != null) _hatchHinge.localRotation = _hatchClosedLocal;
    }

    // ── 풀 / 나무 ────────────────────────────────────────
    private void BuildVegetation()
    {
        var rng = new System.Random(1944);
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

        // 풀 셰이더 색 보정: 어두운 분위기에 맞게 톤 다운 (역광 투과색 _SSSColor가 특히 밝음)
        _grassBlock = new MaterialPropertyBlock();
        _grassBlock.SetColor("Fade_Color", _cfg.grassTint);
        _grassBlock.SetColor("_SSSColor",  _cfg.grassTint * 0.6f);

        if (_cfg.grassPrefabs != null && _cfg.grassPrefabs.Length > 0)
        {
            var parent = new GameObject("TitleGrass").transform;
            parent.SetParent(transform, false);
            int placed = 0, guard = 0;
            while (placed < _cfg.grassCount && guard++ < _cfg.grassCount * 5)
            {
                // 카메라 앞(전경)부터 전차 뒤 중거리까지, 가까울수록 촘촘하게
                float z = Mathf.Lerp(-16f, 70f, Mathf.Pow((float)rng.NextDouble(), 1.7f));
                float halfW = Mathf.Lerp(10f, 60f, Mathf.InverseLerp(-16f, 70f, z));
                float x = R(-halfW, halfW * 0.8f);
                if (Mathf.Abs(x) < 2.6f && Mathf.Abs(z) < 4.6f) continue;   // 전차 바로 밑은 비움

                var prefab = _cfg.grassPrefabs[rng.Next(_cfg.grassPrefabs.Length)];
                if (prefab == null) continue;
                var g = Instantiate(prefab, parent);
                g.transform.localPosition = new Vector3(x, 0f, z);
                g.transform.localRotation = Quaternion.Euler(0f, R(0f, 360f), 0f) * prefab.transform.localRotation;
                g.transform.localScale    = prefab.transform.localScale * R(_cfg.grassScale.x, _cfg.grassScale.y);   // 프리팹 원래 스케일 유지
                foreach (var r in g.GetComponentsInChildren<Renderer>())
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.SetPropertyBlock(_grassBlock);
                }
                foreach (var c in g.GetComponentsInChildren<Collider>()) SafeDestroy(c);
                placed++;
            }
        }

        if (_cfg.treePrefabs != null && _cfg.treePrefabs.Length > 0 && _cfg.treePositions != null)
        {
            var parent = new GameObject("TitleTrees").transform;
            parent.SetParent(transform, false);
            int perCluster = Mathf.Max(1, _cfg.treesPerCluster);
            foreach (var center in _cfg.treePositions)
            for (int k = 0; k < perCluster; k++)
            {
                var prefab = _cfg.treePrefabs[rng.Next(_cfg.treePrefabs.Length)];
                if (prefab == null) continue;
                // 군락: 중심 주변에 흩어 심음 (첫 그루는 중심)
                Vector2 off = k == 0 ? Vector2.zero
                    : new Vector2(R(-1f, 1f), R(-1f, 1f)).normalized * R(_cfg.clusterRadius * 0.4f, _cfg.clusterRadius);
                Vector2 pos = center + off;
                var tr = Instantiate(prefab, parent);
                tr.transform.localPosition = new Vector3(pos.x, 0f, pos.y);
                tr.transform.localRotation = Quaternion.Euler(0f, R(0f, 360f), 0f) * prefab.transform.localRotation;   // FBX 기본 회전(-90 X 등) 유지
                tr.transform.localScale    = prefab.transform.localScale * R(_cfg.treeScale.x, _cfg.treeScale.y);   // 원본이 x175 스케일
                foreach (var c in tr.GetComponentsInChildren<Collider>()) SafeDestroy(c);
            }
        }
    }

    // ── 격파된 T-34 잔해 ─────────────────────────────────
    /// <summary>
    /// 잔해 프리팹에는 게임용 스크립트(모듈·피해 등)가 붙어 있어서, 비활성 상태로 만든 뒤
    /// 스크립트·물리·소리를 모두 끄고 나서 켠다 (보이는 모습만 남김).
    /// </summary>
    private void BuildWrecks()
    {
        if (_cfg.wreckPrefab == null || _cfg.wreckPlacements == null) return;

        var holder = new GameObject("TitleWrecks");
        holder.transform.SetParent(transform, false);
        holder.SetActive(false);                      // 자식의 Awake가 돌지 않게

        for (int i = 0; i < _cfg.wreckPlacements.Length; i++)
        {
            var w = _cfg.wreckPlacements[i];
            var go = Instantiate(_cfg.wreckPrefab, holder.transform);
            go.name = "TitleWreck_" + i;
            go.transform.localPosition = new Vector3(w.x, 0f, w.z);
            go.transform.localRotation = Quaternion.Euler(0f, w.y, 0f) * _cfg.wreckPrefab.transform.localRotation;

            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) mb.enabled = false;
            foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true)) { rb.isKinematic = true; rb.detectCollisions = false; }
            foreach (var col in go.GetComponentsInChildren<Collider>(true)) col.enabled = false;
            foreach (var au in go.GetComponentsInChildren<AudioSource>(true)) { au.playOnAwake = false; au.enabled = false; }
            foreach (var an in go.GetComponentsInChildren<Animator>(true)) an.enabled = false;

            if (i == _cfg.wreckSmokeIndex && _cfg.smokePrefab != null)
            {
                var smoke = Instantiate(_cfg.smokePrefab, go.transform);
                smoke.transform.localPosition = new Vector3(0f, 2f, 0f);
                smoke.transform.rotation = Quaternion.identity;
                smoke.transform.localScale = Vector3.one * 0.7f;
            }
        }
        holder.SetActive(true);
    }

    // ── 배경 마을 ────────────────────────────────────────
    // 모델 재질 이름 → 색 (Tools/make_village_models.py의 Map_* 와 같음)
    private static readonly Dictionary<string, Color> PropColors = new Dictionary<string, Color>
    {
        { "Map_Wood", new Color(0.40f, 0.31f, 0.21f) }, { "Map_Plank", new Color(0.45f, 0.38f, 0.28f) }, { "Map_Roof", new Color(0.30f, 0.28f, 0.24f) },
        { "Map_Dome", new Color(0.30f, 0.36f, 0.32f) }, { "Map_Iron", new Color(0.12f, 0.12f, 0.12f) }, { "Map_Glass", new Color(0.06f, 0.07f, 0.08f) },
        { "Map_Frame", new Color(0.78f, 0.76f, 0.68f) }, { "Map_Brick", new Color(0.42f, 0.22f, 0.17f) }, { "Map_Sail", new Color(0.62f, 0.58f, 0.50f) },
        { "Map_Rust", new Color(0.27f, 0.15f, 0.10f) }, { "Map_Plaster", new Color(0.62f, 0.58f, 0.50f) }, { "Map_Charred", new Color(0.09f, 0.08f, 0.07f) },
        { "Map_Dunkelgelb", new Color(0.50f, 0.44f, 0.29f) }, { "Map_Tire", new Color(0.07f, 0.07f, 0.07f) }, { "Map_Canvas", new Color(0.35f, 0.35f, 0.26f) },
        { "Map_Sand", new Color(0.46f, 0.41f, 0.29f) }, { "Map_Drum", new Color(0.20f, 0.23f, 0.18f) }, { "Map_Birch", new Color(0.82f, 0.80f, 0.74f) },
        { "Map_Helmet", new Color(0.22f, 0.25f, 0.22f) }, { "Map_Dirt", new Color(0.24f, 0.19f, 0.13f) },
    };
    private readonly Dictionary<string, Material> _propMats = new Dictionary<string, Material>();

    /// <summary>
    /// 전차 뒤 안개 속의 벨라루스 마을: 멀리 성당과 풍차의 윤곽, 통나무집 몇 채, 무너진 벽돌 건물, 길 따라 멀어지는 전신주.
    /// 앞쪽 왼편에는 대전차 장애물과 철조망. 카메라는 -z에서 +z를 보고, 전차는 화면 오른쪽이라 왼쪽·가운데 뒤에 배치.
    /// </summary>
    private void BuildVillage()
    {
        if (!_cfg.showVillage) return;
        var holder = new GameObject("TitleVillage").transform;
        holder.SetParent(transform, false);

        // (모델, x, z, 방향, 크기)
        var items = new (string name, float x, float z, float yaw, float scale)[]
        {
            ("Church",   -34f, 150f, 200f, 1.15f),
            ("Windmill", -62f, 128f, 150f, 1.1f),
            ("Izba",     -44f, 112f, 160f, 1f), ("Izba", -24f, 122f, 205f, 1.05f), ("Izba", -10f, 134f, 185f, 0.95f), ("Izba", -58f, 96f, 140f, 1f),
            ("Barn",      12f, 142f, 170f, 1f),
            ("BrickRuin", -18f, 96f, 15f, 1f),
            ("WaysideCross", -12f, 70f, 180f, 1f),
            ("TelegraphPole", -9f, 26f, 75f, 1f), ("TelegraphPole", -13f, 50f, 75f, 1f), ("TelegraphPole", -17f, 74f, 75f, 1f),
            ("TelegraphPole", -21f, 98f, 75f, 1f), ("TelegraphPole", -25f, 122f, 75f, 1f), ("TelegraphPole", -29f, 146f, 75f, 1f),
            ("Hedgehog", -15f, 17f, 20f, 1f), ("Hedgehog", -21f, 22f, 80f, 1.05f), ("Hedgehog", -27f, 16f, 50f, 0.95f), ("Hedgehog", -33f, 24f, 10f, 1f),
            ("BarbedWire", -18f, 31f, 6f, 1f), ("BarbedWire", -26.4f, 31.6f, -4f, 1f), ("BarbedWire", -34.8f, 30.8f, 8f, 1f),
            // 티거 뒤쪽 진지 (전차 바로 뒤는 가려지므로 화면 오른쪽 가장자리와 전차 왼쪽 뒤로)
            ("Supplies", 10.5f, 26f, 30f, 1f), ("Truck", 13.5f, 43f, 205f, 1f), ("Tent", 15.5f, 60f, 250f, 1f), ("Flak88", 19f, 82f, 190f, 1f), ("Dugout", 25f, 98f, 200f, 1f),
            ("Kubelwagen", -9.5f, 19f, 140f, 1f), ("Sandbags", -8f, 36f, 180f, 1f), ("Pak40", -8f, 36.5f, 185f, 1f),
            ("Grave", -3.5f, 50f, 0f, 1f), ("Grave", -1f, 50.5f, 5f, 1f), ("Grave", 1.6f, 50f, -4f, 1f),
        };
        foreach (var it in items)
        {
            var prefab = Resources.Load<GameObject>("Title/Props/" + it.name);
            if (prefab == null) continue;   // 모델이 없으면 그냥 건너뜀
            var go = Instantiate(prefab, holder);
            go.name = "Title_" + it.name;
            go.transform.localPosition = new Vector3(it.x, 0f, it.z);
            go.transform.localRotation = Quaternion.Euler(0f, it.yaw, 0f);
            go.transform.localScale = Vector3.one * it.scale;
            foreach (var c in go.GetComponentsInChildren<Collider>()) SafeDestroy(c);
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = PropMat(mats[i] != null ? mats[i].name : "");
                r.sharedMaterials = mats;
            }
        }

        // 마을 한 곳에서 피어오르는 연기 (불탄 집)
        if (_cfg.smokePrefab != null)
        {
            var smoke = Instantiate(_cfg.smokePrefab, holder);
            smoke.transform.localPosition = new Vector3(-24f, 3f, 122f);
            smoke.transform.rotation = Quaternion.identity;
            smoke.transform.localScale = Vector3.one * 1.6f;
        }
    }

    private Material PropMat(string name)
    {
        name = name.Replace(" (Instance)", "");
        if (_propMats.TryGetValue(name, out var m)) return m;
        var lit = _cfg.groundMaterial != null ? _cfg.groundMaterial.shader : Shader.Find("Universal Render Pipeline/Lit");
        m = new Material(lit) { name = name + "_Title" };
        Color c = PropColors.TryGetValue(name, out var col) ? col : new Color(0.35f, 0.3f, 0.24f);
        m.SetColor("_BaseColor", c * _cfg.villageTint);
        m.SetFloat("_Smoothness", 0.05f);
        m.SetFloat("_Metallic", 0f);
        _ownedMats.Add(m);
        _propMats[name] = m;
        return m;
    }

    // ── 전차장 ───────────────────────────────────────────
    private static readonly string[] WeaponMeshes =
        { "Flammenwerfer", "K98", "Luger_P08", "MG42", "MP40", "Panzerfaust_launcher", "PanzerSchreck", "STG44" };

    /// <summary>
    /// 병사 모델(Generic 리그)을 큐폴라에 허리까지 세우고, 두 팔을 IK로 접어 쌍안경을 눈에 대게 한다.
    /// 다리는 포탑 메시 안에 가려진다. 포탑 자식으로 붙여 포탑과 함께 돈다.
    /// </summary>
    private void BuildCommander()
    {
        if (_cfg.commanderPrefab == null || _tank == null) return;

        var go = Instantiate(_cfg.commanderPrefab);
        go.name = "TitleCommander";
        var root = go.transform;

        foreach (var an in go.GetComponentsInChildren<Animator>(true)) an.enabled = false;   // 포즈를 덮어쓰지 않게
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            if (System.Array.IndexOf(WeaponMeshes, r.name) >= 0) { r.enabled = false; continue; }
            if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;

            // 병사 에셋 재질이 빌트인(Standard) 셰이더라 URP에서 분홍색 → URP Lit 사본으로 교체
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
                if (mats[i] != null && !mats[i].shader.name.StartsWith("Universal Render Pipeline"))
                    mats[i] = ToUrp(mats[i]);
            r.sharedMaterials = mats;
        }

        var hips = FindExact(root, "Bone");
        if (hips == null) { SafeDestroy(go); return; }

        root.rotation = _tank.rotation * Quaternion.Euler(0f, _cfg.commanderYaw, 0f);
        root.position += _tank.TransformPoint(_cfg.commanderHipLocal) - hips.position;

        PoseWithBinoculars(root);

        root.SetParent(_turret != null ? _turret : _tank, true);
        _commander = root;
        _cmdHips = hips;
        _commanderBaseRot = root.localRotation;
    }

    // ── 전차장 팔 IK ─────────────────────────────────────
    private class ArmRig
    {
        public Transform upper, fore, hand;
        public Quaternion upperRest, foreRest;   // T자세 원래 회전 (매 프레임 여기서부터 다시 풂)
        public float side;                       // +1 = 오른팔, -1 = 왼팔
    }
    private ArmRig _armL, _armR;
    private Transform _cmdChest, _cmdHead, _binoculars, _cmdHips;

    private void PoseWithBinoculars(Transform root)
    {
        _cmdChest = FindExact(root, "Bone.002");
        _cmdHead  = FindExact(root, "Bone.025") ?? FindExact(root, "Bone.024");
        if (_cmdChest == null || _cmdHead == null) return;

        var a = MakeArm(root, "Bone.004", "Bone.006", "Bone.008");
        var b = MakeArm(root, "Bone.005", "Bone.007", "Bone.009");
        if (a == null || b == null) return;
        if (a.side > 0f) { _armR = a; _armL = b; } else { _armR = b; _armL = a; }

        Vector3 bino = BinoPoint(root);
        PoseArm(_armL, GripPoint(root, bino, _armL.side), DefaultPole(root, _armL.side));
        PoseArm(_armR, GripPoint(root, bino, _armR.side), DefaultPole(root, _armR.side));

        _binoculars = BuildBinoculars(_cmdHead, bino, root.forward, root.right);
    }

    private ArmRig MakeArm(Transform root, string upper, string fore, string hand)
    {
        var arm = new ArmRig { upper = FindExact(root, upper), fore = FindExact(root, fore), hand = FindExact(root, hand) };
        if (arm.upper == null || arm.fore == null || arm.hand == null) return null;
        arm.upperRest = arm.upper.localRotation;
        arm.foreRest  = arm.fore.localRotation;
        arm.side = Mathf.Sign(Vector3.Dot(arm.upper.position - _cmdChest.position, root.right));
        return arm;
    }

    private Vector3 BinoPoint(Transform root)
    {
        Vector3 eyes = _cmdHead.position + root.up * 0.07f + root.forward * 0.09f;
        return eyes + root.forward * 0.10f;
    }

    // 쌍안경 양쪽 몸통을 잡는 손 위치
    private static Vector3 GripPoint(Transform root, Vector3 bino, float side)
        => bino + root.right * side * 0.07f - root.up * 0.03f - root.forward * 0.03f;

    // 기본 팔꿈치 방향: 아래, 몸에 가깝게
    private static Vector3 DefaultPole(Transform root, float side)
        => -root.up * 1.0f + root.right * side * 0.3f + root.forward * 0.15f;

    /// <summary>두 뼈 IK: 원래 자세에서 시작해 손목이 target에 오도록 위팔·아래팔 회전. pole 쪽으로 팔꿈치.</summary>
    private static void PoseArm(ArmRig arm, Vector3 target, Vector3 poleDir)
    {
        if (arm == null) return;
        arm.upper.localRotation = arm.upperRest;
        arm.fore.localRotation  = arm.foreRest;

        Vector3 S = arm.upper.position, E = arm.fore.position, W = arm.hand.position;
        float L1 = (E - S).magnitude, L2 = (W - E).magnitude;
        Vector3 toT = target - S;
        float d = Mathf.Clamp(toT.magnitude, 0.05f, L1 + L2 - 0.001f);   // 못 닿으면 쭉 뻗음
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

    private Transform BuildBinoculars(Transform head, Vector3 center, Vector3 fwd, Vector3 right)
    {
        var holder = new GameObject("Binoculars").transform;
        holder.SetParent(head, true);
        foreach (float sgn in new[] { -1f, 1f })
        {
            var barrel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            barrel.name = "Barrel";
            SafeDestroy(barrel.GetComponent<Collider>());
            barrel.transform.SetParent(holder, false);
            barrel.transform.position   = center + right * sgn * 0.035f;
            barrel.transform.rotation   = Quaternion.FromToRotation(Vector3.up, fwd);
            barrel.transform.localScale = new Vector3(0.045f, 0.07f, 0.045f);
            if (_cfg.groundMaterial != null) barrel.GetComponent<MeshRenderer>().sharedMaterial = _cfg.groundMaterial;
        }
        return holder;
    }

    private Material ToUrp(Material src)
    {
        var lit = _cfg.groundMaterial != null ? _cfg.groundMaterial.shader : Shader.Find("Universal Render Pipeline/Lit");
        var m = new Material(lit) { name = src.name + "_URP" };
        if (src.HasProperty("_MainTex") && src.mainTexture != null) m.SetTexture("_BaseMap", src.mainTexture);
        if (src.HasProperty("_BumpMap") && src.GetTexture("_BumpMap") != null)
        {
            m.SetTexture("_BumpMap", src.GetTexture("_BumpMap"));
            m.EnableKeyword("_NORMALMAP");
        }
        Color c = src.HasProperty("_Color") ? src.color : Color.white;
        m.SetColor("_BaseColor", c * _cfg.commanderTint);
        m.SetFloat("_Smoothness", 0.15f);
        m.SetFloat("_Metallic", 0f);
        _ownedMats.Add(m);
        return m;
    }

    private static Transform FindExact(Transform root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }

    private void BuildEffects()
    {
        Vector3 smokePos = _cfg.smokePosition;
        if (_cfg.smokePrefab != null)
        {
            var s = Instantiate(_cfg.smokePrefab, transform);
            s.transform.localPosition = smokePos;
            s.transform.localRotation = Quaternion.identity;
        }
        if (_cfg.firePrefab != null)
        {
            var f = Instantiate(_cfg.firePrefab, transform);
            f.transform.localPosition = smokePos;
            f.transform.localRotation = Quaternion.identity;
        }
        if (_cfg.exhaustPrefab != null && _tank != null)
        {
            foreach (var side in new[] { "Exhaust_L", "Exhaust_R" })
            {
                var ex = FindChild(_tank, side, exact: false);
                if (ex == null) continue;
                if (_cfg.exhaustScale <= 0f) break;
                var e = Instantiate(_cfg.exhaustPrefab, ex.position, Quaternion.identity, ex);
                e.transform.localScale = Vector3.one * _cfg.exhaustScale;
                // 배기 연기는 은은하게: 크기를 계층 스케일에 따르게 하고 투명도를 낮춤
                foreach (var ps in e.GetComponentsInChildren<ParticleSystem>())
                {
                    var main = ps.main;
                    main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                    var c = main.startColor;
                    c.colorMin = Fade(c.colorMin); c.colorMax = Fade(c.colorMax); c.color = Fade(c.color);
                    main.startColor = c;
                }
            }
        }
    }

    private void BuildCamera(int width, int height)
    {
        var go = new GameObject("TitleCamera", typeof(Camera));
        go.transform.SetParent(transform, false);
        _cam = go.GetComponent<Camera>();
        _cam.clearFlags      = CameraClearFlags.SolidColor;
        _cam.backgroundColor = _cfg.fogColor;
        _cam.fieldOfView     = _cfg.cameraFov;
        _cam.nearClipPlane   = 0.3f;
        _cam.farClipPlane    = 600f;
        _cam.depth           = -100;

        var data = go.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = false;
        data.renderShadows        = true;

        _rt = new RenderTexture(Mathf.Max(640, width), Mathf.Max(360, height), 24, RenderTextureFormat.ARGB32)
        {
            antiAliasing = 4,
            name = "TitleStageRT"
        };
        _cam.targetTexture = _rt;
        _cam.aspect = _rt.width / (float)_rt.height;
    }

    private void UpdateCamera(float t)
    {
        if (_cam == null) return;
        float orbit = _cfg.orbitPeriod > 0f
            ? Mathf.Sin(t * Mathf.PI * 2f / _cfg.orbitPeriod) * _cfg.orbitAngle
            : 0f;
        var rot = Quaternion.Euler(0f, orbit, 0f);
        Vector3 o = transform.position;

        Vector3 camPos = o + rot * new Vector3(0f, _cfg.cameraHeight, -_cfg.cameraDistance);
        Vector3 look   = o + rot * new Vector3(-_cfg.lookOffsetLeft, _cfg.lookHeight, 0f);
        _cam.transform.position = camPos;
        _cam.transform.rotation = Quaternion.LookRotation(look - camPos, Vector3.up);
    }

    // ── 헬퍼 ─────────────────────────────────────────────
    private static Transform FindChild(Transform root, string key, bool exact = false)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            if (exact ? t.name == key : t.name.EndsWith("_" + key) || t.name.EndsWith(key))
                return t;
        }
        return null;
    }

    private Color Fade(Color c) => new Color(c.r, c.g, c.b, c.a * _cfg.exhaustAlpha);

    private static void SafeDestroy(Object o)
    {
        if (o == null) return;
        if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
    }

    private static bool IsUnderAny(Transform t, List<Transform> list)
    {
        foreach (var x in list) if (t.IsChildOf(x)) return true;
        return false;
    }
}
