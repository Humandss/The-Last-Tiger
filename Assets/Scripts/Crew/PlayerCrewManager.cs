using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PlayerCrewManager : TankCrewManagerBase
{

    private PlayerTankSoundController soundController;

    private readonly Dictionary<ModuleType, ModuleType> playerAssignments = new Dictionary<ModuleType, ModuleType>();
    private Coroutine playerSwapRoutine;
    private Coroutine playerRepairRoutine;
    private Coroutine playerSuppressionRoutine;

    private float playerSwapEndsAt = -1f;
    private ModuleType repairingCrewType = ModuleType.Commander;
    private ModuleDamageController repairingModule;
    private float playerRepairEndsAt = -1f;

    private ModuleType suppressingCrewType = ModuleType.Commander;
    private float playerSuppressionEndsAt = -1f;
    private int suppressionCount = 0;

    // ── 구급상자: 한 판에 3번. 부상(Damaged)한 승무원만 체력 100으로 되돌림. 죽은 승무원은 못 살림 ──
    private const int MaxMedkitCount = 3;
    private int medkitUsed = 0;
    public int MaxMedkits => MaxMedkitCount;
    public int MedkitsLeft => Mathf.Max(0, MaxMedkitCount - medkitUsed);

    public bool CanUseMedkit(ModuleType crewType)
    {
        if (MedkitsLeft <= 0) return false;
        ModuleDamageController m = GetCrewModuleByType(crewType);
        return m != null && !IsDestroyed(m) && m.State == ModuleState.Damaged;
    }

    public bool UseMedkit(ModuleType crewType)
    {
        if (!CanUseMedkit(crewType)) return false;
        GetCrewModuleByType(crewType).RepairToFull();
        medkitUsed++;
        ApplyPlayerAssignments();
        return true;
    }
    private const int MaxSuppressionCount = 3;

    [Header("Fire Suppression")]
    [SerializeField] private float suppressionDuration = 10f;
    // 플레이어 화재 진압은 4초 (씬에 저장된 값 10초 대신. 씬을 다시 저장해도 덮이지 않게 코드에서 정함)
    private float SuppressionTime => 4f;

    private ModuleType movingCrewType = ModuleType.Commander;
    private ModuleType movingTargetSeat = ModuleType.Commander;

    public bool IsPlayerSwapInProgress => movingCrewType != ModuleType.Commander;
    public float PlayerSwapSecondsRemaining => Mathf.Max(0f, playerSwapEndsAt - CrewNow);
    public bool IsPlayerRepairInProgress => repairingCrewType != ModuleType.Commander;
    public float PlayerRepairSecondsRemaining => Mathf.Max(0f, playerRepairEndsAt - CrewNow);
    public ModuleType RepairingCrewType => repairingCrewType;
    public ModuleDamageController RepairingModule => repairingModule;
    public bool IsPlayerSuppressionInProgress => suppressingCrewType != ModuleType.Commander;
    public float PlayerSuppressionSecondsRemaining => Mathf.Max(0f, playerSuppressionEndsAt - CrewNow);
    public ModuleType SuppressingCrewType => suppressingCrewType;
    public int SuppressionCount => suppressionCount;
    public int MaxSuppression => MaxSuppressionCount;
    public ModuleType MovingCrewType => movingCrewType;
    public ModuleType MovingTargetSeat => movingTargetSeat;

    // ── 승무원 작업 시계 ──
    // 수리·소화·자리 교대는 게임 속도와 상관없이 실제 시간으로 잼
    // → 전차 상태 창(Tab)을 열어 게임이 느려져 있어도, 닫혀 있을 때와 똑같은 시간에 끝남.
    // 일시정지(게임 속도 0) 동안에는 멈춤. 한 프레임이 길게 끊겨도 0.1초까지만 셈
    private static float crewNow;
    private static int crewFrame = -1;
    private static float CrewNow
    {
        get
        {
            if (Time.frameCount != crewFrame)
            {
                crewFrame = Time.frameCount;
                if (Time.timeScale > 0f) crewNow += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            }
            return crewNow;
        }
    }

    private static IEnumerator WaitCrew(float seconds)
    {
        float end = CrewNow + seconds;
        while (CrewNow < end) yield return null;
    }

    private void Awake()
    {
        soundController = GetComponent<PlayerTankSoundController>();
    }
    protected override void Start()
    {
        base.Start();
        InitializePlayerAssignments();
        ApplyInitialStates();
    }
    protected override void OnDestroy()
    {
        base.OnDestroy();
    }

    private void InitializePlayerAssignments()
    {

        playerAssignments.Clear();

        if (driverModule == null || !IsDestroyed(driverModule))
            playerAssignments[ModuleType.Driver] = ModuleType.Driver;
        if (gunnerModule == null || !IsDestroyed(gunnerModule))
            playerAssignments[ModuleType.Gunner] = ModuleType.Gunner;
        if (loaderModule == null || !IsDestroyed(loaderModule))
            playerAssignments[ModuleType.Loader] = ModuleType.Loader;
    }

    private void ApplyPlayerAssignments()
    {

        ModuleDamageController gunnerOccupant = GetOccupantForSeat(ModuleType.Gunner);
        ModuleDamageController driverOccupant = GetOccupantForSeat(ModuleType.Driver);
        ModuleDamageController loaderOccupant = GetOccupantForSeat(ModuleType.Loader);

        bool gunnerBlocked = IsCrewUnavailableForPlayer(ModuleType.Gunner);
        bool driverBlocked = IsCrewUnavailableForPlayer(ModuleType.Driver);
        bool loaderBlocked = IsCrewUnavailableForPlayer(ModuleType.Loader);

        gunnerController?.SetGunnerState(gunnerOccupant == null, gunnerOccupant != null ? gunnerOccupant.Hp01 : 0f);
        driverController?.SetDriverState(driverOccupant == null, driverOccupant != null ? driverOccupant.Hp01 : 0f);
        // An empty loader seat should slow reloads rather than disabling them outright.
        loaderController?.SetLoaderState(false, loaderOccupant != null ? loaderOccupant.Hp01 : 0f);
        gunnerController?.SetGunnerTaskBlocked(gunnerBlocked);
        driverController?.SetDriverTaskBlocked(driverBlocked);
        loaderController?.SetLoaderTaskBlocked(loaderBlocked);
    }

    private void HandlePlayerCrewStateChanged(ModuleDamageController who, ModuleState next)
    {
        if (who == null) return;

        if (next == ModuleState.Destroyed)
        {
            RemoveAssignmentsForCrew(who.Type);
            CancelPlayerActionsForCrew(who.Type);
        }

        ApplyPlayerAssignments();
    }
    private void CancelPlayerActionsForCrew(ModuleType crewType)
    {
        if (playerSwapRoutine != null && movingCrewType == crewType)
            ResetPlayerSwapState(true);

        if (playerRepairRoutine != null && repairingCrewType == crewType)
            ResetPlayerRepairState(true);

        if (playerSuppressionRoutine != null && suppressingCrewType == crewType)
            ResetPlayerSuppressionState(true);
    }
    private void ResetPlayerSwapState(bool stopCoroutine)
    {
        if (stopCoroutine && playerSwapRoutine != null)
            StopCoroutine(playerSwapRoutine);

        playerSwapRoutine = null;
        movingCrewType = ModuleType.Commander;
        movingTargetSeat = ModuleType.Commander;
        playerSwapEndsAt = -1f;
    }

    private void ResetPlayerRepairState(bool stopCoroutine)
    {
        if (stopCoroutine && playerRepairRoutine != null)
            StopCoroutine(playerRepairRoutine);

        playerRepairRoutine = null;
        repairingCrewType = ModuleType.Commander;
        repairingModule = null;
        playerRepairEndsAt = -1f;
    }
    public bool CanPlayerMoveCrew(ModuleType sourceCrew, ModuleType targetSeat)
    {
        if (!IsMovableCrew(sourceCrew)) return false;
        if (!IsOperableSeat(targetSeat)) return false;
        if (sourceCrew == ModuleType.Commander) return false;
        if (playerSwapRoutine != null) return false;
        if (IsCrewUnavailableForPlayer(sourceCrew)) return false;

        ModuleDamageController sourceModule = GetCrewModuleByType(sourceCrew);
        if (sourceModule != null && sourceModule.State == ModuleState.Destroyed) return false;

        ModuleType currentSeat = GetAssignedSeatForCrew(sourceCrew);
        if (currentSeat == targetSeat) return false;

        // 그 자리에 살아 있는 승무원이 있으면: 둘 중 하나가 부상일 때만 서로 자리를 맞바꿀 수 있음
        // (다친 포수를 멀쩡한 장전수와 바꾸는 식). 둘 다 멀쩡하면 바꿀 이유가 없어 막음. 자리 주인이 죽었으면 그냥 들어감
        ModuleType? targetOccupant = GetAssignedCrewForSeat(targetSeat);
        if (targetOccupant.HasValue)
        {
            ModuleDamageController occupantModule = GetCrewModuleByType(targetOccupant.Value);
            if (!IsDestroyed(occupantModule))
            {
                if (IsCrewUnavailableForPlayer(targetOccupant.Value)) return false;   // 수리·소화 중인 사람과는 못 바꿈
                bool occupantHurt = occupantModule != null && occupantModule.State == ModuleState.Damaged;
                bool sourceHurt = sourceModule != null && sourceModule.State == ModuleState.Damaged;
                if (!occupantHurt && !sourceHurt) return false;
            }
        }

        return true;
    }

    public ModuleType[] GetAvailablePlayerSwapTargets(ModuleType sourceCrew)
    {
        List<ModuleType> targets = new List<ModuleType>();
        ModuleType[] seats = { ModuleType.Driver, ModuleType.Gunner, ModuleType.Loader };

        for (int i = 0; i < seats.Length; i++)
        {
            if (CanPlayerMoveCrew(sourceCrew, seats[i]))
                targets.Add(seats[i]);
        }

        return targets.ToArray();
    }

    public bool StartPlayerCrewMove(ModuleType sourceCrew, ModuleType targetSeat)
    {
        if (!CanPlayerMoveCrew(sourceCrew, targetSeat))
            return false;

        if (playerSwapRoutine != null)
            ResetPlayerSwapState(true);

        playerSwapRoutine = StartCoroutine(CoPlayerCrewMove(sourceCrew, targetSeat));
        return true;
    }

    public ModuleType GetAssignedSeatForCrew(ModuleType crewType)
    {
        if (playerAssignments.TryGetValue(crewType, out ModuleType seat))
            return seat;
        return ModuleType.Commander;
    }

    public ModuleType? GetAssignedCrewForSeat(ModuleType seatType)
    {
        foreach (var pair in playerAssignments)
        {
            if (pair.Value == seatType)
                return pair.Key;
        }

        return null;
    }

    public string GetCrewSeatLabel(ModuleType crewType)
    {
        if (crewType == ModuleType.Commander)
            return "플레이어";

        if (playerRepairRoutine != null && repairingCrewType == crewType)
            return "수리 중";

        if (playerSuppressionRoutine != null && suppressingCrewType == crewType)
            return "소화 중";

        if (playerSwapRoutine != null && movingCrewType == crewType)
            return $"이동 중 → {GetSeatDisplayName(movingTargetSeat)}";

        if (!playerAssignments.TryGetValue(crewType, out ModuleType seat))
            return "자리 없음";

        return GetSeatDisplayName(seat);
    }

    public bool CanAssignRepairCrew(ModuleType crewType, ModuleDamageController targetModule)
    {
        if (playerRepairRoutine != null) return false;
        if (!IsMovableCrew(crewType)) return false;
        if (crewType == ModuleType.Commander) return false;
        if (targetModule == null) return false;
        if (IsCrewModuleType(targetModule.Type)) return false;
        if (targetModule.State != ModuleState.Damaged && targetModule.State != ModuleState.Destroyed) return false;
        if (IsCrewUnavailableForPlayer(crewType)) return false;

        ModuleDamageController crewModule = GetCrewModuleByType(crewType);
        if (IsDestroyed(crewModule)) return false;

        return true;
    }

    public bool StartPlayerRepair(ModuleType crewType, ModuleDamageController targetModule)
    {
        if (!CanAssignRepairCrew(crewType, targetModule))
            return false;

        if (playerRepairRoutine != null)
            ResetPlayerRepairState(true);

        playerRepairRoutine = StartCoroutine(CoPlayerRepair(crewType, targetModule));
        return true;
    }

    public bool CanAssignFireSuppression(ModuleType crewType)
    {
        if (moduleManager == null || !moduleManager.IsOnFire) return false;
        if (playerSuppressionRoutine != null) return false;
        if (suppressionCount >= MaxSuppressionCount) return false;
        if (!IsMovableCrew(crewType)) return false;
        if (crewType == ModuleType.Commander) return false;
        if (IsCrewUnavailableForPlayer(crewType)) return false;

        ModuleDamageController crewModule = GetCrewModuleByType(crewType);
        if (IsDestroyed(crewModule)) return false;

        return true;
    }

    public bool StartFireSuppression(ModuleType crewType)
    {
        if (!CanAssignFireSuppression(crewType)) return false;

        if (playerSuppressionRoutine != null)
            ResetPlayerSuppressionState(true);

        playerSuppressionRoutine = StartCoroutine(CoFireSuppression(crewType));
        return true;
    }

    private void ResetPlayerSuppressionState(bool stopCoroutine)
    {
        if (stopCoroutine && playerSuppressionRoutine != null)
            StopCoroutine(playerSuppressionRoutine);

        playerSuppressionRoutine = null;
        suppressingCrewType = ModuleType.Commander;
        playerSuppressionEndsAt = -1f;
    }

    private IEnumerator CoFireSuppression(ModuleType crewType)
    {
        suppressingCrewType = crewType;
        playerSuppressionEndsAt = CrewNow + SuppressionTime;

        ApplyPlayerAssignments();

        yield return WaitCrew(SuppressionTime);

        ModuleDamageController crewModule = GetCrewModuleByType(crewType);
        if (!IsDestroyed(crewModule) && moduleManager != null && moduleManager.IsOnFire)
        {
            moduleManager.StopAllFires();
            suppressionCount++;
        }

        ResetPlayerSuppressionState(false);
        ApplyPlayerAssignments();
    }

    public float GetRepairDuration(ModuleDamageController targetModule)
    {
        if (targetModule == null)
            return 0f;

        if (targetModule.State == ModuleState.Destroyed)
            return 15f;

        if (targetModule.State == ModuleState.Damaged)
            return Mathf.Clamp((1f - targetModule.Hp01) * 10f, 1f, 10f);

        return 0f;
    }

    private IEnumerator CoPlayerCrewMove(ModuleType sourceCrew, ModuleType targetSeat)
    {
        movingCrewType = sourceCrew;
        movingTargetSeat = targetSeat;
        playerSwapEndsAt = CrewNow + Mathf.Max(0.1f, swapDelay);

        ModuleType oldSeat = GetAssignedSeatForCrew(sourceCrew);            // 맞바꿀 때 상대가 넘어올 자리
        ModuleType? occupant = GetAssignedCrewForSeat(targetSeat);
        playerAssignments.Remove(sourceCrew);
        ApplyPlayerAssignments();

        yield return WaitCrew(Mathf.Max(0.1f, swapDelay));

        ModuleDamageController sourceModule = GetCrewModuleByType(sourceCrew);
        if (sourceModule == null || !IsDestroyed(sourceModule))
        {
            // 그 자리에 살아 있던 승무원(부상자)은 옮겨 온 사람의 원래 자리로 (자리가 없던 사람과 바꿨으면 대기)
            if (occupant.HasValue && occupant.Value != sourceCrew && !IsDestroyed(GetCrewModuleByType(occupant.Value))
                && GetAssignedSeatForCrew(occupant.Value) == targetSeat)
            {
                if (oldSeat != ModuleType.Commander) playerAssignments[occupant.Value] = oldSeat;
                else playerAssignments.Remove(occupant.Value);
            }
            playerAssignments[sourceCrew] = targetSeat;
        }

        ResetPlayerSwapState(false);

        ApplyPlayerAssignments();
    }

    private IEnumerator CoPlayerRepair(ModuleType crewType, ModuleDamageController targetModule)
    {
        repairingCrewType = crewType;
        repairingModule = targetModule;
        float duration = Mathf.Max(0.1f, GetRepairDuration(targetModule));
        playerRepairEndsAt = CrewNow + duration;

        ApplyPlayerAssignments();

        yield return WaitCrew(duration);

        ModuleDamageController crewModule = GetCrewModuleByType(crewType);
        if (!IsDestroyed(crewModule) && targetModule != null)
        {
            if (targetModule.State == ModuleState.Destroyed)
                targetModule.RepairToDamagedState();
            else if (targetModule.State == ModuleState.Damaged)
                targetModule.RepairToFull();
        }

        ResetPlayerRepairState(false);

        ApplyPlayerAssignments();
    }
    private ModuleDamageController GetOccupantForSeat(ModuleType seatType)
    {
        ModuleType? crewType = GetAssignedCrewForSeat(seatType);
        if (!crewType.HasValue) return null;

        if (IsCrewUnavailableForPlayer(crewType.Value))
            return null;

        ModuleDamageController crewModule = GetCrewModuleByType(crewType.Value);
        return IsDestroyed(crewModule) ? null : crewModule;
    }

    private void RemoveAssignmentsForCrew(ModuleType crewType)
    {
        if (playerAssignments.ContainsKey(crewType))
            playerAssignments.Remove(crewType);
    }

    private bool IsCrewUnavailableForPlayer(ModuleType crewType)
    {
        if (repairingCrewType == crewType)
            return true;

        if (movingCrewType == crewType)
            return true;

        if (suppressingCrewType == crewType)
            return true;

        return false;
    }

    private static bool IsOperableSeat(ModuleType type)
    {
        return type == ModuleType.Driver || type == ModuleType.Gunner || type == ModuleType.Loader;
    }

    private static bool IsMovableCrew(ModuleType type)
    {
        return type == ModuleType.Driver || type == ModuleType.Gunner || type == ModuleType.Loader || type == ModuleType.MachineGunner;
    }

    private static string GetSeatDisplayName(ModuleType seatType)
    {
        switch (seatType)
        {
            case ModuleType.Commander: return "전차장";
            case ModuleType.Driver: return "조종수";
            case ModuleType.Gunner: return "포수";
            case ModuleType.Loader: return "장전수";
            case ModuleType.MachineGunner: return "무전수";
            default: return seatType.ToString();
        }
    }
    private void GetCrewDeadState(ModuleDamageController who, ModuleState next)
    {
        if(who.Type != ModuleType.Driver && who.Type != ModuleType.Gunner &&
            who.Type != ModuleType.MachineGunner && who.Type != ModuleType.Loader ) return;

        // 바로 말하지 않고 쌓아 둠: 피격 직후엔 전차장이 "피해 보고하라/점검해" → 탭(차내 점검)을 열 때 "포수 사망!" 등 보고
        if (next == ModuleState.Destroyed && !_pendingReports.Contains(who.Type))
            _pendingReports.Add(who.Type);
    }

    private readonly List<ModuleType> _pendingReports = new List<ModuleType>();

    /// <summary>탭(승무원 창)을 열었을 때: 쌓인 승무원 사망 보고를 순서대로 말함</summary>
    public void FlushCrewReports()
    {
        if (soundController == null) { _pendingReports.Clear(); return; }
        foreach (var t in _pendingReports)
        {
            if (t == ModuleType.Driver) soundController.PlayDriverDeadCrewVoice();
            else if (t == ModuleType.MachineGunner) soundController.PlayMGDeadCrewVoice();
            else if (t == ModuleType.Gunner) soundController.PlayGunnerDeadCrewVoice();
            else if (t == ModuleType.Loader) soundController.PlayLoaderDeadCrewVoice();
        }
        _pendingReports.Clear();
    }
    public override void OnCrewStateChanged(ModuleDamageController who, ModuleState prev, ModuleState next)
    {
        base.OnCrewStateChanged(who, prev, next);

        // 전차장(= 플레이어): 사망일 때만 게임 오버. 부상이면 잠깐 귀 울림·시야 흐림 (예전엔 부상만 입어도 게임 오버였음)
        if (who.Type == ModuleType.Commander)
        {
            if (next == ModuleState.Destroyed) moduleManager.NotifyCommanderDead();
            else if (next == ModuleState.Damaged && prev == ModuleState.Healthy) ShellShockFx.Play(false, 3.5f);
        }
        else if (next != prev && next != ModuleState.Healthy)
            PlayerTankFoley.CrewHurt(next == ModuleState.Destroyed);   // 해치 안이면 다친 승무원의 신음·비명

        HandlePlayerCrewStateChanged(who, next);
        GetCrewDeadState(who, next);
    }
    public override bool IsLoaderAvailable()
    {
        return GetOccupantForSeat(ModuleType.Loader) != null;
    }

    public override bool IsDriverAvailable()
    {
        return GetOccupantForSeat(ModuleType.Driver) != null;
    }
    public override bool IsGunnerAvailable()
    {
        return GetOccupantForSeat(ModuleType.Gunner) != null;
    }
    public override void ApplyInitialStates()
    {
        ApplyPlayerAssignments();
    }

}
