using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// 피격 충격 연출 (플레이어 = 전차장 시점):
///  - 귀 울림: "삐이이—" (코드로 만든 소리, 다른 소리의 먹먹함 필터를 받지 않음)
///  - 먹먹함: 듣는 소리 전체를 낮은음만 남게 (AudioListener에 로우패스)
///  - 시야: 가장자리부터 어두워지는 비네트 + 화면 어둡게 + 색이 빠지고 흐려짐 (URP 후처리)
/// fatal = 사망 (끝까지 어두워지고 다음 씬에서 저절로 사라짐), 아니면 부상 (몇 초 뒤 회복).
/// </summary>
public class ShellShockFx : MonoBehaviour
{
    private static ShellShockFx _cur;
    private static AudioClip _ringClip;
    private static Texture2D _vigTex;

    /// <summary>fatal: 사망 연출 (duration 동안 어두워짐). 아니면 부상: duration 동안 왔다가 사라짐</summary>
    public static void Play(bool fatal, float duration)
    {
        if (_cur != null)
        {
            if (_cur._fatal) return;         // 이미 사망 연출 중
            Destroy(_cur.gameObject);
        }
        var go = new GameObject(fatal ? "ShellShockFx_Fatal" : "ShellShockFx");
        _cur = go.AddComponent<ShellShockFx>();
        _cur._fatal = fatal;
        _cur._dur = Mathf.Max(0.5f, duration);
    }

    private bool _fatal;
    private float _dur, _t;
    private AudioSource _ring;
    private AudioLowPassFilter _lp;
    private bool _lpAdded; private float _lpOrigCutoff; private bool _lpOrigEnabled;
    private Volume _vol; private VolumeProfile _profile; private ColorAdjustments _color; private DepthOfField _dof;
    private Image _vig, _dark;

    private void Start()
    {
        // 귀 울림
        _ring = gameObject.AddComponent<AudioSource>();
        // 녹음된 포탄 충격 귀 울림 (Squad 44, 약 10초) — 없으면 코드로 만든 "삐—"
        var rec = Resources.Load<AudioClip>("Sound/ShellShock/wounded_shellshock_01");
        _ring.clip = rec != null ? rec : RingClip();
        _ring.loop = rec == null;
        _ring.spatialBlend = 0f;
        _ring.volume = 0f;
        _ring.bypassListenerEffects = true;   // 먹먹함 필터 밖에서 또렷하게
        _ring.bypassReverbZones = true;
        _ring.ignoreListenerPause = true;
        _ring.Play();
        // 몸에 맞은 충격음 (1인칭 "퍽")
        var hits = Resources.LoadAll<AudioClip>("Sound/ShellShock");
        var hitList = new System.Collections.Generic.List<AudioClip>();
        foreach (var c in hits) if (c.name.StartsWith("1P_hit")) hitList.Add(c);
        if (hitList.Count > 0)
        {
            var thud = gameObject.AddComponent<AudioSource>();   // 귀 울림 소리 크기(처음엔 0)와 따로
            thud.spatialBlend = 0f; thud.bypassListenerEffects = true; thud.playOnAwake = false;
            thud.PlayOneShot(hitList[Random.Range(0, hitList.Count)], _fatal ? 1f : 0.8f);
        }
        Debug.Log($"[ShellShock] {(_fatal ? "사망" : "부상")} 연출 시작: 귀 울림 {(_ring.clip != null ? _ring.clip.name : "없음")}, 충격음 {hitList.Count}개, 리스너 {(_lp != null ? "있음" : "없음")}, 전체 음량 {AudioListener.volume:0.00}, 일시정지 {AudioListener.pause}");

        // 먹먹함
        var listener = FindObjectOfType<AudioListener>();
        if (listener != null)
        {
            _lp = listener.GetComponent<AudioLowPassFilter>();
            if (_lp == null) { _lp = listener.gameObject.AddComponent<AudioLowPassFilter>(); _lpAdded = true; _lp.cutoffFrequency = 22000f; }
            else { _lpOrigCutoff = _lp.cutoffFrequency; _lpOrigEnabled = _lp.enabled; }
            _lp.enabled = true;
            _lp.lowpassResonanceQ = 1f;
        }

        // 후처리: 색 빠짐 + 흐림
        _profile = ScriptableObject.CreateInstance<VolumeProfile>();
        _color = _profile.Add<ColorAdjustments>(true);
        _dof = _profile.Add<DepthOfField>(true);
        _dof.mode.Override(DepthOfFieldMode.Gaussian);
        _dof.gaussianStart.Override(0f);
        _dof.gaussianEnd.Override(500f);
        _dof.gaussianMaxRadius.Override(1.5f);
        _dof.highQualitySampling.Override(true);
        _vol = gameObject.AddComponent<Volume>();
        _vol.isGlobal = true;
        _vol.priority = 200f;
        _vol.sharedProfile = _profile;
        _vol.weight = 0f;

        // 화면 위 비네트·어둡게 (사망 페이드 캔버스 32767 바로 아래)
        var cgo = new GameObject("ShellShockCanvas", typeof(Canvas));
        cgo.transform.SetParent(transform, false);
        var canvas = cgo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        _dark = FullScreen(cgo.transform, "Dark", null, Color.black);
        _vig = FullScreen(cgo.transform, "Vignette", VignetteSprite(), Color.black);
        _dark.color = new Color(0f, 0f, 0f, 0f);
        _vig.color = new Color(0f, 0f, 0f, 0f);
        Apply(0f, 0f, 0f);
    }

    private void Update()
    {
        _t += Time.unscaledDeltaTime;
        if (_fatal)
        {
            float u = Mathf.Clamp01(_t / _dur);
            float ring = Mathf.Clamp01(_t / 0.25f) * (1f - Mathf.InverseLerp(_dur - 0.6f, _dur + 0.3f, _t));
            Apply(Mathf.Clamp01(_t / 0.3f), ring * 0.9f, Mathf.SmoothStep(0f, 1f, u));
        }
        else
        {
            // 확 왔다가 (0.15초) 잠깐 머물고 서서히 풀림
            float up = Mathf.Clamp01(_t / 0.15f);
            float down = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(_dur * 0.35f, _dur, _t));
            float k = up * down;
            Apply(k, k * 0.4f, k * 0.55f);
            if (_t >= _dur) Destroy(gameObject);
        }
    }

    /// <summary>muffle 0~1 (먹먹함), ring = 귀 울림 크기, sight 0~1 (시야가 어두워지고 흐려짐)</summary>
    private void Apply(float muffle, float ring, float sight)
    {
        if (_ring != null) _ring.volume = ring;
        if (_lp != null) _lp.cutoffFrequency = Mathf.Lerp(22000f, 550f, Mathf.Pow(muffle, 0.6f));
        if (_vol != null)
        {
            _vol.weight = Mathf.Clamp01(sight * 1.5f);
            _color.saturation.Override(-75f * sight);
            _color.postExposure.Override(-1.2f * sight);
            _dof.gaussianEnd.Override(Mathf.Lerp(500f, 4f, sight));
        }
        if (_vig != null) _vig.color = new Color(0f, 0f, 0f, Mathf.Clamp01(sight * 1.6f));
        if (_dark != null) _dark.color = new Color(0f, 0f, 0f, _fatal ? sight * 0.75f : sight * 0.35f);
        if (_vig != null)
        {
            // 비네트가 조여 들어옴 (시야가 좁아짐)
            float s = Mathf.Lerp(1.6f, 1.0f, sight);
            _vig.rectTransform.localScale = new Vector3(s, s, 1f);
        }
    }

    private void OnDestroy()
    {
        if (_cur == this) _cur = null;
        if (_lp != null)
        {
            if (_lpAdded) Destroy(_lp);
            else { _lp.cutoffFrequency = _lpOrigCutoff; _lp.enabled = _lpOrigEnabled; }
        }
        if (_profile != null) Destroy(_profile);
    }

    private static Image FullScreen(Transform parent, string name, Sprite sprite, Color c)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        var img = go.GetComponent<Image>();
        img.sprite = sprite; img.color = c; img.raycastTarget = false;
        return img;
    }

    /// <summary>가운데는 투명, 가장자리로 갈수록 검게 (화면 비율로 늘여 씀)</summary>
    private static Sprite VignetteSprite()
    {
        if (_vigTex == null)
        {
            const int N = 256;
            _vigTex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "ShellShockVignette" };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / 1.4142f;
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.28f, 0.75f, d));
                    px[y * N + x] = new Color32(0, 0, 0, (byte)(a * 255f));
                }
            _vigTex.SetPixels32(px);
            _vigTex.Apply();
        }
        return Sprite.Create(_vigTex, new Rect(0, 0, _vigTex.width, _vigTex.height), new Vector2(0.5f, 0.5f));
    }

    /// <summary>귀 울림: 약 3.9kHz 두 음이 살짝 어긋나 "삐이이—" 하고 맥놀이, 이음새 없이 반복되게 정수 주기</summary>
    private static AudioClip RingClip()
    {
        if (_ringClip != null) return _ringClip;
        const int sr = 44100; const float len = 2f;
        int n = (int)(sr * len);
        var d = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            d[i] = 0.32f * Mathf.Sin(2f * Mathf.PI * 3900f * t)
                 + 0.18f * Mathf.Sin(2f * Mathf.PI * 3903f * t)
                 + 0.05f * Mathf.Sin(2f * Mathf.PI * 7800f * t);
        }
        _ringClip = AudioClip.Create("Tinnitus", n, 1, sr, false);
        _ringClip.SetData(d, 0);
        return _ringClip;
    }
}
