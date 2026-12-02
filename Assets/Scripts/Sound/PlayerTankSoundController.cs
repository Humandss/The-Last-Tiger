using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using System;
using UnityEngine.Experimental.GlobalIllumination;

public class PlayerTankSoundController : SoundController
{
    private enum EngineLoopState
    {
        Idle,
        RpmLow,
        RpmSpeed
    }

    [Header("Audio")]
    [SerializeField] private AudioSource radioSource;

    [Header("Engine")]
    [SerializeField] private DriverController driverController;
    [SerializeField] private ModuleManager moduleManager;
    [SerializeField] private AudioSource engineOneShotSource;
    [SerializeField] private AudioClip engineStartClip;
    [SerializeField] private AudioClip engineFailureClip;
    [SerializeField] private AudioClip engineIdleClip;
    [SerializeField] private AudioClip engineRpmLowClip;
    [SerializeField] private AudioClip engineRpmSpeedClip;
    [SerializeField] private AudioClip engineThrottleClip;
    [SerializeField, Range(0f, 1f)] private float throttleTriggerThreshold = 0.35f;
    [SerializeField] private float throttleCooldown = 0.2f;
    [SerializeField, Range(0f, 1f)] private float throttleClipGateRatio = 0.85f;
    [SerializeField] private float idleMaxSpeed = 0.15f;
    [SerializeField] private float lowMaxSpeed = 2.5f;
    [SerializeField] private float pivotThreshold = 0.2f;
    [SerializeField] private float steerPivotThreshold = 0.2f;
    [SerializeField] private float inputDeadZone = 0.05f;
    [SerializeField] private float idleForceDelay = 0.02f;
    [SerializeField] private bool forceCutToIdleOnNoInput = true;
    [SerializeField] private float forceIdleCutMaxSpeed = 0.8f;
    [SerializeField] private float engineCrossfadeTime = 0.2f;
    [SerializeField] private float startToIdleFadeTime = 0.3f;
    [SerializeField] private float startIdlePrerollTime = 0.25f;
    [SerializeField] private bool debugEngineState = false;

    [Header("Engine Blend (회전수에 따라 세 소리를 연속으로 섞음)")]
    [Tooltip("켜면: 공회전·저회전·고회전 소리를 동시에 틀어 놓고 회전수에 따라 볼륨과 음높이를 부드럽게 섞음. 끄면 예전처럼 하나씩 갈아 끼움")]
    [SerializeField] private bool smoothEngineBlend = true;
    [Tooltip("공회전에서 최고 회전까지 올라가는 데 걸리는 시간(초)")]
    [SerializeField] private float revUpTime = 1.1f;
    [Tooltip("최고 회전에서 공회전까지 내려오는 데 걸리는 시간(초). 엔진은 올라갈 때보다 천천히 가라앉음")]
    [SerializeField] private float revDownTime = 2.2f;
    [Tooltip("회전수 1.0으로 치는 속도 (m/s)")]
    [SerializeField] private float engineTopSpeed = 6f;
    [Tooltip("저회전 소리가 가장 크게 들리는 회전수 (0~1)")]
    [SerializeField, Range(0.2f, 0.7f)] private float lowLayerPeak = 0.42f;
    [Tooltip("회전수에 따른 음높이 변화 폭 (0.1 = 층마다 ±5% 안팎)")]
    [SerializeField, Range(0f, 0.3f)] private float enginePitchRange = 0.12f;

    [Header("Radio Effect")]
    [SerializeField] private AudioClip[] radioOn;
    [SerializeField] private float radioOnVolume;
    [SerializeField] private AudioClip[] radioOff;
    [SerializeField] private float radioOffVolume;
    [SerializeField] private AudioMixer radioMixer;
    [SerializeField] private AudioMixerSnapshot normalSnapshot;
    [SerializeField] private AudioMixerSnapshot radioSnapshot;
    [SerializeField] private float transitionTime = 0.05f;

    [Header("Crew Commander")]
    [SerializeField] private AudioClip[] loadAP;
    [SerializeField] private AudioClip[] loadHE;
    [SerializeField] private AudioClip[] enemyInSightCrewClip;
    [SerializeField] private AudioClip[] mgDeadCrewClip;
    [SerializeField] private AudioClip[] driverDeadCrewClip;
    [SerializeField] private AudioClip[] gunnerDeadCrewClip;
    [SerializeField] private AudioClip[] loaderDeadCrewClip;
    [SerializeField] private AudioClip[] tankDestroyedCrewClip;

    [Header("Crew Loader")]
    [SerializeField] private AudioClip[] reloadCrewClip;

    [Header("Crew Gunner")]
    [SerializeField] private AudioClip[] targetDownCrewClip;
    [SerializeField] private AudioClip[] fireCrewClip;
    [SerializeField] private AudioClip[] tankPenetrationCrewClip;
    [SerializeField] private AudioClip[] tankNonePenetrationCrewClip;
    [SerializeField] private AudioClip[] tankRicochetCrewClip;

    [Header("Crew Subtitles")]
    [SerializeField] private bool useCrewSubtitles = true;
    [SerializeField] private CrewSubtitleManager subtitleManager;

    [Header("Startup Sequence")]
    private readonly Dictionary<TankAIController, Action> enemyDestroyedHandlers = new();

    [SerializeField] private AudioClip commanderReadyClip;
    [SerializeField] private AudioClip driverReadyClip;
    [SerializeField] private AudioClip gunnerReadyClip;
    [SerializeField] private AudioClip loaderReadyClip;
    [SerializeField] private float clipGap = 0.5f;
    [SerializeField] private float crewVoiceStartDelay = 0.15f;

    [Header("FlyBy")]
    [SerializeField] private float flyByRadius = 8f;
    [SerializeField] private LayerMask shellMask;
    [SerializeField] private AudioClip[] flyByClips;
    [SerializeField] private float flyByVolume = 1f;
    [SerializeField] private float flyByCooldown = 0.3f;

    [Header("Reload")]
    [SerializeField] private AudioClip[] reloadClips;
    [SerializeField] private float reloadVolume = 1f;

    private float cooldownTimer = 0f;
    private float throttleCooldownTimer = 0f;
    private float prevForwardThrottle = 0f;
    private float noDriveInputTimer = 0f;
    private bool idleForcedWhileNoInput = false;
    private bool engineLoopArmed = false;
    private bool startupIdleTransition = false;
    private EngineLoopState currentEngineLoopState = EngineLoopState.Idle;

    [Header("Engine Audio Source")]
    private AudioSource engineLoopA;
    private AudioSource engineLoopB;
    private AudioSource activeEngineLoop;
    private AudioSource inactiveEngineLoop;
    private Coroutine crossfadeRoutine;
    // 연속 섞기용
    private AudioSource engineLoopC;       // 세 번째 층 (고회전)
    private float engineRpm;               // 0 = 공회전, 1 = 최고 회전
    private float engineMaster;            // 시동 직후 0 → 1
    private AudioSource engineThrottleSrc; // 가속음 전용 (볼륨으로 켜고 끔)
    private float throttleGain;
    private float basePitchA = 1f, basePitchB = 1f, basePitchC = 1f;

    private ModuleDamageController engineModule;
    private readonly HashSet<string> busySpeakers = new HashSet<string>();
    private bool engineDestroyed = false;

    // 화자별 음성 큐 — busy 중 들어온 요청을 순서대로 재생
    private struct QueuedVoice { public AudioClip clip; public float volume; public CrewSubtitleCue cue; public string speaker; public string subSpeaker, subLine; }
    private readonly Dictionary<string, Queue<QueuedVoice>> voiceQueues = new Dictionary<string, Queue<QueuedVoice>>();
    private readonly Dictionary<string, Coroutine> voiceQueueRoutines = new Dictionary<string, Coroutine>();

    // 같은 프레임에 우선순위가 높은 큐가 오면 낮은 큐를 억제
    private readonly HashSet<CrewSubtitleCue> suppressedCues = new HashSet<CrewSubtitleCue>();

    // 관통/비관통/도탄 보고 쿨다운
    [Header("Hit Report Cooldown")]
    [SerializeField] private float hitReportCooldown = 1f;
    private float _hitReportLastTime = -999f;

    public void PlayReload() => PlayEffectSounds(reloadClips, reloadVolume);

    // ── 장전 소리: 장전 시간에 맞춰 고름 (Squad 44 팩: 3·4·5·7·9·10·12초, Resources/Sound/Reload) ──
    // 장전 시간 안에 들어가는 가장 긴 소리를 고르고, 소리가 끝나는 순간이 장전이 끝나는(폐쇄기가 닫히는) 순간이 되게
    // 남은 장전 시간이 소리 길이와 같아질 때 재생. 장전 중에 장전수가 다쳐 느려지면 그만큼 늦게 시작함.
    // 장전 시간이 가장 긴 소리(12초)보다 길면(다친 장전수, 최대 20초) 12초 소리를 마지막 12초에.
    private AudioClip[] _reloadSet;
    private AudioSource _reloadSrc;
    private Coroutine _reloadCo;

    public void PlayReloadTimed(System.Func<float> remainingSeconds, float totalSeconds)
    {
        StopReload();
        if (_reloadSet == null)
        {
            _reloadSet = Resources.LoadAll<AudioClip>("Sound/Reload");
            System.Array.Sort(_reloadSet, (a, b) => a.length.CompareTo(b.length));
        }
        if (_reloadSet.Length == 0 || remainingSeconds == null) { PlayReload(); return; }
        AudioClip pick = _reloadSet[0];
        foreach (var c in _reloadSet) if (c.length <= totalSeconds + 0.3f) pick = c;
        if (_reloadSrc == null)
        {
            _reloadSrc = gameObject.AddComponent<AudioSource>();
            _reloadSrc.playOnAwake = false;
            if (normalSource != null)
            {
                _reloadSrc.outputAudioMixerGroup = normalSource.outputAudioMixerGroup;
                _reloadSrc.spatialBlend = normalSource.spatialBlend;
                _reloadSrc.rolloffMode = normalSource.rolloffMode;
                _reloadSrc.minDistance = normalSource.minDistance;
                _reloadSrc.maxDistance = normalSource.maxDistance;
            }
        }
        _reloadCo = StartCoroutine(CoReloadSound(pick, remainingSeconds));
    }

    public void StopReload()
    {
        if (_reloadCo != null) { StopCoroutine(_reloadCo); _reloadCo = null; }
        if (_reloadSrc != null) _reloadSrc.Stop();
    }

    private System.Collections.IEnumerator CoReloadSound(AudioClip clip, System.Func<float> remaining)
    {
        while (remaining() > clip.length) yield return null;
        _reloadSrc.clip = clip;
        _reloadSrc.volume = reloadVolume;
        // 남은 시간이 소리보다 짧으면(장전 도중 빨라짐 등) 앞부분을 건너뛰어 끝을 맞춤
        float skip = Mathf.Clamp(clip.length - remaining(), 0f, clip.length - 0.05f);
        _reloadSrc.time = skip;
        _reloadSrc.Play();
        _reloadCo = null;
    }
    public void PlayFireCrewVoice() => PlayCrewVoicesWithRadio(fireCrewClip, 1f, CrewSubtitleCue.Fire);
    public void PlayReloadCrewVoice(bool byGunner = false)
    {
        if (byGunner)
        {
            // 장전수 전사 → 포수가 대신 장전하고 보고. 포수 목소리 녹음(Voice/Crew/ReloadedGunner)이 있으면 그걸, 없으면 장전 완료 녹음을 씀
            if (PlayRecordedLineAs("ReloadedGunner", ReloadedSubs, "포수", "gunner", 1f)) return;
            if (PlayRecordedLineAs("Reloaded", ReloadedSubs, "포수", "gunner", 1f)) return;
        }
        if (!PlayRecordedLine("Reloaded", ReloadedSubs, CrewSubtitleCue.Reload, 1f))
            PlayCrewVoicesWithRadio(reloadCrewClip, 1f, CrewSubtitleCue.Reload);
    }

    /// <summary>녹음 대사를 정해진 화자 이름·화자 줄로 재생 (자막 화자를 바꿔야 할 때)</summary>
    private bool PlayRecordedLineAs(string folder, string[] subs, string subSpeaker, string queueKey, float volume)
    {
        if (!_lineSets.TryGetValue(folder, out var clips))
        {
            clips = Resources.LoadAll<AudioClip>("Voice/Crew/" + folder);
            System.Array.Sort(clips, (x, y) => string.CompareOrdinal(x.name, y.name));
            _lineSets[folder] = clips;
        }
        if (clips == null || clips.Length == 0) return false;
        int i = UnityEngine.Random.Range(0, clips.Length);
        if (clips.Length > 1 && _lastLine.TryGetValue(folder, out int last) && i == last) i = (i + 1) % clips.Length;
        _lastLine[folder] = i;
        PlayCrewLineWithRadio(clips[i], subSpeaker, subs[Mathf.Min(i, subs.Length - 1)], queueKey, volume);
        return true;
    }
    // 장전 완료 (장전수): Geladen! / Geladen – fertig! / Kanone geladen! / Feuerbereit!
    private static readonly string[] ReloadedSubs = { "장전 완료!", "장전 완료, 준비됐다!", "주포 장전 완료!", "사격 준비 완료!" };
    public void PlayTargetDown() => PlayCrewVoicesWithRadio(targetDownCrewClip, 1f, CrewSubtitleCue.TargetTankDown);
    public void PlayAPLoad()
    {
        if (!PlayRecordedLine("LoadAP", LoadAPSubs, CrewSubtitleCue.LoadAP, flyByVolume))
            PlayCrewVoicesWithRadio(loadAP, flyByVolume, CrewSubtitleCue.LoadAP);
    }

    // ── 새로 녹음한 승무원 대사 묶음 (Resources/Voice/Crew/<폴더>/ 파일 이름 순서 = 자막 순서) ─────
    // 철갑탄 장전 (전차장): Panzergranate! / Panzergranate laden! / Laden – Panzergranate! / Ladeschütze, Panzergranate! / Panzergranate, schnell!
    private static readonly string[] LoadAPSubs = { "철갑탄!", "철갑탄 장전!", "장전 – 철갑탄!", "장전수, 철갑탄!", "철갑탄, 서둘러!" };
    // 포수 보고 (우리 포탄이 적에게): 관통 / 비관통 / 도탄 / 격파
    private static readonly string[] PenetratedSubs = { "관통!", "명중, 관통했다!", "직격! 관통!", "들어갔다! 관통!", "뚫었다!" };
    private static readonly string[] NoPenSubs = { "관통 실패!", "안 뚫렸다!", "명중, 하지만 관통 실패!", "장갑에 막혔다!", "젠장, 안 뚫렸다!" };
    private static readonly string[] RicochetSubs = { "도탄!", "튕겨 나갔다!", "도탄이다!", "튕겼다, 다시 쏜다!" };
    // 사격 (포수): Feuer! / Feuer frei! / Schuss! / Abfeuern! / Feuer – raus damit!
    private static readonly string[] FireSubs = { "발사!", "사격!", "쏜다!", "발포!", "발사, 날려 보내!" };
    private static readonly string[] TargetDownSubs = { "격파!", "적 전차 격파!", "격파! 불타고 있다!", "직격! 끝장났다!", "이제 꼼짝도 안 한다!" };

    // 승무원 사망 (전차장). 파일 순서: _01 = "…가 당했다!", _02 = "… 전사!"
    private static readonly string[] GunnerDeadSubs = { "포수가 당했다!", "포수 전사!" };
    private static readonly string[] DriverDeadSubs = { "조종수가 당했다!", "조종수 전사!" };
    private static readonly string[] MGDeadSubs = { "무전수가 당했다!", "무전수 전사!" };
    private static readonly string[] LoaderDeadSubs = { "장전수가 당했다!", "장전수 전사!" };
    private static bool RecordedSetFor(CrewSubtitleCue cue, out string folder, out string[] subs)
    {
        switch (cue)
        {
            case CrewSubtitleCue.LoadAP: folder = "LoadAP"; subs = LoadAPSubs; return true;
            case CrewSubtitleCue.EnemyInSight: folder = "EnemySpotted"; subs = EnemySubs; return true;
            case CrewSubtitleCue.Reload: folder = "Reloaded"; subs = ReloadedSubs; return true;
            case CrewSubtitleCue.Penetrated: folder = "Penetrated"; subs = PenetratedSubs; return true;
            case CrewSubtitleCue.NoPenetration: folder = "NoPenetration"; subs = NoPenSubs; return true;
            case CrewSubtitleCue.Ricocheted: folder = "Ricochet"; subs = RicochetSubs; return true;
            case CrewSubtitleCue.TargetTankDown: folder = "TargetDown"; subs = TargetDownSubs; return true;
            case CrewSubtitleCue.Fire: folder = "Fire"; subs = FireSubs; return true;
            case CrewSubtitleCue.GunnerDead: folder = "GunnerDead"; subs = GunnerDeadSubs; return true;
            case CrewSubtitleCue.DriverDead: folder = "DriverDead"; subs = DriverDeadSubs; return true;
            case CrewSubtitleCue.MGDead: folder = "MGDead"; subs = MGDeadSubs; return true;
            case CrewSubtitleCue.LoaderDead: folder = "LoaderDead"; subs = LoaderDeadSubs; return true;
        }
        folder = null; subs = null; return false;
    }
    private static readonly Dictionary<string, AudioClip[]> _lineSets = new Dictionary<string, AudioClip[]>();
    private readonly Dictionary<string, int> _lastLine = new Dictionary<string, int>();

    /// <summary>녹음 대사 묶음에서 하나를 골라(바로 전과 다른 것) 자막과 함께 무전으로 재생. 파일이 없으면 false (예전 소리로)</summary>
    private bool PlayRecordedLine(string folder, string[] subs, CrewSubtitleCue cue, float volume)
    {
        if (!_lineSets.TryGetValue(folder, out var clips))
        {
            clips = Resources.LoadAll<AudioClip>("Voice/Crew/" + folder);
            System.Array.Sort(clips, (x, y) => string.CompareOrdinal(x.name, y.name));
            _lineSets[folder] = clips;
        }
        if (clips == null || clips.Length == 0) return false;
        int i = UnityEngine.Random.Range(0, clips.Length);
        if (clips.Length > 1 && _lastLine.TryGetValue(folder, out int last) && i == last) i = (i + 1) % clips.Length;
        _lastLine[folder] = i;
        string spk = "전차장";
        if (subtitleManager != null && subtitleManager.TryGetLine(cue, out var s, out _) && !string.IsNullOrEmpty(s)) spk = s;
        PlayCrewLineWithRadio(clips[i], spk, subs[Mathf.Min(i, subs.Length - 1)], GetSpeaker(cue) ?? folder, volume);
        return true;
    }
    // 화재 발생 (전차장): Feuer! Wir brennen! / Brand im Kampfraum! / Feuer! Feuerlöscher, schnell!  (Voice/Crew/FireOutbreak, 녹음 없으면 조용)
    private static readonly string[] FireOutbreakSubs = { "불이다! 불붙었다!", "전투실에 화재!", "불이다! 소화기, 빨리!" };
    public void PlayFireOutbreakVoice() => PlayRecordedLine("FireOutbreak", FireOutbreakSubs, CrewSubtitleCue.LoadAP, 1f);
    public void PlayHELoad() => PlayCrewVoicesWithRadio(loadHE, flyByVolume, CrewSubtitleCue.LoadHE);
    // 관통 음성은 1프레임 지연 — 같은 프레임에 격파 보고가 오면 suppress됨
    public void PlayPenetratedCrewVoice()      { if (!HitReportReady()) return; StartCoroutine(DelayedCrewVoice(tankPenetrationCrewClip, 1f, CrewSubtitleCue.Penetrated)); }
    public void PlayNonePenetratedCrewVoice()  { if (!HitReportReady()) return; PlayCrewVoicesWithRadio(tankNonePenetrationCrewClip, 1f, CrewSubtitleCue.NoPenetration); }
    public void PlayRicochetCrewVoice()        { if (!HitReportReady()) return; PlayCrewVoicesWithRadio(tankRicochetCrewClip, 1f, CrewSubtitleCue.Ricocheted); }
    private bool HitReportReady() { if (Time.time - _hitReportLastTime < hitReportCooldown) return false; _hitReportLastTime = Time.time; return true; }
    public void PlayInSightCrewVoice()
    {
        if (!PlayRecordedLine("EnemySpotted", EnemySubs, CrewSubtitleCue.EnemyInSight, 1f))
            PlayCrewVoicesWithRadio(enemyInSightCrewClip, 1f, CrewSubtitleCue.EnemyInSight);
    }
    // 적 발견 (전차장): Feindpanzer! / Achtung, Feindpanzer! / Feindpanzer voraus! / Da! Feindpanzer! / Feind in Sicht!
    private static readonly string[] EnemySubs = { "적 전차!", "주의, 적 전차!", "전방에 적 전차!", "저기! 적 전차다!", "적 발견!" };
    public void PlayDriverDeadCrewVoice() => PlayCrewVoicesWithRadio(driverDeadCrewClip, 1f, CrewSubtitleCue.DriverDead);
    public void PlayMGDeadCrewVoice() => PlayCrewVoicesWithRadio(mgDeadCrewClip, 1f, CrewSubtitleCue.MGDead);
    public void PlayGunnerDeadCrewVoice() => PlayCrewVoicesWithRadio(gunnerDeadCrewClip, 1f, CrewSubtitleCue.GunnerDead);
    public void PlayLoaderDeadCrewVoice() => PlayCrewVoicesWithRadio(loaderDeadCrewClip, 1f, CrewSubtitleCue.LoaderDead);
    public void PlayEnemyTankDestroyed()
    {
        // 격파 보고가 오면 같은 프레임의 관통 음성을 억제
        StartCoroutine(SuppressCueTemporarily(CrewSubtitleCue.Penetrated));
        PlayCrewVoicesWithRadio(tankDestroyedCrewClip, 1f, CrewSubtitleCue.TargetTankDown);
    }

    // 플레이어 사운드는 딜레이 없이 즉시 재생
    protected override bool UseSpeedOfSound => false;

    // 해치 안에 있으면 주포·포탑 소리도 전차 안에서 듣는 소리로 (Squad 44 INT 녹음)
    protected override AudioClip[] CurrentGunFireClips =>
        CommanderHatch.Inside01 > 0.5f && InteriorAudio.Fire88 != null ? InteriorAudio.Fire88 : base.CurrentGunFireClips;
    protected override float EchoMuffle => CommanderHatch.Inside01 > 0.5f ? 0.35f : 1f;   // 해치 안: 바깥 울림은 강철 너머로 작게
    protected override AudioClip CurrentTurretClip =>
        CommanderHatch.Inside01 > 0.5f && InteriorAudio.TurretLoop != null ? InteriorAudio.TurretLoop : base.CurrentTurretClip;

    private bool _crewSilenced = false;

    /// <summary>
    /// 탄약고 폭발 등으로 모든 크루 무전음을 즉시 차단합니다.
    /// </summary>
    public void SilenceCrewVoices()
    {
        _crewSilenced = true;

        // 진행 중인 큐 코루틴 전부 중단
        foreach (var kvp in voiceQueueRoutines)
            if (kvp.Value != null) StopCoroutine(kvp.Value);
        voiceQueueRoutines.Clear();

        // 대기 중인 음성 큐 비우기
        foreach (var q in voiceQueues.Values) q.Clear();
        busySpeakers.Clear();

        // 현재 재생 중인 라디오 즉시 정지
        if (radioSource != null) radioSource.Stop();
    }

    private void OnEnable()
    {
        BallisticManager.OnEnemyPenetrated += PlayPenetratedCrewVoice;
        BallisticManager.OnEnemyNoPenetration += PlayNonePenetratedCrewVoice;
        BallisticManager.OnEnemyRicocheted += PlayRicochetCrewVoice;
        SubscribeEnemyDestroyedVoices();
    }
    private void OnDisable()
    {
        BallisticManager.OnEnemyPenetrated -= PlayPenetratedCrewVoice;
        BallisticManager.OnEnemyNoPenetration -= PlayNonePenetratedCrewVoice;
        BallisticManager.OnEnemyRicocheted -= PlayRicochetCrewVoice;
        UnsubscribeEnemyDestroyedVoices();
    }

    private void SubscribeEnemyDestroyedVoices()
    {
        var enemyTanks = FindObjectsOfType<TankAIController>();
        for (int i = 0; i < enemyTanks.Length; i++)
        {
            var tank = enemyTanks[i];
            if (tank == null || enemyDestroyedHandlers.ContainsKey(tank))
                continue;

            Action handler = PlayEnemyTankDestroyed;
            enemyDestroyedHandlers.Add(tank, handler);
            tank.OnEnemyTankDestroyed += handler;
        }
    }

    private void UnsubscribeEnemyDestroyedVoices()
    {
        foreach (var pair in enemyDestroyedHandlers)
        {
            if (pair.Key == null)
                continue;

            pair.Key.OnEnemyTankDestroyed -= pair.Value;
        }

        enemyDestroyedHandlers.Clear();
    }

    protected override void Awake()
    {
        base.Awake();

        if (driverController == null)
            driverController = GetComponent<DriverController>();

        if (engineOneShotSource == null)
            engineOneShotSource = normalSource;

        if (subtitleManager == null)
            subtitleManager = FindAnyObjectByType<CrewSubtitleManager>();

        SetupEngineLoopSources();

        if (activeEngineLoop == null)
            Debug.LogWarning("[EngineSound] loopSource is not assigned.", this);
        if (engineIdleClip == null)
            Debug.LogWarning("[EngineSound] engineIdleClip is not assigned.", this);

        LogLoopSourceDiagnostics("Awake");
    }

    private void SetupRadioVoiceSource()
    {
        if (radioSource == null || radioSource.GetComponent<RadioVoiceFx>() != null) return;
        var go = new GameObject("Audio_RadioVoice");
        go.transform.SetParent(transform, false);
        var src = go.AddComponent<AudioSource>();
        var o = radioSource;
        src.outputAudioMixerGroup = o.outputAudioMixerGroup;
        src.playOnAwake = false; src.loop = false;
        src.volume = o.volume; src.pitch = o.pitch; src.priority = o.priority;
        src.spatialBlend = o.spatialBlend; src.panStereo = o.panStereo; src.spread = o.spread;
        src.rolloffMode = o.rolloffMode; src.minDistance = o.minDistance; src.maxDistance = o.maxDistance;
        src.dopplerLevel = o.dopplerLevel; src.reverbZoneMix = o.reverbZoneMix;
        src.bypassEffects = o.bypassEffects; src.bypassListenerEffects = o.bypassListenerEffects; src.bypassReverbZones = o.bypassReverbZones;
        go.AddComponent<RadioVoiceFx>();
        radioSource = src;
    }

    private void Start()
    {
        // 무전 목소리: 후두 마이크·좁은 대역·찌그러짐·잡음 (radio 믹서 앞에서)
        // 소리 필터는 같은 오브젝트의 소리 전부에 걸리므로(전차 본체엔 엔진·포성 소스도 있음 → 엔진이 무전처럼 웅웅거리고 목소리를 덮었음)
        // 무전 전용 자식 오브젝트에 소스를 새로 만들어 거기에만 건다
        SetupRadioVoiceSource();
        if (moduleManager == null) moduleManager = GetComponent<ModuleManager>();
        if (moduleManager != null)
        {
            engineModule = moduleManager.GetCrew(ModuleType.Engine);
            if (engineModule != null)
                engineModule.OnStateChanged += OnEngineStateChanged;
        }

        StartCoroutine(StartEngineWhenReady());
        StartCoroutine(PlayStartupSequence());
    }

    /// <summary>게임 시작 때 작전 명령서·교범(검은 화면) 동안은 시동을 미루고, 시작 컷씬이 열릴 때 시동</summary>
    public static bool HoldEngineStart;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetEngineHold() => HoldEngineStart = false;

    private IEnumerator StartEngineWhenReady()
    {
        yield return null;   // 작전 명령서 Awake가 먼저 HoldEngineStart를 세우게
        while (HoldEngineStart) yield return null;

        float startDelay = 0f;
        if (engineStartClip != null && engineOneShotSource != null)
        {
            engineOneShotSource.PlayOneShot(InteriorAudio.Pick(engineStartClip));   // 해치 안이면 안에서 듣는 시동음
            startDelay = engineStartClip.length;
        }
        else if (debugEngineState)
        {
            Debug.Log("[EngineSound] Start clip or one-shot source missing. Arming loop immediately.", this);
        }
        yield return ArmEngineLoopAfterStart(startDelay);
    }

    protected override void Update()
    {
        cooldownTimer -= Time.deltaTime;
        if (cooldownTimer <= 0f)
        {
            var cols = Physics.OverlapSphere(transform.position, flyByRadius, shellMask);
            foreach (var col in cols)
            {
                // 충돌체는 탄의 자식("collider")에 붙어 있어서 부모에서 찾아야 함 (예전엔 늘 null → 총알·내 포탄도 포탄 스치는 소리를 냈음)
                var shell = col.GetComponentInParent<BallisticManager>();
                if (shell != null && shell.isPlayerShell) continue;
                if (shell != null && shell.IsBullet) continue;   // 기관총 총알은 포탄 스치는 소리 대신 BulletAudio의 "딱"

                PlayFlyBy();
                cooldownTimer = flyByCooldown;
                break;
            }
        }

        UpdateEngineLoop();
        base.Update();
    }

    private IEnumerator ArmEngineLoopAfterStart(float startDelay)
    {
        float waitBeforeFade = Mathf.Max(0f, startDelay - startIdlePrerollTime);
        if (waitBeforeFade > 0f)
            yield return new WaitForSecondsRealtime(waitBeforeFade);

        float overlapDuration = Mathf.Max(0.01f, startDelay - waitBeforeFade);
        float fadeDuration = Mathf.Max(startToIdleFadeTime, overlapDuration);

        if (debugEngineState)
            Debug.Log($"[EngineSound] Start->Idle overlap begin (wait={waitBeforeFade:0.00}s, fade={fadeDuration:0.00}s)", this);

        yield return FadeInIdleFromStart(fadeDuration);

        engineLoopArmed = true;
        if (debugEngineState)
            Debug.Log("[EngineSound] Start->Idle transition complete. Engine loop armed.", this);
    }

    private void UpdateEngineLoop()
    {
        if (engineDestroyed) return;
        if (!engineLoopArmed || driverController == null) return;

        float currentSpeed = Mathf.Abs(driverController.CurrentSpeed);
        float targetThrottle = driverController.TargetThrottle;
        float targetPivot = driverController.TargetPivot;
        float targetSteer = driverController.TargetSteer;
        float forwardThrottle = Mathf.Clamp01(targetThrottle);

        bool hasCommandInput =
            Mathf.Abs(targetThrottle) >= inputDeadZone ||
            Mathf.Abs(targetPivot) >= inputDeadZone ||
            Mathf.Abs(targetSteer) >= inputDeadZone;

        if (hasCommandInput) noDriveInputTimer = 0f;
        else noDriveInputTimer += Time.deltaTime;

        if (hasCommandInput) idleForcedWhileNoInput = false;

        if (smoothEngineBlend)
        {
            UpdateEngineBlend(currentSpeed, targetThrottle, targetPivot, targetSteer, forwardThrottle, hasCommandInput);
            return;
        }

        if (!startupIdleTransition && forceCutToIdleOnNoInput && !hasCommandInput && noDriveInputTimer >= idleForceDelay && currentSpeed <= forceIdleCutMaxSpeed)
        {
            if (!idleForcedWhileNoInput)
            {
                ForceIdleLoopHard();
                idleForcedWhileNoInput = true;
            }
            return;
        }

        throttleCooldownTimer -= Time.deltaTime;
        if (engineThrottleClip != null && engineOneShotSource != null)
        {
            bool throttleEdge = forwardThrottle >= throttleTriggerThreshold && prevForwardThrottle < throttleTriggerThreshold;
            bool sourceBusy = engineOneShotSource.isPlaying;
            if (throttleEdge && throttleCooldownTimer <= 0f && !sourceBusy)
            {
                engineOneShotSource.PlayOneShot(engineThrottleClip);
                float clipGate = engineThrottleClip.length * throttleClipGateRatio;
                throttleCooldownTimer = Mathf.Max(throttleCooldown, clipGate);
            }
        }
        prevForwardThrottle = forwardThrottle;

        bool isPivoting = Mathf.Abs(targetPivot) >= pivotThreshold ||
                          (Mathf.Abs(targetSteer) >= steerPivotThreshold && Mathf.Abs(targetThrottle) < inputDeadZone && currentSpeed <= lowMaxSpeed);
        bool isReversing = targetThrottle < -inputDeadZone;
        bool isStopped = currentSpeed <= idleMaxSpeed && !hasCommandInput;

        EngineLoopState nextState;
        if (isPivoting)
            nextState = EngineLoopState.RpmSpeed;
        else if (isReversing)
            nextState = EngineLoopState.RpmLow;
        else if (isStopped)
            nextState = EngineLoopState.Idle;
        else if (currentSpeed < lowMaxSpeed)
            nextState = EngineLoopState.RpmLow;
        else
            nextState = EngineLoopState.RpmSpeed;

        SetEngineLoopState(nextState);
    }

    // ── 연속 섞기 ─────────────────────────────────────────────
    /// <summary>
    /// 엔진 회전수(0~1)를 입력과 속도에서 구해 부드럽게 따라가게 하고, 세 소리(공회전·저회전·고회전)를 그 값으로 섞음.
    ///  - 목표 회전수 = 속도에 따른 기본 + 밟고 있을 때의 부하 (느릴 때 세게 밟으면 더 높이 = 가속할 때 으르렁)
    ///  - 발을 떼면 관성으로 굴러가는 동안 낮은 회전으로, 멈추면 공회전으로 천천히 가라앉음 (뚝 끊기지 않음)
    ///  - 제자리 선회는 속도가 없어도 회전수가 올라감
    /// </summary>
    private void UpdateEngineBlend(float currentSpeed, float targetThrottle, float targetPivot, float targetSteer, float forwardThrottle, bool hasCommandInput)
    {
        float speed01 = Mathf.Clamp01(currentSpeed / Mathf.Max(0.1f, engineTopSpeed));
        float demand = Mathf.Max(Mathf.Abs(targetThrottle), Mathf.Abs(targetPivot), Mathf.Abs(targetSteer) * 0.6f);
        float target = hasCommandInput
            ? Mathf.Clamp01(speed01 * 0.72f + demand * (0.30f + 0.28f * (1f - speed01)))
            : speed01 * 0.35f;
        float rate = target > engineRpm ? 1f / Mathf.Max(0.05f, revUpTime) : 1f / Mathf.Max(0.05f, revDownTime);
        // 목표에 가까워질수록 느려지게 (기계적으로 딱 멈추지 않게)
        float step = rate * Time.deltaTime * Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(Mathf.Abs(target - engineRpm) / 0.25f));
        engineRpm = Mathf.MoveTowards(engineRpm, target, step);
        ApplyEngineBlend();

        // 가속음: 밟는 동안에만 들리고, 속도가 붙거나 발을 떼면 잦아들다 멈춤.
        // (가속음 파일은 43초짜리 긴 녹음이라 한 번 틀어 두면 전차가 선 뒤에도 계속 들렸음 → 전용 소리 채널에서 볼륨으로 제어)
        bool pressing = forwardThrottle >= throttleTriggerThreshold;
        bool throttleEdge = pressing && prevForwardThrottle < throttleTriggerThreshold;
        prevForwardThrottle = forwardThrottle;
        if (engineThrottleClip != null)
        {
            if (engineThrottleSrc == null && engineLoopA != null)
            {
                engineThrottleSrc = EnsureSecondaryLoopSource(engineLoopA, "Audio_EngineThrottle");
                if (engineThrottleSrc != null) { engineThrottleSrc.loop = false; engineThrottleSrc.playOnAwake = false; engineThrottleSrc.volume = 0f; }
            }
            if (engineThrottleSrc != null)
            {
                if (throttleEdge && !engineThrottleSrc.isPlaying && engineRpm < 0.45f)
                {
                    engineThrottleSrc.clip = engineThrottleClip;
                    engineThrottleSrc.time = 0f;
                    engineThrottleSrc.volume = 0f;
                    engineThrottleSrc.Play();
                    throttleGain = 0f;
                }
                float want = pressing ? 0.7f * Mathf.Clamp01(1.15f - speed01 * 1.3f) : 0f;   // 가속 중에 가장 크고, 속도가 붙으면 잦아듦
                throttleGain = Mathf.MoveTowards(throttleGain, want, (want > throttleGain ? 4f : 1.8f) * Time.deltaTime);
                if (engineThrottleSrc.isPlaying)
                {
                    engineThrottleSrc.volume = throttleGain * engineMaster;
                    if (throttleGain <= 0.001f && want <= 0f) engineThrottleSrc.Stop();
                }
            }
        }
    }

    /// <summary>회전수 → 세 층의 볼륨(같은 세기로 넘어가는 곡선)과 음높이</summary>
    private void ApplyEngineBlend()
    {
        if (engineLoopA == null) return;
        float r = Mathf.Clamp01(engineRpm);
        float peak = Mathf.Clamp(lowLayerPeak, 0.2f, 0.7f), top = 0.92f;
        float wIdle, wLow, wSpeed;
        if (r <= peak)
        {
            float t = r / peak * Mathf.PI * 0.5f;
            wIdle = Mathf.Cos(t); wLow = Mathf.Sin(t); wSpeed = 0f;
        }
        else
        {
            float t = Mathf.Clamp01((r - peak) / (top - peak)) * Mathf.PI * 0.5f;
            wIdle = 0f; wLow = Mathf.Cos(t); wSpeed = Mathf.Sin(t);
        }
        float pr = enginePitchRange;
        SetLayer(engineLoopA, wIdle,  basePitchA * (1f + pr * 0.6f * Mathf.Clamp01(r / peak)));
        SetLayer(engineLoopB, wLow,   basePitchB * (1f - pr * 0.5f + pr * Mathf.Clamp01(r / top)));
        SetLayer(engineLoopC, wSpeed, basePitchC * (1f - pr * 0.5f + pr * Mathf.Clamp01((r - peak) / (1f - peak))));
    }

    private void SetLayer(AudioSource src, float weight, float pitch)
    {
        if (src == null) return;
        src.volume = Mathf.Clamp01(weight) * engineMaster;
        src.pitch = pitch;
    }

    /// <summary>세 층에 소리를 걸고 모두 재생 (볼륨 0에서 시작). 시동이 걸릴 때 한 번</summary>
    private void StartEngineLayers()
    {
        if (crossfadeRoutine != null) { StopCoroutine(crossfadeRoutine); crossfadeRoutine = null; }
        if (engineLoopC == null && engineLoopA != null)
        {
            engineLoopC = EnsureSecondaryLoopSource(engineLoopA, "Audio_EngineLoop_Blend2");
            if (engineLoopC != null) { engineLoopC.loop = true; engineLoopC.playOnAwake = false; }
        }
        void Arm(AudioSource src, AudioClip clip)
        {
            if (src == null) return;
            src.Stop();
            src.clip = clip != null ? clip : engineIdleClip;
            src.loop = true;
            src.volume = 0f;
            if (src.clip != null)
            {
                src.time = UnityEngine.Random.Range(0f, Mathf.Max(0f, src.clip.length - 0.05f));   // 층마다 시작 위치를 달리해 겹쳐 울리지 않게
                src.Play();
            }
        }
        Arm(engineLoopA, engineIdleClip);
        Arm(engineLoopB, engineRpmLowClip);
        Arm(engineLoopC, engineRpmSpeedClip);
        engineRpm = 0f;
        currentEngineLoopState = EngineLoopState.Idle;
    }

    private void ForceIdleLoopHard()
    {
        if (crossfadeRoutine != null)
        {
            StopCoroutine(crossfadeRoutine);
            crossfadeRoutine = null;
        }

        if (engineOneShotSource != null && engineOneShotSource.isPlaying)
            engineOneShotSource.Stop();

        if (engineLoopA != null) engineLoopA.Stop();
        if (engineLoopB != null) engineLoopB.Stop();

        if (activeEngineLoop != null) activeEngineLoop.volume = 1f;
        if (inactiveEngineLoop != null) inactiveEngineLoop.volume = 0f;

        SetEngineLoopState(EngineLoopState.Idle, forceHardSwitch: true);

        if (debugEngineState)
            Debug.Log("[EngineSound] Force cut -> Idle (ABSOLUTE)", this);
    }

    private IEnumerator FadeInIdleFromStart(float fadeDuration)
    {
        if (activeEngineLoop == null || engineIdleClip == null)
        {
            ForceIdleLoopHard();
            yield break;
        }

        startupIdleTransition = true;

        if (smoothEngineBlend)
        {
            // 세 층을 모두 틀고 전체 세기를 0 → 1로 (시동음 꼬리와 겹치며 공회전이 올라옴)
            StartEngineLayers();
            float d = Mathf.Max(0.01f, fadeDuration), e = 0f;
            while (e < d)
            {
                e += Time.unscaledDeltaTime;
                engineMaster = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(e / d));
                ApplyEngineBlend();
                yield return null;
            }
            engineMaster = 1f;
            ApplyEngineBlend();
            startupIdleTransition = false;
            yield break;
        }

        if (crossfadeRoutine != null)
        {
            StopCoroutine(crossfadeRoutine);
            crossfadeRoutine = null;
        }

        if (engineLoopA != null) engineLoopA.Stop();
        if (engineLoopB != null) engineLoopB.Stop();

        activeEngineLoop.clip = engineIdleClip;
        activeEngineLoop.volume = 0f;
        activeEngineLoop.Play();
        currentEngineLoopState = EngineLoopState.Idle;

        float duration = Mathf.Max(0.01f, fadeDuration);
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            activeEngineLoop.volume = Mathf.Clamp01(t / duration);
            yield return null;
        }

        activeEngineLoop.volume = 1f;
        startupIdleTransition = false;
    }

    private void SetEngineLoopState(EngineLoopState nextState, bool forceHardSwitch = false, float? crossfadeOverride = null)
    {
        if (activeEngineLoop == null || inactiveEngineLoop == null)
            return;

        if (currentEngineLoopState == nextState && activeEngineLoop.isPlaying)
            return;

        currentEngineLoopState = nextState;

        AudioClip nextClip = GetLoopClip(nextState);
        if (nextClip == null)
        {
            if (debugEngineState)
                Debug.LogWarning($"[EngineSound] Missing clip for state={nextState}", this);
            return;
        }

        if (crossfadeRoutine != null)
        {
            StopCoroutine(crossfadeRoutine);
            crossfadeRoutine = null;
        }

        float crossfadeTime = crossfadeOverride ?? engineCrossfadeTime;
        if (forceHardSwitch || crossfadeTime <= 0f || !activeEngineLoop.isPlaying)
        {
            activeEngineLoop.Stop();
            activeEngineLoop.clip = nextClip;
            activeEngineLoop.volume = 1f;
            activeEngineLoop.Play();
            if (debugEngineState)
            {
                Debug.Log($"[EngineSound] Loop -> {nextState} (hard switch)", this);
                LogLoopSourceDiagnostics("After Hard Switch");
            }
            return;
        }

        inactiveEngineLoop.Stop();
        inactiveEngineLoop.clip = nextClip;
        inactiveEngineLoop.volume = 0f;
        inactiveEngineLoop.Play();

        crossfadeRoutine = StartCoroutine(CrossfadeEngineLoops(activeEngineLoop, inactiveEngineLoop, crossfadeTime, nextState));
    }

    private IEnumerator CrossfadeEngineLoops(AudioSource from, AudioSource to, float duration, EngineLoopState targetState)
    {
        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / duration);
            from.volume = 1f - k;
            to.volume = k;
            yield return null;
        }

        from.Stop();
        from.volume = 1f;
        to.volume = 1f;

        SwapActiveLoopSources();
        crossfadeRoutine = null;

        if (debugEngineState)
        {
            Debug.Log($"[EngineSound] Loop -> {targetState} (crossfade)", this);
            LogLoopSourceDiagnostics("After Crossfade");
        }
    }

    private void SetupEngineLoopSources()
    {
        engineLoopA = loopSource;
        if (engineLoopA != null)
        {
            engineLoopA.loop = true;
            engineLoopA.playOnAwake = false;
            engineLoopA.volume = 1f;
        }

        engineLoopB = EnsureSecondaryLoopSource(engineLoopA);
        if (engineLoopB != null)
        {
            engineLoopB.loop = true;
            engineLoopB.playOnAwake = false;
            engineLoopB.volume = 0f;
        }

        activeEngineLoop = engineLoopA;
        inactiveEngineLoop = engineLoopB;
        if (engineLoopA != null) basePitchA = basePitchB = basePitchC = engineLoopA.pitch;
    }

    private AudioSource EnsureSecondaryLoopSource(AudioSource template, string childName = "Audio_EngineLoop_Blend")
    {
        if (template == null) return null;

        Transform child = transform.Find(childName);
        if (child == null)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(transform, false);
            child = go.transform;
        }

        var src = child.GetComponent<AudioSource>();
        if (src == null) src = child.gameObject.AddComponent<AudioSource>();

        src.outputAudioMixerGroup = template.outputAudioMixerGroup;
        src.mute = template.mute;
        src.bypassEffects = template.bypassEffects;
        src.bypassListenerEffects = template.bypassListenerEffects;
        src.bypassReverbZones = template.bypassReverbZones;
        src.priority = template.priority;
        src.pitch = template.pitch;
        src.panStereo = template.panStereo;
        src.spatialBlend = template.spatialBlend;
        src.reverbZoneMix = template.reverbZoneMix;
        src.dopplerLevel = template.dopplerLevel;
        src.spread = template.spread;
        src.minDistance = template.minDistance;
        src.maxDistance = template.maxDistance;
        src.rolloffMode = template.rolloffMode;

        return src;
    }

    private void SwapActiveLoopSources()
    {
        AudioSource tmp = activeEngineLoop;
        activeEngineLoop = inactiveEngineLoop;
        inactiveEngineLoop = tmp;
        loopSource = activeEngineLoop;
    }

    private void LogLoopSourceDiagnostics(string phase)
    {
        if (!debugEngineState) return;
        if (activeEngineLoop == null)
        {
            Debug.LogWarning($"[EngineSound][{phase}] activeLoop=NULL", this);
            return;
        }

        string groupName = activeEngineLoop.outputAudioMixerGroup != null ? activeEngineLoop.outputAudioMixerGroup.name : "None";
        string mixerName = activeEngineLoop.outputAudioMixerGroup != null && activeEngineLoop.outputAudioMixerGroup.audioMixer != null
            ? activeEngineLoop.outputAudioMixerGroup.audioMixer.name
            : "None";
        string clipName = activeEngineLoop.clip != null ? activeEngineLoop.clip.name : "None";

        Debug.Log(
            $"[EngineSound][{phase}] playing={activeEngineLoop.isPlaying}, mute={activeEngineLoop.mute}, vol={activeEngineLoop.volume:0.00}, pitch={activeEngineLoop.pitch:0.00}, spatial={activeEngineLoop.spatialBlend:0.00}, loop={activeEngineLoop.loop}, clip={clipName}, group={groupName}, mixer={mixerName}",
            this);
    }

    private AudioClip GetLoopClip(EngineLoopState state)
    {
        return state switch
        {
            EngineLoopState.RpmLow => engineRpmLowClip,
            EngineLoopState.RpmSpeed => engineRpmSpeedClip,
            _ => engineIdleClip
        };
    }

    private void OnDestroy()
    {
        if (engineModule != null)
            engineModule.OnStateChanged -= OnEngineStateChanged;
    }

    private void OnEngineStateChanged(ModuleDamageController who, ModuleState prev, ModuleState next)
    {
        if (next == ModuleState.Destroyed)
        {
            engineDestroyed = true;
            StopAllEngineSounds();
            if (engineFailureClip != null && engineOneShotSource != null)
                engineOneShotSource.PlayOneShot(InteriorAudio.Pick(engineFailureClip));
        }
        else if (prev == ModuleState.Destroyed)
        {
            engineDestroyed = false;
            RestartEngine();
        }
    }

    private void StopAllEngineSounds()
    {
        engineLoopArmed = false;
        if (crossfadeRoutine != null) { StopCoroutine(crossfadeRoutine); crossfadeRoutine = null; }
        if (engineLoopA != null) engineLoopA.Stop();
        if (engineLoopB != null) engineLoopB.Stop();
        if (engineLoopC != null) engineLoopC.Stop();
        if (engineThrottleSrc != null) engineThrottleSrc.Stop();
        engineRpm = 0f; engineMaster = 0f; throttleGain = 0f;
        if (engineOneShotSource != null) engineOneShotSource.Stop();
    }

    // 스치는 포탄 소리 전용 채널 (이름 끝 _Ext → 해치 안에서는 InteriorAudio가 먹먹하게)
    private AudioSource _flyBySrc;
    private void PlayFlyBy()
    {
        if (flyByClips == null || flyByClips.Length == 0) return;
        if (_flyBySrc == null)
        {
            var go = new GameObject("Audio_FlyBy_Ext");
            go.transform.SetParent(transform, false);
            _flyBySrc = go.AddComponent<AudioSource>();
            _flyBySrc.playOnAwake = false;
            if (normalSource != null) { _flyBySrc.spatialBlend = normalSource.spatialBlend; _flyBySrc.outputAudioMixerGroup = normalSource.outputAudioMixerGroup; }
        }
        _flyBySrc.PlayOneShot(flyByClips[UnityEngine.Random.Range(0, flyByClips.Length)], flyByVolume);
    }

    private void RestartEngine()
    {
        StopAllEngineSounds();

        float startDelay = 0f;
        // 수리한 엔진은 한 번에 안 걸림: 시동 모터가 헛도는 소리 → 그다음 시동
        var ignitionFail = Resources.Load<AudioClip>("Sound/Interior/Armour_Ignition_failure_EXT_01");
        if (ignitionFail != null && engineOneShotSource != null)
        {
            var c = InteriorAudio.Pick(ignitionFail);
            engineOneShotSource.PlayOneShot(c);
            startDelay += c.length + 0.4f;
        }
        if (engineStartClip != null && engineOneShotSource != null && startDelay > 0f)
        {
            StartCoroutine(PlayStartAfter(startDelay));
            StartCoroutine(ArmEngineLoopAfterStart(startDelay + engineStartClip.length));
            return;
        }
        if (engineStartClip != null && engineOneShotSource != null)
        {
            engineOneShotSource.PlayOneShot(InteriorAudio.Pick(engineStartClip));   // 해치 안이면 안에서 듣는 시동음
            startDelay = engineStartClip.length;
        }
        StartCoroutine(ArmEngineLoopAfterStart(startDelay));
    }

    private IEnumerator PlayStartAfter(float delay)
    {
        yield return new WaitForSeconds(delay);
        if (engineOneShotSource != null && !engineDestroyed) engineOneShotSource.PlayOneShot(InteriorAudio.Pick(engineStartClip));
    }

    private IEnumerator PlayStartupSequence()
    {
        // 게임이 일시정지 중이면(작전 지령 등) 해제될 때까지, 시작 컷씬 중이면 끝날 때까지 대기
        yield return new WaitUntil(() => Time.timeScale > 0f && !IntroCutscene.Active);

        // 시작 컷씬에서 전차장이 이미 "전투 준비"를 외쳤으면 나머지 승무원 보고부터
        if (!IntroCutscene.CommanderLineDone)
            yield return PlayAndWait(commanderReadyClip, CrewSubtitleCue.CommanderReady);
        else
            yield return new WaitForSeconds(0.5f);
        yield return PlayAndWait(driverReadyClip, CrewSubtitleCue.DriverReady);
        yield return PlayAndWait(gunnerReadyClip, CrewSubtitleCue.GunnerReady);
        yield return PlayAndWait(loaderReadyClip, CrewSubtitleCue.LoaderReady);
        StartupDone = true;
    }

    public AudioClip CommanderReadyClip => commanderReadyClip;

    /// <summary>시작할 때 "전투 준비 완료" 대사들이 모두 끝났는지</summary>
    public bool StartupDone { get; private set; }

    /// <summary>"전투 준비 완료" 대사가 끝난 뒤(+간격) 실행. 이미 끝났으면 간격만 두고 실행</summary>
    public void RunAfterStartup(System.Action action, float gap = 0.6f)
    {
        if (action == null) return;
        StartCoroutine(RunAfterStartupRoutine(action, gap));
    }

    private IEnumerator RunAfterStartupRoutine(System.Action action, float gap)
    {
        yield return new WaitUntil(() => StartupDone);
        if (gap > 0f) yield return new WaitForSeconds(gap);
        action();
    }

    private IEnumerator PlayAndWait(AudioClip clip, CrewSubtitleCue cue = CrewSubtitleCue.None)
    {
        if (clip == null) yield break;
        yield return PlayCrewVoiceWithRadioRoutine(clip, 1f, clipGap, cue);
    }

    public void PlayCrewVoiceWithRadio(AudioClip clip, float voiceVolume = 1f)
    {
        if (clip == null) return;
        StartCoroutine(PlayCrewVoiceWithRadioRoutine(clip, voiceVolume, 0f, CrewSubtitleCue.None));
    }

    public void PlayCrewVoiceWithRadio(AudioClip clip, float voiceVolume, CrewSubtitleCue cue)
    {
        if (clip == null) return;
        StartCoroutine(PlayCrewVoiceWithRadioRoutine(clip, voiceVolume, 0f, cue));
    }

    /// <summary>컷씬 동안 우리 승무원 무전을 잠시 막음 (적 컷씬에 독일어가 섞이지 않게)</summary>
    public static bool CutsceneMute;

    public void PlayCrewVoicesWithRadio(AudioClip[] clips, float voiceVolume, CrewSubtitleCue cue)
    {
        if (_crewSilenced || CutsceneMute) return; // 탄약고 폭발 후 차단 / 컷씬 중

        // 새로 녹음한 대사 묶음이 있으면 그것으로 (자막도 대사마다 맞춤)
        if (RecordedSetFor(cue, out string folder, out string[] subs) && PlayRecordedLine(folder, subs, cue, voiceVolume)) return;

        AudioClip clip = GetRandomClip(clips);
        if (clip == null) return;

        string speaker = GetSpeaker(cue);

        // speaker가 없으면 즉시 재생 (기존 동작 유지)
        if (speaker == null)
        {
            StartCoroutine(PlayCrewVoiceWithRadioRoutine(clip, voiceVolume, 0f, cue, null));
            return;
        }

        // 화자별 큐에 넣고 순서대로 처리
        if (!voiceQueues.ContainsKey(speaker))
            voiceQueues[speaker] = new Queue<QueuedVoice>();

        voiceQueues[speaker].Enqueue(new QueuedVoice { clip = clip, volume = voiceVolume, cue = cue, speaker = speaker });

        // 이미 처리 중이면 큐에 쌓기만 함
        if (voiceQueueRoutines.ContainsKey(speaker) && voiceQueueRoutines[speaker] != null)
            return;

        voiceQueueRoutines[speaker] = StartCoroutine(ProcessVoiceQueue(speaker));
    }

    /// <summary>
    /// 자막을 직접 정해 무전 효과로 재생 (같은 상황에 대사가 여러 개라 큐 고정 자막을 못 쓰는 경우).
    /// queueKey가 같은 대사끼리는 순서대로 재생된다.
    /// </summary>
    public void PlayCrewLineWithRadio(AudioClip clip, string subSpeaker, string subLine, string queueKey, float voiceVolume = 1f)
    {
        if (_crewSilenced || CutsceneMute || clip == null) return;
        if (!voiceQueues.ContainsKey(queueKey)) voiceQueues[queueKey] = new Queue<QueuedVoice>();
        voiceQueues[queueKey].Enqueue(new QueuedVoice { clip = clip, volume = voiceVolume, cue = CrewSubtitleCue.None, speaker = queueKey, subSpeaker = subSpeaker, subLine = subLine });
        if (voiceQueueRoutines.ContainsKey(queueKey) && voiceQueueRoutines[queueKey] != null) return;
        voiceQueueRoutines[queueKey] = StartCoroutine(ProcessVoiceQueue(queueKey));
    }

    /// <summary>
    /// 컷씬용 무전 대사: 우리 승무원 무전 막힘(CutsceneMute)과 상관없이 바로 재생. 무전 효과(클릭·필터)는 똑같이,
    /// 느린 화면이어도 실제 시간 기준으로 맞춤. speakerColor로 화자 이름 색을 바꿀 수 있음 (적은 빨간색).
    /// </summary>
    public void PlayRadioLineDirect(AudioClip clip, string subSpeaker, string subLine, Color? speakerColor = null, float voiceVolume = 1f)
    {
        if (_crewSilenced || clip == null) return;
        StartCoroutine(DirectRadioRoutine(clip, subSpeaker, subLine, speakerColor, voiceVolume));
    }

    private IEnumerator DirectRadioRoutine(AudioClip clip, string subSpeaker, string subLine, Color? speakerColor, float voiceVolume)
    {
        if (radioSnapshot != null) radioSnapshot.TransitionTo(transitionTime);
        AudioClip onClip = GetRandomClip(radioOn);
        if (onClip != null && normalSource != null)
        {
            normalSource.PlayOneShot(onClip, radioOnVolume);
            yield return new WaitForSecondsRealtime(onClip.length);
        }
        if (useCrewSubtitles && subLine != null)
            CrewSubtitleOverlay.GetOrCreate()?.ShowCutsceneLine(subSpeaker ?? "", subLine, Mathf.Max(1.2f, clip.length + 0.3f), speakerColor);
        if (radioSource != null) radioSource.PlayOneShot(clip, voiceVolume);
        else if (normalSource != null) normalSource.PlayOneShot(clip, voiceVolume);
        yield return new WaitForSecondsRealtime(clip.length);
        AudioClip offClip = GetRandomClip(radioOff);
        if (offClip != null && normalSource != null)
        {
            normalSource.PlayOneShot(offClip, radioOffVolume);
            yield return new WaitForSecondsRealtime(offClip.length);
        }
        if (normalSnapshot != null) normalSnapshot.TransitionTo(transitionTime);
    }

    private IEnumerator ProcessVoiceQueue(string speaker)
    {
        if (!voiceQueues.ContainsKey(speaker)) yield break;

        var queue = voiceQueues[speaker];
        while (queue.Count > 0)
        {
            var entry = queue.Dequeue();
            yield return PlayCrewVoiceWithRadioRoutine(entry.clip, entry.volume, 0f, entry.cue, entry.speaker, entry.subSpeaker, entry.subLine);
        }

        if (voiceQueueRoutines.ContainsKey(speaker))
            voiceQueueRoutines[speaker] = null;
    }

    // 1프레임 후 재생 — suppress 되어 있으면 스킵
    private IEnumerator DelayedCrewVoice(AudioClip[] clips, float volume, CrewSubtitleCue cue)
    {
        yield return null;
        if (suppressedCues.Contains(cue)) yield break;
        PlayCrewVoicesWithRadio(clips, volume, cue);
    }

    // cue를 2프레임 동안 억제 후 자동 해제
    private IEnumerator SuppressCueTemporarily(CrewSubtitleCue cue)
    {
        suppressedCues.Add(cue);
        yield return null;
        yield return null;
        suppressedCues.Remove(cue);
    }

    private static string GetSpeaker(CrewSubtitleCue cue)
    {
        switch (cue)
        {
            case CrewSubtitleCue.Fire:
            case CrewSubtitleCue.Penetrated:
            case CrewSubtitleCue.NoPenetration:
            case CrewSubtitleCue.Ricocheted:
            case CrewSubtitleCue.EnemyInSight:
                return "gunner";
            case CrewSubtitleCue.LoadAP:
            case CrewSubtitleCue.LoadHE:
            case CrewSubtitleCue.CommanderReady:
            case CrewSubtitleCue.TargetTankDown:
            case CrewSubtitleCue.DriverDead:
            case CrewSubtitleCue.GunnerDead:
            case CrewSubtitleCue.LoaderDead:
            case CrewSubtitleCue.MGDead:
                return "commander";
            case CrewSubtitleCue.Reload:
            case CrewSubtitleCue.LoaderReady:
                return "loader";
            case CrewSubtitleCue.DriverReady:
                return "driver";
            default:
                return null;
        }
    }

    private static AudioClip GetRandomClip(AudioClip[] clips)
    {
        if (clips == null || clips.Length == 0) return null;
        return clips[UnityEngine.Random.Range(0, clips.Length)];
    }

    private IEnumerator PlayCrewVoiceWithRadioRoutine(AudioClip voiceClip, float voiceVolume, float extraGapAfter, CrewSubtitleCue cue, string speaker = null,
                                                      string subSpeaker = null, string subLine = null)
    {
        if (voiceClip == null) yield break;
        while (CutsceneMute) yield return null;   // 컷씬이 끝난 뒤에 이어서 (대기열에 있던 대사)

        if (speaker != null) busySpeakers.Add(speaker);

        if (radioSnapshot != null)
            radioSnapshot.TransitionTo(transitionTime);

        AudioClip onClip = GetRandomClip(radioOn);
        if (onClip != null && normalSource != null)
        {
            normalSource.PlayOneShot(onClip, radioOnVolume);
            yield return new WaitForSeconds(onClip.length);
        }

        if (crewVoiceStartDelay > 0f)
            yield return new WaitForSeconds(crewVoiceStartDelay);

        if (subLine != null)
        {
            if (useCrewSubtitles) CrewSubtitleOverlay.GetOrCreate()?.ShowLineNow(subSpeaker ?? "", subLine, Mathf.Max(1.2f, voiceClip.length));
        }
        else ShowSubtitle(cue, voiceClip.length);

        if (radioSource != null)
            radioSource.PlayOneShot(voiceClip, voiceVolume);
        else if (normalSource != null)
            normalSource.PlayOneShot(voiceClip, voiceVolume);

        yield return new WaitForSeconds(voiceClip.length);

        AudioClip offClip = GetRandomClip(radioOff);
        if (offClip != null && normalSource != null)
        {
            normalSource.PlayOneShot(offClip, radioOffVolume);
            yield return new WaitForSeconds(offClip.length);
        }

        if (normalSnapshot != null)
            normalSnapshot.TransitionTo(transitionTime);

        if (extraGapAfter > 0f)
            yield return new WaitForSeconds(extraGapAfter);

        if (speaker != null) busySpeakers.Remove(speaker);
    }

    private void ShowSubtitle(CrewSubtitleCue cue, float duration)
    {
        if (!useCrewSubtitles || cue == CrewSubtitleCue.None) return;
        if (subtitleManager == null) subtitleManager = FindAnyObjectByType<CrewSubtitleManager>();

        if (subtitleManager != null)
        {
            subtitleManager.Show(cue, duration);

        }

    }

}
