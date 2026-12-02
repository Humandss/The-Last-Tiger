using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class EnemyCrewManager : TankCrewManagerBase
{

    [Header("AI")]
    [SerializeField] private TankAIController aiController;

    private bool gunnerSwapPending = false;
    private bool driverSwapPending = false;
    private bool loaderSwapPending = false;

    // 탱크 파괴 후 크루 상태 갱신 차단 (부활 버그 방지)
    private bool tankDestroyed = false;


    protected override void Start()
    {
        base.Start();
        if (moduleManager != null)
            moduleManager.OnTankDestroyed += OnTankDestroyed;
        ApplyInitialStates();
        if (aiController == null) aiController = GetComponent<TankAIController>();
        StartCoroutine(CrewWorkLoop());
    }

    // ── 승무원 작업: 소화·수리 (난이도 Normal 이상) ─────────────────────────
    // 규칙은 플레이어와 같음:
    //  - 소화 10초, 전차당 3번까지. 수리는 파괴된 부품 15초(→ 손상 상태로), 손상된 부품은 깎인 만큼 1~10초(→ 완전 복구)
    //  - 전차장은 작업하지 않음. 작업하는 승무원은 그동안 자기 일을 못 함 (포수가 고치면 그동안 못 쏨)
    //  - 작업 중에 그 승무원이 죽으면 작업은 실패
    // 플레이어와 다른 점: 스스로 판단해서 한 번에 하나씩, 급한 것부터
    //   ① 불 끄기 → ② 공격 부품(폐쇄기·주포) → ③ 승무원 자리 교대(진행 중이면 끝날 때까지 기다림) → ④ 기동 부품(엔진·변속기·궤도) → ⑤ 나머지
    //   같은 단계 안에서는 파괴된 것 먼저.
    // 일꾼은 전투에 지장이 적은 순서로: 무전수 → 장전수 → 조종수 → 포수
    private const int MaxSuppressions = 3;
    // 불 끄는 시간은 난이도(AIProfile.fireSuppressSeconds): Easy 8초, Normal 6초, Hard 4초 (예전엔 모두 10초)
    private float SuppressionSeconds => aiController != null && aiController.Profile != null ? Mathf.Max(1f, aiController.Profile.fireSuppressSeconds) : 10f;
    private int suppressionsUsed;
    private bool crewBusy;

    /// <summary>지금 하고 있는 작업 (없으면 빈 글). 디버그·표시용</summary>
    public string CurrentCrewWork { get; private set; } = "";

    private IEnumerator CrewWorkLoop()
    {
        var tick = new WaitForSeconds(1f);
        yield return new WaitForSeconds(Random.Range(0.5f, 1.5f));   // 전차마다 박자가 어긋나게
        while (!tankDestroyed)
        {
            yield return tick;
            if (crewBusy || tankDestroyed || moduleManager == null) continue;
            AIProfile profile = aiController != null ? aiController.Profile : null;
            if (profile == null) continue;

            // ① 불
            if (profile.crewFightsFire && moduleManager.IsOnFire && suppressionsUsed < MaxSuppressions)
            {
                ModuleType w = PickWorker();
                if (w != ModuleType.Commander) yield return FightFire(w);
                continue;
            }
            if (!profile.crewRepairs) continue;

            // ② 공격 부품
            ModuleDamageController target = MostUrgent(ModuleType.Breech, ModuleType.Gun);
            // ③ 승무원 자리 교대가 진행 중이면 기동 부품은 그 뒤에
            if (target == null && (gunnerSwapPending || driverSwapPending || loaderSwapPending)) continue;
            // ④ 기동 부품
            if (target == null) target = MostUrgent(ModuleType.Engine, ModuleType.Transmission, ModuleType.Track);
            // ⑤ 나머지 (연료탱크 등. 탄약고는 고치지 않음)
            if (target == null) target = MostUrgent(ModuleType.FuelTank);
            if (target == null) continue;

            ModuleType worker = PickWorker();
            if (worker != ModuleType.Commander) yield return Repair(worker, target);
        }
    }

    /// <summary>주어진 종류들 가운데 가장 급한 부품: 파괴된 것 먼저, 그다음 종류를 적은 순서, 그다음 더 많이 깎인 것. 없으면 null</summary>
    private ModuleDamageController MostUrgent(params ModuleType[] types)
    {
        ModuleDamageController best = null; float bestScore = float.MaxValue;
        foreach (var m in moduleManager.GetComponentsInChildren<ModuleDamageController>(false))
        {
            if (m == null || m.State == ModuleState.Healthy || IsCrewModuleType(m.Type)) continue;
            int rank = System.Array.IndexOf(types, m.Type);
            if (rank < 0)
            {
                // 궤도 부품 가운데 종류가 잘못 들어간 것(이름에 Track)이 있어 이름으로도 확인
                if (m.name.Contains("Track")) rank = System.Array.IndexOf(types, ModuleType.Track);
                if (rank < 0) continue;
            }
            else if (m.Type == ModuleType.Gun && m.name.Contains("Track")) { rank = System.Array.IndexOf(types, ModuleType.Track); if (rank < 0) continue; }
            float score = (m.State == ModuleState.Destroyed ? 0f : 100f) + rank * 10f + m.Hp01;
            if (score < bestScore) { bestScore = score; best = m; }
        }
        return best;
    }

    /// <summary>작업할 승무원: 살아 있고 다른 자리를 메우고 있지 않은 사람 가운데 전투에 지장이 적은 순서. 없으면 Commander(= 없음)</summary>
    private ModuleType PickWorker()
    {
        if (!IsDestroyed(machineGunnerModule) && machineGunnerFillingRole == CrewRole.None) return ModuleType.MachineGunner;
        if (!IsDestroyed(loaderModule) && !loaderSwapPending) return ModuleType.Loader;
        if (!IsDestroyed(driverModule) && !driverSwapPending) return ModuleType.Driver;
        if (!IsDestroyed(gunnerModule) && !gunnerSwapPending) return ModuleType.Gunner;
        return ModuleType.Commander;
    }

    /// <summary>작업하는 동안 그 승무원의 원래 일을 막음 (무전수는 맡은 일이 없어 그대로)</summary>
    private void SetWorking(ModuleType worker, bool working)
    {
        switch (worker)
        {
            case ModuleType.Gunner: gunnerController?.SetGunnerTaskBlocked(working); break;
            case ModuleType.Driver: driverController?.SetDriverTaskBlocked(working); break;
            case ModuleType.Loader: loaderController?.SetLoaderTaskBlocked(working); break;
        }
    }

    private IEnumerator FightFire(ModuleType worker)
    {
        crewBusy = true; CurrentCrewWork = "소화";
        SetWorking(worker, true);
        float t = 0f;
        while (t < SuppressionSeconds && !tankDestroyed && !IsDestroyed(GetCrewModuleByType(worker)) && moduleManager.IsOnFire)
        { t += Time.deltaTime; yield return null; }
        if (!tankDestroyed && t >= SuppressionSeconds && !IsDestroyed(GetCrewModuleByType(worker)) && moduleManager.IsOnFire)
        {
            moduleManager.StopAllFires();
            suppressionsUsed++;
            Debug.Log($"[EnemyCrew] {name}: 불을 껐습니다 ({suppressionsUsed}/{MaxSuppressions})");
        }
        SetWorking(worker, false);
        crewBusy = false; CurrentCrewWork = "";
    }

    private IEnumerator Repair(ModuleType worker, ModuleDamageController target)
    {
        crewBusy = true; CurrentCrewWork = "수리: " + target.name;
        SetWorking(worker, true);
        float duration = target.State == ModuleState.Destroyed ? 15f : Mathf.Clamp((1f - target.Hp01) * 10f, 1f, 10f);
        float t = 0f;
        bool interrupted = false;
        while (t < duration)
        {
            if (tankDestroyed || target == null || IsDestroyed(GetCrewModuleByType(worker))) { interrupted = true; break; }
            // 수리 중에 불이 나면 수리를 멈추고 불부터 (다음 박자에 소화를 시작)
            AIProfile profile = aiController != null ? aiController.Profile : null;
            if (profile != null && profile.crewFightsFire && moduleManager.IsOnFire && suppressionsUsed < MaxSuppressions) { interrupted = true; break; }
            t += Time.deltaTime;
            yield return null;
        }
        if (!interrupted && target != null)
        {
            if (target.State == ModuleState.Destroyed) target.RepairToDamagedState();
            else if (target.State == ModuleState.Damaged) target.RepairToFull();
            Debug.Log($"[EnemyCrew] {name}: {target.name} 수리 완료");
        }
        SetWorking(worker, false);
        crewBusy = false; CurrentCrewWork = "";
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        if (moduleManager != null)
            moduleManager.OnTankDestroyed -= OnTankDestroyed;
    }

    private void OnTankDestroyed()
    {
        tankDestroyed = true;
        CurrentCrewWork = "";

        // 모든 크루 강제 사망 처리 — 이후 모듈 상태 변화 이벤트로 부활 못 함
        gunnerController?.SetGunnerState(true, 0f);
        driverController?.SetDriverState(true, 0f);
        loaderController?.SetLoaderState(true, 0f);

        Debug.Log($"[EnemyCrewManager] {gameObject.name} tank destroyed -> crew swap locked");
    }

    private void UpdateAICrewSwap()
    {
        // 탱크 파괴 후엔 크루 상태 갱신 안 함 (부활 방지)
        if (tankDestroyed) return;

        bool gunnerDead = IsDestroyed(gunnerModule) || gunnerSwapPending;
        bool driverDead = IsDestroyed(driverModule) || driverSwapPending;
        bool loaderDead = IsDestroyed(loaderModule) || loaderSwapPending;
        bool mgDead = IsDestroyed(machineGunnerModule);
        bool cmdDead = IsDestroyed(commanderModule);

        bool mgAvail = machineGunnerModule != null && !mgDead;
        bool cmdAvail = commanderModule != null && !cmdDead;

        machineGunnerFillingRole = CrewRole.None;
        commanderFillingRole = CrewRole.None;

        bool mgUsed = false;
        bool cmdUsed = false;

        if (gunnerDead)
        {
            if (cmdAvail && !cmdUsed)
            {
                commanderFillingRole = CrewRole.Gunner;
                cmdUsed = true;
                gunnerController?.SetGunnerState(false, commanderModule.Hp01);
            }
            else if (mgAvail && !mgUsed)
            {
                machineGunnerFillingRole = CrewRole.Gunner;
                mgUsed = true;
                gunnerController?.SetGunnerState(false, machineGunnerModule.Hp01);
            }
            else
            {
                gunnerController?.SetGunnerState(true, 0f);
            }
        }
        else
        {
            gunnerController?.SetGunnerState(false, gunnerModule?.Hp01 ?? 1f);
        }

        if (driverDead)
        {
            if (mgAvail && !mgUsed)
            {
                machineGunnerFillingRole = CrewRole.Driver;
                mgUsed = true;
                driverController?.SetDriverState(false, machineGunnerModule.Hp01);
            }
            else if (cmdAvail && !cmdUsed)
            {
                commanderFillingRole = CrewRole.Driver;
                cmdUsed = true;
                driverController?.SetDriverState(false, commanderModule.Hp01);
            }
            else
            {
                driverController?.SetDriverState(true, 0f);
            }
        }
        else
        {
            driverController?.SetDriverState(false, driverModule?.Hp01 ?? 1f);
        }

        if (loaderDead)
        {
            if (mgAvail && !mgUsed)
            {
                machineGunnerFillingRole = CrewRole.Loader;
                mgUsed = true;
                loaderController?.SetLoaderState(false, machineGunnerModule.Hp01);
            }
            else if (cmdAvail && !cmdUsed)
            {
                commanderFillingRole = CrewRole.Loader;
                cmdUsed = true;
                loaderController?.SetLoaderState(false, commanderModule.Hp01);
            }
            else
            {
                loaderController?.SetLoaderState(true, 0f);
            }
        }
        else
        {
            loaderController?.SetLoaderState(false, loaderModule?.Hp01 ?? 1f);
        }

        bool commanderEffectivelyDead = commanderModule == null || cmdDead || commanderFillingRole != CrewRole.None;
        if (aiController != null)
            aiController.SetCommanderDead(commanderEffectivelyDead);
    }

    public override void OnCrewStateChanged(ModuleDamageController who, ModuleState prev, ModuleState next)
    {
        base.OnCrewStateChanged(who, prev, next);

        if (next == ModuleState.Destroyed)
        {
            if (who == gunnerModule && !gunnerSwapPending)
                StartCoroutine(SwapWithDelay(CrewRole.Gunner));
            else if (who == driverModule && !driverSwapPending)
                StartCoroutine(SwapWithDelay(CrewRole.Driver));
            else if (who == loaderModule && !loaderSwapPending)
                StartCoroutine(SwapWithDelay(CrewRole.Loader));
            else
                UpdateAICrewSwap();
        }
        else
        {
            UpdateAICrewSwap();
        }
            
    }


    private IEnumerator SwapWithDelay(CrewRole role)
    {
        SetPending(role, true);
        ApplyRoleDead(role);

        yield return new WaitForSeconds(swapDelay);

        SetPending(role, false);
        UpdateAICrewSwap();
    }

    private void SetPending(CrewRole role, bool pending)
    {
        switch (role)
        {
            case CrewRole.Gunner: gunnerSwapPending = pending; break;
            case CrewRole.Driver: driverSwapPending = pending; break;
            case CrewRole.Loader: loaderSwapPending = pending; break;
        }
    }

    private void ApplyRoleDead(CrewRole role)
    {
        switch (role)
        {
            case CrewRole.Gunner: gunnerController?.SetGunnerState(true, 0f); break;
            case CrewRole.Driver: driverController?.SetDriverState(true, 0f); break;
            case CrewRole.Loader: loaderController?.SetLoaderState(true, 0f); break;
        }
    }

    public override bool IsGunnerAvailable()
    {
        return (!IsDestroyed(gunnerModule) && !gunnerSwapPending)
            || machineGunnerFillingRole == CrewRole.Gunner
            || commanderFillingRole == CrewRole.Gunner;
    }

    public override bool IsDriverAvailable()
    {
        return (!IsDestroyed(driverModule) && !driverSwapPending)
            || machineGunnerFillingRole == CrewRole.Driver
            || commanderFillingRole == CrewRole.Driver;
    }

    public override bool IsLoaderAvailable()
    {
        return (!IsDestroyed(loaderModule) && !loaderSwapPending)
            || machineGunnerFillingRole == CrewRole.Loader
            || commanderFillingRole == CrewRole.Loader;
    }

    public override void ApplyInitialStates()
    {
        UpdateAICrewSwap();
    }


   
 


}
