using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class DriverController : MonoBehaviour
{
    [SerializeField] private bool isAI = false;

    [Header("Refs")]
    [SerializeField] private Transform hull;
    [SerializeField] private Rigidbody rb;

    [Header("Speeds")]
    [SerializeField] private float fwdMaxSpeed = 6.0f;   // m/s
    [SerializeField] private float bckMaxSpeed = 2.0f;   // m/s
    [SerializeField] private float turnSpeedDeg = 45.0f; // deg/s
    [SerializeField] private float pivotSpeedDeg = 90.0f;

    [Header("Smoothing")]
    [SerializeField] private float axisSharpness = 10f;
    [SerializeField] private float speedAccel = 5f;
    [SerializeField] private float brakeAccel = 8f;
    [SerializeField] private float intensitySharpness = 8f;

    [Header("Inertia (관성)")]
    [Tooltip("가속 페달에서 발을 뗐을 때 굴러가다 서는 감속 (m/s²). 작을수록 멀리 굴러감. 플레이어만 (AI는 목적지를 지나치지 않게 제동)")]
    [SerializeField] private float coastDecel = 1.2f;
    [Tooltip("정지(Space)·반대 방향 입력·AI 정지 때의 제동 감속 (m/s²)")]
    [SerializeField] private float hardBrakeDecel = 3.2f;
    [Tooltip("궤도가 끊기거나 엔진·조종수를 잃어 스스로 서지 못할 때 끌려서 서는 감속 (m/s²)")]
    [SerializeField] private float dragDecel = 2.4f;
    private bool _braking;      // 정지(Space)를 눌러 제동 중

    [Header("Obstacles (나무·건물에 막힘)")]
    [Tooltip("켜면 진행 방향 앞에 나무 줄기·건물 같은 높은 장애물이 있을 때 더 나아가지 못함. 전차는 물리 충돌 없이 위치를 직접 옮기는 방식이라, 이 확인이 없으면 뭐든 뚫고 지나감. 플레이어만 적용 (적은 길찾기로 피해 감)")]
    [SerializeField] private bool blockedByObstacles = true;
    [Tooltip("이보다 낮은 물체(울타리·상자·모래주머니)는 밟고 지나감 (m)")]
    [SerializeField] private float crushableHeight = 1.3f;
    [SerializeField] private Vector3 obstacleProbeHalfExtents = new Vector3(1.45f, 0.45f, 0.25f);   // 차체 앞면 크기의 절반
    [SerializeField] private float obstacleProbeAhead = 3.0f;      // 차체 가운데에서 앞(뒤) 끝까지
    private int _obstacleMask = -1;
    private static readonly RaycastHit[] _blockHits = new RaycastHit[12];

    [Tooltip("켜면 진행 방향 바로 앞에 다른 전차(살아 있든 잔해든)가 있을 때 더 나아가지 못함. 플레이어·적 모두. 끄면 전차끼리 서로 통과함")]
    [SerializeField] private bool blockedByTanks = true;
    private int _tankMask = -1;
    /// <summary>방금 다른 전차에 막혀서 나아가지 못했는지 (적 AI가 보고 돌아갈 길을 잡음)</summary>
    public bool BlockedByTank { get; private set; }
    /// <summary>막고 있는 전차의 위치</summary>
    public Vector3 BlockerPosition { get; private set; }

    /// <summary>진행 방향(전진이면 앞, 후진이면 뒤)으로 step만큼 가는 길에 높은 장애물이 있는지</summary>
    private bool BlockedAhead(float signedStep)
    {
        if (rb == null || Mathf.Abs(signedStep) < 1e-5f) return false;
        Transform t = rb.transform;
        Vector3 dir = t.forward * Mathf.Sign(signedStep);
        Vector3 origin = rb.position + t.up * 1.1f;
        float dist = obstacleProbeAhead + Mathf.Abs(signedStep) + 0.15f;
        int n;

        // 1) 다른 전차 (모든 전차에 적용): 전차의 겉면 충돌체(HitMesh 레이어)를 확인
        if (blockedByTanks)
        {
            if (_tankMask == -1) _tankMask = LayerMask.GetMask("HitMesh");
            n = Physics.BoxCastNonAlloc(origin, obstacleProbeHalfExtents, dir, _blockHits, t.rotation, dist, _tankMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Collider c = _blockHits[i].collider;
                if (c == null || c.transform.IsChildOf(t)) continue;                // 내 전차
                BlockedByTank = true;
                BlockerPosition = c.transform.root.position;
                return true;
            }
        }

        // 2) 나무·건물 (플레이어만. 적은 길찾기로 피해 감)
        if (!blockedByObstacles || isAI) return false;
        if (_obstacleMask == -1) _obstacleMask = LayerMask.GetMask("Default", "Ground");
        n = Physics.BoxCastNonAlloc(origin, obstacleProbeHalfExtents, dir, _blockHits, t.rotation, dist, _obstacleMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Collider c = _blockHits[i].collider;
            if (c == null || c.transform.IsChildOf(t)) continue;                    // 내 전차
            if (c is TerrainCollider)
            {
                if (_blockHits[i].normal.y > 0.5f) continue;                        // 땅바닥(언덕)은 장애물이 아님. 지형의 나무 줄기만
            }
            else if (c.bounds.size.y < crushableHeight) continue;                   // 낮은 물체는 밟고 지나감
            return true;
        }
        return false;
    }

    [Header("Mobility (from tracks)")]
    [SerializeField] private bool leftTrackDestroyed;
    [SerializeField] private bool rightTrackDestroyed;
    private bool ImmobilizedByTracks => (leftTrackDestroyed && rightTrackDestroyed);

    [Header("Mobility (from engine or transmission)")]
    [SerializeField, Range(0f, 1f)] private float mobilityMul = 1f;
    [SerializeField] private bool immobilized = false;
    [SerializeField] private float mobilitySmooth = 8f;
    private float mobilityMulSmoothed = 1f;

    [Header("Intensity Keys")]
    [SerializeField] private KeyCode highKey = KeyCode.LeftShift;
    [SerializeField] private KeyCode lowKey = KeyCode.LeftControl;

    [Header("Intensity Multipliers")]
    [SerializeField] private float smallMul = 0.35f;
    [SerializeField] private float normalMul = 0.65f;
    [SerializeField] private float largeMul = 1.00f;

    [SerializeField, Range(0f, 1f)] private float driverMul = 1f;
    [SerializeField] private bool driverDead = false;
    [SerializeField] private bool driverTaskBlocked = false;
    private float driverMulSmoothed = 1f;


    // ===== raw targets  =====
    float targetThrottle; // -1..+1
    float targetSteer;    // -1..+1
    float targetPivot;    // -1..+1

    // ===== smoothed axes =====
    float throttle;       // -1..+1
    float steer;          // -1..+1
    float pivot;          // -1..+1

    // ===== intensity smoothed =====
    float _mulSmoothed = 0.65f;

    // ===== speed state =====
    float _curSpeed = 0f; // m/s

    public float CurrentSpeed => _curSpeed;
    public float CurrentThrottle => throttle;
    public float TargetThrottle => targetThrottle;
    public float TargetPivot => targetPivot;
    public float TargetSteer => targetSteer;

    [Header("Debug")]
    [SerializeField] private bool debugLog = true;
    [SerializeField] private float debugLogInterval = 0.25f;

    private float _dbgTimer;
    private Vector3 _prevPos;
    private float _prevYaw;

    private float _lastSpeed;   // measured m/s
    private float _lastYawRate; // measured deg/s


    private void Awake()
    {
        if (!hull) hull = transform;
        // 차체 쏠림(급정지 때 앞으로 숙임 등)은 모든 전차에
        if (GetComponent<TankBodySway>() == null) gameObject.AddComponent<TankBodySway>();
        if (GetComponent<TankTrackDust>() == null) gameObject.AddComponent<TankTrackDust>();   // 궤도 뒤 흙먼지
    }

    /// <summary>
    /// 입력을 끊고 주어진 감속으로 서서히 멈춤 (속도가 남아 있는 동안은 계속 굴러감).
    /// 예전에는 이런 경우 속도를 그 자리에서 0으로 만들어 전차가 뚝 멈췄음
    /// </summary>
    private void Halt(float decel, float dt)
    {
        targetThrottle = 0f; targetSteer = 0f; targetPivot = 0f;
        throttle = 0f; steer = 0f; pivot = 0f;
        Roll(decel, dt);
    }

    /// <summary>동력 없이 굴러감: 속도를 decel로 줄이며 그만큼 이동</summary>
    private void Roll(float decel, float dt)
    {
        _curSpeed = Mathf.MoveTowards(_curSpeed, 0f, decel * dt);
        if (Mathf.Abs(_curSpeed) > 0.0001f && rb != null)
        {
            if (BlockedAhead(_curSpeed * dt)) _curSpeed = 0f;
            else rb.MovePosition(rb.position + rb.transform.forward * (_curSpeed * dt));
        }
    }

    private void FixedUpdate()
    {
        float dt = Time.deltaTime;
        BlockedByTank = false;      // 이번 물리 걸음에서 막히면 BlockedAhead가 다시 켬


        float ma = 1f - Mathf.Exp(-mobilitySmooth * dt);
        mobilityMulSmoothed = Mathf.Lerp(mobilityMulSmoothed, mobilityMul, ma);

        float da = 1f - Mathf.Exp(-mobilitySmooth * dt);
        driverMulSmoothed = Mathf.Lerp(driverMulSmoothed, driverMul, da);


        if(!isAI) DriverHotKeys();

        if (driverDead || driverTaskBlocked)
        {
            Halt(dragDecel, dt);
            return;
        }


        if (immobilized)
        {
            Halt(dragDecel, dt);
            return;
        }

        if (leftTrackDestroyed || rightTrackDestroyed)
        {

            if (ImmobilizedByTracks)
            {
                Halt(dragDecel * 1.5f, dt);     // 양쪽 궤도가 다 끊기면 바퀴가 땅을 긁으며 금방 섬
                return;
            }

            targetThrottle = 0f;

        }

        throttle = Smooth(throttle, targetThrottle, axisSharpness, dt);
        steer = Smooth(steer, targetSteer, axisSharpness, dt);
        pivot = Smooth(pivot, targetPivot, axisSharpness, dt);

        float desiredMul = IntensityMul(CurrentIntensity());
        float ia = 1f - Mathf.Exp(-intensitySharpness * dt);
        _mulSmoothed = Mathf.Lerp(_mulSmoothed, desiredMul, ia);

        float pv = pivot * _mulSmoothed;
        if (Mathf.Abs(pv) > 0.0001f)
        {
            Quaternion nextRot = rb.rotation * Quaternion.Euler(0f, pv * pivotSpeedDeg * driverMulSmoothed * dt, 0f);
            rb.MoveRotation(nextRot);
            // 플레이어: 달리다가 제자리 선회로 넘어가면 남은 속도는 제동하며 줄어듦.
            // AI: 길을 따라가며 방향을 자주 고쳐 잡는데, 그때마다 속도를 잃으면 가속이 느려(0.2~0.35m/s²) 거의 기어가게 됨
            //     → 예전처럼 속도를 그대로 둠 (선회가 끝나면 바로 이어서 달림)
            if (!isAI) Roll(hardBrakeDecel, dt);
            return;
        }


        float max = (throttle >= 0f) ? fwdMaxSpeed : bckMaxSpeed;
        float targetSpeed = throttle * max * _mulSmoothed * mobilityMulSmoothed * driverMulSmoothed;


        // 관성: 무엇을 하고 있느냐에 따라 속도가 바뀌는 빠르기가 다름
        //  - 가속: speedAccel
        //  - 정지(Space)·반대 방향 입력·AI가 입력을 끊음: 제동 (hardBrakeDecel)
        //  - 플레이어가 발만 뗌: 굴러가다 섬 (coastDecel)
        //  - 페달을 덜 밟음(같은 방향으로 더 느린 속도): brakeAccel
        float accelUse;
        bool noThrottle = Mathf.Abs(targetThrottle) < 0.01f;
        if (_braking || (targetSpeed * _curSpeed < 0f)) accelUse = hardBrakeDecel;
        else if (Mathf.Abs(targetSpeed) < Mathf.Abs(_curSpeed)) accelUse = noThrottle ? (isAI ? hardBrakeDecel : coastDecel) : brakeAccel;
        else accelUse = speedAccel;
        if (_braking) targetSpeed = 0f;
        _curSpeed = Mathf.MoveTowards(_curSpeed, targetSpeed, accelUse * dt);
        if (_braking && Mathf.Abs(_curSpeed) < 0.0001f) _braking = false;

        if (Mathf.Abs(_curSpeed) > 0.0001f)
        {
            if (BlockedAhead(_curSpeed * dt))
            {
                _curSpeed = 0f;                 // 나무·건물에 막힘: 그 자리에 섬 (반대 방향으로는 빠져나올 수 있음)
            }
            else
            {
                Vector3 nextPos = rb.position + (rb.transform.forward * (_curSpeed * dt));
                rb.MovePosition(nextPos);
            }
        }

        float st = steer * _mulSmoothed;
        if (Mathf.Abs(st) > 0.0001f)
        {
            float turnMul = (_curSpeed < 0f) ? 0.6f : 1.0f;
            Quaternion nextRot = rb.rotation * Quaternion.Euler(0f, st * turnSpeedDeg * turnMul * dt, 0f);
            rb.MoveRotation(nextRot);
        }

        UpdateDebugFixed(dt, hull.position, hull.rotation);
    }

    /// <summary>그 자리에서 완전히 멈춤 (순간이동·초기화용). 평소 정지는 제동(Space)이나 Halt로 서서히</summary>
    public void StopAll()
    {
        _braking = false;
        targetThrottle = 0f;
        targetSteer = 0f;
        targetPivot = 0f;

        throttle = 0f;
        steer = 0f;
        pivot = 0f;

        _curSpeed = 0f;
    }

    public void DriverHotKeys()
    {
        if (GameplayInput.Blocked) return;

        if (Input.GetKeyDown(KeyCode.Space))
        {
            // 정지: 그 자리에서 뚝 멈추지 않고 제동해서 섬
            targetThrottle = 0f; targetSteer = 0f; targetPivot = 0f;
            _braking = true;
            return;
        }

        float t = 0f;
        if (Input.GetKey(KeyCode.W)) t += 1f;
        if (Input.GetKey(KeyCode.S)) t -= 1f;
        if (t != 0f) _braking = false;       // 다시 밟으면 제동 해제


        float s = 0f;
        if (Input.GetKey(KeyCode.A)) s -= 1f;
        if (Input.GetKey(KeyCode.D)) s += 1f;

        targetThrottle = Mathf.Clamp(t, -1f, 1f);
        targetSteer = Mathf.Clamp(s, -1f, 1f);

    }

    private Intensity CurrentIntensity()
    {
        bool hi = Input.GetKey(highKey);
        bool lo = Input.GetKey(lowKey);
        if (hi && !lo) return Intensity.Large;
        if (lo && !hi) return Intensity.Small;
        return Intensity.Normal;
    }

    private float IntensityMul(Intensity i)
    {
        return i switch
        {
            Intensity.Small => smallMul,
            Intensity.Large => largeMul,
            _ => normalMul
        };
    }

    private static float Smooth(float cur, float target, float sharpness, float dt)
    {
        float a = 1f - Mathf.Exp(-Mathf.Max(0.01f, sharpness) * dt);
        return Mathf.Lerp(cur, target, a);
    }

    private void UpdateDebugFixed(float dt, Vector3 curPos, Quaternion curRot)
    {
        if (!debugLog) return;

        // measured speed (m/s)
        Vector3 dp = curPos - _prevPos;
        _lastSpeed = (dt > 1e-6f) ? (dp.magnitude / dt) : 0f;
        _prevPos = curPos;

        // measured yawRate (deg/s)
        float yaw = curRot.eulerAngles.y;
        float dyaw = Mathf.DeltaAngle(_prevYaw, yaw);
        _lastYawRate = (dt > 1e-6f) ? (dyaw / dt) : 0f;
        _prevYaw = yaw;

        _dbgTimer -= dt;
        if (_dbgTimer <= 0f)
        {
            _dbgTimer = debugLogInterval;

            /* Debug.Log(
                 $"[DriverDBG] thr={throttle:0.00} steer={steer:0.00} pivot={pivot:0.00} " +
                 $"mul={_mulSmoothed:0.00} targetSpd={(_curSpeed):0.00}m/s measSpd={_lastSpeed:0.00}m/s " +
                 $"yawRate={_lastYawRate:0.0}deg/s pos={curPos:F1}"
             );*/
        }
    }


    public void SetMobilityModuleState(bool canMove, float maxSpeedMul01)
    {
        immobilized = !canMove;
        mobilityMul = Mathf.Clamp01(maxSpeedMul01);
    }
    public void SetTrackState(bool left, bool right)
    {
        leftTrackDestroyed = left;
        rightTrackDestroyed = right;
    }
    public void SetDriverState(bool dead, float hpRatio)
    {
        driverDead = dead;
        driverMul = Mathf.Lerp(0.6f, 1.0f, hpRatio);
    }

    public void SetDriverTaskBlocked(bool blocked)
    {
        driverTaskBlocked = blocked;
        if (blocked) { targetThrottle = 0f; targetSteer = 0f; targetPivot = 0f; }   // 속도는 FixedUpdate에서 서서히 줄어듦
    }

    public void SetInput(float throttle, float steer, float pivot)
    {
        targetThrottle = Mathf.Clamp(throttle, -1f, 1f);
        targetSteer = Mathf.Clamp(steer, -1f, 1f);
        targetPivot = Mathf.Clamp(pivot, -1f, 1f);
    }
}


