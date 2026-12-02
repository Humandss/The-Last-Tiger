using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Unity.VisualScripting;
using UnityEngine;

public class TankFireEffects : TankEffectsManager
{
    [Header("Refs")]
    [SerializeField] private Transform fireSpawnPoint;

    [Header("Fire Prefab")]
    [SerializeField] private GameObject firePrefab;

    [Header("Options")]
    [SerializeField] private bool onlyOnce = true;
    [SerializeField] private float engineFireChance = 0.3f;
    [Tooltip("불을 끈 뒤 불길이 잦아들어 꺼지기까지 걸리는 시간(초)")]
    [SerializeField] private float extinguishSeconds = 6f;

    private GameObject fireInstance;

    public bool IsOnFire => onFire;

    protected override void Awake()
    {
        base.Awake();
        // Engine: damaged에서 30% 발화
        module.OnDamaged += OnDamaged;
        module.OnHit += OnHit;
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        module.OnDamaged -= OnDamaged;
        module.OnHit -= OnHit;
    }
    protected override void Update()
    {
        base.Update();
    }

    public override void OnStateChanged(ModuleDamageController who, ModuleState prev, ModuleState next)
    {
        base.OnStateChanged(who, prev, next);
        // FuelTank 파괴 시 불
        if (who.Type == ModuleType.FuelTank && next == ModuleState.Destroyed) SpawnFire();
    }
    private void OnDamaged(ModuleDamageController who, float dmg, DamageType type)
    {
        // 엔진 피격 시 30% 확률 불 (파괴 전에도 가능)
        if (who.Type != ModuleType.Engine) return;

        // 이미 불이면 또 시도하지 않기
        if (onlyOnce && fireInstance != null) return;

        if (Random.value < engineFireChance) SpawnFire();

    }
    private void OnHit(ModuleDamageController who, DamageType type)
    {
        if (onFire) return;
        if (who.Type != ModuleType.FuelTank) return;
        if (who.State != ModuleState.Destroyed) return; //파괴되지 않은 상태면 호출x

        SpawnFire();
    }

    public override void StopFire()
    {
        onFire = false;
        life = 0f;
        t = 0f;

        if (fireInstance)
        {
            WreckEffectManager.Instance?.Unregister(fireInstance);
            fireInstance.transform.SetParent(null);
            // 갑자기 사라지지 않고 몇 초에 걸쳐 잦아들며 꺼짐. 예전엔 초당 생성량만 줄여서 반복 버스트·불빛이 남아 "안 꺼진" 것처럼 보였음
            if (PoolManager.Instance != null) PoolManager.Instance.StartCoroutine(Extinguish(fireInstance, extinguishSeconds));
            else EffectFader.FadeOutAndReturn(fireInstance, 2.0f);
        }
        fireInstance = null;
        if (moduleMgr != null) Debug.Log($"[Fire] {moduleMgr.name}: {name} 불 끔 → 아직 타는 곳 {(moduleMgr.IsOnFire ? "있음" : "없음")}");

        soundController?.StopFire();
    }
    /// <summary>
    /// 불길을 천천히 끔: 모든 파티클의 생성량·버스트 개수·크기, 불빛 밝기를 함께 0으로 → 생성 멈춤 → 남은 연기가 사라지면 풀에 반납.
    /// 바꾼 값은 반납 전에 원래대로 되돌림 (풀에서 다시 꺼내 쓸 때 멀쩡하게)
    /// </summary>
    private static IEnumerator Extinguish(GameObject vfx, float seconds)
    {
        if (vfx == null) yield break;
        var ef = vfx.GetComponent<EffectFader>();
        if (ef != null) ef.StopAllCoroutines();   // 붙을 때의 커지는 연출이 아직 돌고 있으면 멈춤
        int gen = PoolManager.Instance.GetGeneration(vfx);

        var systems = vfx.GetComponentsInChildren<ParticleSystem>(true);
        var rate = new float[systems.Length]; var rateD = new float[systems.Length]; var size = new float[systems.Length];
        var bursts = new ParticleSystem.Burst[systems.Length][];
        float maxLife = 0f;
        for (int i = 0; i < systems.Length; i++)
        {
            var em = systems[i].emission; var main = systems[i].main;
            rate[i] = em.rateOverTimeMultiplier; rateD[i] = em.rateOverDistanceMultiplier; size[i] = main.startSizeMultiplier;
            bursts[i] = new ParticleSystem.Burst[em.burstCount];
            em.GetBursts(bursts[i]);
            maxLife = Mathf.Max(maxLife, main.startLifetime.constantMax);
        }
        var lights = vfx.GetComponentsInChildren<Light>(true);
        var lightI = new float[lights.Length];
        for (int i = 0; i < lights.Length; i++) lightI[i] = lights[i].intensity;

        void Apply(float k)
        {
            for (int i = 0; i < systems.Length; i++)
            {
                if (systems[i] == null) continue;
                var em = systems[i].emission; var main = systems[i].main;
                em.rateOverTimeMultiplier = rate[i] * k;
                em.rateOverDistanceMultiplier = rateD[i] * k;
                main.startSizeMultiplier = size[i] * Mathf.Lerp(0.35f, 1f, k);
                if (bursts[i].Length > 0)
                {
                    var b = new ParticleSystem.Burst[bursts[i].Length];
                    for (int j = 0; j < b.Length; j++)
                    {
                        b[j] = bursts[i][j];
                        var c = b[j].count; c.constant *= k; c.constantMin *= k; c.constantMax *= k; c.curveMultiplier *= k;
                        b[j].count = c;
                        if (k <= 0.001f) b[j].probability = 0f;
                    }
                    em.SetBursts(b);
                }
            }
            for (int i = 0; i < lights.Length; i++) if (lights[i] != null) lights[i].intensity = lightI[i] * k;
        }

        // 처음엔 천천히, 끝에 빨리 잦아듦 (불길이 사그라드는 느낌)
        for (float t = 0f; t < seconds && vfx != null && vfx.activeInHierarchy; t += Time.deltaTime)
        {
            float u = t / seconds;
            Apply(1f - u * u * (3f - 2f * u));
            yield return null;
        }
        if (vfx == null) yield break;
        Apply(0f);
        foreach (var ps in systems) if (ps != null) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        yield return new WaitForSeconds(Mathf.Min(maxLife, 8f) + 0.3f);   // 남은 연기는 자연스럽게 사라지게

        if (vfx == null) yield break;
        bool mine = PoolManager.Instance != null && PoolManager.Instance.GetGeneration(vfx) == gen;
        if (!mine) yield break;   // 그 사이 다른 곳이 다시 꺼내 씀
        // 원래 값 복구 (풀에서 다시 쓸 때)
        for (int i = 0; i < systems.Length; i++)
        {
            if (systems[i] == null) continue;
            var em = systems[i].emission; var main = systems[i].main;
            em.rateOverTimeMultiplier = rate[i]; em.rateOverDistanceMultiplier = rateD[i]; main.startSizeMultiplier = size[i];
            if (bursts[i].Length > 0) em.SetBursts(bursts[i]);
        }
        for (int i = 0; i < lights.Length; i++) if (lights[i] != null) lights[i].intensity = lightI[i];
        PoolManager.Instance.Return(vfx);
    }

    public override void TickDamage()
    {
        var list = moduleMgr.GetAliveInternalModules();
        for (int i = 0; i < list.Count; i++)
        {
            list[i].TakeDamage(0.0f, DamageType.DefaultFire);
        }
    }
    public override void SpawnFire()
    {
        if (!firePrefab)
        {
            Debug.LogWarning("[TankFireEffects] firePrefab not set!");
            return;
        }
        onFire = true;
        Transform t = fireSpawnPoint ? fireSpawnPoint : transform;
        Vector3 spawnPos = t.TransformPoint(localOffset);

        fireInstance = PoolManager.Instance.Spawn(firePrefab, spawnPos, Quaternion.identity);
        FlipbookFix.Apply(fireInstance);   // 플립북 불 텍스처를 쓰는 경우 격자째 찍히지 않게
        EffectFader.FadeIn(fireInstance, 1.5f);                   // 작게 붙어서 점점 커짐

        if (followParent)
            fireInstance.transform.SetParent(t, worldPositionStays: true);

        WreckEffectManager.Instance?.Register(fireInstance, t);
        FireDressFx.Play(this, t, moduleMgr != null ? moduleMgr.transform : transform.root);   // 검은 연기 기둥·불 혀·불씨·확 솟구침·불빛 일렁임

        soundController?.PlayFire();
        // 내 전차: 전차장이 화재를 외침
        var player = moduleMgr != null ? moduleMgr.GetComponent<PlayerTankSoundController>() : null;
        if (player != null) player.PlayFireOutbreakVoice();
    }
}
