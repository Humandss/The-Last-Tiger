using UnityEngine;

public class CannonFireController : FireController
{
    protected override bool IsPlayerShell => true;

    [Header("Refs")]
    [SerializeField] private CameraController cameraShotShake;

    [SerializeField, Range(0f, 2f)] private float cameraShakeIntensity = 1.0f;
    [SerializeField, Range(0f, 2f)] private float turretShakeIntensity = 0.35f;

    private void TriggerShotShake()
    {
        // 해치 안에서는 포탑 강철을 통해 충격이 몸으로 그대로 전해져 더 크게 흔들림 (밖 1배 → 안 1.6배)
        if (cameraShotShake) cameraShotShake.TriggerShake(cameraShakeIntensity * (1f + 0.6f * CommanderHatch.Inside01));
    }

    public sealed override void FireProjectile(Vector3 dir, AmmoType type)
    {
        base.FireProjectile(dir, type);
        TriggerShotShake();
        // 포신 반동은 base FireController에서 TankRecoil이 처리
    }
}
