using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Timeline;
using UnityEngine.UI;

public interface ITankGunner
{
    void Aim();
    void AlignHull();
    void SetRange(float meters);
    void CeaseAction();
    void Fire();
}

public class GunnerController : TankGunner, ITankGunner
{
    [Header("Refs")]
    [SerializeField] private Camera commanderCam;
    [SerializeField] private Transform hull;
    [SerializeField] private LayerMask trackableMask;
    private CannonFireController fireController;
    private PlayerTankSoundController playerSoundController;

    [Header("Aim")]
    [SerializeField] private bool fcsHighArc = false;
    private Vector3? targetPoint;
    private LayerMask aimMask = ~0;
    private float maxAimDistance = 5000f;
    private bool isAiming;
    private Vector3 aimPoint;
    private bool isAligning;

    [Header("Range Input")]
    [SerializeField] private float rangeStep = 5f;
    [SerializeField] private float repeatDelay = 0.35f;
    [SerializeField] private float repeatRate = 0.08f;
    private float _rangeRepeatTimer = 0f;
    private int _rangeRepeatDir = 0;

    [Header("Tracking")]
    [SerializeField] private bool tracking = false;
    [SerializeField] private Transform trackingTarget;
    private Transform designatedTarget;
    [SerializeField] private float velSmoothing = 12f;
    [Tooltip("추적 조준점 부드럽게 (클수록 빨리 따라감). 조준점이 튀어 포탑·카메라가 떨리는 것을 막음")]
    [SerializeField] private float aimPointSmoothing = 10f;
    private Rigidbody _trackRb;          // 추적 대상의 물리 속도 (있으면 위치 차분 대신 사용 — 물리 스텝 때문에 생기는 속도 튐 방지)
    private Vector3 _aimSmoothed;
    private bool _hasAimSmoothed;
    private const float VelWindow = 0.1f;   // 위치 차분으로 속도를 잴 때 최소 시간 간격 (프레임마다 재면 물리 스텝 때문에 0/2배로 튐)
    private float _velSampleTime;
    private Vector3 _velRaw;
    [SerializeField] private int leadIterations = 4;
    [SerializeField] private float maxLeadTime = 6f;
    private Vector3 _prevTargetPos;
    private bool _hasPrevTarget;
    private Vector3 _targetVelSmoothed;

    protected override void Awake()
    {
        base.Awake();
        fireController = GetComponent<CannonFireController>();
        playerSoundController = GetComponent<PlayerTankSoundController>();
    }

    private void Start()
    {
        SetRange(rangeMeters);
    }

    private void Update()
    {
        bool inputBlocked = GameplayInput.Blocked;

        if (!inputBlocked)
        {
            if (Input.GetMouseButtonDown(2))
            {
                Ray ray = commanderCam.ScreenPointToRay(Input.mousePosition);
                if (RaycastPastOwnTank(ray, out RaycastHit hit))
                {
                    targetPoint = hit.point;

                    int hitLayerBit = 1 << hit.collider.gameObject.layer;
                    if ((trackableMask.value & hitLayerBit) != 0)
                    {
                        designatedTarget = hit.collider.transform;
                        float dist = Vector3.Distance(ray.origin, hit.point);
                        Debug.Log($"[Designator] TRACK target={designatedTarget.name}, point={hit.point}, dist={dist:0.0}m");
                        playerSoundController.PlayInSightCrewVoice();
                    }
                    else
                    {
                        designatedTarget = null;
                        Debug.Log($"[Designator] POINT only, point={hit.point}");
                    }
                }
                else
                {
                    designatedTarget = null;
                    Debug.Log("[Designator] no hit");
                }
            }

            // 시연용 치트: 지정(추적)한 적 전차를 0번 키로 즉시 격파
            if (Input.GetKeyDown(KeyCode.Alpha0) || Input.GetKeyDown(KeyCode.Keypad0))
                DebugDestroyTarget();
        }

        if (IsGunnerDead())
        {
            isAiming = false;
            isAligning = false;
            StopTracking();
            return;
        }

        if (!inputBlocked) HandleRangeHotkeys();

        if (isAligning)
        {
            if (AlignHullStep())
            {
                isAligning = false;
                isAiming = false;
                tracking = false;
                trackingTarget = null;
            }
        }
        else if (tracking && trackingTarget != null)
        {
            UpdateTracking(Time.deltaTime);
        }
        else if (isAiming)
        {
            AimAtWorldPoint(aimPoint);
            ApplyFcsToWorldPoint();

        }

        DriveGunPitchToTarget();
        UpdateTurretSound();
    }

    private void HandleRangeHotkeys()
    {
        if (Input.GetKeyDown(KeyCode.F)) Aim();
        if (Input.GetKeyDown(KeyCode.Mouse0)) Fire();

        if (Input.GetKeyDown(KeyCode.T))
            CeaseAction();

        if (Input.GetKeyDown(KeyCode.Y))
            AlignHull();

        if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.E))
        {
            SetRange(rangeMeters + rangeStep);
            _rangeRepeatDir = +1;
            _rangeRepeatTimer = repeatDelay;
            return;
        }

        if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.Q))
        {
            SetRange(rangeMeters - rangeStep);
            _rangeRepeatDir = -1;
            _rangeRepeatTimer = repeatDelay;
            return;
        }

        bool holdingUp = Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.E);
        bool holdingDown = Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.Q);

        if (!holdingUp && !holdingDown)
        {
            _rangeRepeatDir = 0;
            return;
        }

        if (holdingUp && holdingDown)
        {
            _rangeRepeatDir = 0;
            return;
        }

        int dir = holdingUp ? +1 : -1;
        if (dir != _rangeRepeatDir)
        {
            _rangeRepeatDir = dir;
            _rangeRepeatTimer = repeatDelay;
            return;
        }

        _rangeRepeatTimer -= Time.deltaTime;
        if (_rangeRepeatTimer <= 0f)
        {
            SetRange(rangeMeters + dir * rangeStep);
            _rangeRepeatTimer = repeatRate;
        }
    }


    /// <summary>
    /// 목표 지정 광선: 내 전차의 충돌체(큐폴라·포탑 등)는 건너뜀.
    /// 해치 안에서는 카메라가 큐폴라 안에 있어서, 그냥 쏘면 내 큐폴라에 먼저 맞아 아무것도 지정되지 않았음
    /// </summary>
    private bool RaycastPastOwnTank(Ray ray, out RaycastHit best)
    {
        best = default;
        Transform own = hull != null ? hull.root : transform.root;
        var hits = Physics.RaycastAll(ray, maxAimDistance, aimMask, QueryTriggerInteraction.Ignore);
        float bestD = float.MaxValue;
        foreach (var h in hits)
        {
            if (h.collider == null || h.collider.transform.IsChildOf(own)) continue;
            if (h.distance < bestD) { bestD = h.distance; best = h; }
        }
        return bestD < float.MaxValue;
    }

    public void Aim()
    {
        if (!targetPoint.HasValue)
        {
            Debug.LogWarning("[Gunner] No designated point. Use middle mouse to designate a point first.");
            return;
        }

        if (designatedTarget != null)
        {
            trackingTarget = designatedTarget;
            StartTracking();
            isAiming = false;
            return;
        }

        StopTracking();
        isAiming = true;
        aimPoint = targetPoint.Value;
    }

    public void AlignHull()
    {
        isAiming = false;
        isAligning = true;
    }

    private bool AlignHullStep()
    {
        if (IsGunnerDead())
        {
            isAligning = false;
            return true;
        }

        // 차체 정면으로: 조준과 같은 관성(서서히 돌기 시작해 부드럽게 멈춤)으로, 부모 기준 좌우 회전만
        float yawError = Mathf.DeltaAngle(turretYaw.eulerAngles.y, hull.eulerAngles.y);
        float curYaw = turretYaw.localEulerAngles.y;
        float nextYaw = StepAngleWithInertia(curYaw, curYaw + yawError, ref _yawVel, yawSpeedDeg * gunnerMul);
        turretYaw.localRotation = Quaternion.Euler(0f, nextYaw, 0f);

        float curPitch = NormalizeAngle(gunPitch.localEulerAngles.x);
        float nextPitch = StepAngleWithInertia(curPitch, 0f, ref _pitchVel, pitchSpeedDeg * gunnerMul);
        Vector3 p = gunPitch.localEulerAngles;
        p.x = nextPitch;
        gunPitch.localEulerAngles = p;

        return Mathf.Abs(Mathf.DeltaAngle(turretYaw.eulerAngles.y, hull.eulerAngles.y)) < 0.5f &&
               Mathf.Abs(Mathf.DeltaAngle(nextPitch, 0f)) < 0.5f;
    }

    private void DebugDestroyTarget()
    {
        Transform t = trackingTarget != null ? trackingTarget : designatedTarget;
        if (t == null) { Debug.Log("[Cheat] 0: 지정된 표적 없음 (휠 클릭으로 적 전차 지정)"); return; }

        var mgr = t.GetComponentInParent<ModuleManager>();
        if (mgr == null || mgr.transform.IsChildOf(transform) || transform.IsChildOf(mgr.transform))
        { Debug.Log($"[Cheat] 0: {t.name} 은(는) 격파할 수 있는 적 전차가 아님"); return; }

        var ammo = mgr.GetComponentInChildren<AmmoRackEffects>(true);
        if (ammo != null) ammo.ForceAmmoExplosion();
        else mgr.NotifyAmmoExplosion();
        Debug.LogWarning($"[Cheat] 0: {mgr.name} 즉시 격파");

        CeaseAction();
    }

    public void CeaseAction()
    {
        isAiming = false;
        isAligning = false;
        designatedTarget = null;
        targetPoint = null;
        StopTracking();
        Debug.Log("[Gunner] Cease action");
    }

    public void SetRange(float meters)
    {
        if (float.IsNaN(meters) || float.IsInfinity(meters))
        {
            Debug.LogWarning("[Gunner] Invalid range input ignored.");
            return;
        }

        float clamped = Mathf.Clamp(meters, 5f, maxAimDistance);
        if (Mathf.Abs(clamped - rangeMeters) < 0.01f) return;
        if (Time.timeSinceLevelLoad > 1f) PlayerTankFoley.RangeClick();   // 조준경 거리 드럼 "딸깍"

        float prevRange = rangeMeters;
        rangeMeters = clamped;

        ShellData loaded = loaderFunc.GetLoadedShell();
        if (loaded == null)
        {
            rangeMeters = prevRange;
            return;
        }

        shell = loaded;

        if (!TrySolvePitchForRange(out float pitchDeg))
        {
            rangeMeters = prevRange;
            return;
        }

        float targetLocalX = -pitchDeg;
        targetLocalX = Mathf.Clamp(targetLocalX, pitchLimits.x, pitchLimits.y);

        pitchTargetLocalX = targetLocalX;
        isAligning = false;

    }

    public override void Fire()
    {
        if (!CanFire)
        {
            return;
        }

        if (!loaderFunc.GetIsLoaded() || loaderFunc.GetIsLoading())
        {
            return;
        }

        if(!IsGunnerDead()) playerSoundController.PlayFireCrewVoice();
        Invoke(nameof(OnFire), 1.3f);

    }
    private void OnFire()
    {
        Vector3 shotDir = GetDispersionShotDirection();
        AmmoType loadedAmmo = loaderFunc.GetLoadedAmmoType();
        Debug.Log($"[Gunner] range={rangeMeters:0}m dir={shotDir}");

        fireController.FireProjectile(shotDir, loadedAmmo);
        soundController.PlayGunFireClips();
        loaderFunc.IsShot();
        //loaderFunc.LoadDefault();
    }

    public void StartTracking()
    {
        if (trackingTarget == null)
        {
            Debug.LogWarning("[Gunner] Tracking fail, target lost!");
            tracking = false;
            return;
        }

        tracking = true;
        isAiming = false;
        _hasPrevTarget = false;
        _targetVelSmoothed = Vector3.zero;
        _trackRb = trackingTarget.GetComponentInParent<Rigidbody>();
        _hasAimSmoothed = false;

        Debug.Log($"[Gunner] Tracking start: {trackingTarget.name}");
    }

    private void StopTracking()
    {
        tracking = false;
        isAiming = false;
        trackingTarget = null;
        _hasPrevTarget = false;
        Debug.Log("[Gunner] Tracking stop");
    }

    private void UpdateTracking(float dt)
    {
        Vector3 vel = EstimateTargetVelocity(dt);
        Vector3 predicted = PredictFutureAimPointIterative(trackingTarget.position, vel);

        // 조준점 부드럽게: 남은 미세한 튐이 포탑(→ 해치 카메라)으로 전달되지 않게
        if (!_hasAimSmoothed) { _aimSmoothed = predicted; _hasAimSmoothed = true; }
        else _aimSmoothed = Vector3.Lerp(_aimSmoothed, predicted, 1f - Mathf.Exp(-aimPointSmoothing * Mathf.Max(1e-5f, dt)));

        AimAtWorldPoint(_aimSmoothed);
        ApplyFcsToWorldPoint();
    }

    private Vector3 EstimateTargetVelocity(float dt)
    {
        dt = Mathf.Max(1e-5f, dt);

        Vector3 cur = trackingTarget.position;
        Vector3 rawVel;

        if (_trackRb != null && !_trackRb.isKinematic)
        {
            // 물리 속도는 프레임마다 일정 → 화면 프레임과 물리 스텝이 어긋나 생기는 0/2배 속도 튐이 없음
            rawVel = _trackRb.velocity;
            _prevTargetPos = cur;
            _hasPrevTarget = true;
        }
        else if (!_hasPrevTarget)
        {
            _prevTargetPos = cur;
            _velSampleTime = Time.time;
            _velRaw = Vector3.zero;
            _hasPrevTarget = true;
            rawVel = Vector3.zero;
        }
        else
        {
            // 0.1초 이상 모아서 평균 속도로 (짧은 간격의 들쭉날쭉한 이동량 무시)
            float elapsed = Time.time - _velSampleTime;
            if (elapsed >= VelWindow)
            {
                _velRaw = (cur - _prevTargetPos) / elapsed;
                _prevTargetPos = cur;
                _velSampleTime = Time.time;
            }
            rawVel = _velRaw;
        }

        float a = 1f - Mathf.Exp(-velSmoothing * dt);
        _targetVelSmoothed = Vector3.Lerp(_targetVelSmoothed, rawVel, a);
        return _targetVelSmoothed;
    }

    private Vector3 PredictFutureAimPointIterative(Vector3 targetPos, Vector3 targetVel)
    {
        Vector3 predicted = targetPos;

        ShellData loaded = loaderFunc.GetLoadedShell();
        if (loaded == null) return predicted;
        shell = loaded;

        for (int i = 0; i < leadIterations; i++)
        {
            if (!TrySolvePitchForRange(out float pitchDeg))
                break;

            float tof = EstimateTimeToHorizontalRange(pitchDeg, turretYaw.forward);
            tof = Mathf.Clamp(tof, 0f, maxLeadTime);
            predicted = targetPos + targetVel * tof;
        }

        return predicted;
    }

    private float EstimateTimeToHorizontalRange(float pitchDeg, Vector3 yawForward)
    {
        Vector3 startPos = gunPitch.position;

        Vector3 flatYaw = Vector3.ProjectOnPlane(yawForward, Vector3.up);
        if (flatYaw.sqrMagnitude < 1e-6f) return maxLeadTime;
        flatYaw.Normalize();

        Quaternion yawRot = Quaternion.LookRotation(flatYaw, Vector3.up);
        Vector3 pitchAxis = yawRot * Vector3.right;

        Quaternion rot = Quaternion.AngleAxis(-pitchDeg, pitchAxis) * yawRot;
        Vector3 dir = (rot * Vector3.forward).normalized;

        Vector3 velocity = dir * shell.muzzleVelocity;
        Vector3 pos = startPos;

        float airDensity = 1.225f;
        Vector3 windWorld = Vector3.zero;
        float invMass = 1f / Mathf.Max(1e-6f, shell.projectileMass);
        float r = Mathf.Max(1e-6f, shell.caliber * 0.001f) * 0.5f;
        float refArea = Mathf.PI * r * r * shell.refAreaScale;
        float k = 0.5f * airDensity * shell.dragCoeff * refArea * invMass;

        float t = 0f;
        while (t < fcsSolveMaxTime)
        {
            Vector3 vRel = velocity - windWorld;
            float spd = vRel.magnitude + 1e-6f;
            Vector3 accel = Physics.gravity + (-k * vRel * spd);

            velocity += accel * fcsDt;
            pos += velocity * fcsDt;

            float traveled = Vector3.ProjectOnPlane(pos - startPos, Vector3.up).magnitude;
            t += fcsDt;

            if (traveled >= rangeMeters) return t;
            if (pos.y < startPos.y - 200f) break;
        }

        return maxLeadTime;
    }

    public override void ApplyFcsToWorldPoint()
    {
        ShellData loaded = loaderFunc.GetLoadedShell();
        if (loaded == null) return;
        shell = loaded;

        if (!TrySolvePitchForRange(out float pitchDeg))
            return;

        float targetLocalX = -pitchDeg;
        targetLocalX = Mathf.Clamp(targetLocalX, pitchLimits.x, pitchLimits.y);
        pitchTargetLocalX = targetLocalX;
    }

    private float GetTargetHeightDelta()
    {
        Vector3 targetPos =
            (tracking && trackingTarget != null) ? trackingTarget.position :
            (targetPoint.HasValue ? targetPoint.Value : gunPitch.position);

        return targetPos.y - gunPitch.position.y;
    }

    public override bool TrySolvePitchForRange(out float solvedPitchDeg)
    {
        solvedPitchDeg = 0f;
        if (shell == null) return false;

        Vector3 yawForward = turretYaw.forward;
        float heightDelta = GetTargetHeightDelta();

        float lo = pitchLimits.x;
        float hi = pitchLimits.y;

        float fLo = SimulateRangeForPitch(lo, yawForward, heightDelta);
        float fHi = SimulateRangeForPitch(hi, yawForward, heightDelta);

        if (Mathf.Sign(fLo) == Mathf.Sign(fHi))
            return false;

        for (int i = 0; i < fcsIterations; i++)
        {
            float mid = 0.5f * (lo + hi);
            float fMid = SimulateRangeForPitch(mid, yawForward, heightDelta);

            if (Mathf.Abs(fMid) < 0.02f)
            {
                solvedPitchDeg = mid;
                return true;
            }

            if (Mathf.Sign(fMid) == Mathf.Sign(fLo))
            {
                lo = mid;
                fLo = fMid;
            }
            else
            {
                hi = mid;
                fHi = fMid;
            }
        }

        solvedPitchDeg = 0.5f * (lo + hi);
        return true;
    }

    public float CurrentRangeMeters => rangeMeters;
    // HUD용 (방위창 표적 표시, 포탑 시계)
    public Transform HullTransform => hull;
    public Transform TurretTransform => turretYaw;
    /// <summary>포의 상하 축 (포미·조준경 등 실내 모형이 여기에 붙어 포와 함께 움직임)</summary>
    public Transform GunPitchTransform => gunPitch;
    public Transform DesignatedTarget => trackingTarget != null ? trackingTarget : designatedTarget;
    public float MaxRangeMeters => maxAimDistance;
    public float MinRangeMeters => 5f;
}

