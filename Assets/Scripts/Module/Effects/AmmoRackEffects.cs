using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using static UnityEngine.CullingGroup;

public class AmmoRackEffects : TankEffectsManager
{
    [Header("Refs")]
    [SerializeField] private Transform fireSpawnPoint;
    [SerializeField] private Transform explosionPoint;
    [SerializeField] private TurretBlowOff blowoff;

    [Header("Prefabs")]
    [SerializeField] private GameObject shockWavePrefab;
    [SerializeField] private GameObject ammoExplosionPrefab;
    [SerializeField] private GameObject ammoFirePrefab;
    [SerializeField] private GameObject ammoSmokePrefab;
    [SerializeField] private GameObject heatHazePrefab;
    [SerializeField] private float heatHazeLife = 1.5f;


    [Header("Ammo Rack Failure")]
    [SerializeField, Range(0f, 1f)] private float ammoExplosionChance = 0.75f;

    [Header("Ammo Pop Loop")]
    [SerializeField] private float popMinInterval = 0.25f;
    [SerializeField] private float popMaxInterval = 1.2f;
    [SerializeField] private float popStartDelay = 0.1f;

    [Header("Lifetime")]
    [SerializeField] private float fadeOutSeconds = 2.5f;
    [SerializeField] private float destroyBuffer = 0.5f;

    [Header("Ammo Fire")]
    [Tooltip("탄약고 불길(유폭 대신 불이 솟는 경우)이 타는 시간. 이 시간이 지나면 천천히 잦아들며 꺼짐")]
    [SerializeField] private float ammoFireSeconds = 12f;

    [Header("Death")]
    [SerializeField] private float deathDelay = 0.3f;

    private GameObject fireInstance;
    private GameObject smokeInstance;
    private GameObject explosionInstance;
    private GameObject shockWaveInstance;

    private Coroutine ammoPopRoutine;
    private bool ammoEventTriggered = false;

    protected override void Awake()
    {
        base.Awake();

    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
    }
    protected override void Update()
    {
        base.Update();

    }
    public override void OnStateChanged(ModuleDamageController who, ModuleState prev, ModuleState next)
    {
        base.OnStateChanged(who, prev, next);

        if (who.Type != ModuleType.Ammo) return;

        TriggerAmmoRackFailure();

    }
    /// <summary>디버그·시연용: 확률 무시하고 즉시 탄약고 유폭 → 격파 처리 (GunnerController의 0번 키)</summary>
    public void ForceAmmoExplosion()
    {
        if (ammoEventTriggered) return;
        ammoEventTriggered = true;
        TriggerAmmoExplosion();
        if (moduleMgr != null) moduleMgr.NotifyAmmoExplosion();
    }

    private void TriggerAmmoRackFailure()
    {
        if (ammoEventTriggered) return;
        ammoEventTriggered = true;

        float r = UnityEngine.Random.value;

        if (r < ammoExplosionChance) TriggerAmmoExplosion();
        else SpawnFire();

        moduleMgr.NotifyAmmoExplosion();

        // 플레이어 탱크일 때만 크루 무전음 + 자막 차단
        var playerSound = moduleMgr.GetComponent<PlayerTankSoundController>();
        if (playerSound != null)
        {
            playerSound.SilenceCrewVoices();
            CrewSubtitleOverlay.Instance?.SilenceAll();
        }
    }
    private void TriggerAmmoExplosion()
    {
        if (!ammoExplosionPrefab)
        {
            Debug.LogWarning("[AmmoRackEffects] ammoExplosion not set!");
            return;
        }

        Transform t = explosionPoint ? explosionPoint : transform;
        Vector3 spawnPos = t.TransformPoint(localOffset);

        shockWaveInstance = PoolManager.Instance.Spawn(shockWavePrefab, spawnPos, Quaternion.identity);
        explosionInstance = PoolManager.Instance.Spawn(ammoExplosionPrefab, spawnPos, Quaternion.identity);

        // 열왜곡 (아지랑이) — 폭발 잔열로 공기 일렁임
        if (heatHazePrefab != null)
        {
            GameObject hazeInstance = PoolManager.Instance.Spawn(heatHazePrefab, spawnPos, Quaternion.identity);
            if (hazeInstance != null)
                PoolManager.Instance.ReturnDelayed(hazeInstance, heatHazeLife);
        }

        blowoff.BlowOff(explosionPoint.position);
        // 내 전차: 전차장 시점 연출 (해치 안 = 실내에 불길 솟고 하얗게 날아감, 밖 = 번쩍 + 잠깐 느리게 날아감)
        if (moduleMgr != null && moduleMgr.GetComponent<PlayerTankSoundController>() != null) CookOffPlayerFx.Play(t);
        // 유폭 뒤 연출: 파편·잔해 → 불기둥 → 연쇄 유폭 → 검은 연기 기둥과 그을린 차체 (CookOffFx)
        CookOffFx.Play(t, moduleMgr != null ? moduleMgr.transform : transform.root, soundController);

        if (followParent)
            explosionInstance.transform.SetParent(t, worldPositionStays: true);

        var list = moduleMgr.GetAliveInternalModules();
        for (int i = 0; i < list.Count; i++)
        {
            var m = list[i];
            if (!m) continue;
            if (m.Type == ModuleType.Ammo) continue;

            m.TakeDamage(0.0f, DamageType.AmmoRack);
        }

        Invoke(nameof(SpawnSmoke), 0.5f);
        soundController.PlayAmmoPop();
        soundController.PlayAmmoExplosion();
        Debug.LogWarning("[AMMO] Explosion!");
    }


    private void SpawnSmoke()
    {
        if (!ammoSmokePrefab)
        {
            Debug.LogWarning("[AmmoRackEffects] ammoSmokePrefab not set!");
            return;
        }
        if (smokeInstance) return;

        Transform t = explosionPoint ? explosionPoint : transform;
        Vector3 spawnPos = t.TransformPoint(localOffset);

        smokeInstance = PoolManager.Instance.Spawn(ammoSmokePrefab, spawnPos, Quaternion.identity);
        EffectFader.FadeIn(smokeInstance, 2.5f);                  // 연기는 더 천천히 피어오름

        if (followParent)
            smokeInstance.transform.SetParent(t, worldPositionStays: true);

        WreckEffectManager.Instance?.Register(smokeInstance, t);
    }


    /// <summary>불·연기를 점점 작아지게 끄고, 남은 입자가 사라지면 풀로 반납 (EffectFader)</summary>
    private void StopVfxSlow(GameObject vfx)
    {
        if (!vfx) return;
        WreckEffectManager.Instance?.Unregister(vfx);
        vfx.transform.SetParent(null);
        EffectFader.FadeOutAndReturn(vfx, Mathf.Max(1.5f, fadeOutSeconds));
    }

    private void StartAmmoPopLoop()
    {
        if (ammoPopRoutine != null && ammoEventTriggered) return;
        ammoPopRoutine = StartCoroutine(CoAmmoPopLoop());
    }

    private void StopAmmoPopLoop()
    {
        if (ammoPopRoutine == null) return;
        StopCoroutine(ammoPopRoutine);
        ammoPopRoutine = null;
    }

    private IEnumerator CoAmmoPopLoop()
    {
        if (popStartDelay > 0f)
            yield return new WaitForSeconds(popStartDelay);

        while (onFire)
        {
            soundController.PlayAmmoPop();

            float t = UnityEngine.Random.Range(popMinInterval, popMaxInterval);
            yield return new WaitForSeconds(t);
        }

        ammoPopRoutine = null;
    }

    public override void SpawnFire()
    {
        if (!ammoFirePrefab)
        {
            Debug.LogWarning("[AmmoRackEffects] firePrefab not set!");
            return;
        }

        onFire = true;
        StartAmmoPopLoop();
        Transform t = fireSpawnPoint ? fireSpawnPoint : transform;
        Vector3 spawnPos = t.TransformPoint(localOffset);

        fireInstance = PoolManager.Instance.Spawn(ammoFirePrefab, spawnPos, Quaternion.identity);
        FlipbookFix.Apply(fireInstance);   // 불 텍스처가 격자째 찍히지 않게 (8×8 플립북)
        EffectFader.FadeIn(fireInstance, 1.5f);

        if (followParent)
            fireInstance.transform.SetParent(t, worldPositionStays: true);

        Invoke(nameof(SpawnSmoke), 2.5f);

        // 불길은 정해진 시간 뒤 반드시 꺼짐. 예전엔 "일정 시간 뒤 끄기"(autoStopAfterTime)가 꺼진 탄약고(내 티거 차체 좌·우 탄약고)는
        // 영원히 탔고, 탄약고 부품이 파괴되며 이 오브젝트가 꺼지면 Update도 멈춰 끌 수가 없었음 → 늘 살아 있는 풀 관리자에서 시간을 잼
        var flame = fireInstance;
        if (PoolManager.Instance != null) PoolManager.Instance.StartCoroutine(StopFlameLater(flame, Mathf.Max(3f, ammoFireSeconds)));

        Debug.Log($"[FIRE] Ammo destroyed -> fire spawned on {gameObject.name}");
    }

    private IEnumerator StopFlameLater(GameObject flame, float seconds)
    {
        yield return new WaitForSeconds(seconds);
        if (flame == null) yield break;
        if (this != null && fireInstance == flame) { StopFire(); yield break; }
        // 이 컴포넌트가 사라졌거나 다른 불로 바뀌었으면 불길만 직접 끔 (아직 켜져 있으면)
        if (flame.activeInHierarchy)
        {
            WreckEffectManager.Instance?.Unregister(flame);
            flame.transform.SetParent(null);
            EffectFader.FadeOutAndReturn(flame, Mathf.Max(1.5f, fadeOutSeconds));
        }
    }

    public override void StopFire()
    {
        onFire = false;
        StopAmmoPopLoop();

        if (fireInstance)
        {
            StopVfxSlow(fireInstance);
            fireInstance = null;
        }

        if (smokeInstance)
        {
            StopVfxSlow(smokeInstance);
            smokeInstance = null;
        }
    }

    public override void TickDamage()
    {
        var list = moduleMgr.GetAliveInternalModules();

        for (int i = 0; i < list.Count; i++)
        {
            var module = list[i];
            if (!module) continue;
            if (module.Type == ModuleType.Ammo) continue;

            module.TakeDamage(0.0f, DamageType.AmmoFire);
        }
    }
}
