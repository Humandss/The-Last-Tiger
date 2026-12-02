using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 내 전차에 불이 붙으면 실내에 연기가 점점 차오름 (해치 안 화면에서 보임).
///  - 불이 붙어 있는 동안 연기 양(0~1)이 약 25초에 걸쳐 가득 참. 불이 꺼지면 환풍기로 약 20초에 걸쳐 빠짐
///  - 연기 덩어리: 아래(바구니 밑·엔진 쪽 뒤)에서 스며 올라와 천장에 고임 (TigerInteriorView.Layer에 그림)
///  - 화면 뿌연 막: 가득 찰수록 회갈색으로 뿌옇게, 위쪽이 더 짙음 (해치 안에 있을 때만)
/// 해치 밖에 나와 있어도 실내 연기 양은 계속 계산됨 (다시 들어가면 이미 차 있음).
/// </summary>
public class InteriorSmokeFx : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (FindObjectOfType<InteriorSmokeFx>() != null) return;
        var go = new GameObject("InteriorSmokeFx");
        DontDestroyOnLoad(go);
        go.AddComponent<InteriorSmokeFx>();
    }

    [SerializeField] private float fillSeconds = 25f;
    [SerializeField] private float clearSeconds = 20f;
    [SerializeField, Range(0f, 1f)] private float maxHaze = 0.62f;

    private float _density, _emitAcc;
    private ParticleSystem _ps;
    private Image _haze, _hazeTop;
    private TigerInteriorView _view;
    private ModuleManager _mm;

    /// <summary>실내 연기 양 0~1 (다른 연출이 참고할 수 있게)</summary>
    public static float Density { get; private set; }

    private void Update()
    {
        var view = TigerInteriorView.Instance;
        if (view != _view) { _view = view; _mm = null; _density = 0f; }
        if (_view == null || _view.Turret == null) { SetHaze(0f); Density = 0f; return; }
        if (_mm == null) _mm = _view.Turret.GetComponentInParent<ModuleManager>();

        bool fire = _mm != null && _mm.IsOnFire;
        float dt = Time.deltaTime;
        _density = fire ? Mathf.Min(1f, _density + dt / fillSeconds) : Mathf.Max(0f, _density - dt / clearSeconds);
        Density = _density;

        bool inside = TigerInteriorView.Active;
        if (fire && inside && Ensure()) Emit(dt);
        float shown = inside ? Mathf.SmoothStep(0f, 1f, _density) * Mathf.Clamp01(CommanderHatch.Inside01 * 1.5f) : 0f;
        SetHaze(shown);
    }

    private void Emit(float dt)
    {
        // 처음엔 가늘게 스며들다가 점점 많이
        _emitAcc += dt * Mathf.Lerp(3f, 22f, _density);
        int n = Mathf.FloorToInt(_emitAcc);
        if (n <= 0) return;
        _emitAcc -= n;
        _view.InteriorVolume(out var min, out var max);
        var tr = _view.Turret;
        for (int i = 0; i < n; i++)
        {
            // 아래·뒤(엔진 쪽)에서 많이 올라옴, 일부는 이미 위에 고인 곳에
            bool low = Random.value < 0.65f;
            var lp = new Vector3(
                Random.Range(min.x, max.x),
                low ? Random.Range(min.y, Mathf.Lerp(min.y, max.y, 0.3f)) : Random.Range(Mathf.Lerp(min.y, max.y, 0.55f), max.y),
                low ? Random.Range(min.z, Mathf.Lerp(min.z, max.z, 0.5f)) : Random.Range(min.z, max.z));
            float g = Random.Range(0.16f, 0.3f);
            _ps.Emit(new ParticleSystem.EmitParams
            {
                position = tr.TransformPoint(lp),
                velocity = tr.up * Random.Range(0.05f, 0.25f) + Random.insideUnitSphere * 0.08f,
                startSize = Random.Range(0.35f, 0.8f),
                startLifetime = Random.Range(7f, 12f),
                startColor = new Color(g, g * 0.96f, g * 0.9f, Random.Range(0.18f, 0.32f) * Mathf.Lerp(0.6f, 1f, _density)),
                rotation = Random.Range(0f, 360f)
            }, 1);
        }
    }

    private void SetHaze(float a)
    {
        if (_haze == null)
        {
            if (a <= 0.001f) return;
            BuildHaze();
        }
        _haze.color = new Color(0.2f, 0.19f, 0.17f, a * maxHaze);
        _hazeTop.color = new Color(0.12f, 0.115f, 0.1f, a * maxHaze * 0.6f);
        bool on = a > 0.001f;
        if (_haze.enabled != on) { _haze.enabled = on; _hazeTop.enabled = on; }
    }

    private void BuildHaze()
    {
        var cgo = new GameObject("InteriorSmokeHaze", typeof(Canvas));
        cgo.transform.SetParent(transform, false);
        var c = cgo.GetComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = 150;   // HUD·자막(20000)보다 아래: 글씨는 그대로 읽힘
        _haze = Full(cgo.transform, "Haze", null);
        // 위쪽이 더 짙음 (연기는 천장에 고임)
        var tex = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 64; y++) tex.SetPixel(0, y, new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, y / 63f)));
        tex.Apply();
        _hazeTop = Full(cgo.transform, "HazeTop", Sprite.Create(tex, new Rect(0, 0, 1, 64), new Vector2(0.5f, 0.5f)));
    }

    private static Image Full(Transform parent, string name, Sprite sprite)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        var img = go.GetComponent<Image>();
        img.sprite = sprite; img.raycastTarget = false; img.color = new Color(0f, 0f, 0f, 0f);
        return img;
    }

    /// <summary>게임 시작 로딩 때 미리 만들어 둠 (GamePrewarm)</summary>
    public void Prewarm() => Ensure();

    private bool Ensure()
    {
        if (_ps != null) return true;
        var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null) return false;
        var mat = CookOffFx.Mat(sh, CookOffFx.Puff(128), false, "InteriorSmoke");
        CookOffFx.EnableSoftParticles(mat);
        _ps = CookOffFx.Make("InteriorSmokeParticles", mat, -0.004f, 0.6f, 600);
        _ps.gameObject.layer = TigerInteriorView.Layer;
        CookOffFx.Fade(_ps, new[] { (0f, 0f), (0.15f, 1f), (0.75f, 0.85f), (1f, 0f) }, Color.white);
        CookOffFx.Grow(_ps, 1f, 2.6f);
        var rot = _ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
        return true;
    }
}
