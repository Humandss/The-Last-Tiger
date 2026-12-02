using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using System;

/// <summary>
/// 미션 진행을 관리합니다.
/// Phase 1 : 지정된 적 탱크를 모두 격파
/// Phase 2 : 긴급 지령 팝업 표시
/// Phase 3 : 증원 스폰 + 증원 격파 카운트
/// Phase 4 : 작전 완료 보고서 표시
/// </summary>
public class MissionManager : MonoBehaviour
{
    [Header("Phase 1 — 격파 목표")]
    [Tooltip("비워두면 씬의 TankAIController 전부를 자동 탐색합니다.")]
    [SerializeField] private TankAIController[] enemyTanks;
    [SerializeField] private float emergencyOrderDelay = 3f;
    [Tooltip("첫 페이즈 적 전차(T-34-76) 수. 씬에 켜진 게 모자라면 꺼 둔 T-34-76을 줄 끝에 이어 세우고, 많으면 줄 끝부터 끔")]
    [SerializeField] private int phase1TankCount = 4;

    [Header("Phase 2 — 긴급 지령")]
    [SerializeField] private MissionBriefingData emergencyData;

    [Header("Phase 3 — 증원 스폰")]
    [SerializeField] private GameObject[] reinforcementPrefab;
    [SerializeField] private Transform[]  spawnPoints;
    [SerializeField] private int          reinforcementCount = 6;
    [SerializeField] private float        spawnSpacing       = 30f;

    [Header("Phase 3.5 — 최후의 적 (증원을 모두 잡으면 등장 컷씬 → 격파해야 작전 완료)")]
    [SerializeField] private GameObject finalBossPrefab;               // IS-2 New
    [SerializeField] private Transform  finalBossSpawn;                // 비우면 증원 출현 지점
    [SerializeField] private float      finalBossDelay = 4f;           // 증원 전멸 후 지령까지
    [SerializeField] private string     finalBossTitle = "IS-2 중전차";
    [SerializeField] private string     finalBossSubtitle = "122mm D-25T 전차포  ·  정면 장갑 120mm";
    [Tooltip("등장 음악 (비우면 Resources/Music/boss_is2). 컷씬 시작과 함께 한 번 재생")]
    [SerializeField] private AudioClip  finalBossMusic;
    [SerializeField, Range(0f, 1f)] private float finalBossMusicVolume = 0.7f;

    [Header("Phase 4 — 작전 완료 보고서")]
    [SerializeField] private MissionBriefingData missionCompleteData;
    [SerializeField] private float missionCompleteDelay = 3f;
    [Tooltip("IS-2 격파 후 작전 지령(작전 완료)이 뜨기까지 인게임을 그대로 보여주는 시간(초)")]
    [SerializeField] private float bossCompleteDelay = 8f;
    [SerializeField] private string briefingSceneName = "TitleScene";   // 작전 완료 후 타이틀로
    [SerializeField] private float returnFadeDuration = 0.8f;

    [Header("킬 카운터 HUD")]
    [SerializeField] private bool  showKillCounter  = true;
    [SerializeField] private Color killCounterColor = new Color(0.85f, 0.72f, 0.20f, 1f);
    [SerializeField] private int   killCounterSize  = 26;

    // ── 내부 상태 ────────────────────────────────────────
    private readonly Dictionary<TankAIController, Action> enemyDestroyedHandlers = new();

    private int  _p1Target;
    private int  _p1Killed;
    private bool _phase1Done;

    private int  _p3Target;
    private int  _p3Killed;
    private bool _phase3Done;

    private Text _counterText;
    private bool _bossPhase, _bossDone;
    private TankAIController _boss;
    private AudioSource _bossMusic;

    // ── 초기화 ───────────────────────────────────────────
    /// <summary>에디터 메뉴 "Tools ▸ Cutscene ▸ Preview IS-2 Entrance"가 남기는 표시 (Play 시작 시 정적 변수가 초기화되므로 PlayerPrefs)</summary>
    public const string PreviewBossKey = "TLT_PreviewBossCutscene";
    /// <summary>"Tools ▸ Cutscene ▸ Preview Game Start" 표시: 작전 지령·교범을 건너뛰고 시작 컷씬만</summary>
    public const string PreviewIntroKey = "TLT_PreviewIntroCutscene";

    private void Start()
    {
#if UNITY_EDITOR
        if (PlayerPrefs.GetInt(PreviewBossKey, 0) == 1)
        {
            PlayerPrefs.DeleteKey(PreviewBossKey);
            StartCoroutine(PreviewBossOnly());
            return;
        }
        if (PlayerPrefs.GetInt(PreviewIntroKey, 0) == 1)
        {
            PlayerPrefs.DeleteKey(PreviewIntroKey);
            StartCoroutine(PreviewIntroOnly());
        }
#endif
        EnsurePhase1Count(phase1TankCount);   // 첫 페이즈 적 전차 수 고정 (숲 엄폐보다 먼저)
        AmbushTreeCover.Build();   // 처음 T-34-76 종대를 숲 속에 숨김 → 움직이며 숲 밖으로 나옴
        SubscribeEnemies();
        _p1Target = enemyDestroyedHandlers.Count;
        Debug.Log($"[MissionManager] Phase1 추적 대상 {_p1Target}대");
        if (showKillCounter) BuildKillCounterHUD();
        RefreshCounter();
    }

    private void OnDestroy()
    {
        UnsubscribeAll();
    }

    // ── 첫 페이즈 전차 수 ───────────────────────────────
    private static void EnsurePhase1Count(int want)
    {
        if (want <= 0) return;
        var all = FindObjectsByType<TankAIController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var active = new List<TankAIController>();
        var spare = new List<TankAIController>();
        foreach (var a in all)
        {
            if (a == null || !a.name.Contains("T-34-76")) continue;
            if (a.gameObject.activeInHierarchy) active.Add(a);
            else if (a.transform.parent == null || a.transform.parent.gameObject.activeInHierarchy) spare.Add(a);
        }
        if (active.Count == 0) return;
        // 횡대 방향(전차들이 늘어선 축)과 간격
        active.Sort((x, y) => x.transform.position.x.CompareTo(y.transform.position.x));
        Vector3 first = active[0].transform.position, last = active[active.Count - 1].transform.position;
        Vector3 step = active.Count > 1 ? (last - first) / (active.Count - 1) : active[0].transform.right * 34f;
        step.y = 0f;
        if (step.magnitude < 15f) step = step.normalized * 34f;

        while (active.Count > want)   // 많으면 줄 끝부터 끔
        {
            var drop = active[active.Count - 1];
            drop.gameObject.SetActive(false);
            active.RemoveAt(active.Count - 1);
        }
        while (active.Count < want && spare.Count > 0)
        {
            var add = spare[0]; spare.RemoveAt(0);
            Vector3 p = active[active.Count - 1].transform.position + step;
            // 땅 높이
            if (Physics.Raycast(p + Vector3.up * 200f, Vector3.down, out var hit, 400f, LayerMask.GetMask("Ground", "Default"), QueryTriggerInteraction.Ignore))
                p.y = hit.point.y;
            add.transform.SetPositionAndRotation(p, active[active.Count - 1].transform.rotation);
            add.gameObject.SetActive(true);
            active.Add(add);
            Debug.Log($"[MissionManager] 첫 페이즈 전차 추가: {add.name} @ {p}");
        }
        if (active.Count < want) Debug.LogWarning($"[MissionManager] 첫 페이즈 전차를 {want}대로 맞추지 못함 (켤 수 있는 T-34-76 부족: {active.Count}대)");
    }

    // ── 이벤트 구독 ──────────────────────────────────────
    private void SubscribeEnemies()
    {
        var tanks = FindObjectsOfType<TankAIController>();
        foreach (var tank in tanks)
        {
            if (tank == null || enemyDestroyedHandlers.ContainsKey(tank)) continue;
            Action handler = OnPhase1EnemyKilled;
            enemyDestroyedHandlers.Add(tank, handler);
            tank.OnEnemyTankDestroyed += handler;
        }
    }

    private void SubscribeReinforcements(TankAIController[] tanks)
    {
        foreach (var tank in tanks)
        {
            if (tank == null || enemyDestroyedHandlers.ContainsKey(tank)) continue;
            Action handler = OnPhase3EnemyKilled;
            enemyDestroyedHandlers.Add(tank, handler);
            tank.OnEnemyTankDestroyed += handler;
        }
    }

    private void UnsubscribeAll()
    {
        foreach (var pair in enemyDestroyedHandlers)
        {
            if (pair.Key != null)
                pair.Key.OnEnemyTankDestroyed -= pair.Value;
        }
        enemyDestroyedHandlers.Clear();
    }

    // ── Phase 1 콜백 ─────────────────────────────────────
    private void OnPhase1EnemyKilled()
    {
        if (_phase1Done) return;

        _p1Killed++;
        RefreshCounter();

        if (_p1Killed >= _p1Target)
        {
            _phase1Done = true;
            StartCoroutine(TriggerEmergencyOrder());
        }
    }

    // ── Phase 2 — 긴급 지령 팝업 ─────────────────────────
    private IEnumerator TriggerEmergencyOrder()
    {
        if (_counterText != null)
            _counterText.gameObject.SetActive(false);

        yield return new WaitForSeconds(emergencyOrderDelay);

        if (emergencyData == null)
        {
            Debug.LogWarning("[MissionManager] emergencyData 가 비어있습니다.");
            yield break;
        }

        var go = new GameObject("EmergencyOrderUI");
        var ui = go.AddComponent<MissionOrderUI>();
        ui.SetData(emergencyData);
        ui.OnConfirmed += SpawnReinforcements;
    }

    // ── Phase 3 — 증원 스폰 ──────────────────────────────
    private void SpawnReinforcements()
    {
        if (reinforcementPrefab == null || reinforcementPrefab.Length == 0)
        {
            Debug.LogWarning("[MissionManager] reinforcementPrefab 이 비어있습니다.");
            return;
        }
        if (spawnPoints == null || spawnPoints.Length == 0)
        {
            Debug.LogWarning("[MissionManager] spawnPoints 가 비어있습니다.");
            return;
        }

        var spawnedTanks = new List<TankAIController>();

        if (spawnPoints.Length == 1)
        {
            Transform origin   = spawnPoints[0];
            float totalWidth   = (reinforcementCount - 1) * spawnSpacing;
            Vector3 start      = origin.position - origin.right * (totalWidth * 0.5f);

            for (int i = 0; i < reinforcementCount; i++)
            {
                Vector3 pos        = start + origin.right * (i * spawnSpacing);
                GameObject prefab  = reinforcementPrefab[i % reinforcementPrefab.Length];
                if (prefab == null) continue;

                var go  = Instantiate(prefab, pos, origin.rotation * Quaternion.Euler(0f, 225f, 0f));
                var ai  = go.GetComponent<TankAIController>();
                if (ai != null) spawnedTanks.Add(ai);
            }
        }
        else
        {
            for (int i = 0; i < spawnPoints.Length; i++)
            {
                if (spawnPoints[i] == null) continue;
                GameObject prefab = reinforcementPrefab[i % reinforcementPrefab.Length];
                if (prefab == null) continue;

                var go = Instantiate(prefab, spawnPoints[i].position, spawnPoints[i].rotation);
                var ai = go.GetComponent<TankAIController>();
                if (ai != null) spawnedTanks.Add(ai);
            }
        }

        _p3Target = spawnedTanks.Count;
        _p3Killed = 0;

        SubscribeReinforcements(spawnedTanks.ToArray());

        if (_counterText != null) _counterText.gameObject.SetActive(true);
        RefreshCounter();

        Debug.Log($"[MissionManager] 증원 {_p3Target}대 스폰 완료");
    }

    // ── Phase 3 콜백 ─────────────────────────────────────
    private void OnPhase3EnemyKilled()
    {
        if (_phase3Done) return;

        _p3Killed++;
        RefreshCounter();

        if (_p3Killed >= _p3Target)
        {
            _phase3Done = true;
            if (finalBossPrefab != null) StartCoroutine(TriggerFinalBoss());
            else StartCoroutine(TriggerMissionComplete());
        }
    }

    // ── Phase 3.5 — 최후의 적 등장 ───────────────────────
    private IEnumerator TriggerFinalBoss()
    {
        if (_counterText != null) _counterText.gameObject.SetActive(false);
        yield return new WaitForSeconds(finalBossDelay);

        // 등장: 증원 출현 지점 가운데, 우리 전차를 바라보게
        Transform at = finalBossSpawn != null ? finalBossSpawn : (spawnPoints != null && spawnPoints.Length > 0 ? spawnPoints[0] : null);
        Vector3 pos = at != null ? at.position : transform.position;
        var player = GameObject.FindWithTag("Player");
        pos = FindClearSpawn(pos, at != null ? at.right : Vector3.right, player != null ? player.transform.position : pos + Vector3.forward);
        Vector3 look = player != null ? Vector3.ProjectOnPlane(player.transform.position - pos, Vector3.up) : Vector3.forward;
        var go = Instantiate(finalBossPrefab, pos, Quaternion.LookRotation(look.sqrMagnitude > 0.01f ? look.normalized : Vector3.forward));
        _boss = go.GetComponent<TankAIController>();
        if (_boss != null)
        {
            Action handler = OnBossKilled;
            enemyDestroyedHandlers[_boss] = handler;
            _boss.OnEnemyTankDestroyed += handler;
        }
        _bossPhase = true;

        // 컷씬 → 끝나면 전차장 전투 준비 지시 + 목표 표시
        var music = finalBossMusic != null ? finalBossMusic : Resources.Load<AudioClip>("Music/boss_is2");
        if (music != null)
        {
            _bossMusic = gameObject.AddComponent<AudioSource>();
            _bossMusic.clip = music;
            _bossMusic.loop = true;   // 곡이 전투보다 짧아서 끊기지 않게 반복 (격파 후 페이드아웃)
            _bossMusic.spatialBlend = 0f;
            _bossMusic.volume = finalBossMusicVolume;
            _bossMusic.ignoreListenerPause = false;
            _bossMusic.Play();
        }

        bool done = false;
        BossCutscene.Play(go.transform, finalBossTitle, finalBossSubtitle, () => done = true);
        while (!done) yield return null;

        // 컷씬 첫 장면(쌍안경)에서 전차장이 "젠장! 저건 무슨 괴물이야!" → 끝나면 전투 준비 지시
        RadioFailureVoice.PlayLine("H-2_is2_ready", "전차장", "모두 신속히 전투 준비할 것!", "commander");
        if (_counterText != null) _counterText.gameObject.SetActive(true);
        RefreshCounter();
    }

#if UNITY_EDITOR
    /// <summary>미리 보기: 작전 명령서·1~3단계를 건너뛰고 바로 IS-2 등장 (기존 적 전차는 숨김)</summary>
    private IEnumerator PreviewIntroOnly()
    {
        yield return null;   // 다른 오브젝트의 Start가 먼저 돌게
        foreach (var ui in FindObjectsByType<MissionOrderUI>(FindObjectsSortMode.None)) Destroy(ui.gameObject);
        Time.timeScale = 1f;
        if (ModuleDebugHUD.Instance != null) ModuleDebugHUD.Instance.show = true;
        Debug.Log("[MissionManager] 시작 컷씬 미리 보기");
        IntroCutscene.Play(null);
    }

    private IEnumerator PreviewBossOnly()
    {
        yield return null;   // 다른 오브젝트의 Start가 먼저 돌게
        foreach (var ui in FindObjectsByType<MissionOrderUI>(FindObjectsSortMode.None)) Destroy(ui.gameObject);
        foreach (var ai in FindObjectsByType<TankAIController>(FindObjectsSortMode.None)) ai.gameObject.SetActive(false);
        Time.timeScale = 1f;
        if (ModuleDebugHUD.Instance != null) ModuleDebugHUD.Instance.show = true;
        TankStatusHUD.SetVisible(true);
        if (showKillCounter && _counterText == null) BuildKillCounterHUD();
        _phase1Done = _phase3Done = true;
        finalBossDelay = 1.5f;
        Debug.Log("[MissionManager] IS-2 등장 컷씬 미리 보기");
        if (finalBossPrefab != null) StartCoroutine(TriggerFinalBoss());
        else Debug.LogWarning("[MissionManager] finalBossPrefab이 비어 있어 미리 볼 수 없습니다.");
    }
#endif

    /// <summary>
    /// 기준 위치 주변에서 다른 전차(살아 있거나 잔해)와 6m 이상 떨어진 빈자리를 찾음. 옆으로 8·16m, 뒤로 10·20m 순으로 시도, NavMesh 위로 붙임.
    /// </summary>
    private static Vector3 FindClearSpawn(Vector3 basePos, Vector3 side, Vector3 player)
    {
        Vector3 back = Vector3.ProjectOnPlane(basePos - player, Vector3.up).normalized;
        side = Vector3.ProjectOnPlane(side, Vector3.up).normalized;
        if (side.sqrMagnitude < 0.01f) side = Vector3.Cross(Vector3.up, back);
        var offsets = new[] { Vector3.zero, side * 8f, -side * 8f, back * 10f, side * 16f, -side * 16f, back * 10f + side * 8f, back * 10f - side * 8f, back * 20f };
        foreach (var o in offsets)
        {
            Vector3 p = basePos + o;
            if (UnityEngine.AI.NavMesh.SamplePosition(p, out var hit, 6f, UnityEngine.AI.NavMesh.AllAreas)) p = hit.position;
            bool blocked = false;
            foreach (var c in Physics.OverlapSphere(p + Vector3.up * 1.2f, 6f, ~0, QueryTriggerInteraction.Ignore))
                if (c.GetComponentInParent<ModuleManager>() != null) { blocked = true; break; }
            if (!blocked) return p;
        }
        return basePos;
    }

    private void OnBossKilled()
    {
        if (_bossDone) return;
        _bossDone = true;
        RefreshCounter();
        if (_bossMusic != null && _bossMusic.isPlaying) StartCoroutine(FadeOutMusic(_bossMusic, 1.5f));
        StartCoroutine(TriggerMissionComplete(bossCompleteDelay));   // 격파 후 잠시 전장을 그대로 보여준 뒤 작전 지령
    }

    private static IEnumerator FadeOutMusic(AudioSource src, float dur)
    {
        float v0 = src.volume;
        for (float t = 0f; t < dur && src != null; t += Time.unscaledDeltaTime)
        {
            src.volume = v0 * (1f - t / dur);
            yield return null;
        }
        if (src != null) src.Stop();
    }

    // ── Phase 4 — 작전 완료 보고서 ───────────────────────
    private IEnumerator TriggerMissionComplete(float delay = -1f)
    {
        if (_counterText != null)
            _counterText.gameObject.SetActive(false);

        yield return new WaitForSeconds(delay >= 0f ? delay : missionCompleteDelay);

        if (missionCompleteData == null)
        {
            Debug.LogWarning("[MissionManager] missionCompleteData 가 비어있습니다.");
            yield break;
        }

        var go = new GameObject("MissionCompleteUI");
        var ui = go.AddComponent<MissionOrderUI>();
        ui.SetData(missionCompleteData);
        ui.OnConfirmed += () => StartCoroutine(ReturnToBriefing());
    }

    // ── 브리핑 씬 복귀 ────────────────────────────────────
    private IEnumerator ReturnToBriefing()
    {
        // 검정 페이드인
        var canvasGo = new GameObject("ReturnFadeCanvas",
            typeof(Canvas), typeof(CanvasScaler));
        DontDestroyOnLoad(canvasGo);
        var canvas          = canvasGo.GetComponent<Canvas>();
        canvas.renderMode   = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32767;

        var cg               = canvasGo.AddComponent<CanvasGroup>();
        cg.alpha             = 0f;
        cg.blocksRaycasts    = true;
        cg.interactable      = false;

        var bgGo   = new GameObject("Black", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        bgGo.transform.SetParent(canvasGo.transform, false);
        var bgRect = bgGo.GetComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = Vector2.zero;
        bgRect.offsetMax = Vector2.zero;
        bgGo.GetComponent<UnityEngine.UI.Image>().color = Color.black;

        float t = 0f;
        while (t < returnFadeDuration)
        {
            t += Time.unscaledDeltaTime;
            cg.alpha = Mathf.Clamp01(t / returnFadeDuration);
            yield return null;
        }
        cg.alpha = 1f;

        // 씬 로드 후 페이드아웃을 담당할 컴포넌트 부착
        canvasGo.AddComponent<ReturnFadeOut>().Init(cg, returnFadeDuration);

        // 작전 완료 → 작전 지도에서 엔딩 에필로그 (지도 씬이 없으면 바로 타이틀)
        Time.timeScale = 1f;
        if (!MapSceneUI.PlayEpilogue())
            SceneManager.LoadScene(briefingSceneName);
    }

    // ── 씬 로드 후 페이드아웃 컴포넌트 ───────────────────
    private class ReturnFadeOut : MonoBehaviour
    {
        private CanvasGroup _cg;
        private float       _duration;

        public void Init(CanvasGroup cg, float duration)
        {
            _cg       = cg;
            _duration = duration;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            StartCoroutine(FadeOut());
        }

        private IEnumerator FadeOut()
        {
            yield return new WaitForSeconds(0.1f);
            float t = 0f;
            while (t < _duration)
            {
                t += Time.deltaTime;
                if (_cg != null) _cg.alpha = 1f - Mathf.Clamp01(t / _duration);
                yield return null;
            }
            Destroy(gameObject);
        }
    }

    // ── 킬 카운터 HUD ────────────────────────────────────
    private void BuildKillCounterHUD()
    {
        var canvasGo = new GameObject("KillCounterCanvas",
            typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));

        var canvas          = canvasGo.GetComponent<Canvas>();
        canvas.renderMode   = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5;

        var scaler                 = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode         = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode     = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight  = 0.5f;

        var textGo = new GameObject("KillCounter", typeof(RectTransform), typeof(Text));
        textGo.transform.SetParent(canvasGo.transform, false);

        var rect              = textGo.GetComponent<RectTransform>();
        rect.anchorMin        = new Vector2(1f, 1f);
        rect.anchorMax        = new Vector2(1f, 1f);
        rect.pivot            = new Vector2(1f, 1f);
        rect.sizeDelta        = new Vector2(260f, 60f);
        rect.anchoredPosition = new Vector2(-28f, -28f);

        _counterText               = textGo.GetComponent<Text>();
        _counterText.font          = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        _counterText.fontSize      = killCounterSize;
        _counterText.fontStyle     = FontStyle.Bold;
        _counterText.color         = killCounterColor;
        _counterText.alignment     = TextAnchor.UpperRight;
        _counterText.raycastTarget = false;
    }

    private void RefreshCounter()
    {
        if (_counterText == null) return;

        if (!_phase1Done)
            _counterText.text = $"◆ 격파  {_p1Killed} / {_p1Target}";
        else if (_bossPhase)
            _counterText.text = $"◆ IS-2 격파  {(_bossDone ? 1 : 0)} / 1";
        else
            _counterText.text = $"◆ 격파  {_p3Killed} / {_p3Target}";
    }
}
