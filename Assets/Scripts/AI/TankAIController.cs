using System;
using UnityEngine;
using UnityEngine.AI;

public class TankAIController : MonoBehaviour
{
    public enum State { Patrol, Combat, Retreat }

    public event Action OnEnemyTankDestroyed;

    [Header("Refs")]
    [SerializeField] private TankAIDriver driver;
    [SerializeField] private TankAIGunner gunner;
    [SerializeField] private LoaderController loader;
    [SerializeField] private Transform turret;
    [SerializeField] private AIProfile profile;
    public AIProfile Profile => profile;
    [SerializeField] private Transform player;
    [SerializeField] private TankCrewManagerBase crewManager;

    [Header("Patrol")]
    [SerializeField] private Transform[] waypoints;
    [SerializeField] private float patrolWaitTime = 2f;
    [SerializeField] private bool loopWaypoints = true;

    [Header("Detection")]
    [SerializeField] private LayerMask occluderMask;
    [SerializeField] private Vector3 eyeOffset = new Vector3(0f, 1.5f, 0f);

    [Header("Detection Penalty")]
    [SerializeField, Range(0f, 1f)] private float commanderDeadRangeMul = 0.5f;
    [SerializeField, Range(0f, 1f)] private float commanderDeadFovMul = 0.6f;
    private bool isCommanderDead;

    [Header("Suspicion Reaction")]
    [SerializeField] private bool useSuspicionReaction = true;
    [SerializeField] private float impactReactionRadius = 40f;
    [SerializeField] private float impactReactionDuration = 4f;
    [SerializeField] private float suspicionAimHeight = 1.2f;
    [SerializeField] private float shellReactionCooldown = 0.75f;

    [Header("Retreat")]
    [SerializeField] private float reverseTime = 3f;
    [SerializeField] private float retreatDistance = 40f;

    [Header("Combat Phase")]
    [SerializeField] private float snipingDuration = 5f;
    [SerializeField] private float advanceDuration = 3f;
    [SerializeField] private float allowAimYawThreshold = 1.5f;
    private enum RetreatPhase { Reversing, Fleeing }
    private enum CombatPhase { Sniping, Advancing }

    private RetreatPhase retreatPhase;
    private CombatPhase combatPhase = CombatPhase.Sniping;
    private State currentState = State.Patrol;
    /// <summary>교전 중 (기관총 등이 봄)</summary>
    public bool InCombat => currentState == State.Combat;
    /// <summary>지금 플레이어가 보이나 (거리·건물·나무·지형 가림, AI의 시야 판정과 같음). 기관총이 씀</summary>
    public bool PlayerVisible => CanSeePlayer();
    /// <summary>지금 움직이는 중 (초속 1.5m 이상). 달리며 쏘면 포·기관총이 더 빗나감</summary>
    public bool IsMoving => _speedSmoothed > 1.5f;
    private Vector3 _lastPosForSpeed; private float _speedSmoothed; private bool _speedInit;

    private float reverseTimer;
    private Vector3 retreatDestination;
    private bool hasRetreatDestination;

    private float phaseTimer;
    private float reactionTimer;
    private bool isReacting;

    private int waypointIndex;
    private float patrolWaitTimer;
    private bool isWaiting;
    private bool isActive;

    private Vector3 suspiciousPoint;
    private float suspiciousUntil = -999f;
    private int lastNearbyShellId = -1;
    private float lastNearbyShellReactTime = -999f;

    private ModuleManager moduleManager;

    /// <summary>켜져 있는 적 전차 목록 (포탄의 근처 통보가 씬 전체를 뒤지지 않게)</summary>
    public static readonly System.Collections.Generic.List<TankAIController> Active = new System.Collections.Generic.List<TankAIController>();

    private void OnEnable()
    {
        if (!Active.Contains(this)) Active.Add(this);
        moduleManager = GetComponent<ModuleManager>();
        if (moduleManager != null)
            moduleManager.OnTankDestroyed += Die;
        else
            Debug.LogWarning($"[TankAI] {name}: ModuleManager 없음");
        if (!Alive.Contains(this)) Alive.Add(this);
    }
    private void OnDisable()
    {
        Active.Remove(this);
        Alive.Remove(this);
        if (moduleManager != null)
            moduleManager.OnTankDestroyed -= Die;
    }
    private void Awake()
    {
        if (GetComponent<EnemyEngineAudio>() == null) gameObject.AddComponent<EnemyEngineAudio>();   // 적 전차 엔진·궤도 소리
        if (GetComponent<EnemyMachineGun>() == null) gameObject.AddComponent<EnemyMachineGun>();     // 동축 기관총 (노출된 전차장을 노림)
        MachineGunModules.Ensure(transform);                                                          // 기관총 부품 (엑스레이·피해)
        if (player == null)
        {
            var playerGo = GameObject.FindWithTag("Player");
            if (playerGo != null)
                player = playerGo.transform;
            else
                Debug.LogWarning("[TankAI] Player object missing.");
        }

        if (crewManager != null && profile != null)
            crewManager.SetSwapDelay(profile.crewSwapDelay);

        if (waypoints == null || waypoints.Length == 0)
        {
            Debug.LogWarning("[TankAI] No waypoints. Staying alert in place.");
            isActive = true;
            return;
        }

        isActive = true;
        driver.SetSpeedMultiplier(patrolSpeedMul);
        GoToWaypoint(0);
    }

    private void Update()
    {
        // 속도 (위치 변화로): 달리며 쏠 때 정확도 감소에 씀
        if (Time.deltaTime > 0f)
        {
            if (!_speedInit) { _speedInit = true; _lastPosForSpeed = transform.position; }
            float v = Vector3.Distance(transform.position, _lastPosForSpeed) / Time.deltaTime;
            _lastPosForSpeed = transform.position;
            _speedSmoothed = Mathf.Lerp(_speedSmoothed, v, 1f - Mathf.Exp(-Time.deltaTime * 3f));
        }
        if (!isActive) return;

        if (currentState != State.Retreat && ShouldRetreat())
        {
            ChangeState(State.Retreat);
            return;
        }

        switch (currentState)
        {
            case State.Patrol:
                UpdatePatrol();
                break;
            case State.Combat:
                UpdateCombat();
                break;
            case State.Retreat:
                UpdateRetreat();
                break;
        }
    }

    private void UpdatePatrol()
    {
        if (CanDetectPlayer())
        {
            ClearSuspicion();
            ChangeState(State.Combat);
            return;
        }

        if (searching) { UpdateSearch(); return; }

        UpdateSuspicionAim();

        // 순찰 경로가 없는 전차(증원·최종 보스): 가만히 서 있지 않고 플레이어 쪽으로 전진해 접촉을 찾음.
        // (예전에는 벽 너머로도 플레이어가 보여서 곧바로 전투에 들어갔지만, 이제 시야가 가려지면 못 보므로 직접 찾아가야 함)
        if (waypoints == null || waypoints.Length == 0)
        {
            if (player != null && Time.time >= nextAdvanceRepathAt)
            {
                nextAdvanceRepathAt = Time.time + 3f;
                driver.SetSpeedMultiplier(patrolSpeedMul);
                driver.SetDestination(player.position);
            }
            return;
        }

        if (isWaiting)
        {
            patrolWaitTimer -= Time.deltaTime;
            if (patrolWaitTimer <= 0f)
            {
                isWaiting = false;
                GoToNextWaypoint();
            }
            return;
        }

        if (driver.IsArrived())
        {
            // 머무는 시간이 거의 없는 순찰 지점은 서지 않고 그대로 지나감
            // (지점마다 멈췄다 다시 가속하면, 가속이 느린 전차는 길 위에서 가다 서다를 반복하게 됨)
            if (patrolWaitTime <= 0.5f && (loopWaypoints || waypointIndex < waypoints.Length - 1))
            {
                GoToNextWaypoint();
                return;
            }
            isWaiting = true;
            patrolWaitTimer = patrolWaitTime;
            driver.Stop();
            Debug.Log($"[TankAI] Reached waypoint {waypointIndex}, waiting.");
        }
    }

    private void UpdateCombat()
    {
        if (!CanSeePlayer() && flankActive && Time.time < flankUntil)
        {
            // 우회 기동 중에 잠깐 가려진 것(숲·언덕을 돌아가는 중)이면 수색으로 끊지 않고 계속 돌아감.
            // 포는 플레이어 쪽에 계속 겨눠 두어 다시 보이는 순간 바로 쏨 (예전: 가려지는 순간 우회를 그만두고 수색 → 우회 중엔 거의 못 쐈음)
            driver.SetDestination(flankPoint);
            AimTurretAtPlayer();
            return;
        }
        if (!CanSeePlayer())
        {
            isReacting = false;
            BeginSearch();
            ChangeState(State.Patrol);
            return;
        }

        lastSeenPlayerPos = player.position;
        ClearSuspicion();

        if (!isReacting)
        {
            isReacting = true;
            reactionTimer = profile.reactionTime;
            driver.Stop();
            Debug.Log("[TankAI] Reaction delay start");
            return;
        }

        if (reactionTimer > 0f)
        {
            reactionTimer -= Time.deltaTime;
            return;
        }

        phaseTimer -= Time.deltaTime;

        switch (combatPhase)
        {
            case CombatPhase.Sniping:
                driver.Stop();
                if (phaseTimer <= 0f)
                {
                    combatPhase = CombatPhase.Advancing;
                    phaseTimer = advanceDuration;
                }
                break;

            case CombatPhase.Advancing:
                float dist = Vector3.Distance(transform.position, player.position);
                if (flankActive && (Vector3.Distance(transform.position, flankPoint) < 18f || Time.time > flankUntil || dist < flankMinRadius * 0.6f))
                {
                    flankActive = false;                       // 옆으로 돌아 들어왔음 → 이제 플레이어 쪽으로
                    Debug.Log($"[TankAI] {name} 우회 완료");
                }
                if (flankActive)
                    driver.SetDestination(flankPoint);
                else if (dist > profile.preferredCombatRange)
                    driver.SetDestination(player.position);
                else
                    driver.Stop();

                if (phaseTimer <= 0f)
                {
                    combatPhase = CombatPhase.Sniping;
                    phaseTimer = snipingDuration;
                    driver.Stop();
                }
                break;
        }

        AimTurretAtPlayer();

        ITankLoader loaderFunc = loader as ITankLoader;
        if (loaderFunc.GetIsLoaded() && IsTurretAimed())
            Shoot();
    }

    private void UpdateRetreat()
    {
        if (!gunner.IsGunnerDead())
            AimTurretAtPlayer();

        // 후퇴 사유가 사라지면(주포를 고쳤거나 포수 자리를 메웠으면) 다시 싸우러 나옴
        if (!ShouldRetreat())
        {
            retreatHolding = false;
            ChangeState(State.Patrol);
            return;
        }

        if (retreatHolding)
        {
            driver.Stop();
            // 자리를 잡은 뒤에 플레이어가 다시 가까이 보이면 한 번 더 물러남
            if (player != null && Vector3.Distance(transform.position, player.position) < retreatDistance && CanSeePlayer())
            {
                retreatHolding = false;
                retreatStartPos = transform.position;
                retreatHiddenTime = 0f;
            }
            return;
        }

        UpdateReversing();
    }

    // ── 우회 공격 ───────────────────────────────────────────
    // 전투에 들어갈 때 한 번 정함:
    //  - 근처(allySpreadRadius)에 아군 전차가 하나라도 있으면 → 그 아군에게서 멀어지는 쪽으로 돌아 들어감.
    //    서로 반대쪽으로 갈라지므로, 여럿이 한 줄로 정면에서 오지 않고 플레이어를 양옆에서 조이게 됨
    //  - 혼자일 때는 난이도 설정의 flankingChance 확률로 우회 (좌우는 무작위)
    // 우회 지점 = 플레이어를 중심으로, 지금 다가가는 방향에서 flankAngleDeg만큼 옆으로 돌아간 자리 (거리는 지금 거리의 60%, 범위 제한).
    // 거기까지는 길찾기로 가고(그동안에도 포는 플레이어를 겨누고 쏨), 도착하면 원래대로 플레이어 쪽으로 전진.
    // 가는 길에 플레이어를 놓치면 수색으로 넘어감
    private static readonly System.Collections.Generic.List<TankAIController> Alive = new System.Collections.Generic.List<TankAIController>();

    [Header("Flanking (우회 공격)")]
    [Tooltip("끄면 이 전차는 우회하지 않고 늘 정면으로 옴 (정면 장갑이 강점인 IS-2는 꺼 둠: 옆으로 돌면 약한 측면을 드러내므로)")]
    [SerializeField] private bool canFlank = true;
    [SerializeField] private float allySpreadRadius = 70f;    // 이 안에 아군이 있으면 갈라짐
    [SerializeField] private float flankAngleDeg = 65f;       // 정면에서 옆으로 돌아가는 각도
    [SerializeField] private float flankMinRadius = 60f;      // 우회 지점과 플레이어 사이 거리 범위
    [SerializeField] private float flankMaxRadius = 220f;
    [SerializeField] private float flankTimeout = 45f;        // 이 시간 안에 못 가면 포기하고 정면으로
    private bool flankActive;
    private Vector3 flankPoint;
    private float flankUntil;

    private void PlanFlank()
    {
        flankActive = false;
        if (!canFlank || player == null || profile == null) return;
        Vector3 me = transform.position;
        Vector3 toPlayer = player.position - me; toPlayer.y = 0f;
        float dist = toPlayer.magnitude;
        if (dist < flankMinRadius) return;                      // 이미 가까우면 돌 것 없이 정면으로

        // 근처의 아군
        Vector3 sum = Vector3.zero; int n = 0;
        foreach (var a in Alive)
        {
            if (a == null || a == this) continue;
            if (Vector3.Distance(a.transform.position, me) < allySpreadRadius) { sum += a.transform.position; n++; }
        }
        if (n == 0 && UnityEngine.Random.value >= profile.flankingChance) return;

        Vector3 dir = toPlayer / dist;
        Vector3 rightOf = Vector3.Cross(Vector3.up, dir);
        float side;
        if (n > 0)
        {
            // 아군이 내 왼쪽에 있으면 오른쪽으로, 오른쪽에 있으면 왼쪽으로.
            // 앞뒤로 나란히(종대) 있어 좌우를 가릴 수 없으면 순번으로 번갈아 좌우
            float s = Vector3.Dot(sum / n - me, rightOf);
            side = Mathf.Abs(s) > 3f ? -Mathf.Sign(s) : (Alive.IndexOf(this) % 2 == 0 ? 1f : -1f);
        }
        else side = UnityEngine.Random.value < 0.5f ? -1f : 1f;

        float radius = Mathf.Clamp(dist * 0.6f, flankMinRadius, flankMaxRadius);
        Vector3 fromPlayer = Quaternion.AngleAxis(side * flankAngleDeg, Vector3.up) * (-dir);
        Vector3 want = player.position + fromPlayer * radius;
        if (!UnityEngine.AI.NavMesh.SamplePosition(want, out var hit, 30f, UnityEngine.AI.NavMesh.AllAreas)) return;

        flankPoint = hit.position;
        flankUntil = Time.time + flankTimeout;
        flankActive = true;
        Debug.Log($"[TankAI] {name} 우회 공격: {(side > 0f ? "오른쪽" : "왼쪽")}으로 ({(n > 0 ? $"근처 아군 {n}대와 갈라짐" : "단독")})");
    }

    // ── 놓친 적 수색 ─────────────────────────────────────────
    // 싸우던 플레이어가 건물·숲 뒤로 사라졌을 때:
    //  ① 그 자리에 서서 마지막으로 본 곳에 포를 겨누고 잠깐 기다림 (다시 나오면 바로 쏠 수 있게)
    //  ② 안 나오면 마지막으로 본 곳으로 직접 가 봄 (포는 계속 그쪽으로)
    //  ③ 도착했는데도 없으면(또는 너무 오래 걸리면) 포기하고 원래 순찰로 돌아감
    // 도중에 다시 보이면 바로 전투로 (UpdatePatrol 맨 앞의 발견 판정).
    // (예전에는 시야를 잃는 일이 없어서 이 처리가 없었고, 멈춰서 쏘던 중에 놓치면 그 자리에 계속 서 있게 됐음)
    [Header("Search (놓친 적 수색)")]
    [SerializeField] private float searchHoldTime = 4f;       // 마지막으로 본 곳을 겨눈 채 기다리는 시간
    [SerializeField] private float searchGiveUpTime = 40f;    // 가 보다가 포기하는 시간
    private float nextAdvanceRepathAt;
    private bool searching, searchMoving;
    private float searchHoldUntil, searchGiveUpAt;
    private Vector3 lastSeenPlayerPos;

    private void BeginSearch()
    {
        if (player != null && lastSeenPlayerPos == Vector3.zero) lastSeenPlayerPos = player.position;
        searching = true; searchMoving = false;
        searchHoldUntil = Time.time + searchHoldTime;
        searchGiveUpAt = Time.time + searchHoldTime + searchGiveUpTime;
        isWaiting = false;
        driver.Stop();
        Debug.Log($"[TankAI] {name} 시야에서 놓침 → 마지막으로 본 곳을 겨누고 대기");
    }

    private void UpdateSearch()
    {
        // 포는 마지막으로 본 곳을 겨눔. 단, 그곳이 가까워지거나(35m 안) 차체 옆·뒤로 넘어가면 정면을 겨눔
        // (가 보는 중에 그 지점을 지나치면 포탑이 뒤로 휙 돌아가던 문제)
        if (gunner != null && !gunner.IsGunnerDead())
        {
            Vector3 to = lastSeenPlayerPos - transform.position; to.y = 0f;
            bool stillAhead = to.magnitude > 35f && Vector3.Dot(to.normalized, Flat(transform.forward)) > -0.2f;
            if (stillAhead || !searchMoving)
            {
                ShellData shellData = (loader as ITankLoader)?.GetLoadedShell();
                gunner.SetAimTarget(lastSeenPlayerPos + Vector3.up * 1.5f, shellData);
            }
            else AimTurretForward();
        }

        if (Time.time < searchHoldUntil) return;                       // ① 기다림

        if (!searchMoving)                                             // ② 가 봄
        {
            searchMoving = true;
            driver.SetSpeedMultiplier(1f);
            driver.SetDestination(lastSeenPlayerPos);
            Debug.Log($"[TankAI] {name} 마지막으로 본 곳으로 이동");
            return;
        }

        if (driver.IsArrived() || Time.time > searchGiveUpAt)          // ③ 포기 → 순찰
        {
            searching = false; searchMoving = false;
            driver.SetSpeedMultiplier(patrolSpeedMul);
            driver.Stop();
            Debug.Log($"[TankAI] {name} 수색 포기 → 순찰로 복귀");
            if (waypoints != null && waypoints.Length > 0)
            {
                isWaiting = true;
                patrolWaitTimer = Mathf.Max(patrolWaitTime, 2f);
                waypointIndex = Mathf.Clamp(waypointIndex - 1, -1, waypoints.Length - 1);   // 가던 순찰 지점부터 다시
            }
        }
    }

    private void GoToWaypoint(int index)
    {
        if (waypoints == null || waypoints.Length == 0) return;

        waypointIndex = index % waypoints.Length;
        driver.SetDestination(waypoints[waypointIndex].position);
        Debug.Log($"[TankAI] Moving to waypoint {waypointIndex}");
    }

    private void GoToNextWaypoint()
    {
        if (!loopWaypoints && waypointIndex >= waypoints.Length - 1)
        {
            driver.Stop();
            return;
        }

        GoToWaypoint((waypointIndex + 1) % waypoints.Length);
    }

    private static readonly RaycastHit[] _sightHits = new RaycastHit[16];
    private int _sightMask = -1;

    /// <summary>
    /// 플레이어 전차가 보이는지: 탐지 거리 안이고, 눈(포탑 높이)에서 플레이어 전차까지 시야가 트여 있어야 함.
    ///  - 건물·담·나무·언덕(Default·Ground 레이어의 충돌체)이 가리면 못 봄.
    ///    (프리팹의 Occluder Mask가 비어 있어서 예전에는 아무것도 시야를 가리지 못했고, 건물 너머로도 봤음
    ///     → 비어 있으면 Default + Ground를 씀)
    ///  - 전차는 크니까 한 점이 아니라 포탑 위쪽과 차체 가운데 두 곳을 봄: 둘 중 하나라도 보이면 발견 (나무줄기 하나에 완전히 가려지지 않게)
    ///  - 자기 자신·플레이어 전차의 충돌체, 트리거(연기·불)는 가리는 것으로 치지 않음
    /// </summary>
    private bool CanSeePlayer()
    {
        if (player == null) return false;

        Vector3 eyePos = transform.position + eyeOffset;
        float effectiveRange = profile.detectionRange * (isCommanderDead ? commanderDeadRangeMul : 1f);
        if ((player.position - eyePos).magnitude > effectiveRange) return false;

        if (_sightMask == -1)
            _sightMask = occluderMask.value != 0 ? occluderMask.value : LayerMask.GetMask("Default", "Ground");

        Transform playerRoot = player.root;
        // 포탑 위쪽(약 2.4m)과 차체 가운데(약 1.2m)
        if (SightClear(eyePos, player.position + Vector3.up * 2.4f, playerRoot)) return true;
        if (SightClear(eyePos, player.position + Vector3.up * 1.2f, playerRoot)) return true;
        return false;
    }

    private bool SightClear(Vector3 from, Vector3 to, Transform playerRoot)
    {
        Vector3 d = to - from;
        float dist = d.magnitude;
        if (dist < 0.01f) return true;
        int n = Physics.RaycastNonAlloc(from, d / dist, _sightHits, dist, _sightMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Transform t = _sightHits[i].collider.transform;
            if (t.IsChildOf(transform) || (playerRoot != null && t.IsChildOf(playerRoot))) continue;
            Debug.DrawLine(from, _sightHits[i].point, Color.red);
            return false;
        }
        Debug.DrawLine(from, to, Color.green);
        return true;
    }

    private bool CanDetectPlayer()
    {
        if (!CanSeePlayer()) return false;

        Vector3 toPlayer = player.position - transform.position;
        Transform facingTransform = turret != null ? turret : transform;
        float angle = Vector3.Angle(facingTransform.forward, toPlayer);
        float effectiveFov = profile.fieldOfView * (isCommanderDead ? commanderDeadFovMul : 1f);
        //Debug.Log($"[TankAI] {name} FOV check: angle={angle:0.0} fov={effectiveFov:0.0} result={angle < effectiveFov * 0.5f}");
        return angle < effectiveFov * 0.5f;
    }

    // 플레이어 속도: 플레이어 전차는 물리 없이 위치를 직접 옮겨서 Rigidbody 속도가 늘 0 → 위치 변화로 잼
    private Vector3 _playerPrevPos, _playerVel;
    private float _playerPrevTime = -1f;
    private const float AimHeight = 1.4f;   // 표적 중앙(차체 가운데 높이)을 겨눔. 기준점은 궤도 바닥이라 그대로 겨누면 발밑에 맞았음

    // 포수 거리 눈대중: 표적을 새로 잡으면(6초 넘게 안 겨눴으면) 난이도만큼 틀린 거리로 시작,
    // 보고 있는 동안 rangeLearnTime마다 오차가 절반으로, 한 발 쏠 때마다 탄착을 보고 correctionPerShot만큼 고침
    private float _rangeErr, _lastAimAt = -99f;
    private int _seenShots;

    private void UpdateGunnerSkill()
    {
        if (gunner == null || profile == null) return;
        float now = Time.time, dt = now - _lastAimAt;
        if (dt > 6f)
        {
            float pct = Mathf.Max(0f, profile.rangeErrorPercent) * 0.01f;
            _rangeErr = (UnityEngine.Random.value < 0.5f ? -1f : 1f) * pct * UnityEngine.Random.Range(0.5f, 1f);
            _seenShots = gunner.ShotCount;
        }
        else if (profile.rangeLearnTime > 0.01f)
            _rangeErr *= Mathf.Pow(0.5f, dt / profile.rangeLearnTime);
        if (gunner.ShotCount != _seenShots)
        {
            _seenShots = gunner.ShotCount;
            float c = Mathf.Clamp01(profile.correctionPerShot);
            _rangeErr = _rangeErr * (1f - c) + UnityEngine.Random.Range(-1f, 1f) * profile.rangeErrorPercent * 0.01f * 0.15f * (1f - c);
        }
        _lastAimAt = now;
        gunner.RangeErrorFrac = _rangeErr;
        // 달리면서 쏘면(우회 중 등) 포가 흔들려 더 퍼짐 (멈춰 쏠 때의 1.8배). 당시 전차는 안정기가 없어 짧게 멈춰 쏘는 게 보통이었음
        gunner.DispersionMul = Mathf.Max(0.1f, profile.dispersionMul) * (IsMoving ? 1.8f : 1f);
    }

    private void AimTurretAtPlayer()
    {
        UpdateGunnerSkill();
        Vector3 targetPos = player.position + Vector3.up * AimHeight;
        ShellData shellData = (loader as ITankLoader).GetLoadedShell();

        // 플레이어 속도 추정 (부드럽게)
        float now = Time.time;
        if (_playerPrevTime > 0f && now - _playerPrevTime > 1e-3f)
        {
            Vector3 v = (player.position - _playerPrevPos) / (now - _playerPrevTime);
            v.y = 0f;
            _playerVel = Vector3.Lerp(_playerVel, v, 1f - Mathf.Exp(-4f * (now - _playerPrevTime)));
        }
        _playerPrevPos = player.position; _playerPrevTime = now;

        // 리드 사격: 탄이 날아가는 동안 표적이 움직일 거리만큼 앞을 겨눔 (공기 저항으로 평균 속도는 포구 속도의 약 92%)
        if (profile.useLeadTarget && shellData != null)
        {
            float dist = Vector3.Distance(turret.position, targetPos);
            float tof = dist / Mathf.Max(100f, shellData.muzzleVelocity * 0.92f);
            targetPos += _playerVel * tof;
        }

        gunner.SetAimTarget(targetPos, shellData);
    }

    private void UpdateSuspicionAim()
    {
        // 경계할 곳이 없으면 포탑을 차체 정면으로 되돌림.
        // (예전에는 마지막으로 겨눈 지점 — 놓친 적 자리·근처 탄착점 — 을 계속 겨눠서, 전차가 지나쳐 가면 포탑이 뒤로 돌아갔음)
        if (!useSuspicionReaction || Time.time > suspiciousUntil) { AimTurretForward(); return; }
        if (gunner == null || gunner.IsGunnerDead()) return;

        Vector3 aimPos = suspiciousPoint + Vector3.up * suspicionAimHeight;
        ShellData shellData = (loader as ITankLoader)?.GetLoadedShell();
       // Debug.Log($"[AI Aim] {name} suspicious aim -> {aimPos} until={suspiciousUntil:0.00} now={Time.time:0.00}");
        gunner.SetAimTarget(aimPos, shellData);
    }

    private void RegisterNearbyShellSuspicion(Vector3 worldPoint)
    {
        if (!useSuspicionReaction)
        {
            Debug.Log($"[AI Suspicion] {name} skipped: useSuspicionReaction off");
            return;
        }
        if (gunner == null || gunner.IsGunnerDead())
        {
            Debug.Log($"[AI Suspicion] {name} skipped: gunner unavailable");
            return;
        }
        if (currentState == State.Combat)
        {
            Debug.Log($"[AI Suspicion] {name} skipped: already in combat");
            return;
        }

        suspiciousPoint = worldPoint;
        suspiciousUntil = Mathf.Max(suspiciousUntil, Time.time + impactReactionDuration);
       // Debug.Log($"[AI Suspicion] {name} registered point={suspiciousPoint} until={suspiciousUntil:0.00}");
    }

    /// <summary>포탑을 차체 정면(300m 앞, 수평)으로 되돌림</summary>
    private void AimTurretForward()
    {
        if (gunner == null || gunner.IsGunnerDead()) return;
        Vector3 f = Flat(transform.forward);
        ShellData shellData = (loader as ITankLoader)?.GetLoadedShell();
        gunner.SetAimTarget(transform.position + f * 300f + Vector3.up * 1.8f, shellData);
    }

    private static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }

    private void ClearSuspicion()
    {
        suspiciousUntil = -999f;
    }

    public void OnNearbyShell(int shellId, Vector3 shellWorldPos) => OnNearbyShell(shellId, shellWorldPos, Vector3.zero);

    /// <param name="shellDir">포탄이 날아가던 방향. 있으면 포탄이 떨어진 곳이 아니라 날아온 쪽(쏜 곳)을 경계함</param>
    public void OnNearbyShell(int shellId, Vector3 shellWorldPos, Vector3 shellDir)
    {
        //Debug.Log($"[AI React] {name} received shell={shellId} pos={shellWorldPos}");

        if (!useSuspicionReaction)
        {
            Debug.Log($"[AI React] {name} ignored: suspicion reaction off");
            return;
        }
        if (currentState == State.Combat)
        {
            Debug.Log($"[AI React] {name} ignored: combat state");
            return;
        }
        if (CanDetectPlayer())
        {
            Debug.Log($"[AI React] {name} ignored: can already detect player");
            return;
        }

        float now = Time.time;
        if (lastNearbyShellId == shellId && now - lastNearbyShellReactTime < shellReactionCooldown)
        {
            Debug.Log($"[AI React] {name} ignored: cooldown");
            return;
        }

        lastNearbyShellId = shellId;
        lastNearbyShellReactTime = now;

        // 포탄이 날아온 쪽을 경계: 내 자리에서 포탄 진행 반대 방향으로 300m (플레이어 포탄이 뒤에 떨어져도 뒤를 보지 않게)
        Vector3 back = -shellDir; back.y = 0f;
        RegisterNearbyShellSuspicion(back.sqrMagnitude > 1e-4f ? transform.position + back.normalized * 300f : shellWorldPos);
    }

    private bool ShouldRetreat()
    {
        if (crewManager == null) return false;

        bool gunBroken = !gunner.IsGunEquipmentOk;
        bool gunnerLost = !crewManager.IsGunnerAvailable();
        bool canRetreat = crewManager.IsDriverAvailable();
        return canRetreat && (gunBroken || gunnerLost);
    }

    // ── 후퇴: 뒤꽁무니를 보이지 않고 후진으로 ─────────────────────
    // 싸울 수 없게 됐을 때(주포·폐쇄기 파손, 포수 상실) 약한 뒷면을 드러내며 돌아서 달아나지 않고,
    // 정면 장갑을 플레이어 쪽에 둔 채 뒤로 물러남.
    //  - 뒤로 갈 방향: 플레이어 반대쪽. 그쪽이 막혀 있으면(건물·내비메시 끝) 좌우 30°, 60°로 비켜서 물러남
    //  - 끝: 충분히(retreatDistance) 물러났거나, 엄폐물 뒤로 들어가 플레이어가 2초 넘게 안 보이면 그 자리에서 버팀
    //  - 사방이 막혔으면 그 자리에서 정면을 유지한 채 버팀
    private static readonly float[] RetreatAngles = { 0f, 30f, -30f, 60f, -60f };
    private Vector3 retreatStartPos;
    private float retreatHiddenTime;
    private bool retreatHolding;

    private void UpdateReversing()
    {
        if (player == null) { driver.Stop(); return; }

        Vector3 pos = transform.position;
        Vector3 away = pos - player.position; away.y = 0f;
        if (away.sqrMagnitude < 0.01f) away = -transform.forward;
        away.Normalize();

        // 뒤로 6m가 트여 있는 방향을 고름
        Vector3 from = pos;
        if (NavMesh.SamplePosition(pos, out var here, 4f, NavMesh.AllAreas)) from = here.position;
        bool found = false; Vector3 dir = away;
        foreach (float ang in RetreatAngles)
        {
            Vector3 d = Quaternion.AngleAxis(ang, Vector3.up) * away;
            if (NavMesh.Raycast(from, from + d * 6f, out _, NavMesh.AllAreas)) continue;   // 막힘
            dir = d; found = true; break;
        }
        if (!found)
        {
            retreatHolding = true;
            driver.Stop();
            Debug.Log($"[TankAI] {name} 뒤가 막혀 그 자리에서 버팀");
            return;
        }

        // 후진: 차체 뒤쪽을 dir로 맞추며 뒤로 감 (= 정면은 플레이어 쪽을 향한 채)
        driver.SetReverseDestination(pos - dir * 5f);

        retreatHiddenTime = CanSeePlayer() ? 0f : retreatHiddenTime + Time.deltaTime;
        Vector3 moved = pos - retreatStartPos; moved.y = 0f;
        if (moved.magnitude >= retreatDistance || retreatHiddenTime > 2f)
        {
            retreatHolding = true;
            driver.Stop();
            Debug.Log($"[TankAI] {name} 후퇴 완료 ({(retreatHiddenTime > 2f ? "엄폐물 뒤로 들어감" : $"{moved.magnitude:0}m 물러남")})");
        }
    }

    private void UpdateFleeing()
    {
        if (!hasRetreatDestination)
        {
            if (!TrySetFleeDestination())
            {
                driver.Stop();
                return;
            }
        }

        if (driver.IsArrived())
        {
            driver.Stop();
            Debug.Log("[TankAI] Retreat complete");
            return;
        }

        driver.SetDestination(retreatDestination);
    }

    private bool TrySetFleeDestination()
    {
        if (player == null) return false;

        Vector3 awayDir = (transform.position - player.position).normalized;
        Vector3 candidate = transform.position + awayDir * retreatDistance;

        if (NavMesh.SamplePosition(candidate, out var hit, retreatDistance * 0.5f, NavMesh.AllAreas))
        {
            retreatDestination = hit.position;
            hasRetreatDestination = true;
            Debug.Log($"[TankAI] Retreat destination: {retreatDestination}");
            return true;
        }

        for (int i = 1; i < 8; i++)
        {
            Vector3 rotDir = Quaternion.Euler(0f, i * 45f, 0f) * awayDir;
            Vector3 rotCandidate = transform.position + rotDir * retreatDistance;

            if (NavMesh.SamplePosition(rotCandidate, out var rotHit, retreatDistance * 0.5f, NavMesh.AllAreas))
            {
                retreatDestination = rotHit.position;
                hasRetreatDestination = true;
                Debug.Log($"[TankAI] Retreat destination retry: {retreatDestination}");
                return true;
            }
        }

        Debug.LogWarning("[TankAI] Could not find retreat destination.");
        return false;
    }

    [Header("Speed")]
    [SerializeField, Range(0f, 1f)] private float patrolSpeedMul = 0.75f;

    private void ChangeState(State next)
    {
        Debug.Log($"[TankAI] {currentState} -> {next}");
        currentState = next;

        if (next == State.Patrol)
        {
            driver.SetSpeedMultiplier(patrolSpeedMul);
        }
        else if (next == State.Combat)
        {
            driver.SetSpeedMultiplier(1f);
            (loader as ITankLoader).Load(AmmoType.AP);
            combatPhase = CombatPhase.Sniping;
            phaseTimer = snipingDuration;
            isReacting = false;
            searching = false; searchMoving = false;
            PlanFlank();
        }
        else if (next == State.Retreat)
        {
            driver.SetSpeedMultiplier(1f);
            retreatPhase = RetreatPhase.Reversing;
            reverseTimer = reverseTime;
            hasRetreatDestination = false;
            retreatStartPos = transform.position;
            retreatHiddenTime = 0f;
            retreatHolding = false;
            searching = false; searchMoving = false; flankActive = false;
            driver.Stop();
            Debug.Log("[TankAI] Retreat start -> 후진으로 물러남");
        }
    }

    private void OnDrawGizmosSelected()
    {
        if (profile == null) return;

        float effectiveRange = profile.detectionRange * (isCommanderDead ? commanderDeadRangeMul : 1f);
        float effectiveFov = profile.fieldOfView * (isCommanderDead ? commanderDeadFovMul : 1f);

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, effectiveRange);

        Vector3 leftDir = Quaternion.Euler(0f, -effectiveFov * 0.5f, 0f) * transform.forward;
        Vector3 rightDir = Quaternion.Euler(0f, effectiveFov * 0.5f, 0f) * transform.forward;
        Gizmos.color = Color.cyan;
        Gizmos.DrawRay(transform.position, leftDir * effectiveRange);
        Gizmos.DrawRay(transform.position, rightDir * effectiveRange);

        if (hasRetreatDestination)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawSphere(retreatDestination, 1f);
            Gizmos.DrawLine(transform.position, retreatDestination);
        }

        if (useSuspicionReaction && Time.time <= suspiciousUntil)
        {
            Gizmos.color = new Color(1f, 0.6f, 0.1f, 1f);
            Gizmos.DrawSphere(suspiciousPoint + Vector3.up * suspicionAimHeight, 0.6f);
            Gizmos.DrawLine(transform.position + eyeOffset, suspiciousPoint + Vector3.up * suspicionAimHeight);
            Gizmos.DrawWireSphere(transform.position, impactReactionRadius);
        }

        if (waypoints == null || waypoints.Length < 2) return;

        Gizmos.color = Color.white;
        for (int i = 0; i < waypoints.Length; i++)
        {
            if (waypoints[i] == null) continue;
            Gizmos.DrawSphere(waypoints[i].position, 0.4f);
            Gizmos.DrawLine(waypoints[i].position, waypoints[(i + 1) % waypoints.Length].position);
        }
    }

    public void Die()
    {
        OnEnemyTankDestroyed?.Invoke();
        driver.SetDriverDead();
        gunner.SetGunnerDead();
        SetCommanderDead(true);

        // 컴포넌트 자체 비활성화 — 외부에서 재활성화되더라도 Update 호출 차단
        if (gunner != null) (gunner as MonoBehaviour).enabled = false;
        if (driver != null) (driver as MonoBehaviour).enabled = false;

        enabled = false;
        Debug.LogWarning($"[TankAI] {gameObject.name} dead -> AI stopped");
    }

    public void SetCommanderDead(bool dead)
    {
        isCommanderDead = dead;
        Debug.Log($"[TankAI] Commander dead={dead} -> detection penalty {(dead ? "on" : "off")}");
    }

    private bool IsTurretAimed() => gunner.IsAimed(allowAimYawThreshold);

    private void Shoot() => gunner.Fire();
}
