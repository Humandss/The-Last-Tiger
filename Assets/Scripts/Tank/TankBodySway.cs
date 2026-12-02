using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 전차 차체의 쏠림 (현가장치 위에 얹힌 무거운 몸통의 관성).
///  - 급히 멈추면 차체가 앞으로 숙였다가 되돌아오며 한두 번 출렁임, 출발·가속하면 뒤로 젖혀짐
///  - 돌 때는 바깥쪽으로 살짝 기울어짐
///  - 포를 쏘면 쏜 반대쪽으로 차체가 밀리며 젖혀졌다가 출렁이며 되돌아옴 (앞으로 쏘면 뒤로, 옆으로 쏘면 옆으로 기움)
///  - 궤도와 바퀴는 땅에 붙은 채 그대로. 차체 메시와 포탑(포·전차장 시점 포함)만 움직임
/// 방법: Model 아래에 "SprungBody"라는 축을 하나 만들고, 차체 메시·포탑 묶음을 그 밑으로 옮긴 뒤 그 축만 기울임.
///       (포탑 선회·포 주퇴 같은 기존 움직임은 그 안에서 그대로 동작)
/// 가속도는 실제 움직임(위치 변화)에서 재므로 플레이어·AI 구분 없이 같음. DriverController가 모든 전차에 붙임.
/// 차체 장갑 충돌체·부품은 옮기지 않음 (피격 판정은 그대로).
/// </summary>
public class TankBodySway : MonoBehaviour
{
    [Tooltip("가속도 1m/s²당 앞뒤로 기우는 각도(도)")]
    [SerializeField] private float pitchPerAccel = 0.9f;
    [SerializeField] private float maxPitch = 4f;
    [Tooltip("옆 가속도 1m/s²당 옆으로 기우는 각도(도)")]
    [SerializeField] private float rollPerAccel = 0.6f;
    [SerializeField] private float maxRoll = 2.5f;
    [Tooltip("출렁이는 빠르기 (1초에 몇 번)")]
    [SerializeField] private float frequency = 1.1f;
    [Tooltip("출렁임이 잦아드는 정도 (작을수록 오래 출렁임)")]
    [SerializeField, Range(0.05f, 1f)] private float damping = 0.3f;
    [Tooltip("기우는 축의 높이 (전차 바닥에서, m)")]
    [SerializeField] private float pivotHeight = 0.85f;

    [Header("포 반동")]
    [Tooltip("정면으로 쐈을 때 차체가 뒤로 젖혀지는 세기 (도/초로 주는 충격. 15면 최대 약 1.6도)")]
    [SerializeField] private float fireKickPitch = 15f;
    [Tooltip("옆으로 쐈을 때 옆으로 기우는 세기 (전차는 폭이 좁아 옆으로 더 크게 흔들림)")]
    [SerializeField] private float fireKickRoll = 19f;
    [Tooltip("차체가 쏜 반대쪽으로 밀리는 세기 (m/초로 주는 충격. 0.8이면 최대 약 3.5cm)")]
    [SerializeField] private float fireKickShift = 0.8f;

    private Transform _pivot;
    private Vector3 _prevPos;
    private float _prevSpeed, _prevYaw;
    private float _accel, _latAccel;
    private float _pitch, _pitchVel, _roll, _rollVel;
    private Vector3 _shift, _shiftVel;      // 반동으로 밀린 거리 (Model 좌표)
    private Vector3 _pivotBase;
    private bool _sampled;

    /// <summary>차체 쏠림이 준비됐는지 (포 반동을 여기로 넘겨도 되는지)</summary>
    public bool Ready => _pivot != null && enabled;

    /// <summary>
    /// 포 발사 반동. shotDir = 포탄이 나가는 방향(월드). 반동은 포 높이에서 반대쪽으로 미는 힘이라
    /// 차체가 그쪽으로 조금 밀리면서 젖혀짐 → 스프링이 받아 한두 번 출렁이며 되돌아옴. strength = 포 크기에 따른 배율
    /// </summary>
    public void Kick(Vector3 shotDir, float strength = 1f)
    {
        if (_pivot == null || shotDir.sqrMagnitude < 1e-6f) return;
        Vector3 f = transform.InverseTransformDirection(-shotDir.normalized);   // 차체가 밀리는 방향 (전차 좌표)
        f.y = 0f;
        if (f.sqrMagnitude < 1e-6f) return;
        f.Normalize();
        _pitchVel += f.z * fireKickPitch * strength;      // 앞으로 쏘면(f.z = −1) 앞머리가 들림
        _rollVel += -f.x * fireKickRoll * strength;       // 오른쪽으로 쏘면(f.x = −1) 왼쪽으로 기움
        _shiftVel += f * (fireKickShift * strength);
    }

    /// <summary>
    /// 포탄에 맞았을 때의 반동. 현실 기준으로 작게: 포탄의 운동량(질량 × 속도)이 전차에 전달되는 만큼만 움찔함.
    ///  - 기준 = 티거가 자기 88mm 포를 쏠 때의 반동(세기 1). 포탄이 무겁고 빠를수록, 맞는 전차가 가벼울수록 큼
    ///  - fraction = 운동량 중 전차에 전달되는 비율 (비관통 1, 관통 0.8, 도탄 0.35 정도). 고폭탄은 폭풍 때문에 더 큼
    ///  - 전차가 밀려나지는 않고, 현가장치 위에서 포탄이 날아온 방향으로 한 번 출렁이는 정도 (최대 발사 반동의 1.4배)
    /// </summary>
    public void Hit(Vector3 shellDir, float shellMassKg, float shellSpeed, float fraction)
    {
        if (_pivot == null || shellDir.sqrMagnitude < 1e-6f) return;
        const float RefMomentum = 10.2f * 773f;      // 88mm PzGr 39
        const float RefTons = 57f;                   // 티거
        float strength = shellMassKg * shellSpeed / RefMomentum * (RefTons / MassTons()) * fraction;
        // 운동량이 아주 작으면(총알: 88mm의 0.1%) 차체는 흔들리지 않음. 예전엔 최소 0.12로 올려서 기관총 한 발도 크게 출렁였음
        if (strength < 0.03f) return;
        Kick(-shellDir, Mathf.Clamp(strength, 0.12f, 1.4f));    // 차체는 포탄이 날아가던 방향으로 밀림
    }

    private float _tons;
    /// <summary>전차 무게(톤). 리지드바디 질량이 실제 값이 아니라서 전차 이름으로 어림</summary>
    private float MassTons()
    {
        if (_tons > 0f) return _tons;
        string n = name;
        _tons = n.Contains("IS-2") || n.Contains("IS_2") ? 46f
              : n.Contains("T-34") || n.Contains("T_34") ? 30f
              : n.Contains("Panzer_VI") || n.Contains("Tiger") ? 57f
              : 35f;
        return _tons;
    }

    private void Start()
    {
        Transform model = transform.Find("Model");
        if (model == null) { enabled = false; return; }
        Transform hullGroup = model.Find("Hull"), turretGroup = model.Find("Turret");

        var move = new List<Transform>();
        if (turretGroup != null) move.Add(turretGroup);
        if (hullGroup != null)
            for (int i = 0; i < hullGroup.childCount; i++)
            {
                Transform c = hullGroup.GetChild(i);
                string n = c.name;
                if (n.Contains("Track") || n.Contains("Wheel")) continue;                 // 궤도·바퀴는 땅에
                if (c.GetComponent<MeshRenderer>() != null && n.EndsWith("_Hull")) move.Add(c);   // 차체 메시 (표시·적재물 포함)
                else if (n.Contains("Exhaust") || n.Contains("Muzzle")) move.Add(c);     // 배기구·기관총 총구도 차체를 따라
            }
        if (move.Count == 0) { enabled = false; return; }

        _pivot = new GameObject("SprungBody").transform;
        _pivot.SetParent(model, false);
        _pivotBase = new Vector3(0f, pivotHeight, 0f);
        _pivot.localPosition = _pivotBase;
        _pivot.localRotation = Quaternion.identity;
        foreach (var t in move) t.SetParent(_pivot, true);

        _prevPos = transform.position;
        _prevYaw = transform.eulerAngles.y;
    }

    private void FixedUpdate()
    {
        if (_pivot == null) return;
        float dt = Time.fixedDeltaTime;
        if (dt <= 1e-5f) return;
        Vector3 pos = transform.position;
        float yaw = transform.eulerAngles.y;
        float speed = Vector3.Dot((pos - _prevPos) / dt, transform.forward);
        float yawRate = Mathf.DeltaAngle(_prevYaw, yaw) / dt * Mathf.Deg2Rad;
        if (_sampled && (pos - _prevPos).sqrMagnitude < 4f)      // 순간이동(스폰·컷씬 배치)은 건너뜀
        {
            _accel = Mathf.Lerp(_accel, (speed - _prevSpeed) / dt, 0.35f);
            _latAccel = Mathf.Lerp(_latAccel, speed * yawRate, 0.3f);
        }
        else { _accel = 0f; _latAccel = 0f; speed = 0f; }
        _prevPos = pos; _prevYaw = yaw; _prevSpeed = speed; _sampled = true;
    }

    private void Update()
    {
        if (_pivot == null) return;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (dt <= 0f) return;
        // 감속(가속도 −) → 앞으로 숙임(+), 가속 → 뒤로 젖힘(−). 오른쪽으로 돌면 바깥(왼쪽)으로 기움
        float targetPitch = Mathf.Clamp(-_accel * pitchPerAccel, -maxPitch, maxPitch);
        float targetRoll = Mathf.Clamp(_latAccel * rollPerAccel, -maxRoll, maxRoll);
        float w = 2f * Mathf.PI * Mathf.Max(0.1f, frequency);
        Spring(ref _pitch, ref _pitchVel, targetPitch, w, dt);
        Spring(ref _roll, ref _rollVel, targetRoll, w, dt);
        _pitch = Mathf.Clamp(_pitch, -maxPitch * 1.5f, maxPitch * 1.5f);
        _roll = Mathf.Clamp(_roll, -maxRoll * 2f, maxRoll * 2f);
        _pivot.localRotation = Quaternion.Euler(_pitch, 0f, _roll);

        // 반동으로 밀린 만큼: 더 뻣뻣한 스프링으로 빨리 제자리 (출렁임은 기울기가 맡음)
        float ws = w * 1.8f;
        _shiftVel += (-ws * ws * _shift - 2f * 0.55f * ws * _shiftVel) * dt;
        _shift += _shiftVel * dt;
        _shift = Vector3.ClampMagnitude(_shift, 0.12f);
        _pivot.localPosition = _pivotBase + _shift;
    }

    private void Spring(ref float x, ref float v, float target, float w, float dt)
    {
        v += (-w * w * (x - target) - 2f * damping * w * v) * dt;
        x += v * dt;
    }
}
