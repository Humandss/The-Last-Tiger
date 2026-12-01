using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.UI;

/// <summary>
/// 타이틀 화면. TitleScene(빌드 첫 씬)에 배치되어 있고, "출격"을 누르면 nextSceneName(브리핑)으로 넘어간다.
/// (예전처럼 브리핑 씬 안에 붙어 있으면 IsShowing으로 브리핑 연출을 잠시 멈춰 두었다가 이어서 진행)
///
/// 배경(포스터 구도): 폭풍 구름 하늘 + 언덕 위 Tiger 실루엣(우측) + 좌측 제목/메뉴.
/// 배경 이미지는 Resources/Title/ 의 title_sky / title_tank / title_ground 를 읽는다.
/// → 나중에 같은 이름의 일러스트로 덮어쓰면 그대로 교체된다. (없으면 해당 레이어 생략)
/// 움직임: 구름 흐름, 느린 확대(켄 번스), 연기, 불씨, 지평선 포격 섬광.
/// 메뉴: 출격 / 조작 교범 / 게임 종료
/// </summary>
public class TitleScreenUI : MonoBehaviour
{
    /// <summary>타이틀이 떠 있는 동안 true. 브리핑 연출이 이 값을 보고 대기한다.</summary>
    public static bool IsShowing { get; private set; }

    /// <summary>에디터 스냅샷 전용: 3D 무대 렌더 해상도 지정 (게임에서는 null → 화면 크기)</summary>
    public static Vector2Int? SizeOverride;

    [Header("문구")]
    [SerializeField] private string gameTitle = "THE LAST TIGER";
    [SerializeField] private string tagline   = "최후의 티거";
    private const float TaglineLift = 18f;   // 부제를 로고 쪽으로 당겨 올리는 정도 (클수록 가까움)
    [SerializeField] private string unitLine  = "GEHEIM · 5. Panzer-Division · s.Pz.Abt. 505 · Tiger 300";

    [Header("씬 흐름")]
    [Tooltip("출격 시 불러올 씬 (같은 씬 안에 브리핑이 있으면 씬 전환 없이 이어짐)")]
    [SerializeField] private string nextSceneName = "MapScene";
    [Tooltip("타이틀 배경 음악/앰비언스 (Create Title Scene 메뉴가 브리핑 씬의 앰비언스를 넣어 줌. 별도 BGM이 생기면 교체)")]
    [SerializeField] private AudioClip titleMusic;
    [SerializeField, Range(0f, 1f)] private float musicVolume = 0.35f;
    [Tooltip("배경음악 (비우면 Resources/Title/title_bgm). 환경음 위에 잔잔하게 깔림")]
    [SerializeField] private AudioClip bgmClip;
    [SerializeField, Range(0f, 1f)] private float bgmVolume = 0.22f;

    [Header("출격 음성")]
    [Tooltip("출격 연출 때 전차장 음성. 비워두면 Resources/Title/depart_voice 를 자동으로 찾음")]
    [SerializeField] private AudioClip departVoice;
    [SerializeField, Range(0f, 1f)] private float departVoiceVolume = 1f;
    [Header("출격 음성 — 무전 효과 (인게임 승무원 음성과 동일, Create Title Scene 메뉴가 전투 씬 값을 복사)")]
    [Tooltip("음성을 보낼 믹서 그룹 (radio.mixer의 radio 그룹)")]
    [SerializeField] private AudioMixerGroup radioGroup;
    [SerializeField] private AudioClip[] radioOn;
    [SerializeField] private float radioOnVolume = 1f;
    [SerializeField] private AudioClip[] radioOff;
    [SerializeField] private float radioOffVolume = 1f;
    [SerializeField] private float crewVoiceStartDelay = 0.15f;

    [Header("출격 — 엔진 시동음 (Create Title Scene 메뉴가 전투 씬 전차의 시동음을 복사)")]
    [SerializeField] private AudioClip engineStartClip;
    [SerializeField, Range(0f, 1f)] private float engineStartVolume = 0.8f;
    [Tooltip("출격 연출 시작 후 몇 초에 시동을 걸지 (해치가 닫히는 순간)")]
    [SerializeField] private float engineStartAt = 2.7f;

    [Tooltip("자막은 인게임 승무원 자막(CrewSubtitleOverlay)과 같은 형식: \"화자: 대사\"")]
    [SerializeField] private string departSpeaker    = "전차장";
    [SerializeField] private string departSubtitleKo = "새로운 임무가 하달됐다. 전투 준비!";

    [Header("연출")]
    [SerializeField] private float fadeIn          = 1.6f;
    [SerializeField] private float fadeOut         = 0.6f;
    [SerializeField] private float cloudSpeed      = 0.004f;   // 하늘 UV 이동 속도
    [SerializeField] private float kenBurnsScale   = 0.06f;    // 느린 확대 정도
    [SerializeField] private float kenBurnsPeriod  = 50f;      // 확대-축소 한 주기(초)
    [SerializeField] private int   emberCount      = 36;
    [SerializeField] private int   smokeCount      = 14;
    [SerializeField] private Vector2 flashInterval = new Vector2(5f, 12f);

    private const string ResDir = "Title/";
    private static readonly Vector2 Ref = new Vector2(1920f, 1080f);

    private CanvasGroup       _cg;
    private AudioSource       _music;
    private AudioSource       _bgm;
    private bool              _busyLeaving;   // 출격 시작 후 (음악 페이드인 중지)
    private readonly List<CanvasGroup> _departFade = new List<CanvasGroup>();
    // 전시용 사진: F12 → 제목(로고·부제)만 남기고 메뉴·안내·부대 표기를 숨긴 채 화면을 저장 (프로젝트 폴더/Exhibition)
    private readonly List<GameObject> _hideForShot = new List<GameObject>();
    private bool _shooting;   // 출격 연출 때 먼저 사라질 글자·메뉴
    private RectTransform     _scene;        // 켄 번스 대상(배경 레이어 묶음)
    private RawImage          _sky;
    private Image             _flash;
    private readonly MenuList _menu = new MenuList();
    private ControlsManualUI  _manual;
    private bool              _busy = true;
    private Text              _hintText;

    // 파티클 (UI Image 풀)
    private class Particle
    {
        public RectTransform rt; public Image img;
        public Vector2 pos, vel; public float life, maxLife, size, growth, wobble, seed;
        public Color col;
    }
    private readonly List<Particle> _embers = new List<Particle>();
    private readonly List<Particle> _smoke  = new List<Particle>();
    private RectTransform _particleLayerBack, _particleLayerFront;

    private float _nextFlashAt;
    private float _flashT = -1f;
    private bool  _keyArtMode;     // Resources/Title/title_keyart 한 장짜리 배경 사용 중
    private bool  _stageMode;      // 3D 무대 배경 사용 중 (Resources/Title/TitleStage.asset)
    private TitleStage3D _stage;

    private Texture2D _softTex, _vGradTex, _hGradTex, _vignetteTex;

    // ─────────────────────────────────────────────────────
    private void Awake()
    {
        IsShowing = true;
        Time.timeScale = 1f;
        AudioListener.pause = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible   = true;

        RuntimeUIKit.EnsureEventSystem();
        // 게임을 처음 켰으면(도입부가 나올 차례) 음악은 도입부 카드가 시작될 때 켬
        if (TitlePrologue.Played) StartTitleAudio();
        BuildTextures();
        Build();
        _nextFlashAt = Time.unscaledTime + Random.Range(2f, 4f);
    }

    private bool _audioStarted;
    private void StartTitleAudio()
    {
        if (_audioStarted) return;
        _audioStarted = true;
        var bgm = bgmClip != null ? bgmClip : Resources.Load<AudioClip>(ResDir + "title_bgm");
        if (bgm != null)
        {
            _bgm = gameObject.AddComponent<AudioSource>();
            _bgm.clip = bgm;
            _bgm.loop = true;
            _bgm.spatialBlend = 0f;
            _bgm.volume = 0f;
            _bgm.Play();
            StartCoroutine(FadeInSource(_bgm, bgmVolume, 3f));   // 잔잔하게 천천히 들어옴
        }
        if (titleMusic != null)
        {
            _music = gameObject.AddComponent<AudioSource>();
            _music.clip = titleMusic;
            _music.loop = true;
            _music.volume = 0f;
            _music.Play();
            StartCoroutine(FadeInMusic(2f));
        }
    }

    private void OnDestroy()
    {
        IsShowing = false;
        foreach (var t in new[] { _softTex, _vGradTex, _hGradTex, _vignetteTex })
            if (t != null) Destroy(t);
    }

    private IEnumerator FadeInSource(AudioSource src, float target, float dur)
    {
        float t = 0f;
        while (t < dur && src != null && !_busyLeaving)
        {
            t += Time.unscaledDeltaTime;
            src.volume = target * Mathf.Clamp01(t / dur);
            yield return null;
        }
    }

    private IEnumerator FadeInMusic(float dur)
    {
        float t = 0f;
        while (t < dur && _music != null && !_busyLeaving)
        {
            t += Time.unscaledDeltaTime;
            _music.volume = musicVolume * Mathf.Clamp01(t / dur);
            yield return null;
        }
    }

    private IEnumerator Start()
    {
        _cg.alpha = 0f;
        // 게임을 켠 뒤 처음이면: 제목 → 도입부 카드 4장 (TitlePrologue). 끝나면 그 화면이 걷히며 타이틀이 밝아짐
        var prologue = TitlePrologue.PlayOnce();
        if (prologue != null)
        {
            while (prologue != null && !prologue.CardsStarted && !prologue.ReadyForTitle) yield return null;
            StartTitleAudio();   // 음악은 도입부 카드가 시작되면서
            while (prologue != null && !prologue.ReadyForTitle) yield return null;
            if (_stage != null) _stage.RestartClock();   // 3D 무대 연출을 타이틀이 보일 때부터
        }
        StartTitleAudio();
        float t = 0f;
        while (t < fadeIn)
        {
            t += Time.unscaledDeltaTime;
            _cg.alpha = Mathf.Clamp01(t / fadeIn);
            yield return null;
        }
        _cg.alpha = 1f;
        _busy = false;
    }

    private void Update()
    {
        float dt  = Time.unscaledDeltaTime;
        float now = Time.unscaledTime;

        AnimateBackground(dt, now);

        if (_hintText != null)
        {
            float a = 0.45f + 0.30f * Mathf.Sin(now * 2.2f);
            _hintText.color = new Color(RuntimeUIKit.Dim.r, RuntimeUIKit.Dim.g, RuntimeUIKit.Dim.b, a);
        }

        if (Input.GetKeyDown(KeyCode.F12) && !_shooting) StartCoroutine(CaptureTitleOnly());
        if (_busy || (_manual != null && _manual.IsOpen)) return;
        _menu.HandleInput();
    }

    // ── 배경 애니메이션 ──────────────────────────────────
    private void AnimateBackground(float dt, float now)
    {
        // 구름 흐름 (텍스처는 가로 이음매 없음, Repeat)
        if (_sky != null)
        {
            var r = _sky.uvRect;
            r.x = (r.x + cloudSpeed * dt) % 1f;
            _sky.uvRect = r;
        }

        // 켄 번스: 아주 느리게 확대/축소 + 살짝 이동 (3D 무대는 카메라가 직접 움직이므로 생략)
        if (_scene != null && !_stageMode)
        {
            float k = 0.5f - 0.5f * Mathf.Cos(now * Mathf.PI * 2f / kenBurnsPeriod);
            _scene.localScale = Vector3.one * (1.02f + kenBurnsScale * k);
            _scene.anchoredPosition = new Vector2(-18f * k, 6f * k);
        }

        if (_flash != null && _keyArtMode)
        {
            // 폐허 속 불길: 아래쪽이 은은하게 일렁이는 불빛
            float n = Mathf.PerlinNoise(now * 2.3f, 0.7f) * 0.7f + Mathf.PerlinNoise(now * 7.1f, 3.1f) * 0.3f;
            _flash.color = new Color(1f, 0.55f, 0.25f, 0.04f + 0.10f * n);
        }
        else if (_flash != null)
        {
            // 지평선 포격 섬광 (두 번 깜빡)
            if (_flashT < 0f && now >= _nextFlashAt)
            {
                _flashT = 0f;
                _nextFlashAt = now + Random.Range(flashInterval.x, flashInterval.y);
            }
            float a = 0f;
            if (_flashT >= 0f)
            {
                _flashT += dt;
                a = Pulse(_flashT, 0.00f, 0.35f) * 0.22f + Pulse(_flashT, 0.22f, 0.6f) * 0.14f;
                if (_flashT > 1.0f) _flashT = -1f;
            }
            _flash.color = new Color(1f, 0.78f, 0.52f, a);
        }

        UpdateParticles(_smoke, dt, now, isSmoke: true);
        UpdateParticles(_embers, dt, now, isSmoke: false);
    }

    private static float Pulse(float t, float start, float dur)
    {
        float x = (t - start) / dur;
        if (x < 0f || x > 1f) return 0f;
        return x < 0.12f ? x / 0.12f : 1f - (x - 0.12f) / 0.88f;
    }

    // ── 파티클 ───────────────────────────────────────────
    private void UpdateParticles(List<Particle> list, float dt, float now, bool isSmoke)
    {
        foreach (var p in list)
        {
            p.life += dt;
            if (p.life >= p.maxLife) { Respawn(p, isSmoke, initial: false); continue; }

            float t = p.life / p.maxLife;
            p.pos += (p.vel + new Vector2(Mathf.Sin(now * 1.3f + p.seed) * p.wobble, 0f)) * dt;
            p.rt.anchoredPosition = p.pos;

            float size = p.size + p.growth * p.life;
            p.rt.sizeDelta = new Vector2(size, size);

            float fade = isSmoke
                ? Mathf.Sin(t * Mathf.PI)                                   // 서서히 나타났다 사라짐
                : Mathf.Clamp01(t * 6f) * (1f - t) * (0.6f + 0.4f * Mathf.Sin(now * 12f + p.seed)); // 깜빡임
            p.img.color = new Color(p.col.r, p.col.g, p.col.b, p.col.a * fade);
        }
    }

    private void Respawn(Particle p, bool isSmoke, bool initial)
    {
        if (isSmoke)
        {
            // 화면 왼쪽 멀리, 불타는 잔해에서 피어오르는 연기 기둥
            // 키아트: 그림 속 왼쪽/오른쪽 불길 위치, 기본 배경: 지평선 중앙
            Vector2 src = !_keyArtMode ? new Vector2(630f, 260f)
                        : (Random.value < 0.5f ? new Vector2(690f, 250f) : new Vector2(1810f, 300f));
            p.pos     = src + new Vector2(Random.Range(-30f, 30f), Random.Range(-10f, 10f));
            p.vel     = new Vector2(Random.Range(10f, 22f), Random.Range(26f, 40f));
            p.size    = Random.Range(60f, 110f);
            p.growth  = Random.Range(28f, 45f);
            p.wobble  = Random.Range(4f, 10f);
            p.maxLife = Random.Range(9f, 14f);
            float g   = Random.Range(0.10f, 0.18f);
            p.col     = new Color(g, g, g * 1.05f, Random.Range(0.30f, 0.45f));
        }
        else
        {
            // 화면 아래에서 바람 타고 오른쪽 위로 날리는 불씨
            p.pos     = new Vector2(Random.Range(-100f, Ref.x), Random.Range(-40f, 260f));
            p.vel     = new Vector2(Random.Range(20f, 70f), Random.Range(35f, 90f));
            p.size    = Random.Range(3f, 7f);
            p.growth  = 0f;
            p.wobble  = Random.Range(10f, 30f);
            p.maxLife = Random.Range(4f, 9f);
            p.col     = new Color(1f, Random.Range(0.45f, 0.70f), 0.20f, Random.Range(0.6f, 0.95f));
        }
        p.seed = Random.Range(0f, 100f);
        p.life = initial ? Random.Range(0f, p.maxLife) : 0f;
        if (initial) p.pos += p.vel * p.life;

        // 첫 Update 전에도 엉뚱한 곳에 흰 점으로 보이지 않도록 즉시 반영
        if (p.rt != null)
        {
            p.rt.anchoredPosition = p.pos;
            float s = p.size + p.growth * p.life;
            p.rt.sizeDelta = new Vector2(s, s);
            p.img.color = new Color(p.col.r, p.col.g, p.col.b, 0f);
        }
    }

    private void SpawnParticles(List<Particle> list, int count, RectTransform layer, bool isSmoke)
    {
        for (int i = 0; i < count; i++)
        {
            var go = new GameObject(isSmoke ? "Smoke" : "Ember", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(layer, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            var img = go.GetComponent<Image>();
            img.sprite = Sprite.Create(_softTex, new Rect(0, 0, _softTex.width, _softTex.height), new Vector2(0.5f, 0.5f));
            img.raycastTarget = false;

            var p = new Particle { rt = rt, img = img };
            Respawn(p, isSmoke, initial: true);
            list.Add(p);
        }
    }

    // ── 화면 구성 ─────────────────────────────────────────
    private void Build()
    {
        _cg = RuntimeUIKit.CreateCanvas("TitleScreenCanvas", 30000, transform);
        var root = (RectTransform)_cg.transform;

        // 바탕(이미지가 없을 때 대비)
        RuntimeUIKit.AddPanel(root, new Color(0.06f, 0.07f, 0.08f, 1f));

        // ── 배경 레이어 묶음 (켄 번스 대상) ──
        _scene = NewRect("Scene", root);
        var keyTex = Resources.Load<Texture2D>(ResDir + "title_keyart");
        _keyArtMode = keyTex != null;
        // 키아트는 로고가 위쪽에 있어서, 위를 고정한 채 확대(로고가 잘리지 않게)
        _scene.pivot = _keyArtMode ? new Vector2(0.45f, 1f) : new Vector2(0.5f, 0.5f);
        StretchFull(_scene);

        if (_keyArtMode)
        {
            // 한 장짜리 키아트(로고 포함): 화면을 꽉 채우되 위쪽 기준으로 맞춰 아래만 잘림
            var art = NewRaw("KeyArt", _scene, keyTex);
            var r = art.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 1f);
            float aspect = keyTex.width / (float)keyTex.height;
            float w = Mathf.Max(Ref.x, Ref.y * aspect);
            r.sizeDelta = new Vector2(w, w / aspect);
            r.anchoredPosition = Vector2.zero;
        }

        // 3D 무대(Resources/Title/TitleStage.asset)가 있으면 2D 하늘·탱크·언덕 대신 사용
        var stageCfg = _keyArtMode ? null : TitleStage3D.LoadConfig();
        if (stageCfg != null)
        {
            _stageMode = true;
            var stageGo = new GameObject("TitleStage3D");
            stageGo.transform.SetParent(transform, false);
            _stage = stageGo.AddComponent<TitleStage3D>();
            var size = SizeOverride ?? new Vector2Int(Screen.width, Screen.height);
            _stage.Init(stageCfg, size.x, size.y);

            var view = NewRaw("Stage3DView", _scene, _stage.Texture);
            StretchFull(view.rectTransform);
        }

        var skyTex = (_keyArtMode || _stageMode) ? null : Resources.Load<Texture2D>(ResDir + "title_sky");
        if (skyTex != null)
        {
            _sky = NewRaw("Sky", _scene, skyTex);
            StretchFull(_sky.rectTransform);
            // 화면 비율에 맞춰 늘어나지 않게 가로 UV 폭 조정
            float uvW = (Ref.x / Ref.y) / (skyTex.width / (float)skyTex.height);
            _sky.uvRect = new Rect(0f, 0f, Mathf.Min(1f, uvW), 1f);
        }

        // 지평선 포격 섬광(아래가 밝은 세로 그라데이션)
        var flashGo = new GameObject("HorizonFlash", typeof(RectTransform), typeof(Image));
        flashGo.transform.SetParent(_scene, false);
        StretchFull(flashGo.GetComponent<RectTransform>());
        _flash = flashGo.GetComponent<Image>();
        _flash.sprite = Sprite.Create(_vGradTex, new Rect(0, 0, _vGradTex.width, _vGradTex.height), new Vector2(0.5f, 0.5f));
        _flash.raycastTarget = false;
        _flash.color = new Color(1f, 0.78f, 0.52f, 0f);

        _particleLayerBack = NewRect("SmokeLayer", _scene);
        StretchFull(_particleLayerBack);

        // Tiger 실루엣 (오른쪽, 포신이 왼쪽으로 화면을 가로지름)
        var tankTex = (_keyArtMode || _stageMode) ? null : Resources.Load<Texture2D>(ResDir + "title_tank");
        if (tankTex != null)
        {
            var tank = NewRaw("Tank", _scene, tankTex);
            var r = tank.rectTransform;
            r.anchorMin = r.anchorMax = new Vector2(0f, 0f);
            r.pivot = new Vector2(0.5f, 0f);
            float h = 820f;
            r.sizeDelta = new Vector2(h * tankTex.width / (float)tankTex.height, h);
            r.anchoredPosition = new Vector2(1310f, -40f);
        }

        // 언덕 / 풀 (탱크 하부를 살짝 덮음)
        var groundTex = (_keyArtMode || _stageMode) ? null : Resources.Load<Texture2D>(ResDir + "title_ground");
        if (groundTex != null)
        {
            var ground = NewRaw("Ground", _scene, groundTex);
            var r = ground.rectTransform;
            r.anchorMin = new Vector2(0f, 0f);
            r.anchorMax = new Vector2(1f, 0f);
            r.pivot = new Vector2(0.5f, 0f);
            r.offsetMin = new Vector2(-60f, -30f);
            r.offsetMax = new Vector2(60f, -30f);
            r.sizeDelta = new Vector2(r.sizeDelta.x, (Ref.x + 120f) * groundTex.height / groundTex.width);
        }

        _particleLayerFront = NewRect("EmberLayer", _scene);
        StretchFull(_particleLayerFront);

        // 3D 무대에는 실제 연기 이펙트가 있으므로 UI 연기는 생략 (불씨만)
        SpawnParticles(_smoke,  _stageMode ? 0 : smokeCount, _particleLayerBack,  isSmoke: true);
        SpawnParticles(_embers, emberCount, _particleLayerFront, isSmoke: false);

        // ── 가독성용 왼쪽 어둠 + 비네트 (켄 번스 영향 없음) ──
        var leftDark = NewRaw("LeftShade", root, _hGradTex);
        _departFade.Add(leftDark.gameObject.AddComponent<CanvasGroup>());
        StretchFull(leftDark.rectTransform);
        // 키아트는 이미 어둡고 로고가 왼쪽 위에 있으므로 덜 어둡게
        leftDark.color = new Color(0f, 0f, 0f, _keyArtMode ? 0.45f : 0.75f);

        var vignette = NewRaw("Vignette", root, _vignetteTex);
        StretchFull(vignette.rectTransform);
        vignette.color = new Color(0f, 0f, 0f, _keyArtMode ? 0.6f : 0.85f);

        RuntimeUIKit.AddScanlines(root, 0.08f);

        // ── 글자 / 메뉴 (왼쪽 정렬, 화면 왼쪽 위) ──
        var ui = NewRect("UI", root);
        _departFade.Add(ui.gameObject.AddComponent<CanvasGroup>());
        ui.anchorMin = ui.anchorMax = new Vector2(0f, 1f);
        ui.pivot = new Vector2(0f, 1f);
        ui.sizeDelta = new Vector2(900f, 1000f);

        // 키아트 모드: 로고가 그림에 들어 있으므로 제목 글자는 생략하고 로고 아래에 부제·메뉴 배치
        float yOff;
        if (_keyArtMode)
        {
            ui.anchoredPosition = new Vector2(290f, -205f);
            LeftText(ui, tagline, 30, RuntimeUIKit.Body, 0f, 50f);
            yOff = -175f;
        }
        else
        {
            ui.anchoredPosition = new Vector2(150f, -150f);
            _hideForShot.Add(LeftText(ui, unitLine, 20, RuntimeUIKit.Dim, 0f, 40f).gameObject);

            // 로고 이미지(Resources/Title/title_logo)가 있으면 글자 대신 사용
            var logoTex = Resources.Load<Texture2D>(ResDir + "title_logo");
            if (logoTex != null)
            {
                var logo = NewRaw("Logo", ui, logoTex);
                var lr = logo.rectTransform;
                lr.anchorMin = lr.anchorMax = lr.pivot = new Vector2(0f, 1f);
                float lw = 880f;
                lr.sizeDelta = new Vector2(lw, lw * logoTex.height / logoTex.width);
                lr.anchoredPosition = new Vector2(-8f, -45f);

                var sh = logo.gameObject.AddComponent<Shadow>();
                sh.effectColor    = new Color(0f, 0f, 0f, 0.6f);
                sh.effectDistance = new Vector2(3f, -3f);

                // 부제(한국어 제목)는 로고 바로 밑에 붙임 (로고 그림 아래쪽 여백만큼 당겨 올림)
                LeftText(ui, tagline, 34, RuntimeUIKit.Body, -45f - lr.sizeDelta.y + TaglineLift, 50f);
                yOff = 27f;   // 로고가 글자 제목보다 커서 아래 요소를 내림 (부제를 로고에 붙인 만큼 메뉴도 당겨 올림)
            }
            else
            {
                LeftText(ui, gameTitle, 104, RuntimeUIKit.Accent, -40f, 130f, bold: true);
                LeftText(ui, tagline, 30, RuntimeUIKit.Body, -175f, 50f);
                yOff = 0f;
            }
        }

        var rule = new GameObject("Rule", typeof(RectTransform), typeof(Image));
        rule.transform.SetParent(ui, false);
        var rr = rule.GetComponent<RectTransform>();
        rr.anchorMin = rr.anchorMax = rr.pivot = new Vector2(0f, 1f);
        rr.sizeDelta = new Vector2(420f, 2f);
        rr.anchoredPosition = new Vector2(0f, -245f - yOff);
        rule.GetComponent<Image>().color = new Color(RuntimeUIKit.Accent.r, RuntimeUIKit.Accent.g, RuntimeUIKit.Accent.b, 0.5f);
        rule.GetComponent<Image>().raycastTarget = false;
        _hideForShot.Add(rule);

        // 메뉴 버튼 (MenuButton은 중앙 앵커라 UI 박스 안에서 위치 계산)
        var menuBox = NewRect("Menu", ui);
        menuBox.anchorMin = menuBox.anchorMax = menuBox.pivot = new Vector2(0f, 1f);
        menuBox.sizeDelta = new Vector2(420f, 300f);
        menuBox.anchoredPosition = new Vector2(0f, -264f - yOff);
        _hideForShot.Add(menuBox.gameObject);

        _menu.Add(RuntimeUIKit.AddMenuButton(menuBox, "출  격",    new Vector2(0f,  110f), OnStart,  38, 420f, 64f, leftAligned: true));
        _menu.Add(RuntimeUIKit.AddMenuButton(menuBox, "조작 교범", new Vector2(0f,   44f), OnManual, 30, 420f, 58f, leftAligned: true));
        _menu.Add(RuntimeUIKit.AddMenuButton(menuBox, "게임 종료", new Vector2(0f,  -14f), OnQuit,   30, 420f, 58f, leftAligned: true));

        // ── 하단 안내 ──
        var bottom = NewRect("Bottom", root);
        _departFade.Add(bottom.gameObject.AddComponent<CanvasGroup>());
        bottom.anchorMin = bottom.anchorMax = bottom.pivot = new Vector2(0f, 0f);
        bottom.sizeDelta = new Vector2(1400f, 90f);
        bottom.anchoredPosition = new Vector2(_keyArtMode ? 290f : 150f, 60f);   // 메뉴 왼쪽 줄에 맞춤
        _hideForShot.Add(bottom.gameObject);

        LeftText(bottom, "※ 전투 중 V 키를 누른 채 말하면 승무원에게 음성으로 지휘할 수 있습니다", 20,
            new Color(0.30f, 0.85f, 0.70f, 0.9f), 0f, 30f, anchorBottom: true, y: 40f);
        _hintText = LeftText(bottom, "↑↓ 선택   ·   Enter 결정   ·   마우스 클릭", 18, RuntimeUIKit.Dim,
            0f, 30f, anchorBottom: true, y: 0f);
    }

    // ── 전시용 사진 (F12) ─────────────────────────────────
    // 제목(로고·한국어 부제)과 배경만 남기고 찍음. 가로 3840px 이상이 되게 확대 저장(게임 창을 3840×2160으로 두면 그대로 가장 선명).
    // 저장 위치: 프로젝트 폴더/Exhibition/title_YYYYMMDD_HHMMSS.png
    private IEnumerator CaptureTitleOnly()
    {
        _shooting = true;
        var was = new List<bool>();
        foreach (var go in _hideForShot) { was.Add(go != null && go.activeSelf); if (go != null) go.SetActive(false); }
        yield return null;
        yield return new WaitForEndOfFrame();
        string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "Exhibition"));
        System.IO.Directory.CreateDirectory(dir);
        string path = System.IO.Path.Combine(dir, "title_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png");
        int super = Mathf.Max(1, Mathf.CeilToInt(3840f / Mathf.Max(1, Screen.width)));
        ScreenCapture.CaptureScreenshot(path, super);
        // 저장은 이 프레임 끝에 일어나므로 두 프레임 뒤에 되돌림
        yield return null;
        yield return null;
        for (int i = 0; i < _hideForShot.Count; i++) if (_hideForShot[i] != null) _hideForShot[i].SetActive(was[i]);
        Debug.Log($"[TitleScreenUI] 전시용 타이틀 사진 저장: {path} ({Screen.width * super}×{Screen.height * super})");
        _shooting = false;
    }

    // ── 런타임 텍스처 ─────────────────────────────────────
    private void BuildTextures()
    {
        // 부드러운 원(연기/불씨)
        const int S = 64;
        _softTex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < S; y++)
        for (int x = 0; x < S; x++)
        {
            float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(S / 2f, S / 2f)) / (S / 2f);
            float a = Mathf.Clamp01(1f - d);
            _softTex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
        }
        _softTex.Apply();

        // 세로 그라데이션: 아래 밝음 → 위 투명 (지평선 섬광)
        _vGradTex = new Texture2D(1, 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 128; y++)
        {
            float v = y / 127f;
            _vGradTex.SetPixel(0, y, new Color(1f, 1f, 1f, Mathf.Pow(1f - Mathf.Clamp01(v / 0.6f), 2f)));
        }
        _vGradTex.Apply();

        // 가로 그라데이션: 왼쪽 어둠 → 오른쪽 투명 (제목/메뉴 가독성)
        // 어두운 화면에서 8비트 그라데이션 계단(세로 줄무늬)이 보이지 않도록 디더링
        const int GW = 512, GH = 64;
        var rng = new System.Random(7);
        _hGradTex = new Texture2D(GW, GH, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < GH; y++)
        for (int x = 0; x < GW; x++)
        {
            float u = x / (GW - 1f);
            float a = Mathf.Pow(1f - Mathf.Clamp01(u / 0.6f), 1.6f);
            a += ((float)rng.NextDouble() - 0.5f) * (2f / 255f);
            _hGradTex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(a)));
        }
        _hGradTex.Apply();

        // 비네트
        const int V = 256;
        _vignetteTex = new Texture2D(V, V, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < V; y++)
        for (int x = 0; x < V; x++)
        {
            float dx = (x / (V - 1f) - 0.5f) * 2f, dy = (y / (V - 1f) - 0.5f) * 2f;
            float d = Mathf.Sqrt(dx * dx * 0.8f + dy * dy * 1.1f);
            float va = Mathf.SmoothStep(0.55f, 1.35f, d) + ((float)rng.NextDouble() - 0.5f) * (2f / 255f);
            _vignetteTex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(va)));
        }
        _vignetteTex.Apply();
    }

    // ── 헬퍼 ─────────────────────────────────────────────
    private static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    private static RawImage NewRaw(string name, Transform parent, Texture tex)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(RawImage));
        go.transform.SetParent(parent, false);
        var raw = go.GetComponent<RawImage>();
        raw.texture = tex;
        raw.raycastTarget = false;
        return raw;
    }

    private static void StretchFull(RectTransform r) => RuntimeUIKit.StretchFull(r);

    private static Text LeftText(RectTransform parent, string text, int size, Color color,
                                 float top, float height, bool bold = false,
                                 bool anchorBottom = false, float y = 0f)
    {
        var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var r = go.GetComponent<RectTransform>();
        if (anchorBottom)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 0f);
            r.anchoredPosition = new Vector2(0f, y);
        }
        else
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 1f);
            r.anchoredPosition = new Vector2(0f, top);
        }
        r.sizeDelta = new Vector2(1400f, height);

        var t = go.GetComponent<Text>();
        t.font               = RuntimeUIKit.DefaultFont;
        t.text               = text;
        t.fontSize           = size;
        t.color              = color;
        t.alignment          = TextAnchor.MiddleLeft;
        t.fontStyle          = bold ? FontStyle.Bold : FontStyle.Normal;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow   = VerticalWrapMode.Overflow;
        t.raycastTarget      = false;

        var shadow = go.AddComponent<Shadow>();
        shadow.effectColor    = new Color(0f, 0f, 0f, 0.7f);
        shadow.effectDistance = new Vector2(2f, -2f);
        return t;
    }

    // ── 메뉴 동작 ─────────────────────────────────────────
    private void OnStart()
    {
        if (_busy) return;
        StartCoroutine(CloseAndStart());
    }

    private IEnumerator CloseAndStart()
    {
        _busy = true;
        _busyLeaving = true;
        float t = 0f;
        bool briefingInThisScene = FindObjectOfType<MissionBriefingUI>() != null;

        // 출격 음성 + 자막 (음성 파일이 있을 때)
        float voiceEndsAt = PlayDepartVoice();

        // 3D 무대: 글자·메뉴를 먼저 걷어내고, 전차장이 해치를 닫으며 카메라가 다가가는 연출
        if (_stageMode && _stage != null && !briefingInThisScene)
        {
            var departRoutine = StartCoroutine(_stage.PlayDepart());
            if (engineStartClip != null) StartCoroutine(EngineStartAfter(engineStartAt));
            float f = 0f;
            while (f < 0.45f)
            {
                f += Time.unscaledDeltaTime;
                foreach (var g in _departFade) if (g != null) g.alpha = 1f - Mathf.Clamp01(f / 0.45f);
                yield return null;
            }
            yield return departRoutine;
        }

        // 음성이 아직 남았으면 끝날 때까지 기다림 (말이 끊기지 않게)
        while (Time.unscaledTime < voiceEndsAt) yield return null;

        // 별도 TitleScene이면 검정으로 덮은 뒤 다음 씬을 불러옴
        CanvasGroup black = null;
        if (!briefingInThisScene)
        {
            black = RuntimeUIKit.CreateCanvas("TitleLeaveFade", 32760, transform);
            RuntimeUIKit.AddPanel(black.transform, Color.black);
            black.alpha = 0f;
        }

        float startVol = _music != null ? _music.volume : 0f;
        float bgmStart = _bgm != null ? _bgm.volume : 0f;
        while (t < fadeOut)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / fadeOut);
            if (black != null) black.alpha = k;
            else               _cg.alpha = 1f - k;
            if (_music != null) _music.volume = startVol * (1f - k);
            if (_bgm != null) _bgm.volume = bgmStart * (1f - k);
            yield return null;
        }

        if (!briefingInThisScene)
        {
            UnityEngine.SceneManagement.SceneManager.LoadScene(nextSceneName);
            yield break;
        }
        IsShowing = false;      // → 같은 씬의 MissionBriefingUI가 연출 시작
        Destroy(gameObject);
    }

    /// <summary>
    /// 출격 음성: 인게임 승무원 음성과 같은 순서로 재생
    ///   무전 켜짐 클릭 → (짧은 간격) → 음성(radio 믹서 그룹) + 자막 → 무전 꺼짐 클릭
    /// 전체가 끝나는 시각(unscaled)을 돌려준다. 음성 파일이 없으면 0.
    /// </summary>
    private float PlayDepartVoice()
    {
        var clip = departVoice != null ? departVoice : Resources.Load<AudioClip>(ResDir + "depart_voice");
        if (clip == null) return 0f;

        var onClip  = PickRandom(radioOn);
        var offClip = PickRandom(radioOff);
        float total = (onClip != null ? onClip.length : 0f) + crewVoiceStartDelay + clip.length
                    + (offClip != null ? offClip.length : 0f);

        if (_music != null) _music.volume *= 0.4f;      // 음성이 잘 들리게 음악을 낮춤
        if (_bgm != null) _bgm.volume *= 0.4f;
        StartCoroutine(DepartVoiceRoutine(clip, onClip, offClip));
        return Time.unscaledTime + total + 0.1f;
    }

    private IEnumerator DepartVoiceRoutine(AudioClip voice, AudioClip onClip, AudioClip offClip)
    {
        var normal = gameObject.AddComponent<AudioSource>();   // 클릭음: 효과 없이 (인게임 normalSource와 동일)
        normal.spatialBlend = 0f;
        var radio = gameObject.AddComponent<AudioSource>();    // 음성: 무전 믹서 그룹 (인게임 radioSource와 동일)
        radio.spatialBlend = 0f;
        radio.outputAudioMixerGroup = radioGroup;

        if (onClip != null)
        {
            normal.PlayOneShot(onClip, radioOnVolume);
            yield return new WaitForSecondsRealtime(onClip.length);
        }
        if (crewVoiceStartDelay > 0f) yield return new WaitForSecondsRealtime(crewVoiceStartDelay);

        // 인게임 승무원 자막과 같은 컴포넌트·형식으로 표시 (타이틀 화면보다 위에 보이도록 정렬 순서만 올림)
        var subGo = new GameObject("CrewSubtitleOverlay");
        subGo.transform.SetParent(transform, false);   // 타이틀과 함께 사라짐 (전투 씬의 자막과 섞이지 않게)
        var overlay = subGo.AddComponent<CrewSubtitleOverlay>();
        overlay.SetSortingOrder(32000);
        overlay.ShowLine(departSpeaker, departSubtitleKo, voice.length);

        radio.PlayOneShot(voice, departVoiceVolume);
        yield return new WaitForSecondsRealtime(voice.length);

        if (offClip != null) normal.PlayOneShot(offClip, radioOffVolume);
    }

    /// <summary>엔진 시동음: 씬이 바뀌어도 이어지도록 따로 두고, 다음 씬이 뜨면 서서히 줄여 끈다.</summary>
    private IEnumerator EngineStartAfter(float delay)
    {
        yield return new WaitForSecondsRealtime(delay);
        var go = new GameObject("EngineStartCarry");
        DontDestroyOnLoad(go);
        var src = go.AddComponent<AudioSource>();
        src.clip = engineStartClip;
        src.volume = engineStartVolume;
        src.spatialBlend = 0f;
        src.Play();
        go.AddComponent<CarryOverFade>().Init(src, 2.5f);
    }

    /// <summary>씬이 바뀐 뒤 소리를 서서히 줄이고 스스로 사라지는 도우미 (끝까지 재생되면 그대로 사라짐)</summary>
    private class CarryOverFade : MonoBehaviour
    {
        private AudioSource _src;
        private float _fade;
        private bool  _fading;

        public void Init(AudioSource src, float fade)
        {
            _src = src;
            _fade = fade;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnLoaded;
        }

        private void OnDestroy() => UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnLoaded;

        private void OnLoaded(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m)
        {
            if (!_fading) { _fading = true; StartCoroutine(FadeOut()); }
        }

        private IEnumerator FadeOut()
        {
            float v = _src.volume, t = 0f;
            while (t < _fade && _src != null && _src.isPlaying)
            {
                t += Time.unscaledDeltaTime;
                _src.volume = v * (1f - t / _fade);
                yield return null;
            }
            Destroy(gameObject);
        }

        private void Update()
        {
            if (_src != null && !_src.isPlaying) Destroy(gameObject);
        }
    }

    private static AudioClip PickRandom(AudioClip[] clips)
    {
        if (clips == null || clips.Length == 0) return null;
        return clips[Random.Range(0, clips.Length)];
    }

    private void OnManual()
    {
        if (_busy) return;
        if (_manual == null)
        {
            var go = new GameObject("TitleControlsManual");
            go.transform.SetParent(transform, false);
            _manual = go.AddComponent<ControlsManualUI>();
        }

        // 교범 캔버스가 타이틀보다 아래 순서라서, 보는 동안 타이틀을 숨기고 클릭도 막는다
        _cg.alpha = 0f;
        _cg.blocksRaycasts = false;
        _manual.Open(() =>
        {
            if (_cg == null) return;
            _cg.alpha = 1f;
            _cg.blocksRaycasts = true;
        });
    }

    private void OnQuit()
    {
        if (_busy) return;
        GameFlowBootstrap.QuitGame();
    }
}
