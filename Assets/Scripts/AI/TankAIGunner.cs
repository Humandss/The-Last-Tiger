using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class TankAIGunner : TankGunner
{
    [Header("Refs")]
    private AICannonFireController fireController;


    private ShellData Shell => loaderFunc.GetLoadedShell();

    [Header("FCS Activation")]
    [SerializeField] private float fcsActivateYawDeg = 15f; // 이 각도 이내일 때만 피치 FCS 계산

    private Vector3 aimTargetPos;
    private bool isAiming = false;

    // 포수 실력 (TankAIController가 난이도 AIProfile에 따라 정함)
    /// <summary>거리 눈대중 오차 (비율, +면 실제보다 멀게 봄 → 표적 위로 넘어감)</summary>
    public float RangeErrorFrac { get; set; }
    /// <summary>탄착 분산 배율</summary>
    public float DispersionMul { get; set; } = 1f;
    /// <summary>지금까지 쏜 발수 (쏠 때마다 거리 오차를 고치는 데 씀)</summary>
    public int ShotCount { get; private set; }

    protected override void Awake()
    {
        base.Awake();
        fireController = GetComponent<AICannonFireController>();
    }

    private void Update()
    {
        if(IsGunnerDead()) return;

        if (!isAiming) return;

        // Yaw 회전
        AimAtWorldPoint(aimTargetPos);

        // Yaw가 충분히 정렬됐을 때만 FCS 피치 계산
        // 회전 중 엉뚱한 앙각이 계산되는 것을 방지
        Vector3 toTarget = aimTargetPos - turretYaw.position;
        toTarget.y = 0f;
        float yawError = toTarget.sqrMagnitude > 0.0001f
            ? Vector3.Angle(turretYaw.forward, toTarget)
            : 180f;

        shell = Shell;
        if (shell != null && yawError < fcsActivateYawDeg)
            ApplyFcsToWorldPoint();

        // 피치 구동
        DriveGunPitchToTarget();
    }

    public void SetAimTarget(Vector3 worldPos, ShellData shellData)
    {
        aimTargetPos = worldPos;
        shell = shellData;
        isAiming = true;
    }

    // 조준 완료 판정 — Yaw + Pitch 둘 다 확인
    public bool IsAimed(float thresholdDeg = 2f)
    {
        // Yaw (수평) 체크
        Vector3 toTarget = (aimTargetPos - turretYaw.position);
        toTarget.y = 0f;
        if (toTarget.sqrMagnitude < 0.0001f) return false;
        float yawError = Vector3.Angle(turretYaw.forward, toTarget);
        if (yawError >= thresholdDeg) return false;

        // Pitch (앙각) 체크 — 현재 각도가 목표에 충분히 가까운지
        float curPitch  = NormalizeAngle(gunPitch.localEulerAngles.x);
        float pitchError = Mathf.Abs(Mathf.DeltaAngle(curPitch, pitchTargetLocalX));
        return pitchError < thresholdDeg;
    }

    public override void Fire()
    {
        if (!CanFire)
        {
            Debug.Log("[AIGunner]��� �Ұ�");
            return;
        }

        if (!loaderFunc.GetIsLoaded() || loaderFunc.GetIsLoading())
        {
            Debug.Log("[AIGunner] ���� �ȵ�");
            return;
        }
    
        Vector3 shotDir = GetDispersionShotDirection();
        // 난이도별 분산: 포신 방향에서 벗어난 각도를 배율만큼 늘이거나 줄임
        if (!Mathf.Approximately(DispersionMul, 1f))
        {
            Vector3 f = gunPitch.forward;
            shotDir = Quaternion.SlerpUnclamped(Quaternion.identity, Quaternion.FromToRotation(f, shotDir), Mathf.Max(0f, DispersionMul)) * f;
        }
        ShotCount++;
        AmmoType type = loaderFunc.GetLoadedAmmoType();
        fireController.FireProjectile(shotDir, type);
        soundController.PlayGunFireClips();

        loaderFunc.IsShot();
        loaderFunc.LoadDefault(); // �߻� �� �ڵ� ������
    }

    private void UpdateRange()
    {
        // Ÿ�ٱ��� ���� �Ÿ��� �ڵ����� ��Ÿ��� ����
        Vector3 flat = Vector3.ProjectOnPlane(
            aimTargetPos - gunPitch.position, Vector3.up);
        rangeMeters = Mathf.Clamp(flat.magnitude, 5f, 5000f);
    }
    public override void ApplyFcsToWorldPoint()
    {
        if (shell == null) return;

        rangeMeters = Vector3.ProjectOnPlane(
            aimTargetPos - gunPitch.position, Vector3.up).magnitude;
        rangeMeters = Mathf.Clamp(rangeMeters * (1f + RangeErrorFrac), 5f, 5000f);   // 포수가 눈대중으로 잰 거리

        if (!TrySolvePitchForRange(out float pitchDeg)) return;
        pitchTargetLocalX = Mathf.Clamp(-pitchDeg, pitchLimits.x, pitchLimits.y);
    }
    public override bool TrySolvePitchForRange(out float solvedPitchDeg)
    {
        solvedPitchDeg = 0f;
        if (shell == null) return false;

        Vector3 yawForward = turretYaw.forward;
        float heightDelta = aimTargetPos.y - gunPitch.position.y;

        float lo = pitchLimits.x;
        float hi = pitchLimits.y;
        float fLo = SimulateRangeForPitch(lo, yawForward, heightDelta);
        float fHi = SimulateRangeForPitch(hi, yawForward, heightDelta);

        if (Mathf.Sign(fLo) == Mathf.Sign(fHi)) return false;

        for (int i = 0; i < fcsIterations; i++)
        {
            float mid = 0.5f * (lo + hi);
            float fMid = SimulateRangeForPitch(mid, yawForward, heightDelta);

            if (Mathf.Abs(fMid) < 0.02f)
            {
                solvedPitchDeg = mid;
                return true;
            }

            if (Mathf.Sign(fMid) == Mathf.Sign(fLo)) { lo = mid; fLo = fMid; }
            else { hi = mid; fHi = fMid; }
        }

        solvedPitchDeg = 0.5f * (lo + hi);
        return true;
    }
}
