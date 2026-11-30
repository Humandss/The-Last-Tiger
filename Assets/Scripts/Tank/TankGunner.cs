using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public abstract class TankGunner : MonoBehaviour
{
    [SerializeField] protected Transform turretYaw;
    [SerializeField] protected Transform gunPitch;
    public Transform TurretYawPivot => turretYaw;
    protected LoaderController loader;
    protected SoundController soundController;
    protected ITankLoader loaderFunc;

    [Header("Aim Settings")]
    [SerializeField] protected float yawSpeedDeg = 120f;
    [SerializeField] protected float pitchSpeedDeg = 90f;
    [SerializeField] protected Vector2 pitchLimits = new Vector2(-10f, 20f);
    [SerializeField] protected float fcsSolveMaxTime = 8.0f;
    [SerializeField] protected float fcsDt = 0.01f;
    [SerializeField] protected int fcsIterations = 18;

    protected float pitchTargetLocalX = 0f;
    protected float rangeMeters = 200f;
    protected ShellData shell;

    [SerializeField] private bool gunDestroyed;
    [SerializeField] private bool breechDestroyed;
    [SerializeField] private bool gunnerDead;
    [SerializeField] private bool gunnerTaskBlocked;

    [Header("Dispersion")]
    [SerializeField] protected bool useDispersion = true;

    // 거리별 분산(도) 선형 보간
    [SerializeField] protected float dispersionAt100mDeg = 0.01f;
    [SerializeField] protected float dispersionAt2000mDeg = 0.1f;

    [Header("Dispersion Penalty")]
    [SerializeField] protected float maxGunnerDispersionPenalty = 1.8f; // 거너 상태 나쁠 때 최대
    [SerializeField] protected float maxGunDispersionPenalty = 2.2f;    // 포신 상태 나쁠 때 최대

    [SerializeField, Range(0f, 1f)] protected float gunHpRatio = 1f;    // 브릿지에서 넣어줄 값


    protected float prevTurretYaw;
    protected float prevGunPitch;

    public void SetGunDestroyed() => gunDestroyed = true;
    public void SetGunDestroyed(bool destroyed) => gunDestroyed = destroyed;
    public void SetBreechDestroyed() => breechDestroyed = true;
    public void SetBreechDestroyed(bool destroyed) => breechDestroyed = destroyed;
    public void SetGunnerDead() => gunnerDead = true;
    public bool IsGunnerDead() => gunnerDead || gunnerTaskBlocked;
    public bool CanFire => !gunDestroyed && !breechDestroyed && !gunnerDead && !gunnerTaskBlocked;

    public bool IsGunEquipmentOk => !gunDestroyed && !breechDestroyed;

    [SerializeField, Range(0f, 1f)] protected float gunnerMul = 1f; // 회전/조절 속도 배율


    protected virtual void Awake()
    {
        loader = GetComponent<LoaderController>();
        soundController = GetComponent<SoundController>();
        loaderFunc = loader as ITankLoader;
    }

    // ===== 공통 함수 =====

    protected void AimAtWorldPoint(Vector3 worldPoint)
    {
        Vector3 to = worldPoint - turretYaw.position;
        Vector3 flat = Vector3.ProjectOnPlane(to, Vector3.up);
        if (flat.sqrMagnitude < 0.0001f) return;

        // 포탑은 부모(차체) 기준으로 좌우로만 돎 → 차체가 쏠려 기울어도 포탑이 차체에서 들뜨지 않음
        Transform par = turretYaw.parent;
        Vector3 local = par != null ? par.InverseTransformDirection(to) : to;
        float targetYaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
        float cur = turretYaw.localEulerAngles.y;
        float next = StepAngleWithInertia(cur, targetYaw, ref _yawVel, yawSpeedDeg * gunnerMul);
        turretYaw.localRotation = Quaternion.Euler(0f, next, 0f);
    }

    // ===== 관성 =====
    // 수십 톤짜리 포탑과 긴 포신은 바로 최고 속도로 돌지 못하고, 멈출 때도 서서히 느려짐.
    //  - 돌기 시작: inertiaSpinUpTime 동안 최고 속도까지 가속
    //  - 멈출 때: 목표 각도에 맞춰 미리 감속 (남은 각도에서 설 수 있는 속도까지만) → 지나치지 않고 부드럽게 섬
    //  - 방향을 바꾸면 먼저 감속한 뒤 반대로 돎
    [Header("Inertia")]
    [SerializeField] protected float inertiaSpinUpTime = 0.45f;   // 최고 속도까지 걸리는 시간(초)
    [SerializeField] protected float inertiaBrakeRatio = 1.6f;    // 가속 대비 감속 세기
    protected float _yawVel, _pitchVel;                            // 지금 도는 속도 (도/초, 부호 있음)

    protected float StepAngleWithInertia(float cur, float target, ref float vel, float maxSpeed)
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return cur;
        maxSpeed = Mathf.Max(0.01f, maxSpeed);
        float delta = Mathf.DeltaAngle(cur, target);
        float accel = maxSpeed / Mathf.Max(0.02f, inertiaSpinUpTime);
        float brake = accel * Mathf.Max(1f, inertiaBrakeRatio);
        // 남은 각도 안에서 설 수 있는 가장 빠른 속도
        float want = Mathf.Sign(delta) * Mathf.Min(maxSpeed, Mathf.Sqrt(2f * brake * Mathf.Abs(delta)));
        bool slowing = Mathf.Abs(want) < Mathf.Abs(vel) || want * vel < 0f;
        vel = Mathf.MoveTowards(vel, want, (slowing ? brake : accel) * dt);
        float step = vel * dt;
        if (Mathf.Abs(delta) < 0.03f && Mathf.Abs(vel) < 2f) { vel = 0f; return target; }
        if (step * delta > 0f && Mathf.Abs(step) >= Mathf.Abs(delta)) { vel = 0f; return target; }
        return cur + step;
    }

    // ===== 격파되면 포신이 힘없이 처짐 =====
    private bool _drooping;
    private ModuleManager _droopSource;

    protected virtual void OnEnable()
    {
        if (_droopSource == null) _droopSource = GetComponentInParent<ModuleManager>();
        if (_droopSource != null) { _droopSource.OnTankDestroyed -= Droop; _droopSource.OnTankDestroyed += Droop; }
    }

    protected virtual void OnDestroy()
    {
        if (_droopSource != null) _droopSource.OnTankDestroyed -= Droop;
    }

    /// <summary>전차가 격파됐을 때: 포신이 받쳐 주는 힘을 잃고 아래로 떨어져 끝까지 처짐 (살짝 튕긴 뒤 멈춤)</summary>
    public void Droop()
    {
        if (_drooping || gunPitch == null || !gameObject.activeInHierarchy) return;
        _drooping = true;
        StartCoroutine(DroopRoutine());
    }

    private System.Collections.IEnumerator DroopRoutine()
    {
        yield return new WaitForSeconds(Random.Range(0.25f, 0.7f));
        if (gunPitch == null) yield break;
        float limit = Mathf.Max(pitchLimits.x, pitchLimits.y);      // 로컬 x가 클수록 포신이 아래로
        float x = NormalizeAngle(gunPitch.localEulerAngles.x), v = 0f;
        int bounces = 0;
        while (gunPitch != null && bounces < 3)
        {
            v += 70f * Time.deltaTime;                               // 무게로 점점 빨리 떨어짐
            x += v * Time.deltaTime;
            if (x >= limit)
            {
                x = limit;
                if (v < 6f) break;
                v = -v * 0.28f; bounces++;                           // 받침에 닿아 살짝 튕김
            }
            var e = gunPitch.localEulerAngles; e.x = x; gunPitch.localEulerAngles = e;
            yield return null;
        }
        if (gunPitch != null) { var e = gunPitch.localEulerAngles; e.x = limit; gunPitch.localEulerAngles = e; }
    }

    protected void DriveGunPitchToTarget()
    {
        if (_drooping) return;                                       // 격파돼 포신이 처진 뒤에는 움직이지 않음
        float cur = NormalizeAngle(gunPitch.localEulerAngles.x);
        float next = StepAngleWithInertia(cur, pitchTargetLocalX, ref _pitchVel, pitchSpeedDeg * gunnerMul);
        var e = gunPitch.localEulerAngles;
        e.x = next;
        gunPitch.localEulerAngles = e;
    }
  
    protected Vector3 GetDispersionShotDirection()
    {
        Vector3 baseDir = gunPitch.forward; 

        if (!useDispersion) return baseDir.normalized;

        //거리 기반 기본 분산
        float t = Mathf.InverseLerp(100f, 1000f, rangeMeters);
        float baseDispDeg = Mathf.Lerp(dispersionAt100mDeg, dispersionAt2000mDeg, t);

        //거너 체력 페널티 (HP 낮을수록 분산 증가)
        float gunnerHp01 = Mathf.InverseLerp(0.45f, 1f, gunnerMul); 
        float gunnerPenalty = Mathf.Lerp(maxGunnerDispersionPenalty, 1f, gunnerHp01);

        //포신 체력 페널티
        float gunPenalty = Mathf.Lerp(maxGunDispersionPenalty, 1f, gunHpRatio);
        float finalDispDeg = baseDispDeg * gunnerPenalty * gunPenalty;

        //원형 분산
        Vector2 rnd = Random.insideUnitCircle * finalDispDeg;
        float yawOffset = rnd.x;
        float pitchOffset = rnd.y;

        Quaternion spreadRot =
            Quaternion.AngleAxis(yawOffset, gunPitch.up) *
            Quaternion.AngleAxis(pitchOffset, gunPitch.right);

        return (spreadRot * baseDir).normalized;
    }

    // ===== FCS 솔버 =====
    protected float SimulateRangeForPitch(float pitchDeg, Vector3 yawForward, float targetHeightDelta = 0f)
    {
        Vector3 startPos = gunPitch.position;

        Vector3 flatYaw = Vector3.ProjectOnPlane(yawForward, Vector3.up);
        if (flatYaw.sqrMagnitude < 1e-6f) return -9999f;
        flatYaw.Normalize();

        Quaternion yawRot = Quaternion.LookRotation(flatYaw, Vector3.up);
        Vector3 pitchAxis = yawRot * Vector3.right;
        Quaternion rot = Quaternion.AngleAxis(-pitchDeg, pitchAxis) * yawRot;
        Vector3 dir = (rot * Vector3.forward).normalized;

        Vector3 velocity = dir * shell.muzzleVelocity;
        Vector3 pos = startPos;

        float airDensity = 1.225f;
        float invMass = 1f / Mathf.Max(1e-6f, shell.projectileMass);
        float r = Mathf.Max(1e-6f, shell.caliber * 0.001f) * 0.5f;
        float refArea = Mathf.PI * r * r * shell.refAreaScale;
        float k = 0.5f * airDensity * shell.dragCoeff * refArea * invMass;

        float t = 0f;
        while (t < fcsSolveMaxTime)
        {
            Vector3 vRel = velocity;
            float spd = vRel.magnitude + 1e-6f;
            Vector3 accel = Physics.gravity + (-k * vRel * spd);

            velocity += accel * fcsDt;
            Vector3 prev = pos;
            pos += velocity * fcsDt;

            float traveled = Vector3.ProjectOnPlane(pos - startPos, Vector3.up).magnitude;
            if (traveled >= rangeMeters)
            {
                float prevTraveled = Vector3.ProjectOnPlane(prev - startPos, Vector3.up).magnitude;
                float u = Mathf.InverseLerp(prevTraveled, traveled, rangeMeters);
                float yAtRange = Mathf.Lerp(prev.y, pos.y, u);
                return yAtRange - (startPos.y + targetHeightDelta);
            }

            if (pos.y < startPos.y - 200f) break;
            t += fcsDt;
        }

        return -9999f;
    }

    // ===== 유틸 =====

    protected static float NormalizeAngle(float a)
    {
        a %= 360f;
        if (a > 180f) a -= 360f;
        return a;
    }
    public void SetGunnerState(bool dead, float hpRatio)
    {
        gunnerDead = dead;
        gunnerMul = Mathf.Lerp(0.45f, 1f, Mathf.Clamp01(hpRatio)); // 최소 45%까지
    }
    public void SetGunnerTaskBlocked(bool blocked)
    {
        gunnerTaskBlocked = blocked;
    }
    public void SetGunHpRatio(float hpRatio)
    {
        gunHpRatio = Mathf.Clamp01(hpRatio);
    }

    protected void UpdateTurretSound()
    {
        if (soundController == null) return;

        // 포탑 Yaw 회전량 체크
        float yawDelta = Mathf.Abs(Mathf.DeltaAngle(
        prevTurretYaw, turretYaw.localEulerAngles.y)); 

        // 포신 Pitch 회전량 체크
        float pitchDelta = Mathf.Abs(Mathf.DeltaAngle(
            prevGunPitch, gunPitch.localEulerAngles.x));

        bool isMoving = (yawDelta + pitchDelta) > 0.01f;
        soundController.IsTurretMoving(isMoving);

        prevTurretYaw = turretYaw.localEulerAngles.y; 
        prevGunPitch = gunPitch.localEulerAngles.x;
    }
    /// <summary>
    /// 추상 함수
    /// </summary>
    public abstract void Fire();
    public abstract void ApplyFcsToWorldPoint();
    public abstract bool TrySolvePitchForRange(out float solvedPitchDeg);
}




