using System;
using System.Collections;
using UnityEngine;

public enum ImpactType
{
    Penetration,
    Ricochet,
    NoPenetration,
}

public class BallisticManager : MonoBehaviour
{
    [Header("Refs")]
    private ShellSoundController shellSoundController;
    [SerializeField] private ShellData shell;
    public ShellData Shell => shell;
    /// <summary>총알(소구경, 20mm 미만): 같은 탄도·관통·도탄 계산을 쓰되, 효과·소리는 총알용 (폭발 불꽃·포탄 소리·화면 흔들림·파편 없음)</summary>
    public bool IsBullet => shell != null && shell.caliber < 20f;
    /// <summary>실행 중에 탄 자료를 바꿈 (적 기관총이 포탄 틀을 빌려 총알로 쓸 때)</summary>
    public void SetShellData(ShellData data) { if (data != null) shell = data; }
    private bool _bulletCracked;   // 이번 비행에서 귀 옆을 스치는 소리를 냈음
    [SerializeField] private GameObject explosionPrefab;

    [Header("Impact Decals")]
    [SerializeField] private GameObject decalPenetrationPrefab;
    [SerializeField] private GameObject decalRicochetPrefab;
    [SerializeField] private GameObject decalNoPenPrefab;
    [SerializeField] private float decalSurfaceOffset = 0.05f;

    [Header("Decal Caliber Scaling")]
    [Tooltip("데칼 스케일 = 구경(mm) × 이 값")]
    [SerializeField] private float decalCaliberFactor = 0.04f;

    [Header("Flyby Vignette")]
    [Tooltip("이 거리(m) 이내로 카메라에 접근 시 Vignette 부스트")]
    [SerializeField] private float flybyRadius = 8f;
    [Tooltip("초당 부스트량 (가까울수록 비례해서 강해짐). decay보다 커야 누적됨")]
    [SerializeField] private float flybyBoostPerSecond = 6f;

    [Header("Hit Layers")]
    [SerializeField] private LayerMask worldMask;
    [SerializeField] private LayerMask moduleMask;
    [SerializeField] private LayerMask hitMeshMask;
    [SerializeField] private LayerMask armorZoneMask;
    [SerializeField] private LayerMask groundMask;
    [SerializeField] private LayerMask fragmentHitMask;
    [SerializeField] private LayerMask occluderMask;

    [Header("Bullet Value")]
    private int id = 0;
    private static int idSeq = 0;
    private Vector3 velocity;
    private Vector3 pos;
    private Vector3 prevPos;
    private Vector3 dir;
    private float refArea;
    private float flightTime;
    private int ricochetChance = 0;
    private float speed;
    private float pen;
    private bool isPenetratingTerrain = false;
    private float radius;

    [Header("World")]
    private float airDensity = 1.225f;
    private Vector3 windWorld = Vector3.zero;
    private float k;
    private const float exit = 0.04f;
    private const float enter = 0.02f;

    [Header("Penetration")]
    [SerializeField] private float penetrationSpeedLoss = 0.25f;
    [SerializeField] private float minSpeedAfterPen = 30f;
    [SerializeField] private int maxPenetrations = 3;
    [SerializeField] private int maxImpactChainPerStep = 4;
    private int penCount = 0;

    [Header("Module Hit")]
    [SerializeField] private float moduleDirectDamage = 35f;

    [Header("Hit Cast")]
    [SerializeField] private float zoneSearchRadius = 0.35f;
    [SerializeField] private float minCosForArmor = 0.05f;

    [Header("Object Penetration (thickness based)")]
    [SerializeField] private float maxDist = 20f;
    [SerializeField] private float probeDist = 0.4f;
    [SerializeField] private float penCostPerMeter = 80f;
    [SerializeField] private float speedLossPerCost = 0.002f;
    [SerializeField] private float minThicknessM = 0.01f;

    [Header("Shell Info")]
    [SerializeField] private float lifeTimeAfterRicochet = 3f;
    [SerializeField] private int maxRicochet = 2;
    [SerializeField] private float aiReactionRadius = 40.0f;
    [SerializeField] private float radiusAt1Kg = 6.0f;
    [SerializeField] private int raysAt1Kg = 120;
    [SerializeField] private float baseFragDamage = 100.0f;
    public bool isPlayerShell = false;
    private float fuzeTimer = 0.0f;
    private bool fuzeArmed;
    private bool hasFuzeOrigin;
    private Vector3 fuzeOrigin, fuzeDir;
    private bool _detonated;   // 이번 비행에서 이미 터졌음 (터진 뒤에는 더 나아가지 않음)

    // 관통한 탄이 안에서 터지지 않고 반대편 장갑까지 가면: 그 장갑을 안에서 밖으로 뚫고 나가거나(출구 구멍) 박혀 멈춤.
    // 탄은 겉면 메시의 안쪽 면에 부딪히지 않으므로, 관통 순간 반대편 겉면(출구 자리)을 미리 찾아 두고 탄이 거기 닿을 때 처리
    private bool _exitPending;
    private RaycastHit _exitHit;
    private Vector3 _exitDir;
    private bool _exitIsPlayer;
    [SerializeField] private float fuzeOriginNudge = 0.1f;
    private bool isInitialized = false;
    private float lifeTime = 0f;

    public static event Action OnEnemyPenetrated;
    public static event Action OnEnemyRicocheted;
    public static event Action OnEnemyNoPenetration;

    public int Id => id;

#if true
    [SerializeField] private TrailRenderer trail;
    [SerializeField] private Light tracerLight;
    [SerializeField] private float igniteDelay = 0.08f;
    [SerializeField] private float burnTime = 2.0f;

    void Awake()
    {
        shellSoundController = GetComponent<ShellSoundController>();
        if (trail) trail.emitting = false;
        if (tracerLight) tracerLight.enabled = false;
        fuzeArmed = false;
    }

    void OnEnable()
    {
        if (trail) { trail.emitting = false; trail.Clear(); }
        if (tracerLight) tracerLight.enabled = false;
        StartCoroutine(Run());
    }

    IEnumerator Run()
    {
        yield return new WaitForSeconds(igniteDelay);

        if (trail) trail.emitting = true;
        if (tracerLight) tracerLight.enabled = true;

        yield return new WaitForSeconds(burnTime);

        if (trail) trail.emitting = false;
        if (tracerLight) tracerLight.enabled = false;
    }
#endif

    // 탄 뒤를 따라가는 공기 굴절(아지랑이, PS_ShellFlyByEffects) 크기를 구경에 맞춤.
    // 프리팹에서는 부모 크기(0.76·0.85·0.88·1.22)로 맞추려 했지만 파티클이 "자기 크기만"(Local) 모드라 효과가 없었음 → 계층 크기를 따르게 바꾸고
    // 크기 = 구경/88 (88mm = 지금 그대로, 122mm 1.39배, 76mm 0.87배, 기관총 7.62mm 0.09배)
    private Transform _haze;
    private bool _hazeTried;
    private void ScaleHazeToCaliber()
    {
        if (!_hazeTried)
        {
            _hazeTried = true;
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name.Contains("FlyBy") || t.name.Contains("HeatHaze")) { _haze = t; break; }
            if (_haze != null)
                foreach (var ps in _haze.GetComponentsInChildren<ParticleSystem>(true)) { var m = ps.main; m.scalingMode = ParticleSystemScalingMode.Hierarchy; }
        }
        if (_haze == null || shell == null) return;
        float k = Mathf.Clamp(shell.caliber / 88f, 0.05f, 2f);
        Vector3 ps0 = _haze.parent != null ? _haze.parent.lossyScale : Vector3.one;
        _haze.localScale = new Vector3(k / Mathf.Max(1e-4f, ps0.x), k / Mathf.Max(1e-4f, ps0.y), k / Mathf.Max(1e-4f, ps0.z));
    }

    // ── 예광 꼬리 길이·굵기를 구경에 맞춤 (예전: 모든 탄이 굵기 0.5m, 꼬리 0.075초 ≈ 60m로 같았음 — 기관총 총알도 포탄만 한 꼬리)
    //  굵기: 88mm 0.5m 기준 구경^0.8 비례 (76mm 0.45, 122mm 0.65), 총알 0.06m
    //  길이: 88mm 30m 기준 구경 비례 (76mm 26m, 122mm 42m), 총알 8m. 날아가는 속도에 맞춰 시간으로 바꿈
    //  타는 시간: 포탄 2초(PzGr 39 예광제 기록), 총알 3초(소련 T-46 예광탄 기록)
    public const float TracerWidth88 = 0.5f, TracerLength88 = 30f, BulletTracerWidth = 0.06f, BulletTracerLength = 8f;
    private void ConfigureTracer()
    {
        if (trail == null || shell == null) return;
        float cal = Mathf.Max(1f, shell.caliber);
        bool bullet = IsBullet;
        trail.widthMultiplier = bullet ? BulletTracerWidth : TracerWidth88 * Mathf.Pow(cal / 88f, 0.8f);
        float len = bullet ? BulletTracerLength : TracerLength88 * (cal / 88f);
        trail.time = len / Mathf.Max(100f, shell.muzzleVelocity);
        burnTime = bullet ? 3f : 2f;
    }

    public void Initialize(Vector3 position, Vector3 direction)
    {
        ScaleHazeToCaliber();
        ConfigureTracer();
        fuzeArmed = false;
        fuzeTimer = 0f;
        hasFuzeOrigin = false;
        fuzeOrigin = Vector3.zero;
        _detonated = false;
        _exitPending = false;
        _bulletCracked = false;

        id = System.Threading.Interlocked.Increment(ref idSeq);
        isPenetratingTerrain = false;
        ricochetChance = 0;
        penCount = 0;
        flightTime = 0.0f;
        pos = position;
        prevPos = pos;
        dir = direction.normalized;
        pen = shell.penetrationPower;
        radius = (shell.caliber * 0.001f) * 0.5f;
        velocity = dir * shell.muzzleVelocity;
        lifeTime = shell.lifeTime;
        float invMass = 1.0f / Mathf.Max(1e-6f, shell.projectileMass);
        float r = Mathf.Max(1e-6f, shell.caliber * 0.001f) * 0.5f;
        refArea = Mathf.PI * r * r * shell.refAreaScale;
        k = 0.5f * airDensity * shell.dragCoeff * refArea * invMass;
        isInitialized = true;
    }

    private void FixedUpdate()
    {
        if (!isInitialized) return;

        float dt = Time.fixedDeltaTime;
        flightTime += dt;
        if (flightTime > lifeTime)
        {
            PoolManager.Instance.Return(gameObject);
            return;
        }

        prevPos = pos;

        Vector3 vRel = velocity - windWorld;
        speed = vRel.magnitude + 1e-6f;
        Vector3 g = Physics.gravity + (-k * vRel * speed);

        velocity += g * dt;
        pos += velocity * dt;

        NotifyNearbyAI(prevPos, pos);
        if (IsBullet) TryBulletCrack(prevPos, pos);
        else TryReportFlyby(dt);
        // 지난 걸음에 신관이 작동했고 터지는 지점이 이번 걸음 안에 있으면: 거기까지만 가서 터짐
        // (장갑에 걸음 끝 무렵 맞아 터질 곳이 다음 걸음으로 넘어간 경우)
        Vector3 stepEnd = pos;
        if (fuzeArmed && hasFuzeOrigin && !_detonated)
        {
            Vector3 step = pos - prevPos;
            float len = step.magnitude;
            float along = len > 1e-5f ? Vector3.Dot(fuzeOrigin - prevPos, step / len) : 0f;
            if (along <= len)
            {
                if (along > 0.02f) HandleImpactSegment(prevPos, prevPos + step / len * along, maxImpactChainPerStep);
                if (!_detonated) { pos = fuzeOrigin; ExplodeNow(); }
                XRayHitCam.NotifyShellStep(id, pos);
                return;
            }
        }
        HandleImpactSegment(prevPos, stepEnd, maxImpactChainPerStep);
        if (_exitPending && !_detonated && gameObject.activeInHierarchy && Vector3.Dot(pos - _exitHit.point, _exitDir) >= 0f)
        {
            _exitPending = false;
            if (!ExitThroughFarArmor()) return;      // 반대편 장갑에 박혀 멈춤
        }
        if (_detonated)
        {
            XRayHitCam.NotifyShellStep(id, pos);  // 경로는 터진 곳에서 끝
            return;
        }

        transform.position = pos;
        XRayHitCam.NotifyShellStep(id, pos);      // 피격 분석 창: 관통 후 내부 경로 기록
        TickFuze(dt);
    }

    private void TryBulletCrack(Vector3 a, Vector3 b)
    {
        if (_bulletCracked || CameraController.cameraInstance == null) return;
        Vector3 ear = CameraController.cameraInstance.transform.position;
        Vector3 ab = b - a; float L2 = ab.sqrMagnitude;
        if (L2 < 1e-6f) return;
        float t = Mathf.Clamp01(Vector3.Dot(ear - a, ab) / L2);
        Vector3 c = a + ab * t;
        float d = Vector3.Distance(c, ear);
        if (d > 5f || t <= 0f || t >= 1f) return;     // 지나가는 순간만 (맞기 직전·직후는 피탄음으로)
        _bulletCracked = true;
        BulletAudio.Crack(c, d);
    }

    private void TryReportFlyby(float dt)
    {
        if (VignetteFlybyController.Instance == null) return;
        if (CameraController.cameraInstance == null) return;

        Vector3 camPos = CameraController.cameraInstance.transform.position;
        float dist = Vector3.Distance(pos, camPos);
        if (dist > flybyRadius) return;

        // 가까울수록 강하게 (선형)
        float closeness = 1f - (dist / flybyRadius);
        float amount = closeness * flybyBoostPerSecond * dt;
        VignetteFlybyController.Instance.Boost(amount);
    }

    private void HandleImpactSegment(Vector3 start, Vector3 end, int depth)
    {
        if (depth <= 0) return;

        Vector3 seg = end - start;
        float segLen = seg.magnitude;
        if (segLen <= 1e-6f) return;

        Vector3 segDir = seg / segLen;

        if (!Physics.SphereCast(start, radius, segDir, out RaycastHit hit, segLen, worldMask, QueryTriggerInteraction.Ignore))
            return;

        int layerBit = 1 << hit.collider.gameObject.layer;
        float cosToNormal = Mathf.Clamp(Vector3.Dot(-segDir, hit.normal.normalized), -1f, 1f);
        float angleToNormal = Mathf.Acos(cosToNormal) * Mathf.Rad2Deg;

        // 카메라 흔들림 — 플레이어 탱크 hit이면 (지면 제외) 항상 발동
        // 모듈/장갑/월드 분기와 무관하게 통합 처리
        if (!IsBullet && hit.collider.transform.root.CompareTag("Player") &&
            (groundMask.value & layerBit) == 0)
        {
            TryTriggerHitShake(segDir);
        }

        // 피격 사운드 — 모듈/장갑/지면/월드 어디든 명중 시 항상 재생
        // 분기 전에 호출해서 조기 return으로 누락되지 않게
        // 땅이면 흙 소리(고폭탄은 폭발+흙), 장갑·전차·그 밖은 쇳소리 "깡"
        // 전차 장갑에 맞았으면 "깡" 소리와 불꽃은 결과(관통·비관통·도탄)를 정한 뒤 HandleArmorHit에서 따로 냄
        //  (예전엔 도탄도 관통·비관통과 똑같은 폭발 불꽃 + "깡"이 먼저 나고, 그 위에 도탄음이 겹쳤음)
        ArmorManager armorZone = (hitMeshMask.value & layerBit) != 0 ? FindZone(hit.point) : null;
        var hitProp = hit.collider.GetComponentInParent<PenetrableProp>();
        bool soft = (groundMask.value & layerBit) != 0 || (hitProp != null && !hitProp.metal);
        if (IsBullet)
        {
            // 총알: 흙·나무에 박히는 소리, 장갑이 아닌 쇠붙이엔 "땅" (장갑은 결과를 정한 뒤 HandleArmorHit에서)
            if (soft) BulletAudio.Dirt(hit.point);
            else if (armorZone == null && (moduleMask.value & layerBit) == 0) BulletAudio.Metal(hit.point, false);
        }
        else
        {
            if (soft)
                shellSoundController.PlayGroundHit(hit.point, shell != null && shell.type == AmmoType.HE);   // 흙·나무·벽돌
            else if (armorZone == null)
                shellSoundController.PlayHit(hit.point);
            CommanderHatch.ReportImpact(hit.point, shell != null && shell.type == AmmoType.HE);
            PlayerTankFoley.ReportHit(hit.collider);
        }   // 내 전차에 맞았으면 강철 울림   // 해치 밖에 나온 전차장이 튄 파편에 다칠 수 있음

        if ((moduleMask.value & layerBit) != 0 && HandleModuleHit(hit, segDir, segLen, depth))
            return;

        // 폭발 불꽃: 장갑은 HandleArmorHit에서, 땅에 맞은 철갑탄은 불꽃 없이 흙만 (HandleGroundHit) — 고폭탄만 땅에서도 폭발
        bool groundHit = (groundMask.value & layerBit) != 0;
        if (!IsBullet && armorZone == null && !(groundHit && shell.type != AmmoType.HE)) SpawnExplosion(hit);

        if ((groundMask.value & layerBit) != 0)
        {
            HandleGroundHit(hit, segDir, angleToNormal);
            return;
        }

        if ((hitMeshMask.value & layerBit) != 0)
        {
            ArmorManager zone = armorZone;
            if (zone != null)
            {
                bool penetrated = HandleArmorHit(hit, segDir, cosToNormal, angleToNormal, zone);
                if (!IsBullet) PlayerTankFoley.ReportArmorResult(hit.collider, penetrated, hit.point, segDir, shell != null ? shell.caliber : 85f);   // 내 전차: 관통 = 실내 파편 소리, 비관통 = 안에서 "깡"
                if (penetrated)
                    ContinueAfterPenetration(hit, segDir, segLen, depth);
                return;
            }

            bool worldPassed = HandleWorldHit(hit, segDir, angleToNormal);
            if (worldPassed)
                ContinueAfterPenetration(hit, segDir, segLen, depth);
            return;
        }

        bool passed = HandleWorldHit(hit, segDir, angleToNormal);
        if (passed)
            ContinueAfterPenetration(hit, segDir, segLen, depth);
    }

    private void ContinueAfterPenetration(RaycastHit hit, Vector3 segDir, float segLen, int depth)
    {
        if (_detonated) return;
        float remain = segLen - hit.distance;
        if (remain <= 1e-4f) return;

        // 신관이 작동했으면 터지는 지점까지만 가서 거기서 터짐 (실제로는 터지는 순간 탄이 사라짐).
        // 예전에는 한 물리 걸음(10m 넘게)을 끝까지 간 뒤 걸음 끝에서 터뜨려서, 그 사이 승무원·반대편 장갑까지 뚫고 지나갔음
        if (fuzeArmed && hasFuzeOrigin)
        {
            float toFuze = Vector3.Dot(fuzeOrigin - pos, segDir);
            if (toFuze <= remain)
            {
                if (toFuze > 0.02f) HandleImpactSegment(pos, pos + segDir * toFuze, depth - 1);   // 가는 길의 승무원·부품
                if (!_detonated) { pos = fuzeOrigin; ExplodeNow(); }
                return;
            }
        }

        Vector3 newStart = pos;
        Vector3 newEnd = newStart + segDir * remain;
        HandleImpactSegment(newStart, newEnd, depth - 1);
    }

    // ── 장갑 파편 (스폴, behind-armor debris) ─────────────────────────
    // 관통하는 순간 장갑 안쪽 면이 깨지며 쇳조각이 포탄 진행 방향으로 원뿔 모양(반각 35°)으로 쏟아짐.
    // 실제 전차 승무원 사상의 큰 원인. 포탄이 굵을수록, 장갑을 남은 힘으로 뚫을수록 조각이 많고 셈.
    //  - 조각 수 = 구경×0.35 + 남은 관통력×0.1 (12~70)  · 사거리 = 2.5m + 구경×0.012
    //  - 조각 하나 피해 = 구경×0.22 × (0.6~1, 남은 관통력에 따라) × 거리 감쇠
    //  - 한 부품·승무원이 받는 합계는 구경×0.8까지 (122mm ≈ 98, 88mm ≈ 70, 76mm ≈ 61; 승무원 체력 75)
    [Header("Spall (관통 시 장갑 파편)")]
    [SerializeField] private float spallConeDeg = 35f;
    private static readonly RaycastHit[] _spallHits = new RaycastHit[24];
    private readonly System.Collections.Generic.Dictionary<ModuleDamageController, float> _spallDmg = new System.Collections.Generic.Dictionary<ModuleDamageController, float>();

    /// <param name="strength">1 = 관통 파편. 비관통 스캐빙은 0~0.45 (조각 수·조각 피해·상한을 함께 줄임)</param>
    private void SpawnSpall(Vector3 point, Vector3 dir, float penLeft, float strength = 1f)
    {
        if (shell == null || dir.sqrMagnitude < 1e-8f || strength <= 0.01f) return;
        dir.Normalize();
        float cal = shell.caliber;
        int rays = Mathf.Clamp(Mathf.RoundToInt((cal * 0.35f + penLeft * 0.1f) * Mathf.Sqrt(strength)), strength < 1f ? 4 : 12, 70);
        float len = (2.5f + cal * 0.012f) * (strength < 1f ? 0.6f : 1f);
        float perRay = cal * 0.22f * (0.6f + 0.4f * Mathf.Clamp01(penLeft / 50f)) * Mathf.Sqrt(strength);
        float cap = cal * 0.8f * strength;
        Vector3 start = point + dir * 0.12f;   // 막 뚫은 장갑 안쪽
        int mask = fragmentHitMask.value | occluderMask.value | hitMeshMask.value;   // 겉면 메시까지 막음 (장갑 구역 상자 사이 틈)
        Vector3 u = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.right).normalized, w = Vector3.Cross(dir, u);
        float cosMax = Mathf.Cos(spallConeDeg * Mathf.Deg2Rad);
        bool prevBack = Physics.queriesHitBackfaces;
        Physics.queriesHitBackfaces = true;   // 안에서 밖으로 나가는 조각이 겉면 메시 안쪽 면에 걸리게
        _spallDmg.Clear();
        XRayHitCam.NotifyBurstBegin(id, start);
        for (int i = 0; i < rays; i++)
        {
            float cosT = Mathf.Lerp(1f, cosMax, UnityEngine.Random.value), sinT = Mathf.Sqrt(Mathf.Max(0f, 1f - cosT * cosT));
            float phi = UnityEngine.Random.value * Mathf.PI * 2f;
            Vector3 d = dir * cosT + (u * Mathf.Cos(phi) + w * Mathf.Sin(phi)) * sinT;
            int n = Physics.RaycastNonAlloc(start, d, _spallHits, len, mask, QueryTriggerInteraction.Collide);
            float best = float.MaxValue; int bi = -1;
            for (int k = 0; k < n; k++) if (_spallHits[k].distance < best) { best = _spallHits[k].distance; bi = k; }
            if (bi < 0) { if (XRayHitCam.FragmentsWanted) XRayHitCam.NotifyFragmentRay(start, start + d * len, false); continue; }
            var h = _spallHits[bi];
            var mod = (fragmentHitMask.value & (1 << h.collider.gameObject.layer)) != 0 ? h.collider.GetComponentInParent<ModuleDamageController>() : null;
            if (XRayHitCam.FragmentsWanted) XRayHitCam.NotifyFragmentRay(start, h.point, mod != null);
            if (mod == null) continue;   // 반대편 장갑 등에 막힘
            float dmg = perRay * (1f - 0.7f * h.distance / len);
            _spallDmg.TryGetValue(mod, out float sum);
            _spallDmg[mod] = Mathf.Min(cap, sum + dmg);
        }
        Physics.queriesHitBackfaces = prevBack;
        XRayHitCam.NotifyBurstEnd();
        foreach (var kv in _spallDmg) if (kv.Key != null) kv.Key.TakeDamage(kv.Value, DamageType.Fragment);
        Debug.Log($"[SPALL] {shell.shellName} 조각 {rays}개 → 맞은 부품·승무원 {_spallDmg.Count}");
    }

    private bool HandleModuleHit(RaycastHit hit, Vector3 segDir, float segLen, int depth)
    {
        ModuleDamageController module = hit.collider.GetComponentInParent<ModuleDamageController>();
        if (module == null) return false;

        // 포탄 자체가 부품·승무원을 뚫고 지나감: 구경에 비례 (88mm 기준 = moduleDirectDamage)
        if (IsBullet)
        {
            bool crew = module.Type == ModuleType.Commander || module.Type == ModuleType.Gunner || module.Type == ModuleType.Loader
                        || module.Type == ModuleType.Driver || module.Type == ModuleType.MachineGunner;
            float dmg = crew ? UnityEngine.Random.Range(30f, 55f) : 2f;
            module.TakeDamage(dmg, DamageType.DirectHit);
            if (crew && hit.collider.transform.root.CompareTag("Player"))
            {
                CameraController.cameraInstance?.TriggerHitShake(segDir, 0.8f);
                Debug.Log($"[BULLET] {module.name} 피격 (총알) 피해 {dmg:0}");
            }
            PoolManager.Instance.Return(gameObject);   // 사람·부품에 박힘
            return true;
        }
        module.TakeDamage(moduleDirectDamage * Mathf.Clamp(shell != null ? shell.caliber / 88f : 1f, 0.5f, 2f), DamageType.DirectHit);

        bool penetrated = HandleObjectPenetration(hit, segDir);
        if (!penetrated) return true;

        ContinueAfterPenetration(hit, segDir, segLen, depth);
        return true;
    }

    private ArmorManager FindZone(Vector3 point)
    {
        Collider[] cols = Physics.OverlapSphere(point, zoneSearchRadius, armorZoneMask, QueryTriggerInteraction.Collide);
        if (cols == null || cols.Length == 0) return null;

        ArmorManager best = null;
        float bestD = float.MaxValue;

        for (int i = 0; i < cols.Length; i++)
        {
            ArmorManager z = cols[i].GetComponentInParent<ArmorManager>();
            if (!z) continue;

            Vector3 cp = cols[i].ClosestPoint(point);
            float d = (cp - point).sqrMagnitude;
            if (d < bestD)
            {
                bestD = d;
                best = z;
            }
        }

        return best;
    }

    private void TryTriggerHitShake(Vector3 segDir)
    {
        if (CameraController.cameraInstance == null) return;

        // 속도비 (현재 속도 / 머즐 속도) — 0~1
        float speedRatio = Mathf.Clamp01(speed / Mathf.Max(1e-3f, shell.muzzleVelocity));

        // 무게비 — 30kg 기준 정규화 (이전엔 1kg+ 다 1.0이라 변별력 없었음)
        float massRatio = Mathf.Clamp01(shell.projectileMass / 30f);

        float intensity = speedRatio * massRatio;
        CameraController.cameraInstance.TriggerHitShake(segDir, intensity);
    }

    /// <summary>맞은 전차의 차체를 포탄 운동량만큼 출렁이게 함 (TankBodySway). fraction = 전달되는 운동량 비율</summary>
    private void RockTarget(ArmorManager zone, Vector3 segDir, float fraction)
    {
        if (IsBullet) return;   // 총알은 전차를 흔들지 못함
        if (zone == null || shell == null) return;
        var sway = zone.GetComponentInParent<TankBodySway>();
        if (sway == null) return;
        if (shell.type == AmmoType.HE) fraction *= 1.4f;      // 고폭탄은 폭풍이 차체를 더 밂
        sway.Hit(segDir, shell.projectileMass, velocity.magnitude, fraction);
    }

    /// <summary>
    /// 도탄 기준 각도 (장갑면 법선에서 벗어난 각도). 실제 사격 시험을 바탕으로:
    ///  - 탄두 모양(ShellData.baseRicochetAngleDeg): 뾰족한 철갑탄(BR-471·BR-365K) 약 60°,
    ///    캡을 씌운·둥근 탄두(PzGr 39 APCBC·BR-350B) 약 70°, 고폭탄은 맞으면 바로 터져 거의 튕기지 않음(80°)
    ///  - 구경 대 장갑 두께: 포탄이 장갑보다 굵을수록 장갑을 눌러 뚫어서 잘 안 튕김.
    ///    두께/구경 비가 1보다 작으면 그만큼 기준이 올라가고(최대 +10°), 0.5보다 작으면(장갑이 구경 절반도 안 됨) 튕기지 않음
    /// </summary>
    private float RicochetThresholdDeg(ArmorManager zone)
    {
        float th = zone.GetRicochetThresholdDeg(shell.baseRicochetAngleDeg);
        float tOverD = zone.GetBaseArmorMm() / Mathf.Max(1f, shell.caliber);
        if (tOverD < 0.5f) return 91f;
        if (tOverD < 1f) th += (1f - tOverD) * 20f;
        return Mathf.Min(th, 88f);
    }

    /// <summary>
    /// 경사 장갑의 유효 두께. 예전엔 모든 포탄에 두께 / cos(각도)를 그대로 썼음.
    /// 실제로는 포탄이 장갑보다 굵을수록(두께/구경 비가 작을수록) 경사의 이득이 줄어듦 — 굵은 포탄은 장갑을 "눌러" 뚫어서
    /// 비스듬해도 덜 미끄러짐 (사격 시험 기반의 경사 보정표: 두께/구경 0.8에서 45°면 약 1.27배, 1.0이면 약 1.35배, 그보다 두꺼우면 1/cos 이상).
    /// 그래서 경사 배율 = (1/cos)^n, n = 두께/구경에 따라 0.55 ~ 1.05 (두께 = 구경×0.8 → 0.69, 구경과 같음 → 0.87).
    ///  예) IS-2 122mm vs 티거 정면 100mm(비 0.82): 45°로 각을 줘도 약 128mm (예전 141mm) → 1.2km(관통력 약 141mm)에서 뚫림, 55° 이상이면 막힘
    ///      티거 88mm vs T-34 정면 45mm·60° 경사(비 0.51): 약 66mm (예전 90mm) — 굵은 포 앞에서 T-34 경사 장갑이 덜 통했던 기록과 맞음
    ///      T-34 76mm vs 티거 100mm(비 1.31): 경사 이득이 조금 더 커짐 (얇은 포탄은 비스듬하면 더 잘 막힘)
    /// </summary>
    private float EffectiveArmorMm(float baseMm, float cosToNormal)
    {
        float c = Mathf.Max(minCosForArmor, cosToNormal);
        float tOverD = baseMm / Mathf.Max(1f, shell != null ? shell.caliber : baseMm);
        float n = Mathf.Clamp(0.69f + 0.9f * (tOverD - 0.8f), 0.55f, 1.05f);
        return baseMm * Mathf.Pow(1f / c, n);
    }

    private bool HandleArmorHit(RaycastHit hit, Vector3 segDir, float cosToNormal, float angleToNormal, ArmorManager zone)
    {
        bool onPlayer = hit.collider.transform.root.CompareTag("Player");
        // 총알이 큐폴라 관측창(방탄유리)에 맞음 → 유리에 박혀 금이 감 (안에서 보면 그 창이 흐려짐). 유리가 막으므로 여기서 끝
        if (IsBullet && onPlayer && TigerInteriorView.ReportBulletHit(hit.point, segDir))
        {
            BulletAudio.Glass(hit.point);
            EnemyMgFx.ArmorPing(hit.point, Vector3.Reflect(segDir, hit.normal), hit.normal);
            PoolManager.Instance.Return(gameObject);
            return false;
        }
        float ricTh = RicochetThresholdDeg(zone);
        // 기준 각도 ±4° 안에서는 튕길 수도, 박힐 수도 있음 (실제 사격 시험처럼 칼같이 갈리지 않음)
        float ricChance = Mathf.InverseLerp(ricTh - 4f, ricTh + 4f, angleToNormal);
        if (shell.canRicochet && ricChance > 0f && UnityEngine.Random.value < ricChance)
        {
            Debug.Log($"[RICOCHET] zone={zone.zoneName} angle={angleToNormal:0.0} threshold={ricTh:0.0}");
            if (IsBullet)
            {
                EnemyMgFx.ArmorPing(hit.point, Vector3.Reflect(segDir, hit.normal), hit.normal);
                BulletAudio.Ricochet(hit.point, onPlayer);
            }
            else
            {
                SpawnImpactDecal(hit, ImpactType.Ricochet);
                RicochetSparks.Emit(hit.point, Vector3.Reflect(segDir, hit.normal), hit.normal, shell.caliber);   // 도탄: 폭발 없이 튕겨 나가는 쪽으로 불똥 줄기
            }
            RockTarget(zone, segDir, 0.35f);           // 스치며 튕김: 일부만 전달 (튕기기 전 속도 기준)
            HandleRicochet(hit, segDir);
            if (isPlayerShell) OnEnemyRicocheted?.Invoke();
            XRayHitCam.NotifyArmorRicochet(id, isPlayerShell, zone, hit.point, segDir, hit.normal, velocity, angleToNormal, zone.GetBaseArmorMm(), ricTh, shell);   // velocity = 튕겨 나간 뒤 방향

            return false;
        }

        float baseArmorMm = zone.GetBaseArmorMm();
        float effectiveMm = EffectiveArmorMm(baseArmorMm, cosToNormal);
        // 장갑 위에 걸어 둔 예비 궤도를 먼저 지났으면 그만큼 더 (궤도 한 짝 ≈ 20mm, 비스듬하면 더 두껍게)
        if (SpareTrackArmor.Crossed(hit.collider.transform.root, hit.point, segDir, out float trackCos))
        {
            float extra = EffectiveArmorMm(SpareTrackArmor.LinkMm, trackCos);
            effectiveMm += extra;
            Debug.Log($"[SPARE TRACK] zone={zone.zoneName} 예비 궤도 +{extra:0}mm");
        }

        float vNow = velocity.magnitude;
        float v0 = Mathf.Max(1e-3f, shell.muzzleVelocity);
        float scale = Mathf.Pow(Mathf.Clamp01(vNow / v0), shell.penVelocityExponent);
        scale = Mathf.Max(shell.minPenScale, scale);

        float penMm = shell.penetrationPower * scale;

        if (IsBullet && penMm < effectiveMm)
        {
            // 총알이 장갑에 막힘: 작은 불똥 + "땅" (자국·폭발·스캐빙 없음)
            EnemyMgFx.ArmorPing(hit.point, Vector3.Reflect(segDir, hit.normal), hit.normal);
            BulletAudio.Metal(hit.point, onPlayer);
            PoolManager.Instance.Return(gameObject);
            return false;
        }

        if (penMm >= effectiveMm)
        {
            float penLeft = penMm - effectiveMm;
            Debug.Log($"[PEN] zone={zone.zoneName}, original pen ={pen:0}, effective pen={penMm:0}, original armor ={baseArmorMm:0}, eff={effectiveMm:0} angleN={angleToNormal:0}");
            SpawnImpactDecal(hit, ImpactType.Penetration);
            SpawnExplosion(hit);
            shellSoundController.PlayHit(hit.point);
            // 뚫린 구멍에서 몇 초 동안 연기가 피어오름 (신관이 작동해 안에서 터질 탄이면 더 짙고 오래)
            RicochetSparks.HoleSmoke(hit.point, hit.normal, hit.collider.transform, shell.caliber,
                                     shell.canExplode && effectiveMm >= shell.fuzeSensitivity);
            RockTarget(zone, segDir, 0.8f);            // 관통: 대부분 안에서 멈추며 전달
            if (isPlayerShell) OnEnemyPenetrated?.Invoke();
            XRayHitCam.NotifyArmorPenetration(id, isPlayerShell, zone, hit.point, segDir, angleToNormal, baseArmorMm, effectiveMm, penMm, shell);
            SpawnSpall(hit.point, segDir, penLeft);    // 장갑 안쪽으로 쏟아지는 쇳조각 (신관과 상관없이 늘)
            if (hit.collider.transform.root.CompareTag("Player"))
                TigerInteriorView.ReportPenetration(hit.point, segDir, shell.caliber);   // 내 전차: 포탑·차체 안쪽 벽에도 관통 자국
            FindExitPoint(hit, segDir);
            if (shell.canExplode)
                TryArmFuzeAfterPen(effectiveMm, hit.point, segDir, penLeft / Mathf.Max(1e-3f, penMm));

            return HandleArmorPenetration(hit, segDir, penMm, penLeft);
        }

        Debug.Log($"[NO PEN] zone={zone.zoneName}, original pen ={pen:0}, effective pen={penMm:0} eff={effectiveMm:0} angleN={angleToNormal:0}");
        // 뚫지 못해도 아주 무거운 포탄(100mm 이상)이 거의 뚫을 만큼 세게 맞으면 장갑 안쪽 면이 깨져 떨어져 나옴(스캐빙).
        // 122mm에 맞은 티거 승무원이 관통 없이도 다치거나 장비가 망가졌다는 기록이 많음. 관통의 75% 이상일 때, 세기는 관통 직전일수록 강하게(최대 관통 파편의 45%)
        float ratio = penMm / Mathf.Max(1f, effectiveMm);
        if (shell.caliber >= 100f && ratio >= 0.75f && shell.type != AmmoType.HE)
            SpawnSpall(hit.point, segDir, 0f, 0.45f * Mathf.InverseLerp(0.75f, 1f, ratio));
        SpawnImpactDecal(hit, ImpactType.NoPenetration);
        SpawnExplosion(hit);
        shellSoundController.PlayHit(hit.point);
        RockTarget(zone, segDir, 1f);                  // 비관통: 장갑에서 멈추며 전부 전달
        if (isPlayerShell) OnEnemyNoPenetration?.Invoke();
        XRayHitCam.NotifyArmorNoPenetration(id, isPlayerShell, zone, hit.point, segDir, hit.normal, angleToNormal, baseArmorMm, effectiveMm, penMm, shell);
        if (shell.type == AmmoType.HE) ExplodeAt(hit.point - segDir * 0.08f);     // 장갑 겉면에서 (안으로는 못 들어감)
        else PoolManager.Instance.Return(gameObject);
        return false;
    }

    private bool HandleWorldHit(RaycastHit hit, Vector3 segDir, float angleToNormal)
    {
        if (isPenetratingTerrain) return false;

        int layerBit = 1 << hit.collider.gameObject.layer;

        if ((groundMask.value & layerBit) != 0)
        {
            HandleGroundHit(hit, segDir, angleToNormal);
            return false;
        }

        return HandleObjectPenetration(hit, segDir);
    }

    private void HandleRicochet(RaycastHit hit, Vector3 dirN, bool metalSound = true)
    {
        if (ricochetChance >= maxRicochet) { PoolManager.Instance.Return(gameObject); return; }

        lifeTime = flightTime + lifeTimeAfterRicochet;

        // 모든 도탄에 사운드 재생 — 플레이어 탱크에 맞고 튕기는 케이스도 커버
        // (Spatial audio라 거리 따라 자연 감쇠됨)
        if (metalSound && !IsBullet) shellSoundController.PlayRicochet(hit.point);   // 쇠에 튕긴 소리 (땅에서 튕기면 흙 착탄음만)

        Vector3 recochetAngle = Vector3.Reflect(dirN, hit.normal).normalized;
        Vector3 axis = Vector3.Cross(hit.normal, recochetAngle);
        axis.Normalize();

        float maxRecochetAngle = Mathf.Lerp(0.0f, 6.0f, Mathf.Clamp01(shell.randomRicochetAngle));
        float angle = UnityEngine.Random.Range(-maxRecochetAngle, maxRecochetAngle);
        recochetAngle = (Quaternion.AngleAxis(angle, axis) * recochetAngle).normalized;

        float aterRicochetSpeed = speed * shell.afterRicochetEnergyPercent;
        velocity = recochetAngle * aterRicochetSpeed;
        pos = hit.point + hit.normal * exit;
        transform.position = pos;
        ricochetChance++;

    }

    private bool HandleArmorPenetration(RaycastHit hit, Vector3 segDir, float penBefore, float penLeft)
    {
        penCount++;
        if (penCount > maxPenetrations)
        {
            PoolManager.Instance.Return(gameObject);
            return false;
        }

        Vector3 dirN = segDir.sqrMagnitude > 1e-8f ? segDir.normalized : velocity.normalized;
        if (dirN.sqrMagnitude < 1e-8f)
        {
            PoolManager.Instance.Return(gameObject);
            return false;
        }

        pos = hit.point + dirN * enter;
        prevPos = pos;
        transform.position = pos;

        pen = penLeft;
        if (pen <= 0f)
        {
            if (shell.type == AmmoType.HE) ExplodeNow();
            else PoolManager.Instance.Return(gameObject);
            return false;
        }

        float keep = penBefore <= 1e-3f ? 0.5f : Mathf.Clamp01(penLeft / penBefore);
        float vScale = Mathf.Sqrt(Mathf.Max(0.05f, keep));
        vScale *= 1f - Mathf.Clamp01(penetrationSpeedLoss);

        velocity *= vScale;
        speed = velocity.magnitude;

        if (speed < minSpeedAfterPen)
        {
            if (shell.type == AmmoType.HE) ExplodeNow();
            else PoolManager.Instance.Return(gameObject);
            return false;
        }

        return true;
    }

    private bool HandleObjectPenetration(RaycastHit hit, Vector3 dirN)
    {
        if (dirN.sqrMagnitude < 1e-8f)
        {
            PoolManager.Instance.Return(gameObject);
            return false;
        }

        dirN.Normalize();

        Vector3 startInside = hit.point + dirN * enter;
        if (!TryFindExitPoint(hit.collider, startInside, dirN, out RaycastHit exitHit))
        {
            Debug.Log("[ObjPen] exit not found -> destroy");
            PoolManager.Instance.Return(gameObject);
            return false;
        }

        float thicknessM = Vector3.Distance(exitHit.point, hit.point);

        if (thicknessM < minThicknessM)
        {
            pos = hit.point + dirN * exit;
            prevPos = pos;
            transform.position = pos;
            return true;
        }

        // 맵 소품은 재질에 따라 관통 비용을 조정 (속 빈 집·얇은 철판 등, PenetrableProp)
        var prop = hit.collider.GetComponentInParent<PenetrableProp>();
        float cost = thicknessM * penCostPerMeter * (prop != null ? prop.costMultiplier : 1f);
        pen -= cost;

        if (pen <= 0f)
        {
            Debug.Log($"[ObjPen] stop thickness={thicknessM:F3} cost={cost:F1} pen<=0");
            if (shell.type == AmmoType.HE) ExplodeAt(hit.point - dirN * 0.08f);       // 맞은 벽·소품 겉면에서
            else PoolManager.Instance.Return(gameObject);
            return false;
        }

        float loss01 = Mathf.Clamp01(cost * speedLossPerCost);
        speed *= 1f - loss01;
        velocity = dirN * speed;

        if (speed < minSpeedAfterPen)
        {
            if (shell.type == AmmoType.HE) ExplodeAt(exitHit.point + dirN * 0.05f);
            else PoolManager.Instance.Return(gameObject);
            return false;
        }

        pos = exitHit.point + dirN * exit;
        prevPos = pos;
        transform.position = pos;

        Debug.Log($"[ObjPen] pass thickness={thicknessM:F3}m cost={cost:F1} pen={pen:F1} speed={speed:F1}");
        return true;
    }

    private bool TryFindExitPoint(Collider col, Vector3 entryPoint, Vector3 dirN, out RaycastHit exitHit)
    {
        exitHit = default;
        if (col == null) return false;
        if (dirN.sqrMagnitude < 1e-8f) return false;

        dirN.Normalize();

        Vector3 startInside = entryPoint + dirN * enter;
        if (col.Raycast(new Ray(startInside, dirN), out exitHit, maxDist))
            return true;

        Vector3 probeStart = entryPoint + dirN * probeDist;
        if (col.Raycast(new Ray(probeStart, -dirN), out exitHit, probeDist * 1.5f))
            return true;

        // 두꺼운 물체(집·흙 둑·차량 등): 반대편 멀리서 거꾸로 쏴서 뒤쪽 겉면을 찾음 → 통과 두께 = 물체 전체 폭
        // (위 두 방법은 0.4m보다 두꺼운 속 찬 콜라이더에서는 출구를 못 찾아 포탄이 거기서 멈춤)
        // 맵 소품(PenetrableProp)만: 바위처럼 따로 설정 안 된 두꺼운 물체는 예전처럼 포탄을 막음
        if (col.GetComponentInParent<PenetrableProp>() == null) return false;
        Vector3 farStart = entryPoint + dirN * maxDist;
        if (col.Raycast(new Ray(farStart, -dirN), out exitHit, maxDist))
            return true;

        return false;
    }

    /// <summary>
    /// 철갑유탄 신관: 장갑을 충분히 두껍게 뚫으면(fuzeSensitivity mm 이상) 작동.
    /// 터지는 곳 = 장갑을 뚫고 남은 속도 × 신관 지연(약 1ms) 만큼 더 들어간 곳 (보통 0.3~1m 안쪽, 전투실 가운데).
    /// 가는 길에 부품·승무원·반대편 장갑이 있으면 그 바로 앞에서 터짐.
    /// (예전에는 지연과 상관없이 늘 장갑 바로 안쪽 10cm에서 터져서, 파편 절반이 방금 뚫은 장갑에 막혔음)
    /// </summary>
    private void TryArmFuzeAfterPen(float traversedArmorMm, Vector3 originCandidate, Vector3 shotDir, float keepFrac = 1f)
    {
        if (!shell.canExplode || fuzeArmed) return;

        if (traversedArmorMm < shell.fuzeSensitivity)
        {
            Debug.Log($"[APHE] FUZE NOT ARMED (thin) {traversedArmorMm:0.0}mm < {shell.fuzeSensitivity:0.0}mm");
            return;
        }

        Vector3 dirN = shotDir.sqrMagnitude > 1e-8f ? shotDir.normalized : velocity.normalized;
        if (dirN.sqrMagnitude < 1e-8f) dirN = transform.forward;

        float nudge = Mathf.Max(fuzeOriginNudge, enter + 0.04f);
        // 뚫고 남은 속도 (HandleArmorPenetration과 같은 식) × 지연 = 더 들어가는 거리
        float vRes = velocity.magnitude * Mathf.Sqrt(Mathf.Max(0.05f, Mathf.Clamp01(keepFrac))) * (1f - Mathf.Clamp01(penetrationSpeedLoss));
        float travel = Mathf.Clamp(vRes * Mathf.Max(0f, shell.fuzeDelay), 0.15f, 2.5f);
        Vector3 inside = originCandidate + dirN * nudge;
        int stopMask = fragmentHitMask.value | occluderMask.value | hitMeshMask.value;
        bool prevBack = Physics.queriesHitBackfaces;
        Physics.queriesHitBackfaces = true;
        if (Physics.Raycast(inside, dirN, out RaycastHit stop, travel, stopMask, QueryTriggerInteraction.Collide))
            travel = Mathf.Max(0.05f, stop.distance - 0.08f);
        Physics.queriesHitBackfaces = prevBack;
        fuzeOrigin = inside + dirN * travel;
        fuzeDir = dirN;
        hasFuzeOrigin = true;

        fuzeArmed = true;
        fuzeTimer = Mathf.Max(0f, shell.fuzeDelay);

        Debug.Log($"[APHE] FUZE ARMED armor={traversedArmorMm:0.0}mm delay={fuzeTimer:0.000}s → 안쪽 {Vector3.Distance(originCandidate, fuzeOrigin):0.00}m에서 폭발");
    }

    private void TickFuze(float dt)
    {
        if (_detonated || !fuzeArmed || !shell.canExplode) return;

        fuzeTimer -= dt;
        if (fuzeTimer > 0f) return;

        ExplodeNow();
    }

    private void ExplodeNow()
    {
        if (_detonated) return;
        _detonated = true;
        fuzeArmed = false;
        Vector3 origin = hasFuzeOrigin ? fuzeOrigin : pos;
        pos = origin;

        XRayHitCam.NotifyBurstBegin(id, origin);   // 피격 분석 창: 파편 기록 시작
        ShellExplosion.ExplodeFragmentsFromTntGrams(
            origin: origin,
            tntGrams: shell.tntMass,
            // 전차 안에서 터질 때(철갑유탄 신관)만 겉면 메시로도 막음 (장갑 구역 상자 사이 틈으로 새지 않게).
            // 바깥에서 터진 고폭탄은 예전대로 → 궤도·포신 같은 바깥 부품에 파편이 닿음
            occluderMask: hasFuzeOrigin ? (occluderMask | hitMeshMask) : occluderMask,
            damageMask: fragmentHitMask,
            // 작약이 많을수록 파편이 크고 셈: 기준 피해 × (작약 / 100g)^(1/3) (88mm PzGr39 109g ≈ 1.03배, 85mm 77g ≈ 0.92배, 122mm 246g ≈ 1.35배)
            // 예전엔 모든 탄이 같은 기준(120)이라 한 대상이 받는 상한(기준×1.6)도 같아서, 122mm가 85mm와 다를 바 없었음
            baseDamageAtCenter: baseFragDamage * Mathf.Clamp(Mathf.Pow(Mathf.Max(1f, shell.tntMass) / 100f, 1f / 3f), 0.6f, 1.6f),
            radiusAt1Kg: radiusAt1Kg,
            raysAt1Kg: raysAt1Kg,
            includeTriggers: true,
            debug: false,
            forward: hasFuzeOrigin ? fuzeDir : Vector3.zero,
            coneDeg: hasFuzeOrigin && shell.type != AmmoType.HE ? 70f : 180f
        );
        XRayHitCam.NotifyBurstEnd();

        float explosionRadius = ShellExplosion.ComputeRadiusFromTntGrams(shell.tntMass, radiusAt1Kg);
        int candidates = Physics.OverlapSphere(origin, explosionRadius, fragmentHitMask, QueryTriggerInteraction.Collide).Length;
        bool insideOcc = Physics.CheckSphere(origin, 0.01f, occluderMask, QueryTriggerInteraction.Collide);
        _ = candidates;
        _ = insideOcc;

        PoolManager.Instance.Return(gameObject);
    }

    private void HandleGroundHit(RaycastHit hit, Vector3 dirN, float angleToNormal)
    {
        if (shell.canRicochet && angleToNormal >= shell.baseRicochetAngleDeg)
        {
            // 땅에서 튕김: 불꽃·쇠 도탄음 없이, 튕겨 나가는 쪽으로 흙을 낮게 긁어 올림 (소리는 이미 낸 흙 착탄음)
            if (IsBullet) EnemyMgFx.GroundPuff(hit.point, hit.normal);
            else RicochetSparks.EmitDirt(hit.point, dirN, hit.normal, shell.caliber, ricochet: true);
            HandleRicochet(hit, dirN, metalSound: false);
            return;
        }

        if (IsBullet) EnemyMgFx.GroundPuff(hit.point, hit.normal);
        else RicochetSparks.EmitDirt(hit.point, dirN, hit.normal, shell.caliber, ricochet: false);   // 박힘: 흙기둥
        if (shell.type == AmmoType.HE) ExplodeAt(hit.point + hit.normal * 0.1f);   // 땅 위에서
        else PoolManager.Instance.Return(gameObject);
    }

    /// <summary>그 자리에서 폭발 (고폭탄이 맞은 곳). 신관 지연 위치는 쓰지 않음</summary>
    private void ExplodeAt(Vector3 point)
    {
        pos = point;
        hasFuzeOrigin = false;
        ExplodeNow();
    }

    private void SpawnExplosion(RaycastHit hit)
    {
        if (explosionPrefab == null) return;

        GameObject go = PoolManager.Instance.Spawn(explosionPrefab, hit.point + hit.normal * enter, Quaternion.LookRotation(hit.normal));
        if (go == null) return;

        ParticleSystem ps = go.GetComponentInChildren<ParticleSystem>();
        float delay = ps ? ps.main.duration + ps.main.startLifetime.constantMax + 0.5f : 1.3f;
        PoolManager.Instance.ReturnDelayed(go, delay);
    }

    // 들어간 전차의 반대편 겉면: 탄 진행 방향 멀리서 거꾸로 쏴서 같은 전차 겉면 중 처음 걸리는 곳 = 탄이 빠져나갈 자리
    private void FindExitPoint(RaycastHit entry, Vector3 dir)
    {
        _exitPending = false;
        Transform root = entry.collider.transform.root;
        const float L = 14f;
        Vector3 from = entry.point + dir * L;
        var hits = Physics.RaycastAll(from, -dir, L - 0.05f, hitMeshMask, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        foreach (var h in hits)
        {
            if (h.collider.transform.root != root) continue;
            if (Vector3.Dot(h.normal, dir) <= 0.05f) continue;          // 바깥을 향한 뒤쪽 면만
            if (h.distance < best) { best = h.distance; _exitHit = h; }
        }
        if (best == float.MaxValue) return;
        _exitDir = dir;
        _exitIsPlayer = root.CompareTag("Player");
        _exitPending = true;
    }

    // 반대편 장갑을 안에서 밖으로: 남은 관통력이 그 장갑의 유효 두께보다 크면 뚫고 나감(출구 구멍), 아니면 박혀 멈춤
    // 반환: 탄이 계속 날아가면 true
    private bool ExitThroughFarArmor()
    {
        float cos = Mathf.Clamp01(Vector3.Dot(_exitDir, _exitHit.normal));
        ArmorManager zone = FindZone(_exitHit.point);
        float farMm = zone != null ? EffectiveArmorMm(zone.GetBaseArmorMm(), cos) : 0f;
        if (pen < farMm)
        {
            Debug.Log($"[EXIT STOP] 반대편 장갑에 박힘: 남은 관통력 {pen:0} < 유효 두께 {farMm:0}");
            pos = _exitHit.point - _exitDir * 0.05f;
            transform.position = pos;
            XRayHitCam.NotifyShellStep(id, pos);
            PoolManager.Instance.Return(gameObject);
            return false;
        }
        pen -= farMm;
        Debug.Log($"[EXIT] 반대편 장갑을 뚫고 나감: 유효 두께 {farMm:0}, 남은 관통력 {pen:0}");
        SpawnImpactDecal(_exitHit, ImpactType.Penetration, 1.3f);
        RicochetSparks.HoleSmoke(_exitHit.point, _exitHit.normal, _exitHit.collider.transform, shell.caliber, false);   // 출구 구멍에도 옅게       // 바깥: 출구 구멍 (안에서 밀려 나와 들어간 구멍보다 크고 거침)
        if (_exitIsPlayer)
            TigerInteriorView.ReportPenetration(_exitHit.point, _exitDir, shell.caliber);   // 내 전차: 반대편 안쪽 벽에도 자국
        return true;
    }

    private void SpawnImpactDecal(RaycastHit hit, ImpactType type, float sizeMul = 1f)
    {
        GameObject prefab = type switch
        {
            ImpactType.Penetration => decalPenetrationPrefab,
            ImpactType.Ricochet => decalRicochetPrefab,
            ImpactType.NoPenetration => decalNoPenPrefab,
            _ => null,
        };

        if (prefab == null) return;

        int layerBit = 1 << hit.collider.gameObject.layer;
        bool isValidSurface =
            (hitMeshMask.value & layerBit) != 0 ||
            (armorZoneMask.value & layerBit) != 0;

        if (!isValidSurface) return;

        Vector3 spawnPos = hit.point + hit.normal * decalSurfaceOffset;
        Quaternion rot;
        Vector3 along = Vector3.ProjectOnPlane(velocity, hit.normal);   // 맞기 직전 탄이 가던 방향 (장갑면에 눕힘)
        if (type == ImpactType.Ricochet && along.sqrMagnitude > 1e-4f)
            rot = Quaternion.LookRotation(-hit.normal, along.normalized);   // 도탄: 긁힌 홈이 탄이 스친 방향으로 (텍스처 위쪽 = 빠져나간 쪽)
        else
        {
            rot = Quaternion.LookRotation(-hit.normal, Mathf.Abs(Vector3.Dot(hit.normal, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up);
            rot *= Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f));
        }

        GameObject decal = PoolManager.Instance.Spawn(prefab, spawnPos, rot);
        if (decal == null) return;

        // 1) 부모 연결 전에 월드 스케일 먼저 세팅
        //    (이 시점엔 부모 없으므로 localScale = worldScale)
        // 데칼 프로젝터는 크기 고정 모드라 변환 배율로는 안 커짐 → 프로젝터 크기를 구경에 맞춰 직접 정함
        //  관통: 지름 4.5×구경 (구멍 + 맨 쇠 고리 + 그을음), 비관통: 3.5×구경, 도탄: 폭 2.5×구경 · 길이 8×구경
        decal.transform.localScale = prefab.transform.localScale;
        var proj = decal.GetComponent<UnityEngine.Rendering.Universal.DecalProjector>();
        if (proj == null) proj = decal.GetComponentInChildren<UnityEngine.Rendering.Universal.DecalProjector>();
        if (proj != null)
        {
            float cal = Mathf.Max(0.02f, shell.caliber * 0.001f);
            Vector2 sz = type == ImpactType.Penetration ? new Vector2(4.5f, 4.5f) * cal
                       : type == ImpactType.Ricochet ? new Vector2(2.5f * cal, 8f * cal)
                       : new Vector2(3.5f, 3.5f) * cal;
            sz *= sizeMul;
            proj.size = new Vector3(sz.x, sz.y, 0.3f);
        }

        // 2) 그 후 부모 연결 (worldPositionStays:true → 월드 스케일 보존)
        //    Unity가 부모 lossyScale을 고려해 localScale을 자동 계산하므로
        //    실제 화면상 크기는 1)에서 정한 값 그대로 유지됨
        decal.transform.SetParent(hit.collider.transform, worldPositionStays: true);

        // 버젯 매니저 등록 — 라이프타임 대신 버젯 초과 시 LRU 회수
        if (DecalBudgetManager.Instance != null)
            DecalBudgetManager.Instance.Register(decal);
    }

    private void NotifyNearbyAI(Vector3 from, Vector3 to)
    {
        if (!isPlayerShell) return;

        var controllers = TankAIController.Active;   // 예전: 포탄마다 매 물리 프레임 씬 전체에서 찾음
        float radiusSqr = aiReactionRadius * aiReactionRadius;

        for (int i = controllers.Count - 1; i >= 0; i--)
        {
            TankAIController ai = controllers[i];
            if (ai == null) continue;

            float distSqr = DistancePointToSegmentSqr(ai.transform.position, from, to);
            if (distSqr > radiusSqr) continue;

            ai.OnNearbyShell(id, to, to - from);   // 날아온 방향도 넘김 (적이 쏜 쪽을 경계하게)
        }
    }

    private static float DistancePointToSegmentSqr(Vector3 point, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float denom = ab.sqrMagnitude;
        if (denom <= 1e-6f) return (point - a).sqrMagnitude;

        float t = Mathf.Clamp01(Vector3.Dot(point - a, ab) / denom);
        Vector3 closest = a + ab * t;
        return (point - closest).sqrMagnitude;
    }
}
